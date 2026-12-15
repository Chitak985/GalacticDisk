#if UNITY_EDITOR
using System;
using System.IO;
using System.Threading;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class StellarWorkerChecks
{
    private static int checks;
    public static void Run()
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);
            Case(false,false,false);Case(true,false,false);Case(true,true,false);Case(true,false,true);
            SharedBasis();UnavailableAndChangedSource();DependencyWaits();
            Directory.CreateDirectory("BackgroundLoadingVerification");File.WriteAllText("BackgroundLoadingVerification/StellarWorker.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\nCold/warm imported/procedural physical fields and weighted catalogs match synchronous coefficients, samples, luminosities and complete cache bytes. Warps, flare, associations, type mixtures/caps, transferred import ownership, worker-only array reads, no native worker resources, shared physical dependencies, missing/oversized dependency fallback, changed-source rejection and cancellation passed. KSP APIs are substitutes.\n");Debug.Log("GALACTICDISK_STELLAR_WORKER_PASSED: "+checks);
        }
        catch(Exception error){BackgroundBakeReader.Active?.Dispose();Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static PhysicalGalaxyConfig Config(bool imported)
    {
        var c=PhysicalPersistenceChecks.Config();var p=c.populations[0];p.profile=PhysicalProfile.Disk;p.outerRadiusKpc=2;p.radialScaleKpc=.6f;p.scaleHeightKpc=.15f;p.warpOnsetKpc=.7f;p.warpReferenceRadiusKpc=2;p.warpAmplitudeKpc=.1f;p.warpPhaseDegrees=30;p.warpAsymmetry=.2f;p.flareOnsetKpc=.9f;p.flareRatePerKpc=.2f;p.rotationDegrees=new Vector3(5,20,8);p.maxSampleLuminositySolar=2;
        p.stellarTypes.Add(new PhysicalStellarType{name="cool",numberWeight=1,luminositySolar=1,temperatureKelvin=3500});p.stellarTypes.Add(new PhysicalStellarType{name="hot",numberWeight=.02f,luminositySolar=100,temperatureKelvin=15000});
        if(imported){WriteInput(0);c.dust[0].densityField=new PhysicalDensityConfig{path="GalacticDisk/Data/StellarWorkerFixture.gdd",provenance="Synthetic verification",positionKpc=new Vector3(.1f,0,0),rotationDegrees=new Vector3(5,15,0),sizeKpc=new Vector3(1.8f,1,1.4f)};}
        return c.Snapshot();
    }
    private static void Case(bool imported,bool physicalWarm,bool catalogWarm)
    {
        var c=Config(imported);string key=c.Key,starKey=c.StellarKey;
        using(var reference=new PhysicalGalaxyField(c,true))using(var stars=new PhysicalStellarField(c,reference,true))
        {
            byte[] physicalBytes=File.ReadAllBytes(PhysicalBakeStore.PathFor(1,key)),stellarBytes=File.ReadAllBytes(PhysicalBakeStore.PathFor(2,starKey));
            if(!physicalWarm)Delete(1,key);if(!catalogWarm)Delete(2,starKey);
            var inputs=PhysicalDensityInput.Sources.Capture(c);
            if(imported){using(var file=File.OpenRead(PhysicalDensityInput.Resolve(c.dust[0].densityField.path)))using(var sha=System.Security.Cryptography.SHA256.Create())Require(inputs.Fingerprint(c.dust[0].densityField.path)==Convert.ToBase64String(sha.ComputeHash(file)),"Source fingerprint matches independent managed SHA256");}
            Require(c.KeyFor(inputs.Fingerprint)==key&&c.StellarKeyFor(key)==starKey,"Captured source identities preserve original keys");
            var basis=new PhysicalGalaxyField.SamplingBasis();var requests=new[]{new BackgroundBakeReader.Request(1,key,PhysicalGalaxyField.BakeReader(c,true,basis,inputs)),new BackgroundBakeReader.Request(2,starKey,PhysicalStellarField.CatalogReader(c,basis))};
            int textures=Resources.FindObjectsOfTypeAll<Texture3D>().Length,meshes=Resources.FindObjectsOfTypeAll<Mesh>().Length;PhysicalDensityInput retained=null;
            using(var reader=new BackgroundBakeReader(requests,16))
            {
                Wait(()=>reader.IsReady(requests[1]));Require(Resources.FindObjectsOfTypeAll<Texture3D>().Length==textures&&Resources.FindObjectsOfTypeAll<Mesh>().Length==meshes,"No worker textures or meshes");
                using(var actual=new PhysicalGalaxyField(c,true))using(var samples=new PhysicalStellarField(c,actual,true))
                {
                    Same(reference.emissionData,actual.emissionData);Same(reference.extinctionData,actual.extinctionData);Same(reference.scatteringData,actual.scatteringData);Same(reference.illuminationData,actual.illuminationData);Same(reference.localVolumes[0].extinctionData,actual.localVolumes[0].extinctionData);Same(reference.localVolumes[0].illuminationData,actual.localVolumes[0].illuminationData);Same(stars,samples);
                    if(imported){retained=actual.model.dust[0].importedDensity;Require(retained!=null&&retained.loadThreadId==reader.WorkerThreadId&&retained.loadThreadId!=Thread.CurrentThread.ManagedThreadId,"Main renderer reuses worker import arrays without rereading");for(int i=0;i<retained.values.Length;i++)Require(retained.values[i].Equals(reference.model.dust[0].importedDensity.values[i]),"Imported cell exact");}
                    Require(reader.TypedRestores==2&&reader.GeneratedRestores==(physicalWarm?0:1)+(catalogWarm?0:1)&&reader.BufferedBytes==0,"Both dependent results consumed within budget");
                }
            }
            if(retained!=null)Require(retained.values.Length==1728,"Transferred import arrays survive reader disposal");
            Bytes(physicalBytes,File.ReadAllBytes(PhysicalBakeStore.PathFor(1,key)));Bytes(stellarBytes,File.ReadAllBytes(PhysicalBakeStore.PathFor(2,starKey)));
        }
    }
    private static void SharedBasis()
    {
        var a=Config(false);var b=a.Snapshot();b.stellarSeed+=171;b.populations[0].sampleCount=257;Require(a.Key==b.Key&&a.StellarKey!=b.StellarKey,"Distinct catalogs share one physical identity");
        using(var field=new PhysicalGalaxyField(a,true))using(var refA=new PhysicalStellarField(a,field,true))using(var refB=new PhysicalStellarField(b,field,true))
        {
            Delete(1,a.Key);Delete(2,a.StellarKey);Delete(2,b.StellarKey);var basis=new PhysicalGalaxyField.SamplingBasis();var requests=new[]{new BackgroundBakeReader.Request(1,a.Key,PhysicalGalaxyField.BakeReader(a,true,basis)),new BackgroundBakeReader.Request(2,a.StellarKey,PhysicalStellarField.CatalogReader(a,basis)),new BackgroundBakeReader.Request(2,b.StellarKey,PhysicalStellarField.CatalogReader(b,basis))};
            using(var reader=new BackgroundBakeReader(requests,16)){Wait(()=>reader.IsReady(requests[2]));using(var actual=new PhysicalGalaxyField(a,true))using(var catA=new PhysicalStellarField(a,actual,true))using(var catB=new PhysicalStellarField(b,actual,true)){Same(refA,catA);Same(refB,catB);Require(reader.GeneratedRestores==3,"One physical result supplies multiple cold catalogs");}}
        }
    }
    private static void UnavailableAndChangedSource()
    {
        var c=Config(false);Delete(1,c.Key);Delete(2,c.StellarKey);var basis=new PhysicalGalaxyField.SamplingBasis();var requests=new[]{new BackgroundBakeReader.Request(1,c.Key,PhysicalGalaxyField.BakeReader(c,true,basis)),new BackgroundBakeReader.Request(2,c.StellarKey,PhysicalStellarField.CatalogReader(c,basis))};
        using(var reader=new BackgroundBakeReader(requests,1)){Wait(()=>reader.IsReady(requests[1]));Require(reader.Bypassed==2&&reader.BufferedBytes==0,"Oversized physical dependency bypasses both jobs without waiting");using(var field=new PhysicalGalaxyField(c,true))using(var stars=new PhysicalStellarField(c,field,true))Require(stars.samples.Length==512&&reader.GeneratedRestores==0,"Unavailable dependency retains normal synchronous fallback");}
        c=Config(true);var inputs=PhysicalDensityInput.Sources.Capture(c);string capturedKey=c.KeyFor(inputs.Fingerprint);var changed=new BackgroundBakeReader.Request(1,capturedKey,PhysicalGalaxyField.BakeReader(c,true,null,inputs));Delete(1,capturedKey);WriteInput(1);
        using(var reader=new BackgroundBakeReader(new[]{changed},16)){Wait(()=>reader.IsReady(changed));Require(PhysicalBakeStore.Read(1,capturedKey,r=>new object())==null&&reader.GeneratedRestores==0&&!File.Exists(changed.path),"Changed imports cannot publish under the captured key");}Require(c.Key!=capturedKey,"Changed import selects a new physical identity");
        var cancel=PhysicalStellarField.CatalogReader(Config(false),new PhysicalGalaxyField.SamplingBasis());bool stopped=false;try{cancel.generate(()=>{throw new OperationCanceledException();});}catch(BackgroundBakeReader.GenerationUnavailable){stopped=true;}Require(stopped,"Missing sampling basis is an explicit fallback");
    }
    private static void DependencyWaits()
    {
        foreach(bool budgetBlocked in new[]{false,true})
        {
            string first="catalog wait first "+budgetBlocked,second="catalog wait second "+budgetBlocked;Delete(5,first);Delete(5,second);
            using(var started=new ManualResetEvent(false))using(var release=new ManualResetEvent(budgetBlocked))
            {
                var read=LegacyBakeCache.StructureReader(1);long bytes=budgetBlocked?700000:128;
                var requests=new[]{new BackgroundBakeReader.Request(5,first,new BackgroundBakeReader.Parser(typeof(Color[]),bytes,read.read,check=>new[]{Color.red},(w,v)=>PhysicalBakeStore.Colors(w,(Color[])v))),new BackgroundBakeReader.Request(5,second,new BackgroundBakeReader.Parser(typeof(Color[]),bytes,read.read,check=>{started.Set();while(!release.WaitOne(1))check();return new[]{Color.blue};},(w,v)=>PhysicalBakeStore.Colors(w,(Color[])v)))};
                using(var reader=new BackgroundBakeReader(requests,1))
                {
                    Wait(()=>reader.IsReady(requests[0]));
                    if(budgetBlocked){Wait(()=>reader.IsReadyFor(requests,true));Require(!reader.IsReady(requests[1]),"Budget-blocked dependency allows parent consumption");}
                    else{Require(started.WaitOne(10000)&&!reader.IsReadyFor(requests,true),"Active dependent work is awaited while budget permits");release.Set();}
                    Require(PhysicalBakeStore.Read(5,first,r=>PhysicalBakeStore.Colors(r,1))[0]==Color.red,"Parent is consumable");Wait(()=>reader.IsReady(requests[1]));Require(reader.IsReadyFor(requests,true),"All dependencies are ready after consumption");Require(PhysicalBakeStore.Read(5,second,r=>PhysicalBakeStore.Colors(r,1))[0]==Color.blue&&reader.GeneratedRestores==2,"Dependent work resumes after reservation release");
                }
            }
        }
        var c=Config(false);var basis=new PhysicalGalaxyField.SamplingBasis();var parent=new BackgroundBakeReader.Request(1,c.Key,PhysicalGalaxyField.BakeReader(c,true,basis));
        using(var reader=new BackgroundBakeReader(new[]{parent},16)){Wait(()=>reader.IsReady(parent));using(var field=new PhysicalGalaxyField(c,true)){} }
        var heavy=c.Snapshot();heavy.populations[0].sampleCount=32768;string key=heavy.StellarKey;Delete(2,key);var parser=PhysicalStellarField.CatalogReader(heavy,basis);int calls=0;
        var request=new BackgroundBakeReader.Request(2,key,new BackgroundBakeReader.Parser(parser.type,parser.bytes,parser.read,check=>parser.generate(()=>{check();if(Interlocked.Increment(ref calls)>130)throw new OperationCanceledException();}),parser.write));
        int meshes=Resources.FindObjectsOfTypeAll<Mesh>().Length;
        using(var reader=new BackgroundBakeReader(new[]{request},16)){Wait(()=>reader.IsReady(request));Require(calls>130&&reader.Bypassed==1&&reader.BufferedBytes==0&&!File.Exists(request.path)&&Resources.FindObjectsOfTypeAll<Mesh>().Length==meshes,"Cancelled real catalog work releases records and publishes no partial resources");}
    }
    private static void WriteInput(int offset)
    {
        string path=Path.Combine(KSPUtil.ApplicationRootPath,"GameData/GalacticDisk/Data/StellarWorkerFixture.gdd");Directory.CreateDirectory(Path.GetDirectoryName(path));using(var w=new BinaryWriter(File.Create(path))){w.Write(0x31444447u);w.Write(12);w.Write(12);w.Write(12);for(int i=0;i<1728;i++)w.Write(i%31==0?-1f:.2f+(i%17)*.03f+offset);}
    }
    private static void Same(Color[] a,Color[] b){Require(a.Length==b.Length,"Coefficient dimensions");for(int i=0;i<a.Length;i++)Require(a[i].Equals(b[i]),"Exact coefficients");}
    private static void Same(PhysicalStellarField a,PhysicalStellarField b){Same(a.partitionData,b.partitionData);Require(a.samples.Length==b.samples.Length,"Sample counts");for(int i=0;i<a.samples.Length;i++)Require(a.samples[i].Equals(b.samples[i]),"Exact position/luminosity/type/radius");foreach(var pair in a.luminosities)Require(b.luminosities[pair.Key].Equals(pair.Value),"Integrated sampled luminosity");}
    private static void Bytes(byte[] a,byte[] b){Require(a.Length==b.Length,"Cache byte length");for(int i=0;i<a.Length;i++)Require(a[i]==b[i],"Exact cache bytes");}
    private static void Delete(int kind,string key){string path=PhysicalBakeStore.PathFor(kind,key);if(!Path.GetFullPath(path).StartsWith(Path.GetFullPath(PhysicalBakeStore.Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new Exception("Invalid fixture target");if(File.Exists(path))File.Delete(path);}
    private static void Wait(Func<bool> condition){var clock=System.Diagnostics.Stopwatch.StartNew();while(!condition()){if(clock.Elapsed.TotalSeconds>30)throw new Exception("Stellar worker timed out");Thread.Sleep(1);}}
    private static void Require(bool value,string message){checks++;if(!value)throw new Exception("Stellar worker check failed: "+message);}
}
#endif
