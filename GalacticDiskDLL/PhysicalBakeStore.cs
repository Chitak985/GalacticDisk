using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace GalacticDisk
{
    // Explicit binary records only: no object deserialization or executable payloads.
    internal static class PhysicalBakeStore
    {
        private const uint Magic=0x43424447; // GDBC
        private const int Version=1,HeaderBytes=84;
        private const long MaxBytes=2147483648;
        internal static int Hits,Misses,Writes;
        internal static string Root {get{return Path.Combine(Path.GetFullPath(KSPUtil.ApplicationRootPath),"GameData","GalacticDisk","PluginData","V3Cache");}}
        internal static byte[] Digest(string key)
        {
            string version=Application.unityVersion+"|"+typeof(PhysicalBakeStore).Assembly.ManifestModule.ModuleVersionId+"|"+key;
            using(var sha=SHA256.Create())return sha.ComputeHash(Encoding.UTF8.GetBytes(version));
        }
        internal static string Extension(int kind)
        {
            switch(kind){case 1:return ".gdphysical";case 2:return ".gdstars";case 3:return ".gdlegacycloud";case 4:return ".gdlegacystars";case 5:return ".gdv2structure";case 6:return ".gdparticles";default:throw new ArgumentException("Unknown generated cache kind.");}
        }
        internal static string PathFor(int kind,string key){return Path.Combine(Root,BitConverter.ToString(Digest(key)).Replace("-","").ToLowerInvariant()+Extension(kind));}
        internal static T Read<T>(int kind,string key,Func<BinaryReader,T> read) where T:class
        {
            try
            {
                string path=PathFor(kind,key);Stream prepared;Exception failure;object typed;IDisposable lease;Action publish;
                var state=BackgroundBakeReader.Take(path,typeof(T),out prepared,out typed,out lease,out failure,out publish);if(state==BackgroundBakeReader.Result.Missing){Misses++;return null;}if(state==BackgroundBakeReader.Result.Failed)throw failure;
                if(typed!=null){using(lease){publish?.Invoke();Hits++;DiskCachePolicy.Touch(path);return (T)typed;}}
                T restored=null;Action<Stream> decode=stream=>{using(var payload=new BinaryReader(stream,Encoding.UTF8,true)){restored=read(payload);if(stream.ReadByte()!=-1)throw new InvalidDataException("Unexpected trailing cache data.");}};
                if(state==BackgroundBakeReader.Result.Ready){using(prepared)decode(prepared);}
                else {if(!File.Exists(path)){Misses++;return null;}Decode(path,kind,Digest(key),decode);}
                Hits++;DiskCachePolicy.Touch(path);return restored;
            }
            catch(Exception e){if(!Expected(e))throw;Misses++;Debug.LogWarning("[GalacticDisk] Ignoring generated cache: "+e.Message+" Regenerating normally.");return null;}
        }
        // Pure file/numeric work. Requests capture Unity version, root and key digest
        // on the main thread before this method can be called by a worker.
        internal static void Decode(string path,int kind,byte[] digest,Action<Stream> decode,Action check=null)
        {
            using(var file=ChunkedFile.OpenRead(path))
            {
                Stream input=check==null?(Stream)file:new CheckedReadStream(file,check);
                using(var reader=new BinaryReader(input,Encoding.UTF8,true))
                {
                    if(input.Length<HeaderBytes||input.Length>MaxBytes||reader.ReadUInt32()!=Magic||reader.ReadInt32()!=Version||reader.ReadInt32()!=kind)throw new InvalidDataException("Cache header/version is invalid.");
                    if(!Equal(reader.ReadBytes(32),digest))throw new InvalidDataException("Cache key does not match.");
                    byte[] expected=reader.ReadBytes(32);long length=reader.ReadInt64();if(length!=input.Length-HeaderBytes)throw new InvalidDataException("Cache length does not match.");
                    if(!Equal(expected,CacheChecksum.Compute(input)))throw new InvalidDataException("Cache checksum does not match.");input.Position=HeaderBytes;
                    using(var compressed=kind==6?null:new DeflateStream(input,CompressionMode.Decompress,true))using(var bounded=new LimitedReadStream(compressed??input,MaxBytes))decode(bounded);
                }
            }
        }
        internal static void Write(int kind,string key,Action<BinaryWriter> write)
        {
            PreparedWrite prepared=null;
            try{prepared=PrepareWrite(PathFor(kind,key),kind,Digest(key),(long)DiskCachePolicy.Settings.maxDiskMiB*1048576,write);prepared.Commit();}
            catch(Exception error){if(!Expected(error))throw;WarnWrite(error);}
            finally{prepared?.Dispose();}
        }
        // File/numeric work only. Target, digest and quota are captured on main.
        internal static PreparedWrite PrepareWrite(string path,int kind,byte[] digest,long limitBytes,Action<BinaryWriter> write,Action check=null)
        {
            string temporary=null;
            try
            {
                check?.Invoke();Directory.CreateDirectory(Path.GetDirectoryName(path));temporary=path+"."+Guid.NewGuid().ToString("N").Substring(0,16)+".tmp";
                long bytes;
                using(var file=File.Open(temporary,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))using(var header=new BinaryWriter(file,Encoding.UTF8,true))
                {
                    header.Write(Magic);header.Write(Version);header.Write(kind);header.Write(digest);header.Write(new byte[32]);header.Write((long)0);header.Flush();
                    using(var compressed=kind==6?null:new DeflateStream(file,System.IO.Compression.CompressionLevel.Fastest,true))
                    {
                        Stream output=compressed??(Stream)file;if(check!=null)output=new CheckedWriteStream(output,check);
                        using(var payload=new BinaryWriter(output,Encoding.UTF8,true))write(payload);
                    }
                    check?.Invoke();bytes=file.Length;long length=bytes-HeaderBytes;
                    long storedBytes=bytes+(bytes>ChunkedFile.ChunkBytes?ChunkedFile.IndexBytes:0);
                    if(bytes>MaxBytes||(limitBytes>0&&storedBytes>limitBytes))throw new InvalidDataException("Cache file exceeds the configured size budget; leaving this model uncached.");
                    file.Position=HeaderBytes;byte[] hash=CacheChecksum.Compute(check==null?(Stream)file:new CheckedReadStream(file,check));
                    file.Position=44;header.Write(hash);header.Write(length);header.Flush();file.Flush();
                }
                check?.Invoke();return new PreparedWrite(path,ChunkedFile.Prepare(path,temporary,check),bytes);
            }
            catch{DeleteTemporary(temporary);throw;}
        }
        internal sealed class PreparedWrite:IDisposable
        {
            internal readonly string path;internal readonly long bytes;private ChunkedFile.Publication publication;
            internal PreparedWrite(string path,ChunkedFile.Publication publication,long bytes){this.path=path;this.publication=publication;this.bytes=bytes;}
            internal void Commit()
            {
                if(publication==null)throw new InvalidOperationException("Generated cache write has already been finalized.");
                long replaced=File.Exists(path)?ChunkedFile.StoredLength(path):0;
                publication.Commit();publication.Dispose();publication=null;Writes++;DiskCachePolicy.Published(path,ChunkedFile.StoredLength(path),replaced);
            }
            public void Dispose(){publication?.Dispose();publication=null;}
        }
        internal static void Publish(PreparedWrite prepared)
        {
            try{prepared.Commit();}catch(Exception error){if(!Expected(error))throw;WarnWrite(error);}finally{prepared.Dispose();}
        }
        internal static void WarnWrite(Exception error){Debug.LogWarning("[GalacticDisk] Could not save generated cache: "+error.Message+" Rendering continues normally.");}
        private static void DeleteTemporary(string temporary){if(temporary==null)return;try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}}
        private sealed class CheckedWriteStream:Stream
        {
            private readonly Stream output;private readonly Action check;
            internal CheckedWriteStream(Stream output,Action check){this.output=output;this.check=check;}
            public override void Write(byte[] buffer,int offset,int count){check();output.Write(buffer,offset,count);}
            public override void WriteByte(byte value){check();output.WriteByte(value);}
            public override void Flush(){check();output.Flush();}
            public override bool CanRead{get{return false;}}public override bool CanSeek{get{return false;}}public override bool CanWrite{get{return true;}}
            public override long Length{get{throw new NotSupportedException();}}public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
            public override int Read(byte[] buffer,int offset,int count){throw new NotSupportedException();}public override long Seek(long offset,SeekOrigin origin){throw new NotSupportedException();}public override void SetLength(long value){throw new NotSupportedException();}
        }
        internal static bool Expected(Exception e){return e is IOException||e is InvalidDataException||e is UnauthorizedAccessException||e is System.Security.SecurityException||e is NotSupportedException||e is ArgumentException;}
        private static bool Equal(byte[] a,byte[] b){if(a.Length!=b.Length)return false;int different=0;for(int i=0;i<a.Length;i++)different|=a[i]^b[i];return different==0;}
        internal static void Vector(BinaryWriter w,Vector3 v){w.Write(v.x);w.Write(v.y);w.Write(v.z);}
        internal static Vector3 Vector(BinaryReader r){var v=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());if(!Finite(v.x)||!Finite(v.y)||!Finite(v.z))throw new InvalidDataException("Nonfinite cache vector.");return v;}
        internal static bool Finite(float value){return !float.IsNaN(value)&&!float.IsInfinity(value);}
        internal static void Count(BinaryReader r,int expected){if(r.ReadInt32()!=expected)throw new InvalidDataException("Cache array dimensions do not match.");}
        internal static void Colors(BinaryWriter w,Color[] values)
        {
            w.Write(values.Length);const int chunk=4096;var floats=new float[chunk*4];var bytes=new byte[chunk*16];
            for(int start=0;start<values.Length;start+=chunk)
            {
                int n=Math.Min(chunk,values.Length-start);for(int i=0;i<n;i++){var c=values[start+i];floats[i*4]=c.r;floats[i*4+1]=c.g;floats[i*4+2]=c.b;floats[i*4+3]=c.a;}
                Buffer.BlockCopy(floats,0,bytes,0,n*16);if(!BitConverter.IsLittleEndian)Swap(bytes,n*16);w.Write(bytes,0,n*16);
            }
        }
        internal static Color[] Colors(BinaryReader r,int expected)
        {
            Count(r,expected);var values=new Color[expected];const int chunk=4096;var floats=new float[chunk*4];var bytes=new byte[chunk*16];
            for(int start=0;start<values.Length;start+=chunk)
            {
                int n=Math.Min(chunk,values.Length-start),length=n*16,read=0;while(read<length){int got=r.Read(bytes,read,length-read);if(got==0)throw new EndOfStreamException();read+=got;}
                if(!BitConverter.IsLittleEndian)Swap(bytes,length);Buffer.BlockCopy(bytes,0,floats,0,length);
                for(int i=0;i<n;i++){int p=i*4;for(int j=0;j<4;j++)if(!Finite(floats[p+j]))throw new InvalidDataException("Nonfinite cache coefficient.");if(floats[p]<0||floats[p+1]<0||floats[p+2]<0)throw new InvalidDataException("Negative cache coefficient.");values[start+i]=new Color(floats[p],floats[p+1],floats[p+2],floats[p+3]);}
            }
            return values;
        }
        private static void Swap(byte[] data,int length){for(int i=0;i<length;i+=4){byte a=data[i],b=data[i+1];data[i]=data[i+3];data[i+1]=data[i+2];data[i+2]=b;data[i+3]=a;}}
        private sealed class LimitedReadStream:Stream
        {
            private readonly Stream input;private readonly long limit;private long read;
            internal LimitedReadStream(Stream input,long limit){this.input=input;this.limit=limit;}
            public override int Read(byte[] buffer,int offset,int count){int n=input.Read(buffer,offset,count);read+=n;if(read>limit)throw new InvalidDataException("Decompressed cache exceeds its limit.");return n;}
            public override int ReadByte(){var b=input.ReadByte();if(b>=0&&++read>limit)throw new InvalidDataException("Decompressed cache exceeds its limit.");return b;}
            public override bool CanRead{get{return true;}}public override bool CanSeek{get{return false;}}public override bool CanWrite{get{return false;}}
            public override long Length{get{throw new NotSupportedException();}}public override long Position{get{return read;}set{throw new NotSupportedException();}}
            public override void Flush(){}public override long Seek(long o,SeekOrigin s){throw new NotSupportedException();}public override void SetLength(long v){throw new NotSupportedException();}public override void Write(byte[] b,int o,int c){throw new NotSupportedException();}
        }
        internal sealed class CheckedReadStream:Stream
        {
            private readonly Stream input;private readonly Action check;
            internal CheckedReadStream(Stream input,Action check){this.input=input;this.check=check;}
            public override int Read(byte[] buffer,int offset,int count){check();return input.Read(buffer,offset,count);}public override int ReadByte(){check();return input.ReadByte();}
            public override bool CanRead{get{return true;}}public override bool CanSeek{get{return input.CanSeek;}}public override bool CanWrite{get{return false;}}
            public override long Length{get{return input.Length;}}public override long Position{get{return input.Position;}set{input.Position=value;}}
            public override void Flush(){}public override long Seek(long offset,SeekOrigin origin){return input.Seek(offset,origin);}public override void SetLength(long value){throw new NotSupportedException();}public override void Write(byte[] buffer,int offset,int count){throw new NotSupportedException();}
        }
    }
}
