#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using GalacticDisk;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class BackgroundLoadingBenchmark
{
    private const string Key="GalacticDisk.BackgroundLoadingBenchmark";
    static BackgroundLoadingBenchmark(){if(SessionState.GetBool(Key,false))EditorApplication.update+=Wait;}
    public static void TypedWarm(){Begin(3);}
    public static void Cold(){Begin(0);}public static void SyncWarm(){Begin(1);}public static void BackgroundWarm(){Begin(2);}
    private static void Begin(int mode){SessionState.SetInt(Key+".mode",mode);SessionState.SetBool(Key,true);EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);EditorApplication.update+=Wait;EditorApplication.isPlaying=true;}
    private static void Wait(){if(!Application.isPlaying)return;EditorApplication.update-=Wait;SessionState.SetBool(Key,false);new GameObject("Background benchmark driver").AddComponent<BackgroundLoadingDriver>().StartCoroutine(Guard(Run(SessionState.GetInt(Key+".mode",0))));}
    private static IEnumerator Guard(IEnumerator steps)
    {
        while(true){bool more;object current=null;try{more=steps.MoveNext();if(more)current=steps.Current;}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);yield break;}if(!more)break;yield return current;}EditorApplication.Exit(0);
    }
    private static IEnumerator Run(int mode)
    {
        KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.SPACECENTER;GameDatabase.Instance.nodes.Clear();FlightGlobals.Bodies.Clear();
        var body=new GameObject("BackgroundBenchmarkBody").AddComponent<CelestialBody>();body.scaledBody=body.gameObject;FlightGlobals.Bodies.Add(body);
        const int count=128;for(int i=0;i<count;i++)
        {
            var n=new ConfigNode("GalacticDiskDefinition");n.AddValue("planet",body.name);n.AddValue("renderMode","Volumetric");n.AddValue("rendererVersion",2);n.AddValue("starCount",2000);n.AddValue("bulgeFraction",1);n.AddValue("enableDustClouds",false);n.AddValue("enableStarFormation",false);n.AddValue("cloudResolution",64);n.AddValue("seed",12001+i);n.AddValue("cacheToDisk",true);n.AddValue("enableDistantDots",false);GameDatabase.Instance.nodes.Add(n);
            if(mode==0){var s=VolumeConfig.SettingsFor(GalaxyConfig.FromConfigNode(n));string path=PhysicalBakeStore.PathFor(4,LegacyBakeCache.StarKey(s,new GalaxyCloudField{regions=new Vector4[0]}));if(File.Exists(path))File.Delete(path);}
        }
        var policy=new ConfigNode(DiskCachePolicy.NodeName);policy.AddValue("backgroundLoading",mode>=2);policy.AddValue("backgroundTypedParsing",mode==3);policy.AddValue("scheduleTextureUploads",mode==3);policy.AddValue("prefetchMiB",16);policy.AddValue("uploadBudgetMilliseconds",4);GameDatabase.Instance.nodes.Add(policy);
        // Isolate loading/cache scheduling from the one-time asset-bundle import.
        Shader volume,stars;GalaxyShaderAssets.Load(out volume,out stars);GalaxyShaderAssets.LoadVolumeV2();
        var manager=new GameObject("Background benchmark manager").AddComponent<GalacticDiskGenerator>();manager.enabled=false;int hits=PhysicalBakeStore.Hits;var clock=System.Diagnostics.Stopwatch.StartNew();manager.LoadDefinitions();double last=clock.Elapsed.TotalSeconds,maxGap=last;int frames=0;
        while(GalacticDiskGenerator.IsDefinitionLoading)
        {
            if(clock.Elapsed.TotalSeconds>60)throw new Exception("Background loading benchmark timed out.");yield return null;double now=clock.Elapsed.TotalSeconds;maxGap=Math.Max(maxGap,now-last);last=now;frames++;
        }
        clock.Stop();if(DiskSceneCache.Count!=count)throw new Exception("Benchmark did not load every definition.");if(mode>0&&PhysicalBakeStore.Hits-hits!=count)throw new Exception("Benchmark did not restore every seeded layout.");if(mode>=2&&GalacticDiskGenerator.LastPreparedPayloads==0)throw new Exception("Benchmark did not use background reads.");
        string label=mode==0?"Cold":mode==1?"SyncWarm":mode==2?"BackgroundWarm":"TypedWarm";
        Directory.CreateDirectory("BackgroundLoadingVerification");File.WriteAllText("BackgroundLoadingVerification/Benchmark"+label+".txt","PASS - Unity "+Application.unityVersion+"; "+label+".\n128 analytic V2 spheroids, 2000 stars each, distinct seeds, one shared body anchor; no rendering cameras. Shader bundle imported before measurement.\nTotal batch ready: "+clock.Elapsed.TotalSeconds.ToString("F4")+" s; observed maximum editor-update gap: "+maxGap.ToString("F4")+" s; yielded frames: "+frames+"; disk payload hits: "+(PhysicalBakeStore.Hits-hits)+".\n"+(mode>=2?"Prepared payloads: "+GalacticDiskGenerator.LastPreparedPayloads+"; typed payloads: "+GalacticDiskGenerator.LastTypedPayloads+"; scheduled uploads: "+GalacticDiskGenerator.LastScheduledUploads+"; peak prefetch buffers "+(GalacticDiskGenerator.LastPeakPrefetchBytes/1048576d).ToString("F3")+" MiB; cooperative budget 4 ms.\n":"Synchronous loading occupies one blocking call.\n")+"Local editor/play-mode scheduling measurement, not live KSP FPS or total scene-load time. Update gaps include editor/GC overhead; publication/activation is atomic. Each complete disk, texture or mesh batch can exceed the budget. Native resource memory and CPU records are additional; cold numeric bakes stay on main, typed parsing is optional on the worker.\n");Debug.Log("GALACTICDISK_BACKGROUND_BENCHMARK_PASSED");DiskSceneCache.Clear();UnityEngine.Object.Destroy(manager.gameObject);
    }
}
#endif
