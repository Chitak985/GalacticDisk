#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class ColdBakeChecks
{
    private static int checks;
    public static void Run()
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);Require(!DiskCachePolicy.Settings.backgroundColdGeneration,"Cold worker default is off");
            var config=PhysicalPersistenceChecks.Config();using(var field=new PhysicalGalaxyField(config,true)){}
            Check(new BackgroundBakeReader.Request(1,config.Key,PhysicalGalaxyField.BakeReader(config,true)));
            foreach(int version in new[]{1,2,0})
            {
                var s=new GalaxySettings{rendererVersion=version==0?2:version,isRing=version==0,innerRingRadius=40,cacheToDisk=true,cloudResolution=64,starCount=128,dustCloudCount=4,starFormingRegionCount=3,seed=681+version};
                Vector3 extents=VolumetricDiskRenderer.VolumeExtents(s);int height=Mathf.Clamp(Mathf.RoundToInt(s.cloudResolution*extents.y/Mathf.Max(extents.x,extents.z)),32,128);
                var cloud=new GalaxyCloudField();var pixels=GalaxyCloudField.GeneratePixels(s,extents,cloud,true);LegacyBakeCache.SaveCloud(s,extents,height,cloud,pixels);LegacyBakeCache.ClearWeakStars();LegacyBakeCache.Stars(s,cloud);
                Check(new BackgroundBakeReader.Request(3,GalaxyCloudCache.Key(s,extents),LegacyBakeCache.CloudReader(s,height,extents,true)));
                Check(new BackgroundBakeReader.Request(4,LegacyBakeCache.StarKey(s,cloud),LegacyBakeCache.StarReader(s.starCount,s,cloud)));
                int size=256;string key=GalaxyStructureField.Key(s,extents);LegacyBakeCache.SaveStructure(key,GalaxyStructureField.GeneratePixels(s,extents,size));Check(new BackgroundBakeReader.Request(5,key,LegacyBakeCache.StructureReader(size*size,s,extents)));
            }
            CorruptionAndCancellation();
            Directory.CreateDirectory("BackgroundLoadingVerification");File.WriteAllText("BackgroundLoadingVerification/ColdBakes.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" aggregate checks plus exact comparisons of every numeric record.\nV3 physical/global/local dust/radiation/associations and V1/V2/ring clouds, seeded stars and structure maps match synchronous generation exactly. No worker-created textures; generation/publishing thread identities and normal cache round trips verified. Corrupt-file recovery, oversized bypass and worker cancellation passed. KSP APIs are substitutes.\n");Debug.Log("GALACTICDISK_COLD_BAKES_PASSED: "+checks);
        }
        catch(Exception error){BackgroundBakeReader.Active?.Dispose();Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static void Check(BackgroundBakeReader.Request request)
    {
        object reference=null;PhysicalBakeStore.Decode(request.path,request.kind,request.digest,stream=>{using(var r=new BinaryReader(stream))reference=request.parser.read(r);});Delete(request.path);
        int main=Thread.CurrentThread.ManagedThreadId,generated=0,published=0;var p=request.parser;
        var wrapped=new BackgroundBakeReader.Request(request.kind,request.key,new BackgroundBakeReader.Parser(p.type,p.bytes,p.read,check=>{generated=Thread.CurrentThread.ManagedThreadId;return p.generate(check);},(w,value)=>{published=Thread.CurrentThread.ManagedThreadId;p.write(w,value);},p.prepared));
        int textures=Resources.FindObjectsOfTypeAll<Texture3D>().Length;
        using(var reader=new BackgroundBakeReader(new[]{wrapped},8))
        {
            Wait(()=>reader.IsReady(wrapped));Require(generated!=0&&generated!=main&&generated==reader.WorkerThreadId,"Actual cold generation runs on worker");Require(!File.Exists(request.path),"Worker result is not published before main-thread consumption");Require(Resources.FindObjectsOfTypeAll<Texture3D>().Length==textures,"Numeric worker creates no textures");
            var actual=PhysicalBakeStore.Read(request.kind,request.key,r=>p.read(r));Require(actual!=null&&reader.GeneratedRestores==1&&reader.TypedRestores==1,"Generated result consumed without synchronous rebake");TypedLoadingChecks.Same(reference,actual);
            Require(published==main&&File.Exists(request.path)&&reader.BufferedBytes==0,"Publication is on main and retained reservation is released");
        }
        object persisted=null;PhysicalBakeStore.Decode(request.path,request.kind,request.digest,stream=>{using(var r=new BinaryReader(stream))persisted=p.read(r);});TypedLoadingChecks.Same(reference,persisted);Require(persisted!=null,"Original cache format round trip");
    }
    private static void CorruptionAndCancellation()
    {
        string key="cold corruption fixture";var read=LegacyBakeCache.StructureReader(1);var parser=new BackgroundBakeReader.Parser(typeof(Color[]),128,read.read,check=>new[]{Color.red},(w,v)=>PhysicalBakeStore.Colors(w,(Color[])v));var request=new BackgroundBakeReader.Request(5,key,parser);Directory.CreateDirectory(PhysicalBakeStore.Root);File.WriteAllBytes(request.path,new byte[]{1,2,3});
        using(var reader=new BackgroundBakeReader(new[]{request},1)){Wait(()=>reader.IsReady(request));Require(PhysicalBakeStore.Read(5,key,r=>PhysicalBakeStore.Colors(r,1))[0]==Color.red&&reader.GeneratedRestores==1,"Corruption regenerates on worker and replaces invalid cache");}
        key="cold publication failure";request=new BackgroundBakeReader.Request(5,key,new BackgroundBakeReader.Parser(typeof(Color[]),128,read.read,check=>new[]{Color.red},(w,v)=>{throw new IOException("injected write failure");}));Delete(request.path);
        using(var reader=new BackgroundBakeReader(new[]{request},1)){Wait(()=>reader.IsReady(request));Require(PhysicalBakeStore.Read(5,key,r=>PhysicalBakeStore.Colors(r,1))[0]==Color.red&&reader.GeneratedRestores==1&&!File.Exists(request.path),"Publication failure preserves generated rendering data");}
        bool allocated=false;request=new BackgroundBakeReader.Request(5,"cold oversize",new BackgroundBakeReader.Parser(typeof(Color[]),2*1048576,read.read,check=>{allocated=true;return new[]{Color.red};},parser.write));
        using(var reader=new BackgroundBakeReader(new[]{request},1)){Wait(()=>reader.IsReady(request));Require(!allocated&&reader.PeakBufferedBytes==0,"Oversized generation bypasses before numeric allocation");}
        var started=new ManualResetEvent(false);request=new BackgroundBakeReader.Request(5,"cold cancellation",new BackgroundBakeReader.Parser(typeof(Color[]),128,read.read,check=>{started.Set();while(true){check();Thread.Sleep(1);}},parser.write));Delete(request.path);
        var cancel=new BackgroundBakeReader(new[]{request},1);Require(started.WaitOne(10000),"Cancellation fixture starts generating");cancel.Dispose();Require(cancel.WaitForExit(2000)&&cancel.BufferedBytes==0&&BackgroundBakeReader.Active==null&&!File.Exists(request.path),"Cancelled generation exits without publishing partial data");started.Dispose();
        var imported=PhysicalPersistenceChecks.Config();imported.dust[0].densityField=new PhysicalDensityConfig{path="GalacticDisk/Data/SyntheticSolarNeighborhood.gdd",provenance="Synthetic fixture"};Require(PhysicalGalaxyField.BakeReader(imported,true).generate!=null,"Imported density cold worker factory is available");
    }
    private static void Delete(string path){if(!Path.GetFullPath(path).StartsWith(Path.GetFullPath(PhysicalBakeStore.Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new Exception("Invalid fixture target");if(File.Exists(path))File.Delete(path);}
    private static void Wait(Func<bool> condition){var clock=System.Diagnostics.Stopwatch.StartNew();while(!condition()){if(clock.Elapsed.TotalSeconds>30)throw new Exception("Cold bake worker timeout");Thread.Sleep(1);}}
    private static void Require(bool value,string message){checks++;if(!value)throw new Exception("Cold bake check failed: "+message);}
}
#endif
