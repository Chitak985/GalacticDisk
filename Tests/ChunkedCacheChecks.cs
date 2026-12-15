#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading;
using GalacticDisk;
using UnityEditor;
using UnityEngine;
using Random=System.Random;

public static class ChunkedCacheChecks
{
    private static int checks;
    private const string Folder="ChunkedCacheVerification";
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath(Folder+"/TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);
            StreamAndPublication();LargeCacheAndWorkers();QuotaAndOrphans();ActualFiles();
            File.WriteAllText(Folder+"/Checks.txt","PASS - "+checks+" checks; Unity "+Application.unityVersion+". Legacy and multipart streams, cross-boundary reads/seeks, atomic replacement with an open reader, cancellation cleanup, malformed/missing/truncated chunks, checksum rejection, automatic >90 MB publication, synchronous and typed/background readers, quota/group eviction, abandoned-part cleanup and actual migrated cache decoding.\n");Debug.Log("GALACTICDISK_CHUNKED_CACHE_PASSED: "+checks);
        }
        catch(Exception error){BackgroundBakeReader.Active?.Dispose();File.WriteAllText(Folder+"/Failure.txt",error.ToString());Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static void StreamAndPublication()
    {
        byte[] bytes=new byte[9327];new Random(512).NextBytes(bytes);string path=Path.GetFullPath(Folder+"/fixture.bin");File.WriteAllBytes(path,bytes);
        using(var raw=ChunkedFile.OpenRead(path))Require(raw.Length==bytes.Length&&raw.ReadByte()==bytes[0],"Single-file input remains supported");
        Split(path,bytes,257);Require(new FileInfo(path).Length==56&&ChunkedFile.StoredLength(path)==bytes.Length+56,"Index and storage accounting include every part");
        using(var stream=ChunkedFile.OpenRead(path))
        {
            var restored=new byte[bytes.Length];int got=stream.Read(restored,0,restored.Length);Require(got==bytes.Length&&restored.SequenceEqual(bytes),"Read spans all chunk boundaries exactly");
            foreach(int offset in new[]{0,1,255,256,257,258,513,bytes.Length-1,bytes.Length,bytes.Length+100})
            {stream.Seek(offset,SeekOrigin.Begin);Require(stream.ReadByte()==(offset<bytes.Length?bytes[offset]:-1),"Seek/read at "+offset);}
            stream.Seek(-3,SeekOrigin.End);var tail=new byte[10];Require(stream.Read(tail,2,8)==3&&tail[2]==bytes[bytes.Length-3]&&tail[4]==bytes[bytes.Length-1],"Short EOF read honors destination offset");
            stream.Seek(-2,SeekOrigin.Current);Require(stream.ReadByte()==bytes[bytes.Length-2],"Relative seek");
            bool negative=false;try{stream.Seek(-1,SeekOrigin.Begin);}catch(IOException){negative=true;}Require(negative,"Negative seek rejected");
            // Replacing a logical cache must not invalidate an already opened generation.
            byte[] next=bytes.Reverse().ToArray();Split(path,next,173);stream.Position=0;Require(stream.ReadByte()==bytes[0],"An open old reader survives atomic publication");
            using(var current=ChunkedFile.OpenRead(path))Require(current.ReadByte()==next[0],"New readers see the complete replacement");
        }
        string[] before=Directory.GetFiles(Folder,"fixture.bin.*");string temporary=path+".cancel.tmp";File.WriteAllBytes(temporary,bytes);int calls=0;bool cancelled=false;
        try{using(var pending=ChunkedFile.Prepare(path,temporary,()=>{if(++calls==3)throw new OperationCanceledException();},257))pending.Commit();}catch(OperationCanceledException){cancelled=true;}
        Require(cancelled&&!File.Exists(temporary)&&Directory.GetFiles(Folder,"fixture.bin.*").Length==before.Length,"Canceled split removes all private chunks without replacing old data");
        string part=Directory.GetFiles(Folder,"fixture.bin.*.part0000").Single();byte[] first=File.ReadAllBytes(part);File.Delete(part);Reject(()=>ChunkedFile.OpenRead(path).Dispose(),"Missing part rejected");File.WriteAllBytes(part,first.Take(first.Length-1).ToArray());Reject(()=>ChunkedFile.OpenRead(path).Dispose(),"Truncated part rejected");File.WriteAllBytes(part,first);
        byte[] index=File.ReadAllBytes(path);byte[] invalid=(byte[])index.Clone();invalid[24]=(byte)'/';File.WriteAllBytes(path,invalid);Reject(()=>ChunkedFile.OpenRead(path).Dispose(),"Index cannot supply a traversal path");
        // Restore a valid group, then verify deleting its parent deletes all its parts.
        File.WriteAllBytes(path,index);ChunkedFile.Delete(path);Require(!File.Exists(path)&&Directory.GetFiles(Folder,"fixture.bin.*").Length==0,"Group deletion removes index and parts");
    }
    private sealed class Payload{internal byte[] bytes;}
    private static void LargeCacheAndWorkers()
    {
        const string key="automatic ninety MB split";byte[] bytes=new byte[ChunkedFile.ChunkBytes+65539];new Random(713).NextBytes(bytes);
        PhysicalBakeStore.Write(6,key,w=>{w.Write(bytes.Length);w.Write(bytes);});string path=PhysicalBakeStore.PathFor(6,key);Require(new FileInfo(path).Length==56,"Large generated caches split automatically");
        Require(Directory.GetFiles(PhysicalBakeStore.Root,Path.GetFileName(path)+".*.part*").All(p=>new FileInfo(p).Length<=90000000),"No part exceeds 90 decimal MB");
        Func<BinaryReader,Payload> decode=r=>{int count=r.ReadInt32();return new Payload{bytes=r.ReadBytes(count)};};
        var direct=PhysicalBakeStore.Read(6,key,decode);Require(direct!=null&&direct.bytes.SequenceEqual(bytes),"Large synchronous load reconstructs exact payload");direct=null;
        bool quota=false;try{using(var pending=PhysicalBakeStore.PrepareWrite(path+".quota",6,PhysicalBakeStore.Digest(key),bytes.Length+88L+55,w=>{w.Write(bytes.Length);w.Write(bytes);}))pending.Commit();}catch(InvalidDataException){quota=true;}Require(quota&&!File.Exists(path+".quota"),"Write budget includes the multipart index overhead");
        var parser=new BackgroundBakeReader.Parser(typeof(Payload),bytes.Length+64, r=>decode(r));var request=new BackgroundBakeReader.Request(6,key,parser);
        using(var worker=new BackgroundBakeReader(new[]{request},256)){Wait(()=>worker.IsReady(request));var typed=PhysicalBakeStore.Read(6,key,decode);Require(typed!=null&&typed.bytes.SequenceEqual(bytes)&&worker.TypedRestores==1,"Typed worker restores multipart payload exactly");}
        using(var worker=new BackgroundBakeReader(new[]{new BackgroundBakeReader.Request(6,key)},256)){Wait(()=>worker.IsReady(request));var raw=PhysicalBakeStore.Read(6,key,decode);Require(raw!=null&&raw.bytes.SequenceEqual(bytes)&&worker.Restores==1,"Raw background reader restores multipart payload exactly");}
        string part=Directory.GetFiles(PhysicalBakeStore.Root,Path.GetFileName(path)+".*.part0000").Single();using(var damage=File.Open(part,FileMode.Open,FileAccess.ReadWrite)){damage.Position=97;int b=damage.ReadByte();damage.Position--;damage.WriteByte((byte)(b^1));}
        Require(PhysicalBakeStore.Read(6,key,decode)==null,"Existing GDBC checksum rejects altered chunk bytes");
        // Replacement can shrink back to the legacy representation without leaving parts.
        PhysicalBakeStore.Write(6,key,w=>{w.Write(3);w.Write(new byte[]{1,2,3});});Require(new FileInfo(path).Length==91&&Directory.GetFiles(PhysicalBakeStore.Root,Path.GetFileName(path)+".*.part*").Length==0,"A small replacement removes old parts and remains single-file");
    }
    private static void QuotaAndOrphans()
    {
        string path=PhysicalBakeStore.PathFor(2,"group quota fixture");byte[] bytes=new byte[1500000];new Random(31).NextBytes(bytes);Split(path,bytes,500000);File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddDays(-2));
        string orphan=path+"."+new string('a',16)+".part0000";File.WriteAllText(orphan,"orphan");File.SetLastWriteTimeUtc(orphan,DateTime.UtcNow.AddDays(-2));
        var settings=new ConfigNode(DiskCachePolicy.NodeName);settings.AddValue("maxDiskMiB",1);DiskCachePolicy.Configure(new[]{settings});Require(!File.Exists(path)&&Directory.GetFiles(PhysicalBakeStore.Root,Path.GetFileName(path)+".*.part*").Length==0,"Quota counts and evicts complete groups, including orphan cleanup");
        Require(DiskCachePolicy.EvictedBytes>=bytes.Length+56,"Eviction statistics include chunk data");DiskCachePolicy.Configure(new ConfigNode[0]);
    }
    private static void ActualFiles()
    {
        string list="MigratedCachePaths.txt";if(!File.Exists(list))return;
        foreach(string path in File.ReadAllLines(list))
        {
            int kind;byte[] digest;using(var stream=ChunkedFile.OpenRead(path))using(var r=new BinaryReader(stream)){r.ReadUInt32();r.ReadInt32();kind=r.ReadInt32();digest=r.ReadBytes(32);}
            long total=0;PhysicalBakeStore.Decode(path,kind,digest,stream=>{var buffer=new byte[65536];int count;while((count=stream.Read(buffer,0,buffer.Length))>0)total+=count;});Require(total>90000000,"Actual migrated "+Path.GetExtension(path)+" validates and decompresses completely");
        }
    }
    private static void Split(string path,byte[] bytes,int chunk){string temporary=path+".tmp";File.WriteAllBytes(temporary,bytes);using(var pending=ChunkedFile.Prepare(path,temporary,null,chunk))pending.Commit();}
    private static void Reject(Action action,string message){bool rejected=false;try{action();}catch(IOException){rejected=true;}catch(InvalidDataException){rejected=true;}Require(rejected,message);}
    private static void Wait(Func<bool> ready){var timer=System.Diagnostics.Stopwatch.StartNew();while(!ready()){if(timer.Elapsed.TotalSeconds>60)throw new Exception("Chunked background cache read timed out");Thread.Sleep(1);}}
    private static void Require(bool value,string message){checks++;if(!value)throw new Exception("Chunked cache check failed: "+message);}
}
#endif
