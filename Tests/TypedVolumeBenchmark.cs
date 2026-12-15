#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using GalacticDisk;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class TypedVolumeBenchmark
{
    private const string Key="GalacticDisk.TypedVolumeBenchmark";
    static TypedVolumeBenchmark(){if(SessionState.GetBool(Key,false))EditorApplication.update+=Wait;}
    public static void OverlapCold(){Begin(9);}
    public static void OverlapStaged(){Begin(10);}
    public static void StagedCold(){Begin(6);}
    public static void WriteCold(){Begin(7);}
    public static void SplitCold(){Begin(8);}
    public static void ColdScheduled(){Begin(5);}
    public static void ColdWorker(){Begin(4);}
    public static void Cold(){Begin(0);}public static void SyncWarm(){Begin(1);}public static void RawWarm(){Begin(2);}public static void TypedWarm(){Begin(3);}
    private static void Begin(int mode){SessionState.SetInt(Key+".mode",mode);SessionState.SetBool(Key,true);EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);EditorApplication.update+=Wait;EditorApplication.isPlaying=true;}
    private static void Wait(){if(!Application.isPlaying)return;EditorApplication.update-=Wait;SessionState.SetBool(Key,false);new GameObject("Typed V3 benchmark driver").AddComponent<BackgroundLoadingDriver>().StartCoroutine(Guard(Run(SessionState.GetInt(Key+".mode",0))));}
    private static IEnumerator Guard(IEnumerator steps)
    {
        while(true){bool more;object current=null;try{more=steps.MoveNext();if(more)current=steps.Current;}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);yield break;}if(!more)break;yield return current;}EditorApplication.Exit(0);
    }
    private static IEnumerator Run(int mode)
    {
        KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.SPACECENTER;GameDatabase.Instance.nodes.Clear();FlightGlobals.Bodies.Clear();
        var body=new GameObject("TypedVolumeBenchmarkBody").AddComponent<CelestialBody>();body.scaledBody=body.gameObject;FlightGlobals.Bodies.Add(body);
        for(int i=0;i<5;i++)
        {
            var p=new PhysicalGalaxyConfig{cacheToDisk=true,resolution=new Vector3(64,32,64),singleScattering=true,illuminationResolution=new Vector3(4,4,4),illuminationDirections=6,illuminationSteps=16,stellarSeed=3180+i};
            p.populations.Add(new PhysicalPopulation{name="source "+i,profile=PhysicalProfile.Gaussian,axesKpc=new Vector3(2,.3f,2),luminositySolar=1e7f*(1+i*.05f),sampleCount=2000,sampledLightFraction=.1f});
            p.dust.Add(new PhysicalDust{name="dust",outerRadiusKpc=8,referenceRadiusKpc=0,scaleHeightKpc=.2f,extinctionPerKpc=Vector3.one*.2f});
            p.localVolumes.Add(new PhysicalLocalVolumeConfig{name="local",resolution=new Vector3(16,16,16),illuminationResolution=new Vector3(4,4,4),illuminationSteps=32});p=p.Snapshot();
            if(mode==0||mode>=4)foreach(var pair in new[]{new BackgroundBakeReader.Request(1,p.Key),new BackgroundBakeReader.Request(2,p.StellarKey)})if(File.Exists(pair.path))File.Delete(pair.path);
            var node=new ConfigNode("GalacticDiskDefinition");node.AddValue("planet",body.name);node.AddValue("renderMode","Volumetric");node.AddValue("rendererVersion",3);node.AddValue("enableDistantDots",false);node.AddNode(p.ToNode());GameDatabase.Instance.nodes.Add(node);
        }
        var policy=new ConfigNode(DiskCachePolicy.NodeName);policy.AddValue("backgroundLoading",mode>=2);policy.AddValue("backgroundTypedParsing",mode>=3);policy.AddValue("backgroundColdGeneration",mode==4||mode>=6);policy.AddValue("backgroundCacheWrites",mode==6||mode==7||mode>=9);policy.AddValue("overlapCacheWrites",mode>=9);policy.AddValue("splitUploadStages",mode==6||mode==8||mode==10);policy.AddValue("scheduleTextureUploads",mode>=3);policy.AddValue("prefetchMiB",64);policy.AddValue("uploadBudgetMilliseconds",4);GameDatabase.Instance.nodes.Add(policy);
        Shader volume,composite;GalaxyShaderAssets.LoadPhysical(out volume,out composite);GalaxyShaderAssets.LoadPhysicalStars();
        var manager=new GameObject("Typed V3 benchmark manager").AddComponent<GalacticDiskGenerator>();manager.enabled=false;int hits=PhysicalBakeStore.Hits;var clock=System.Diagnostics.Stopwatch.StartNew();manager.LoadDefinitions();double last=clock.Elapsed.TotalSeconds,maxGap=last;int frames=0;
        while(GalacticDiskGenerator.IsDefinitionLoading){if(clock.Elapsed.TotalSeconds>120)throw new Exception("V3 loading benchmark timed out");yield return null;double now=clock.Elapsed.TotalSeconds;maxGap=Math.Max(maxGap,now-last);last=now;frames++;}
        clock.Stop();if(DiskSceneCache.Count!=5)throw new Exception("V3 benchmark did not load all disks");if(mode>0&&mode<4&&PhysicalBakeStore.Hits-hits!=10)throw new Exception("V3 benchmark did not restore every payload");if(mode>=3&&((mode==3&&GalacticDiskGenerator.LastTypedPayloads==0)||GalacticDiskGenerator.LastScheduledUploads<40))throw new Exception("V3 benchmark did not use typed/resource scheduling");
        if((mode==4||mode>=6)&&GalacticDiskGenerator.LastGeneratedPayloads!=10)throw new Exception("V3 benchmark did not generate every physical field and catalog on worker");
        if((mode==6||mode==7||mode>=9)&&GalacticDiskGenerator.LastPreparedWrites!=10)throw new Exception("Benchmark did not consume every prepared cache file");
        if(mode>=9&&GalacticDiskGenerator.LastWriterThreadId==0)throw new Exception("Benchmark did not start a separate file writer");
        string label=mode==0?"Cold":mode==1?"SyncWarm":mode==2?"RawWarm":mode==3?"TypedWarm":mode==4?"ColdWorker":mode==5?"ColdScheduled":mode==6?"StagedCold":mode==7?"WriteCold":mode==8?"SplitCold":mode==9?"OverlapCold":"OverlapStaged";Directory.CreateDirectory("BackgroundLoadingVerification");
        File.WriteAllText("BackgroundLoadingVerification/Volume"+label+".txt","PASS - Unity "+Application.unityVersion+"; V3 "+label+".\nFive distinct physical models; each has a 64x32x64 global grid, 16-cubed local dust grid, six-direction 4-cubed global/local illumination, and 2000 sampled stars. One body anchor; no rendering cameras; shaders preloaded.\nTotal batch ready: "+clock.Elapsed.TotalSeconds.ToString("F4")+" s; observed maximum editor-update gap: "+maxGap.ToString("F4")+" s; yielded frames: "+frames+"; payload hits: "+(PhysicalBakeStore.Hits-hits)+".\nPrepared payloads: "+GalacticDiskGenerator.LastPreparedPayloads+"; typed payloads: "+GalacticDiskGenerator.LastTypedPayloads+"; generated payloads: "+GalacticDiskGenerator.LastGeneratedPayloads+"; separate writer thread: "+GalacticDiskGenerator.LastWriterThreadId+"; worker-prepared writes: "+GalacticDiskGenerator.LastPreparedWrites+"; scheduled upload steps: "+GalacticDiskGenerator.LastScheduledUploads+"; peak prefetch records/buffers: "+(GalacticDiskGenerator.LastPeakPrefetchBytes/1048576d).ToString("F3")+" MiB (64 MiB budget).\nLocal Unity editor/play-mode measurement, not live KSP FPS. Editor/GC and final activation are included. Single resource uploads and cold generation remain atomic; native/model/queued-upload memory is additional.\n");
        Debug.Log("GALACTICDISK_TYPED_VOLUME_BENCHMARK_PASSED");DiskSceneCache.Clear();UnityEngine.Object.Destroy(manager.gameObject);
    }
}
#endif
