#if UNITY_EDITOR
using System;
using System.IO;
using GalacticDisk;
using UnityEngine;
using UnityEditor;

[InitializeOnLoad]
public static class MenuV3OptimizationChecks
{
    private const string Key="GalacticDisk.MenuV3OptimizationChecks";
    private static int checks;
    static MenuV3OptimizationChecks(){if(SessionState.GetBool(Key,false))EditorApplication.update+=Wait;}
    public static void Begin(){SessionState.SetBool(Key,true);EditorApplication.update+=Wait;EditorApplication.isPlaying=true;}
    private static void Wait(){if(!Application.isPlaying)return;SessionState.SetBool(Key,false);EditorApplication.update-=Wait;Run();}
    private static void Run()
    {
        try
        {
            HighLogic.LoadedScene=GameScenes.MAINMENU;KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");
            var p=PhysicalPerformanceChecks.Small();p.displayExposure=1e10f;p.adaptiveVolumeResolution=false;p.singleScattering=true;p.illuminationResolution=Vector3.one*6;p.illuminationDirections=6;p.illuminationSteps=24;
            p.dust.Add(new PhysicalDust{name="menu dust",outerRadiusKpc=1.8f,radialScaleKpc=1,scaleHeightKpc=.2f,referenceRadiusKpc=.5f,structureStrength=0,asymmetry=.4f});
            var root=new GameObject("Menu optimization fixture"){layer=10};var config=new GalaxyConfig{physical=p,galaxyRadius=1,objectScale=1,renderScale=1,renderMode=DiskRenderMode.Volumetric,enableDistantDots=false};config.volume.rendererVersion=3;
            GalacticDiskGenerator.RegenerateDisk(root,config);var owner=root.GetComponent<GalacticDiskObject>();owner.LateUpdate();var renderer=owner.physical;float unit=renderer.WorldScale;
            var camera=new GameObject("Moving menu camera").AddComponent<Camera>();camera.enabled=false;camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.nearClipPlane=.01f;camera.farClipPlane=100;camera.fieldOfView=50;camera.aspect=16f/9;camera.allowHDR=true;
            Vector3 eye=new Vector3(0,.1f,-2)*unit;camera.transform.position=eye;camera.transform.LookAt(Vector3.zero);var rotation=camera.transform.rotation;
            var first=Capture(camera,640,360);int start=renderer.FullFrameRenders;
            Require(renderer.StellarCacheUpdates>0,"Menu uses the same stellar attenuation acceleration as gameplay");Require(renderer.ScatteringCacheUpdates>0,"Menu uses view-dependent scattering acceleration");
            Color[] last=null;
            for(int frame=0;frame<100;frame++)
            {
                camera.transform.position=eye+Vector3.right*(Mathf.Sin(frame)*.00005f*unit);camera.transform.rotation=rotation*Quaternion.Euler(0,Mathf.Sin(frame*.7f)*.0002f,0);
                last=Capture(camera,640,360);
            }
            Require(renderer.FullFrameRenders==start,"Subpixel menu bob reuses the image instead of integrating every frame");Require(renderer.CachedFrameReuses>=100,"Every small-bob frame reuses the cache");Require(Difference(first,last)<1e-8,"Subpixel reuse preserves the cached image exactly");
            var states=(System.Collections.IDictionary)typeof(PhysicalDiskRenderer).GetField("cameras",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(renderer);
            object state=states[camera];state.GetType().GetField("valid",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(state,false);
            var fresh=Capture(camera,640,360);double mean=0;foreach(var pixel in fresh)mean+=pixel.r+pixel.g+pixel.b;mean/=fresh.Length;
            double imageError=Difference(last,fresh)/Math.Max(1e-12,mean);Require(imageError<.02,"Subpixel image reuse agrees with a fresh render within 2%: "+imageError);
            start=renderer.FullFrameRenders;
            for(int frame=0;frame<100;frame++){camera.transform.position=eye+Vector3.right*(frame*.0001f*unit);Capture(camera,640,360);}
            int driftDraws=renderer.FullFrameRenders-start;Require(driftDraws>0&&driftDraws<100,"Accumulated slow camera motion eventually refreshes the cache");
            camera.transform.position=eye+Vector3.right*.2f*unit;last=Capture(camera,640,360);Require(renderer.FullFrameRenders>start+driftDraws,"Free-camera translation refreshes the galaxy");Require(Difference(first,last)>1e-6,"A real camera move produces a new image");
            int before=renderer.FullFrameRenders;camera.fieldOfView=35;Capture(camera,640,360);Require(renderer.FullFrameRenders>before,"Free-camera zoom refreshes the galaxy");
            before=renderer.FullFrameRenders;Capture(camera,320,180);Require(renderer.FullFrameRenders>before,"Resolution changes refresh the menu targets");
            root.transform.position=Vector3.right*4*unit;camera.transform.position=Vector3.back*20*unit;camera.transform.rotation=Quaternion.identity;camera.fieldOfView=50;
            var offCenter=Capture(camera,640,360);int offCenterDraws=renderer.FullFrameRenders;
            for(int i=0;i<15;i++){camera.transform.position=Vector3.back*20*unit+Vector3.right*(i%2*.0001f*unit);last=Capture(camera,640,360);}
            Require(renderer.FullFrameRenders==offCenterDraws&&Difference(offCenter,last)<1e-8,"Off-center menu galaxies reuse subpixel views even when the viewport grid misses them");
            camera.transform.position=root.transform.position+new Vector3(.01f,.01f,.01f)*unit;Capture(camera,320,180);int internalStart=renderer.FullFrameRenders;
            for(int i=0;i<3;i++){camera.transform.position+=Vector3.right*.00005f*unit;Capture(camera,320,180);}
            Require(renderer.FullFrameRenders==internalStart+3,"An observer inside the galaxy retains exact camera updates");
            HighLogic.LoadedScene=GameScenes.TRACKSTATION;before=renderer.FullFrameRenders;int reused=renderer.CachedFrameReuses;for(int i=0;i<3;i++){camera.transform.position+=Vector3.right*.00005f*unit;Capture(camera,320,180);}Require(renderer.FullFrameRenders>=before+3&&renderer.CachedFrameReuses==reused,"Gameplay does not use approximate menu-image reuse");
            root.SetActive(false);owner.ReleaseRenderer();UnityEngine.Object.Destroy(root);UnityEngine.Object.Destroy(camera.gameObject);
            Require(PhysicalGalaxyCache.Count==0&&PhysicalStellarCache.Count==0,"Resources release after menu/gameplay transitions");
            Directory.CreateDirectory("MenuV3OptimizationVerification");File.WriteAllText("MenuV3OptimizationVerification/Checks.txt","PASS - "+checks+" checks. 100 subpixel bob frames reuse one image; cumulative drift, actual free-camera movement, zoom and resize refresh it; GPU stellar/scattering acceleration works on the menu; gameplay retains exact updates; resources release.\nSlow-drift redraws="+driftDraws+" out of 100 frames. Real Unity GPU with substitute KSP APIs.\n");Debug.Log("GALACTICDISK_MENU_V3_OPTIMIZATION_PASSED: "+checks);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static Color[] Capture(Camera camera,int w,int h)
    {
        var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);var previous=RenderTexture.active;var read=new Texture2D(w,h,TextureFormat.RGBAFloat,false,true);
        try{camera.targetTexture=target;camera.Render();RenderTexture.active=target;read.ReadPixels(new Rect(0,0,w,h),0,0);read.Apply();return read.GetPixels();}
        finally{camera.targetTexture=null;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.DestroyImmediate(read);}
    }
    private static double Difference(Color[] a,Color[] b){double sum=0;for(int i=0;i<a.Length;i++)sum+=Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);return sum/a.Length;}
    private static void Require(bool value,string message){checks++;if(!value)throw new Exception("Menu V3 optimization check failed: "+message);}
}
#endif
