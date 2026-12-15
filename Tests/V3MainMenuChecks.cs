#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using GalacticDisk;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class V3MainMenuChecks
{
    private const string Key="GalacticDisk.V3MainMenuChecks";
    private static MainMenuGalaxy menu;private static Camera camera,background,ui;private static GameObject environment;
    private static GameObject renderRoot;private static PhysicalDiskRenderer physical;
    private static RenderTexture display;
    private static int stage,wait,frame,checks;private static DateTime deadline;
    static V3MainMenuChecks(){EditorApplication.playModeStateChanged+=Changed;EditorApplication.update+=Tick;}
    public static void Begin(){SessionState.SetBool(Key+".uncached",false);SessionState.SetBool(Key+".healthOnly",false);Start();}
    public static void Uncached(){SessionState.SetBool(Key+".uncached",true);SessionState.SetBool(Key+".healthOnly",false);Start();}
    public static void HealthOnly(){SessionState.SetBool(Key+".healthOnly",true);Start();}
    private static void Start(){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);SessionState.SetBool(Key,true);SessionState.SetBool(Key+".failed",false);EditorApplication.isPlaying=true;}
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.MAINMENU;FlightGlobals.Bodies=null;GameDatabase.Instance.nodes.Clear();
            var c=PhysicalPerformanceChecks.Small();c.cacheToDisk=false;c.displayExposure=1e12f;c.cacheMainMenuFrames=!SessionState.GetBool(Key+".uncached",false);
            var g=new ConfigNode("GalacticDiskDefinition");g.AddValue("planet","menu-only");g.AddValue("renderMode","Volumetric");g.AddValue("rendererVersion",3);g.AddValue("randomMainMenuDisk",true);g.AddValue("mainMenuScale",.02f);g.AddValue("mainMenuPosition","0, 0, 8");g.AddNode(c.ToNode());GameDatabase.Instance.nodes.Add(g);
            background=new GameObject("Stacked sky camera").AddComponent<Camera>();background.allowHDR=false;background.depth=-4;background.cullingMask=0;background.clearFlags=CameraClearFlags.SolidColor;background.backgroundColor=Color.black;
            camera=new GameObject("Native menu camera").AddComponent<Camera>();camera.depth=-1;camera.tag="MainCamera";camera.transform.rotation=Quaternion.identity;camera.cullingMask=1;camera.clearFlags=CameraClearFlags.Depth;camera.backgroundColor=Color.black;camera.nearClipPlane=.1f;camera.farClipPlane=1000;camera.allowHDR=true;camera.allowMSAA=false;
            ui=new GameObject("Stacked UI camera").AddComponent<Camera>();ui.allowHDR=false;ui.depth=90;ui.cullingMask=0;ui.clearFlags=CameraClearFlags.Depth;
            display=new RenderTexture(320,240,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);display.Create();background.targetTexture=camera.targetTexture=ui.targetTexture=display;
            environment=new GameObject("Menu environment");environment.AddComponent<MainMenuEnvLogic>().landscapeCamera=camera;
            menu=new GameObject("Real V3 main-menu addon").AddComponent<MainMenuGalaxy>();stage=0;wait=Time.frameCount+4;frame=-1;deadline=DateTime.UtcNow.AddSeconds(60);
        }
        catch(Exception error){Fail(error);}
        else if(state==PlayModeStateChange.EnteredEditMode){SessionState.SetBool(Key,false);EditorApplication.Exit(SessionState.GetBool(Key+".failed",false)?1:0);}
    }
    private static void Tick()
    {
        if(!SessionState.GetBool(Key,false)||!EditorApplication.isPlaying||Time.frameCount==frame)return;frame=Time.frameCount;
        try
        {
            if(stage>0&&camera!=null){background.Render();camera.Render();ui.Render();}
            if(frame<wait)return;
            if(DateTime.UtcNow>deadline)throw new Exception("V3 menu session timed out");
            if(stage==0)
            {
                Check(menu!=null&&menu.DiskRoot!=null,"Actual addon creates a V3 menu disk before bodies exist");var owner=menu.DiskRoot.GetComponent<GalacticDiskObject>();renderRoot=owner.renderRoot;physical=owner.physical;Check(physical!=null&&physical.IsReady,"V3 resources are ready");
                if(!SessionState.GetBool(Key+".healthOnly",false)){Backbuffer();DiscoveryBenchmark();}wait=frame+100;stage=1;return;
            }
            if(stage==1)
            {
                var owner=menu.DiskRoot.GetComponent<GalacticDiskObject>();Check(renderRoot!=null&&owner.renderRoot==renderRoot&&physical!=null&&owner.physical==physical,"Healthy V3 renderer survives multiple recovery intervals without regeneration");
                Check(PhysicalGalaxyCache.Count==1&&PhysicalStellarCache.Count==1,"Shared V3 resources remain owned once");
                if(!SessionState.GetBool(Key+".healthOnly",false)){if(!SessionState.GetBool(Key+".uncached",false))Check(physical.CachedFrameReuses>=90&&physical.FullFrameRenders<=3,"A running menu reuses the same image across the recovery intervals");Backbuffer();}
                physical.DisposeResources();Check(!physical.IsReady,"Lost V3 resources are detected");stage=2;wait=frame+40;return;
            }
            if(stage==2)
            {
                var owner=menu.DiskRoot.GetComponent<GalacticDiskObject>();Check(owner.physical!=null&&owner.physical.IsReady&&owner.physical!=physical,"Recovery still rebuilds a genuinely missing V3 renderer");
                UnityEngine.Object.DestroyImmediate(menu.gameObject);UnityEngine.Object.DestroyImmediate(camera.gameObject);UnityEngine.Object.DestroyImmediate(background.gameObject);UnityEngine.Object.DestroyImmediate(ui.gameObject);UnityEngine.Object.DestroyImmediate(environment);UnityEngine.Object.DestroyImmediate(display);FlightGlobals.Bodies=new List<CelestialBody>();GameDatabase.Instance.nodes.Clear();
                Check(PhysicalGalaxyCache.Count==0&&PhysicalStellarCache.Count==0,"Menu cleanup releases shared resources");
                Directory.CreateDirectory("V3MainMenuVerification");File.WriteAllText("V3MainMenuVerification/Checks.txt","PASS - "+checks+" checks. Real V3 menu addon, depth-only camera stack with a shared color target, 100 rendered Unity frames across recovery intervals, cache reuse, genuine resource-loss recovery and cleanup. Native Unity with KSP substitutes; actual KSP display output checked separately.\n");Debug.Log("GALACTICDISK_V3_MAIN_MENU_PASSED: "+checks);EditorApplication.isPlaying=false;stage=3;
            }
        }
        catch(Exception error){Fail(error);}
    }
    private static void Backbuffer()
    {
        Check(camera.targetTexture==display&&ui.targetTexture==display,"The camera stack shares its display color target");Color[] pixels=null;int w=camera.pixelWidth,h=camera.pixelHeight;
        Camera.CameraCallback capture=rendered=>{if(rendered!=ui)return;var previous=RenderTexture.active;RenderTexture.active=display;var read=new Texture2D(w,h,TextureFormat.RGBAFloat,false,true);read.ReadPixels(new Rect(0,0,w,h),0,0);read.Apply();pixels=read.GetPixels();UnityEngine.Object.DestroyImmediate(read);RenderTexture.active=previous;};
        Camera.onPostRender+=capture;try{background.Render();camera.Render();ui.Render();}finally{Camera.onPostRender-=capture;}
        Check(pixels!=null,"Display camera completed rendering");double sum=0;float peak=0;foreach(var pixel in pixels){sum+=pixel.r+pixel.g+pixel.b;peak=Mathf.Max(peak,pixel.r,pixel.g,pixel.b);}
        Debug.Log("V3_MENU_STACK: "+w+"x"+h+" sum="+sum+" draws="+physical.FullFrameRenders+" reuses="+physical.CachedFrameReuses);
        Directory.CreateDirectory("V3MainMenuVerification");PhysicalRendererChecks.Save(pixels,w,h,"MenuCameraStack","V3MainMenuVerification");Check(sum>100&&peak>.1f,"Cached V3 galaxy is visible through the camera stack");
    }
    private static void DiscoveryBenchmark()
    {
        var clutter=new GameObject("Menu discovery benchmark hierarchy");for(int i=0;i<5000;i++)new GameObject("Menu scenery "+i).transform.SetParent(clutter.transform,false);
        var method=typeof(MainMenuGalaxy).GetMethod("UpdateSkybox",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);var late=typeof(MainMenuGalaxy).GetMethod("LateUpdate",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        var timer=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<30;i++)method.Invoke(menu,null);timer.Stop();double scanning=timer.Elapsed.TotalMilliseconds/30;int discoveries=menu.SkyboxDiscoveries;
        timer.Restart();for(int i=0;i<1000;i++)late.Invoke(menu,null);timer.Stop();double steady=timer.Elapsed.TotalMilliseconds/1000;
        Check(menu.SkyboxDiscoveries==discoveries,"Steady menu updates do not repeat scene-wide skybox discovery");UnityEngine.Object.DestroyImmediate(clutter);
        Directory.CreateDirectory("V3MainMenuVerification");File.WriteAllText("V3MainMenuVerification/DiscoveryBenchmark.txt","Native Unity 2019; 5000 extra menu GameObjects, no render/readback in timed regions.\nPrevious equivalent (forced full discovery every update): "+scanning.ToString("F5")+" ms/update.\nThrottled steady LateUpdate: "+steady.ToString("F5")+" ms/update.\nDiscovery runs once per second; known skyboxes and new camera clear flags remain enforced by onPreCull. Microbenchmark of this mod's CPU work, not KSP FPS.\n");
    }
    private static void Check(bool value,string message){checks++;if(!value)throw new Exception("V3 main menu check failed: "+message);}
    private static void Fail(Exception error){Debug.LogException(error);SessionState.SetBool(Key+".failed",true);if(menu!=null)UnityEngine.Object.DestroyImmediate(menu.gameObject);EditorApplication.isPlaying=false;}
}
#endif
