using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GalacticDisk
{
    // A logical binary file: legacy single file, or a small index and adjacent parts.
    // Part names are derived locally; an index can never refer outside its directory.
    internal static class ChunkedFile
    {
        internal const int ChunkBytes=90000000; // Decimal MB, below both common GitHub limits.
        internal const int IndexBytes=56;
        private const string Magic="GDCHNK01";
        private sealed class Index
        {
            internal long length;internal int size,count;internal string id;
            internal string Part(string path,int i){return path+"."+id.Substring(0,16)+".part"+i.ToString("D4",System.Globalization.CultureInfo.InvariantCulture);}
        }
        private static Index ReadIndex(Stream file)
        {
            if(file.Length<8)return null;var reader=new BinaryReader(file,Encoding.ASCII,true);
            if(Encoding.ASCII.GetString(reader.ReadBytes(8))!=Magic)return null;
            if(file.Length!=IndexBytes)throw new InvalidDataException("Chunk index is truncated or has trailing data.");
            var index=new Index{length=reader.ReadInt64(),size=reader.ReadInt32(),count=reader.ReadInt32(),id=Encoding.ASCII.GetString(reader.ReadBytes(32))};
            if(index.length<=0||index.length>2147483648L||index.size<1||index.size>ChunkBytes||index.count<1||index.count>4096||index.count!=(index.length+index.size-1)/index.size)throw new InvalidDataException("Invalid chunk index dimensions.");
            foreach(char c in index.id)if(!((c>='0'&&c<='9')||(c>='a'&&c<='f')))throw new InvalidDataException("Invalid chunk generation identifier.");return index;
        }
        private static Index ReadIndex(string path){using(var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))return ReadIndex(file);}
        internal static Stream OpenRead(string path)
        {
            var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
            try{var index=ReadIndex(file);if(index==null){file.Position=0;return file;}var parts=new PartsStream(path,index);file.Dispose();return parts;}
            catch{file.Dispose();throw;}
        }
        internal static long StoredLength(string path)
        {
            var file=new FileInfo(path);Index index;try{index=ReadIndex(path);}catch(InvalidDataException){return file.Length;}
            if(index==null)return file.Length;long length=file.Length;for(int i=0;i<index.count;i++){var p=new FileInfo(index.Part(path,i));if(p.Exists)length+=p.Length;}return length;
        }
        internal static void Delete(string path)
        {
            Index index=null;try{if(File.Exists(path))index=ReadIndex(path);}catch(InvalidDataException){}
            File.Delete(path);if(index!=null)for(int i=0;i<index.count;i++)File.Delete(index.Part(path,i));
        }
        internal static bool IsReferencedPart(string path,string parent)
        {
            try{var index=ReadIndex(parent);if(index!=null)for(int i=0;i<index.count;i++)if(string.Equals(path,index.Part(parent,i),StringComparison.OrdinalIgnoreCase))return true;}catch(IOException){}catch(InvalidDataException){}return false;
        }
        // Encoding and splitting happen before publication, including on background writers.
        // Until Commit, existing readers continue to see the complete previous generation.
        internal static Publication Prepare(string path,string temporary,Action check=null,int chunkBytes=ChunkBytes)
        {
            if(chunkBytes<1||chunkBytes>ChunkBytes)throw new ArgumentOutOfRangeException("chunkBytes");var output=new Publication(path,temporary);
            try
            {
                long length=new FileInfo(temporary).Length;if(length<=chunkBytes)return output;
                if(length>2147483648L||(length+chunkBytes-1)/chunkBytes>4096)throw new InvalidDataException("Chunked file exceeds supported dimensions.");
                var index=new Index{length=length,size=chunkBytes,count=(int)((length+chunkBytes-1)/chunkBytes),id=Guid.NewGuid().ToString("N")};var buffer=new byte[1048576];
                using(var source=File.OpenRead(temporary))for(int i=0;i<index.count;i++)
                {
                    string part=index.Part(path,i);using(var target=File.Open(part,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    {
                        output.parts.Add(part);long remaining=Math.Min(chunkBytes,length-source.Position);
                        while(remaining>0){check?.Invoke();int count=source.Read(buffer,0,(int)Math.Min(buffer.Length,remaining));if(count==0)throw new EndOfStreamException();target.Write(buffer,0,count);remaining-=count;}target.Flush();
                    }
                }
                check?.Invoke();using(var writer=new BinaryWriter(File.Open(temporary,FileMode.Create,FileAccess.Write,FileShare.None),Encoding.ASCII))
                {writer.Write(Encoding.ASCII.GetBytes(Magic));writer.Write(index.length);writer.Write(index.size);writer.Write(index.count);writer.Write(Encoding.ASCII.GetBytes(index.id));}
                return output;
            }
            catch{output.Dispose();throw;}
        }
        internal sealed class Publication:IDisposable
        {
            private readonly string path;private string temporary;internal readonly List<string> parts=new List<string>();
            internal Publication(string path,string temporary){this.path=path;this.temporary=temporary;}
            internal void Commit()
            {
                if(temporary==null)throw new InvalidOperationException("Chunked publication already finalized.");Index old=null;try{if(File.Exists(path))old=ReadIndex(path);}catch(InvalidDataException){}
                if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);temporary=null;parts.Clear();
                // Open readers hold delete-sharing handles to the old generation.
                if(old!=null)for(int i=0;i<old.count;i++)try{File.Delete(old.Part(path,i));}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            public void Dispose(){if(temporary==null)return;TryDelete(temporary);foreach(var part in parts)TryDelete(part);temporary=null;parts.Clear();}
            private static void TryDelete(string path){try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
        private sealed class PartsStream:Stream
        {
            private readonly Index index;private readonly List<FileStream> files=new List<FileStream>();private long position;private bool disposed;
            internal PartsStream(string path,Index index)
            {
                this.index=index;try{for(int i=0;i<index.count;i++){var file=File.Open(index.Part(path,i),FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);files.Add(file);if(file.Length!=Math.Min(index.size,index.length-(long)i*index.size))throw new InvalidDataException("Missing or truncated chunk: "+file.Name);}}catch{Dispose();throw;}
            }
            public override int Read(byte[] buffer,int offset,int count)
            {
                if(disposed)throw new ObjectDisposedException("Chunked file");if(buffer==null)throw new ArgumentNullException("buffer");if(offset<0||count<0||offset>buffer.Length-count)throw new ArgumentOutOfRangeException();int total=0;
                while(count>0&&position<index.length){int part=(int)(position/index.size);var file=files[part];file.Position=position%index.size;int n=file.Read(buffer,offset,(int)Math.Min(count,file.Length-file.Position));if(n==0)throw new EndOfStreamException("Chunk changed while reading.");position+=n;offset+=n;count-=n;total+=n;}return total;
            }
            public override long Seek(long offset,SeekOrigin origin){long next=checked((origin==SeekOrigin.Begin?0:origin==SeekOrigin.Current?position:origin==SeekOrigin.End?index.length:throw new ArgumentException("Invalid seek origin."))+offset);if(next<0)throw new IOException("Cannot seek before the file.");position=next;return position;}
            protected override void Dispose(bool disposing){if(disposing&&!disposed){foreach(var file in files)file.Dispose();disposed=true;}base.Dispose(disposing);}
            public override bool CanRead{get{return !disposed;}}public override bool CanSeek{get{return !disposed;}}public override bool CanWrite{get{return false;}}
            public override long Length{get{return index.length;}}public override long Position{get{return position;}set{Seek(value,SeekOrigin.Begin);}}
            public override void Flush(){}public override void SetLength(long value){throw new NotSupportedException();}public override void Write(byte[] buffer,int offset,int count){throw new NotSupportedException();}
        }
    }
}
