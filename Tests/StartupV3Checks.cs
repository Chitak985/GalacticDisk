#if UNITY_EDITOR
using System;
using System.IO;
using GalacticDisk;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class StartupV3Checks
{
    private const string Key="GalacticDisk.StartupV3Checks";
    private static GameObject root,screenRoot;private static PhysicalStartupLoading startup;private static int stage,frame,wait,checks;private static DateTime deadline;
    static StartupV3Checks(){EditorApplication.playModeStateChanged+=Changed;EditorApplication.update+=Tick;}
    public static void Begin(){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);SessionState.SetBool(Key+".failed",false);SessionState.SetBool(Key,true);EditorApplication.isPlaying=true;}
    public static void BeginBenchmark(){SessionState.SetBool(Key+".benchmark",true);Begin();}
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.LOADING;GameDatabase.Instance.nodes.Clear();GameDatabase.Instance.ready=false;
            var c=PhysicalPerformanceChecks.Small();c.cacheToDisk=true;var g=new ConfigNode("GalacticDiskDefinition");g.AddValue("planet","startup-only");g.AddValue("renderMode","Volumetric");g.AddValue("rendererVersion",3);g.AddValue("randomMainMenuDisk",true);g.AddNode(c.ToNode());GameDatabase.Instance.nodes.Add(g);
            var settings=new ConfigNode(DiskCachePolicy.NodeName);settings.AddValue("startupWorkers",1);settings.AddValue("startupWorkingMiB",64);settings.AddValue("startupGpuMiB",64);settings.AddValue("uploadBudgetMilliseconds",1);GameDatabase.Instance.nodes.Add(settings);
            var prepared=PhysicalObservation.Prepare(c);foreach(int kind in new[]{1,2}){string path=PhysicalBakeStore.PathFor(kind,kind==1?prepared.Key:prepared.StellarKey);if(File.Exists(path))File.Delete(path);}
            screenRoot=new GameObject("fake KSP loader");LoadingScreen.Instance=screenRoot.AddComponent<LoadingScreen>();root=new GameObject("instant V3 preload");startup=root.AddComponent<PhysicalStartupLoading>();stage=0;frame=-1;wait=Time.frameCount+6;deadline=DateTime.UtcNow.AddSeconds(40);
        }
        catch(Exception e){Fail(e);}
        else if(state==PlayModeStateChange.EnteredEditMode){SessionState.SetBool(Key,false);EditorApplication.Exit(SessionState.GetBool(Key+".failed",false)?1:0);}
    }
    private static void Tick()
    {
        if(!SessionState.GetBool(Key,false)||!EditorApplication.isPlaying||(stage<2&&startup==null)||Time.frameCount==frame)return;frame=Time.frameCount;
        try
        {
            if(DateTime.UtcNow>deadline)throw new Exception("Startup V3 timeout");
            if(stage==0&&frame>=wait){Check(PhysicalStartupLoading.IsBusy&&LoadingScreen.Instance.loaders.Count==1,"Instant service attaches final gate while waiting for final configs");Check(startup.Completed==0,"Unpatched database is not consumed");GameDatabase.Instance.ready=true;stage=1;wait=frame;}
            else if(stage==1&&startup.Finished)
            {
                Check(frame>wait+1,"Unity continues advancing frames while loading");Check(startup.Total==2&&startup.Completed==2,"Field and dependent stellar catalog finish during loading");Check(LoadingScreen.Instance.loaders[0].IsReady(),"Final loader completes only after preparation");Check(PhysicalGalaxyCache.Count==1&&PhysicalStellarCache.Count==1,"Bounded GPU warm entries are ready before the menu");
                UnityEngine.Object.Destroy(root);wait=frame+3;stage=2;
            }
            else if(stage==2&&frame>=wait)
            {
                Check(PhysicalGalaxyCache.Count==0&&PhysicalStellarCache.Count==0&&BackgroundBakeReader.Active==null,"Shutdown releases worker, warm entries and native resources");LoadingScreen.Instance=null;UnityEngine.Object.Destroy(screenRoot);GameDatabase.Instance.ready=true;GameDatabase.Instance.nodes.Clear();PhysicalPerformanceChecks.Run();Directory.CreateDirectory("StartupV3Verification");File.WriteAllText("StartupV3Verification/Checks.txt","PASS - "+checks+" checks. Post-database gating, frame-responsive cold generation, dependent catalog, final loading gate and warm GPU ownership. KSP loader/database APIs are substitutes; native API signatures were inspected separately.\n");Debug.Log("GALACTICDISK_STARTUP_V3_PASSED: "+checks);EditorApplication.isPlaying=false;stage=3;
            }
        }
        catch(Exception e){Fail(e);}
    }
    private static void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
    private static void Fail(Exception e){Debug.LogException(e);SessionState.SetBool(Key+".failed",true);if(root!=null)UnityEngine.Object.Destroy(root);EditorApplication.isPlaying=false;}
}
#endif
