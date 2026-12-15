#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class TypedLoadingChecks
{
    private static int checks;
    public static void Run()
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);
            Require(!DiskCachePolicy.Settings.backgroundTypedParsing&&!DiskCachePolicy.Settings.scheduleTextureUploads,"New settings default off");
            var requests=Fixtures();int main=Thread.CurrentThread.ManagedThreadId;
            foreach(var request in requests)
            {
                object reference=null;PhysicalBakeStore.Decode(request.path,request.kind,request.digest,stream=>{using(var r=new BinaryReader(stream))reference=request.parser.read(r);});
                int observed=0;var parser=new BackgroundBakeReader.Parser(request.parser.type,request.parser.bytes,r=>{observed=Thread.CurrentThread.ManagedThreadId;return request.parser.read(r);});
                var wrapped=new BackgroundBakeReader.Request(request.kind,keys[request.kind],parser);
                using(var reader=new BackgroundBakeReader(new[]{wrapped},8))
                {
                    Wait(()=>reader.IsReady(wrapped));bool called=false;var actual=PhysicalBakeStore.Read(request.kind,keys[request.kind],r=>{called=true;return request.parser.read(r);});
                    Require(!called&&actual!=null&&observed!=main&&observed==reader.WorkerThreadId,"Actual format "+request.kind+" parsed on worker and transferred without main-thread parsing");
                    Same(reference,actual);Require(reader.TypedRestores==1&&reader.BufferedBytes==0&&reader.PeakBufferedBytes<=8*1048576,"Typed reservation transferred/released within budget");
                }
            }
            Require(ParticleBakeCache.Reader(new GalaxyConfig())==null,"Global-RNG particle state never goes through worker JSON APIs");
            string key="typed invalid numeric";PhysicalBakeStore.Write(5,key,w=>{w.Write(1);w.Write(float.NaN);w.Write(0f);w.Write(0f);w.Write(0f);});
            var invalid=new BackgroundBakeReader.Request(5,key,LegacyBakeCache.StructureReader(1));
            using(var reader=new BackgroundBakeReader(new[]{invalid},1)){Wait(()=>reader.IsReady(invalid));Require(PhysicalBakeStore.Read(5,key,r=>PhysicalBakeStore.Colors(r,1))==null,"Checksum-valid invalid numeric data rejected");}
            key="typed fallback";PhysicalBakeStore.Write(5,key,w=>PhysicalBakeStore.Colors(w,new[]{Color.red}));
            var wrong=new BackgroundBakeReader.Request(5,key,new BackgroundBakeReader.Parser(typeof(object),64,r=>{PhysicalBakeStore.Colors(r,1);return new object();}));
            using(var reader=new BackgroundBakeReader(new[]{wrong},1)){Wait(()=>reader.IsReady(wrong));var value=PhysicalBakeStore.Read(5,key,r=>PhysicalBakeStore.Colors(r,1));Require(value[0]==Color.red&&reader.Restores==0&&reader.BufferedBytes==0,"Wrong DTO type safely falls back to original parser");}
            var big=new BackgroundBakeReader.Request(5,key,new BackgroundBakeReader.Parser(typeof(Color[]),2*1048576,r=>{throw new Exception("Oversized parser must not run");}));
            using(var reader=new BackgroundBakeReader(new[]{big},1)){Wait(()=>reader.IsReady(big));Require(PhysicalBakeStore.Read(5,key,r=>PhysicalBakeStore.Colors(r,1))[0]==Color.red&&reader.PeakBufferedBytes==0,"Oversized DTO bypasses before allocation");}
            var pending=new[]{new BackgroundBakeReader.Request(5,key,new BackgroundBakeReader.Parser(typeof(Color[]),700000,r=>PhysicalBakeStore.Colors(r,1))),new BackgroundBakeReader.Request(5,keys[5],new BackgroundBakeReader.Parser(typeof(Color[]),700000,r=>PhysicalBakeStore.Colors(r,64)))};
            var cancel=new BackgroundBakeReader(pending,1);Wait(()=>cancel.IsReady(pending[0]));cancel.Dispose();Require(cancel.WaitForExit(2000)&&cancel.BufferedBytes==0,"Typed budget-blocked worker cancels and releases DTOs");
            Uploads(main);
            Directory.CreateDirectory("BackgroundLoadingVerification");File.WriteAllText("BackgroundLoadingVerification/TypedReader.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\nAll six actual persisted formats parse on a distinct worker and match synchronous numeric records exactly, including local radiation and stellar associations. Invalid numeric data, DTO type fallback, oversized reservations, typed cancellation, actual texture/mesh uploads, external flush and queued-failure cleanup passed.\n");
            Debug.Log("GALACTICDISK_TYPED_READER_PASSED: "+checks);
        }
        catch(Exception error){BackgroundBakeReader.Active?.Dispose();Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static readonly Dictionary<int,string> keys=new Dictionary<int,string>();
    private static List<BackgroundBakeReader.Request> Fixtures()
    {
        var c=new PhysicalGalaxyConfig{cacheToDisk=true,resolution=new Vector3(16,16,16),singleScattering=true,illuminationResolution=new Vector3(4,4,4),illuminationDirections=6,illuminationSteps=16};
        c.populations.Add(new PhysicalPopulation{name="typed source",profile=PhysicalProfile.Gaussian,axesKpc=Vector3.one*.4f,luminositySolar=1000,sampleCount=32,sampledLightFraction=.4f,association="complexes",associationFraction=.5f});
        c.associations.Add(new PhysicalAssociationConfig{name="complexes",sourcePopulation="typed source",count=4,placementResolution=new Vector3(16,16,16)});
        c.dust.Add(new PhysicalDust{name="dust",outerRadiusKpc=2,referenceRadiusKpc=0,scaleHeightKpc=.2f,extinctionPerKpc=Vector3.one*.2f});
        c.localVolumes.Add(new PhysicalLocalVolumeConfig{name="local",resolution=new Vector3(16,16,16),illuminationResolution=new Vector3(4,4,4),illuminationSteps=32});c=c.Snapshot();
        using(var f=new PhysicalGalaxyField(c))using(var stars=new PhysicalStellarField(c,f)){}
        keys[1]=c.Key;keys[2]=c.StellarKey;
        var s=new GalaxySettings{cacheToDisk=true,starCount=32,cloudResolution=64,dustCloudCount=4,starFormingRegionCount=3,seed=831};var extents=VolumetricDiskRenderer.VolumeExtents(s);
        int height=Mathf.Clamp(Mathf.RoundToInt(s.cloudResolution*extents.y/Mathf.Max(extents.x,extents.z)),32,128);var cloud=new GalaxyCloudField();var pixels=GalaxyCloudField.GeneratePixels(s,extents,cloud,false);LegacyBakeCache.SaveCloud(s,extents,height,cloud,pixels);LegacyBakeCache.Stars(s,cloud);
        keys[3]=GalaxyCloudCache.Key(s,extents);keys[4]=LegacyBakeCache.StarKey(s,cloud);keys[5]="typed structure actual format";
        var profile=new Color[64];for(int i=0;i<profile.Length;i++)profile[i]=new Color(i*.01f,i*.02f,i*.03f,1);LegacyBakeCache.SaveStructure(keys[5],profile);
        var node=new ConfigNode("GalacticDiskDefinition");node.AddValue("planet","Fixture");node.AddValue("starCount",32);node.AddValue("cacheToDisk",true);node.AddValue("useParticleSeed",true);node.AddValue("seed",381);var particleConfig=GalaxyConfig.FromConfigNode(node);
        var go=new GameObject("Typed particle fixture");try{var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);string meshKey;ParticleBakeCache.Generate(ps,particleConfig,out meshKey);}finally{UnityEngine.Object.DestroyImmediate(go);}
        keys[6]=ParticleBakeCache.Key(particleConfig,default(UnityEngine.Random.State));
        return new List<BackgroundBakeReader.Request>{new BackgroundBakeReader.Request(1,keys[1],PhysicalGalaxyField.BakeReader(c)),new BackgroundBakeReader.Request(2,keys[2],PhysicalStellarField.CatalogReader(c)),new BackgroundBakeReader.Request(3,keys[3],LegacyBakeCache.CloudReader(s,height)),new BackgroundBakeReader.Request(4,keys[4],LegacyBakeCache.StarReader(s.starCount)),new BackgroundBakeReader.Request(5,keys[5],LegacyBakeCache.StructureReader(64)),new BackgroundBakeReader.Request(6,keys[6],ParticleBakeCache.Reader(particleConfig))};
    }
    private static void Uploads(int main)
    {
        var texture=new Texture3D(2,2,2,TextureFormat.RGBAFloat,false);var mesh=new Mesh();
        try
        {
            using(var queue=new DeferredGpuUploads())
            {
                bool applied=false;using(queue.Capture()){DeferredGpuUploads.Apply(texture,()=>{Require(Thread.CurrentThread.ManagedThreadId==main,"Native upload stays on main thread");var colors=new Color[8];for(int i=0;i<8;i++)colors[i]=Color.red;texture.SetPixels(colors);texture.Apply(false,false);applied=true;});DeferredGpuUploads.Apply(mesh,()=>{mesh.vertices=new[]{Vector3.zero,Vector3.right,Vector3.up};mesh.triangles=new[]{0,1,2};mesh.UploadMeshData(false);});}
                Require(!applied&&queue.Count==2,"Capture records each native resource independently");queue.ExecuteOne();Require(applied&&queue.Count==1&&texture.GetPixels()[0]==Color.red,"One actual texture uploaded without running next mesh");
                DeferredGpuUploads.EnsureExternalReady();Require(queue.Count==0&&mesh.vertexCount==3&&queue.Completed==2,"External consumer flushes pending shared resources safely");
            }
            bool discarded=false;var cancelled=new DeferredGpuUploads();using(cancelled.Capture())DeferredGpuUploads.Apply(texture,()=>discarded=true);cancelled.Dispose();DeferredGpuUploads.EnsureExternalReady();Require(!discarded,"Cancellation discards queued closures");
            using(var queue=new DeferredGpuUploads()){using(queue.Capture()){DeferredGpuUploads.Apply(texture,()=>{throw new InvalidOperationException("injected upload failure");});DeferredGpuUploads.Apply(mesh,()=>{throw new Exception("Must be discarded");});}try{queue.ExecuteOne();}catch(InvalidOperationException){}Require(queue.Error!=null&&queue.Count==0,"Failed native work records error and clears later tasks");}
            var dead=new Mesh();using(var queue=new DeferredGpuUploads()){using(queue.Capture())DeferredGpuUploads.Apply(dead,()=>{throw new Exception("Destroyed target must be skipped");});UnityEngine.Object.DestroyImmediate(dead);queue.ExecuteOne();Require(queue.Completed==0&&queue.Count==0,"Destroyed resource is skipped");}
        }
        finally{UnityEngine.Object.DestroyImmediate(texture);UnityEngine.Object.DestroyImmediate(mesh);}
    }
    internal static void Same(object a,object b)
    {
        Require((a==null)==(b==null),"Matching null fields");if(a==null)return;Require(a.GetType()==b.GetType(),"Matching DTO types");var type=a.GetType();
        if(type.IsValueType||a is string){Require(a.Equals(b),"Exact numeric record: "+type.Name);return;}
        var sequence=a as IEnumerable;if(sequence!=null){var left=sequence.GetEnumerator();var right=((IEnumerable)b).GetEnumerator();while(left.MoveNext()){Require(right.MoveNext(),"Sequence length");Same(left.Current,right.Current);}Require(!right.MoveNext(),"No extra sequence entries");return;}
        foreach(var field in type.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic))Same(field.GetValue(a),field.GetValue(b));
    }
    private static void Wait(Func<bool> condition){var watch=System.Diagnostics.Stopwatch.StartNew();while(!condition()){if(watch.Elapsed.TotalSeconds>20)throw new Exception("Typed reader timed out");Thread.Sleep(1);}}
    private static void Require(bool value,string message){checks++;if(!value)throw new Exception("Typed loading check failed: "+message);}
}
#endif
