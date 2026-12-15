#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using GalacticDisk;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Exercise the real startup service with the complete balanced preset, cold and warm.
[InitializeOnLoad]
public static class StartupV3Benchmark
{
    private const string Key="GalacticDisk.StartupV3Benchmark";
    private static PhysicalStartupLoading service;private static GameObject screen;
    private static readonly StringBuilder report=new StringBuilder();
    private static int phase,firstFrame,lastFrame;private static double lastTick,maxGap;
    private static System.Diagnostics.Stopwatch clock;private static DateTime deadline;
    static StartupV3Benchmark(){EditorApplication.playModeStateChanged+=Changed;EditorApplication.update+=Tick;}
    public static void Begin(){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);SessionState.SetBool(Key,true);SessionState.SetBool(Key+".failed",false);EditorApplication.isPlaying=true;}
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.LOADING;GameDatabase.Instance.nodes.Clear();GameDatabase.Instance.ready=true;
            var node=ConfigNode.Parse(File.ReadAllText("MilkyWayV3Gaia.txt")).GetNode("GalacticDiskDefinition");GameDatabase.Instance.nodes.Add(node);
            var options=PhysicalObservation.Prepare(GalaxyConfig.FromConfigNode(node).physical.Snapshot());
            foreach(int kind in new[]{1,2}){string path=PhysicalBakeStore.PathFor(kind,kind==1?options.Key:options.StellarKey);if(File.Exists(path))File.Delete(path);}
            screen=new GameObject("startup benchmark loader");LoadingScreen.Instance=screen.AddComponent<LoadingScreen>();
            report.AppendLine("PASS - complete balanced Gaia Milky Way; Unity "+Application.unityVersion+", "+SystemInfo.processorType+" / "+SystemInfo.graphicsDeviceName+". KSP loader API substitutes; actual worker, file cache and GPU upload implementation.");StartPhase();
        }
        catch(Exception error){Fail(error);}
        else if(state==PlayModeStateChange.EnteredEditMode){SessionState.SetBool(Key,false);EditorApplication.Exit(SessionState.GetBool(Key+".failed",false)?1:0);}
    }
    private static void StartPhase()
    {
        var root=new GameObject(phase==0?"cold startup":"warm startup");clock=System.Diagnostics.Stopwatch.StartNew();firstFrame=Time.frameCount;lastFrame=-1;lastTick=EditorApplication.timeSinceStartup;maxGap=0;deadline=DateTime.UtcNow.AddMinutes(12);service=root.AddComponent<PhysicalStartupLoading>();
    }
    private static void Tick()
    {
        if(!SessionState.GetBool(Key,false)||!EditorApplication.isPlaying||service==null||Time.frameCount==lastFrame)return;
        lastFrame=Time.frameCount;double now=EditorApplication.timeSinceStartup;maxGap=Math.Max(maxGap,now-lastTick);lastTick=now;
        try
        {
            if(DateTime.UtcNow>deadline)throw new Exception("Full V3 startup benchmark timeout");
            if(!service.Finished)return;
            if(service.Total!=2||service.Completed!=2||PhysicalGalaxyCache.Count!=1||PhysicalStellarCache.Count!=1||Time.frameCount<=firstFrame+2)throw new Exception("Full-preset startup must finish both payloads, advance frames and retain ready GPU entries.");
            var options=PhysicalObservation.Prepare(GalaxyConfig.FromConfigNode(GameDatabase.Instance.nodes[0]).physical.Snapshot());
            foreach(int kind in new[]{1,2})if(!File.Exists(PhysicalBakeStore.PathFor(kind,kind==1?options.Key:options.StellarKey)))throw new Exception("Startup did not persist its full-preset payload.");
            report.AppendLine((phase==0?"Cold":"Warm")+" startup: "+clock.Elapsed.TotalSeconds.ToString("F3")+" s; Unity frames advanced="+(Time.frameCount-firstFrame)+"; longest observed editor-update gap="+(maxGap*1000).ToString("F2")+" ms. Default 2 workers, 1024 MiB retained-payload budget, 768 MiB GPU warm budget, 4 ms upload yield target. Editor-update gaps include editor/GC/driver work, not isolated mod frame costs.");
            UnityEngine.Object.DestroyImmediate(service.gameObject);service=null;
            if(PhysicalGalaxyCache.Count!=0||PhysicalStellarCache.Count!=0||BackgroundBakeReader.Active!=null)throw new Exception("Startup resources were not released");
            LoadingScreen.Instance.loaders.Clear();
            if(phase++==0){StartPhase();return;}
            report.AppendLine("Cold and warm runs share exactly the same model/catalog identity. Warm startup restores persistent data rather than regenerating it. Other KSP loaders were represented by advancing Unity frames, not by a real populated KSP install.");
            Directory.CreateDirectory("StartupV3Verification");File.WriteAllText("StartupV3Verification/FullPresetBenchmark.txt",report.ToString());Debug.Log("GALACTICDISK_STARTUP_V3_FULL_PRESET_PASSED");LoadingScreen.Instance=null;UnityEngine.Object.DestroyImmediate(screen);GameDatabase.Instance.nodes.Clear();EditorApplication.isPlaying=false;
        }
        catch(Exception error){Fail(error);}
    }
    private static void Fail(Exception error){Debug.LogException(error);SessionState.SetBool(Key+".failed",true);if(service!=null)UnityEngine.Object.DestroyImmediate(service.gameObject);EditorApplication.isPlaying=false;}
}
#endif
