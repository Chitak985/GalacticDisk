#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class StagedLoadingChecks
{
    private static int checks;private static bool overlap;
    public static void RunOverlap(){overlap=true;Run();}
    public static void Run()
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);Require(!DiskCachePolicy.Settings.backgroundCacheWrites&&!DiskCachePolicy.Settings.splitUploadStages,"New flags default off");
            var data=new byte[65536+137];new System.Random(1482).NextBytes(data);
            for(int kind=1;kind<=6;kind++)RoundTrip(kind,data);
            FailuresAndCancellation(data);Stages();
            Directory.CreateDirectory("BackgroundLoadingVerification");File.WriteAllText("BackgroundLoadingVerification/"+(overlap?"OverlapCacheFiles":"StagedLoading")+".txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\nAll six compressed/plain formats are byte-identical with worker preparation/main publication. No serialization on consume; write failure, quota failure, commit failure, discarded-ready work and cancellation remove temporary files while retaining render data where applicable. Native texture/mesh stages preserve data/order, coalesced defaults, external flush and failure cleanup. KSP APIs are substitutes.\n");Debug.Log("GALACTICDISK_STAGED_LOADING_PASSED: "+checks);
        }
        catch(Exception error){BackgroundBakeReader.Active?.Dispose();Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static BackgroundBakeReader.Parser Parser(byte[] data,Action<int> thread=null)
    {
        return new BackgroundBakeReader.Parser(typeof(byte[]),data.Length+128,r=>{PhysicalBakeStore.Count(r,data.Length);return r.ReadBytes(data.Length);},check=>{check();return (byte[])data.Clone();},(w,value)=>{thread?.Invoke(Thread.CurrentThread.ManagedThreadId);w.Write(((byte[])value).Length);w.Write((byte[])value);});
    }
    private static void RoundTrip(int kind,byte[] data)
    {
        string key="prepared cache format "+kind;var parser=Parser(data);PhysicalBakeStore.Write(kind,key,w=>parser.write(w,data));string path=PhysicalBakeStore.PathFor(kind,key);byte[] expected=File.ReadAllBytes(path);DeleteFile(path);int observed=0,calls=0;
        var request=new BackgroundBakeReader.Request(kind,key,Parser(data,id=>{observed=id;calls++;}));int writes=PhysicalBakeStore.Writes;
        using(var reader=new BackgroundBakeReader(new[]{request},4,true,4*1048576,overlap))
        {
            Wait(()=>reader.IsReady(request));Require(observed==(overlap?reader.WriterThreadId:reader.WorkerThreadId)&&observed!=Thread.CurrentThread.ManagedThreadId&&calls==1,"Encoding executes on worker");Require(!File.Exists(path)&&Temps(path)==1&&PhysicalBakeStore.Writes==writes,"Only complete private temporary file exists before consumption");
            var actual=PhysicalBakeStore.Read<byte[]>(kind,key,r=>{throw new Exception("Prepared result must not parse on main");});Bytes(data,actual);
            Require(calls==1&&reader.PreparedWrites==1&&reader.BufferedBytes==0&&PhysicalBakeStore.Writes==writes+1&&Temps(path)==0,"Consumption publishes without serializing again");
        }
        Bytes(expected,File.ReadAllBytes(path));
    }
    private static void FailuresAndCancellation(byte[] data)
    {
        foreach(bool quota in new[]{false,true})
        {
            string key="prepared write failure "+quota;var baseParser=Parser(data);var request=new BackgroundBakeReader.Request(5,key,quota?baseParser:new BackgroundBakeReader.Parser(baseParser.type,baseParser.bytes,baseParser.read,baseParser.generate,(w,value)=>{w.Write(17);throw new IOException("injected write failure");}));DeleteFile(request.path);
            using(var reader=new BackgroundBakeReader(new[]{request},4,true,quota?128:4*1048576,overlap)){Wait(()=>reader.IsReady(request));Bytes(data,PhysicalBakeStore.Read(5,key,r=>(byte[])baseParser.read(r)));Require(reader.GeneratedRestores==1&&reader.PreparedWrites==0&&!File.Exists(request.path)&&Temps(request.path)==0,"Preparation failure keeps render data without incomplete files");}
        }
        var discard=new BackgroundBakeReader.Request(5,"prepared discarded",Parser(data));DeleteFile(discard.path);
        using(var reader=new BackgroundBakeReader(new[]{discard},4,true,0,overlap)){Wait(()=>reader.IsReady(discard));Require(Temps(discard.path)==1,"Ready prepared fixture exists");reader.Discard(new[]{discard});Require(Temps(discard.path)==0&&!File.Exists(discard.path)&&reader.BufferedBytes==0,"Discarded ready result removes private file");}
        var commit=new BackgroundBakeReader.Request(5,"prepared commit failure",Parser(data));DeleteFile(commit.path);Directory.CreateDirectory(commit.path);
        try{using(var reader=new BackgroundBakeReader(new[]{commit},4,true,0,overlap)){Wait(()=>reader.IsReady(commit));Bytes(data,PhysicalBakeStore.Read(5,commit.key,r=>(byte[])commit.parser.read(r)));Require(reader.PreparedWrites==1&&Temps(commit.path)==0&&!File.Exists(commit.path),"Atomic publication failure preserves data and cleans private file");}}finally{Directory.Delete(commit.path,false);}
        using(var started=new ManualResetEvent(false))
        {
            var p=Parser(data);var request=new BackgroundBakeReader.Request(5,"prepared cancellation",new BackgroundBakeReader.Parser(p.type,p.bytes,p.read,p.generate,(w,value)=>{started.Set();while(true){w.Write(data);Thread.Sleep(1);}}));DeleteFile(request.path);
            var reader=new BackgroundBakeReader(new[]{request},4,true,0,overlap);Require(started.WaitOne(10000),"Real encoding cancellation starts");reader.Dispose();Require(reader.WaitForExit(2000)&&reader.BufferedBytes==0&&!File.Exists(request.path)&&Temps(request.path)==0,"Cancellation exits writer and removes partial file");
        }
    }
    private static void Stages()
    {
        var texture=new Texture3D(2,2,2,TextureFormat.RGBAFloat,false);var mesh=new Mesh();int main=Thread.CurrentThread.ManagedThreadId;var order=new List<int>();var colors=new Color[8];for(int i=0;i<8;i++)colors[i]=new Color(i*.1f,.2f,.3f,.4f);
        try
        {
            using(var queue=new DeferredGpuUploads(true))
            {
                using(queue.Capture())
                {
                    DeferredGpuUploads.Stages(texture,()=>{Require(Thread.CurrentThread.ManagedThreadId==main,"Texture stage stays main");order.Add(1);texture.SetPixels(colors);},()=>{order.Add(2);texture.Apply(false,false);});
                    DeferredGpuUploads.Stages(mesh,()=>{order.Add(3);mesh.vertices=new[]{Vector3.zero,Vector3.right,Vector3.up};},()=>{order.Add(4);mesh.colors=new[]{Color.red,Color.green,Color.blue};},()=>{order.Add(5);mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.up};},()=>{order.Add(6);mesh.triangles=new[]{0,1,2};},()=>{order.Add(7);mesh.UploadMeshData(false);});
                }
                Require(queue.Count==7&&order.Count==0,"Individual native stages captured");queue.ExecuteOne();Require(order.Count==1&&order[0]==1&&queue.Count==6&&mesh.vertexCount==0,"One texture stage does not run later work");DeferredGpuUploads.EnsureExternalReady();Require(queue.Completed==7&&queue.Count==0,"External consumer flushes every stage");for(int i=0;i<7;i++)Require(order[i]==i+1,"Stage order exact");for(int i=0;i<8;i++)Require(texture.GetPixels()[i].Equals(colors[i]),"Texture values exact");Require(mesh.vertices[1]==Vector3.right&&mesh.colors[2]==Color.blue&&mesh.triangles[2]==2,"Mesh data exact after stages");
            }
            using(var queue=new DeferredGpuUploads()){int count=0;using(queue.Capture())DeferredGpuUploads.Stages(texture,()=>count++,()=>count++);Require(queue.Count==1,"Default queue coalesces stages");queue.ExecuteOne();Require(count==2&&queue.Completed==1,"Coalesced default executes in order");}
            using(var queue=new DeferredGpuUploads(true)){bool ran=false;using(queue.Capture())DeferredGpuUploads.Stages(texture,()=>{throw new InvalidOperationException("injected stage failure");},()=>ran=true);try{queue.ExecuteOne();}catch(InvalidOperationException){}Require(queue.Error!=null&&queue.Count==0&&!ran,"Failed stage discards remaining closures");}
        }
        finally{UnityEngine.Object.DestroyImmediate(texture);UnityEngine.Object.DestroyImmediate(mesh);}
    }
    private static int Temps(string path){return Directory.Exists(Path.GetDirectoryName(path))?Directory.GetFiles(Path.GetDirectoryName(path),Path.GetFileName(path)+".*.tmp").Length:0;}
    private static void DeleteFile(string path){if(!Path.GetFullPath(path).StartsWith(Path.GetFullPath(PhysicalBakeStore.Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new Exception("Invalid fixture target");if(File.Exists(path))File.Delete(path);}
    private static void Bytes(byte[] a,byte[] b){Require(b!=null&&a.Length==b.Length,"Record byte length");for(int i=0;i<a.Length;i++)Require(a[i]==b[i],"Exact byte");}
    private static void Wait(Func<bool> condition){var clock=System.Diagnostics.Stopwatch.StartNew();while(!condition()){if(clock.Elapsed.TotalSeconds>20)throw new Exception("Staged loading timed out");Thread.Sleep(1);}}
    private static void Require(bool value,string message){checks++;if(!value)throw new Exception("Staged loading check failed: "+message);}
}
#endif
