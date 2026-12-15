#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class PhysicalPerformanceChecks
{
    private static int checks;
    internal static PhysicalGalaxyConfig Small()
    {
        var c=new PhysicalGalaxyConfig{resolution=Vector3.one*24,displayExposure=1e8f,rayStepKpc=.03f,haloStepKpc=.06f,stellarExtinctionSteps=32,volumeRenderScale=.5f};
        c.populations.Add(new PhysicalPopulation{name="small",profile=PhysicalProfile.Gaussian,axesKpc=Vector3.one*.4f,ellipsoidCutoff=3,luminositySolar=1000,sampleCount=1024,sampledLightFraction=.3f});return c.Snapshot();
    }
    public static void Run()
    {
        try{KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");Sampler();CachedMenu();Directory.CreateDirectory("PhysicalPerformanceVerification");File.WriteAllText("PhysicalPerformanceVerification/Checks.txt","PASS - "+checks+" checks. Continuous height/warp/flare statistics, deterministic samples, menu image reuse, camera invalidation, moving opaque foreground, split-resolution stars and resource release. Native Unity rendering with KSP substitutes.\n");Debug.Log("GALACTICDISK_V3_PERFORMANCE_PASSED: "+checks);}
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static void Sampler()
    {
        var p=new PhysicalPopulation{name="warped",outerRadiusKpc=10,radialScaleKpc=2.6f,scaleHeightKpc=.3f,flareOnsetKpc=3,flareRatePerKpc=.2f,warpOnsetKpc=3,warpReferenceRadiusKpc=10,warpAmplitudeKpc=.7f};
        var shape=new PhysicalShape(p,null);var grid=new PhysicalGrid(shape.bounds,new Vector3(256,128,256),.1f);var sampler=new PhysicalPositionSampler(shape,grid,null,true);
        double mean=0,absolute=0,variance=0;var heights=new System.Collections.Generic.HashSet<float>();
        for(int i=0;i<40000;i++)
        {
            var random=new PhysicalRandom(101,"height",i);var q=sampler.Sample(shape,ref random);float r=new Vector2(q.x,q.z).magnitude,n=(q.y-p.Midplane(r,Mathf.Atan2(q.z,q.x)))/p.Height(r);
            mean+=n;absolute+=Math.Abs(n);variance+=n*n;heights.Add(q.y);Require(shape.BaseStellar(q)>0,"Sample belongs to the warped volume");
            if(i<10){var again=new PhysicalRandom(101,"height",i);Require(q.Equals(sampler.Sample(shape,ref again)),"Continuous placement is counter-seed deterministic");}
        }
        Require(Math.Abs(mean/40000)<.03&&Math.Abs(absolute/40000-1)<.03&&Math.Abs(variance/40000-2)<.1,"Analytic exponential vertical moments remain correct through warp and flare");Require(heights.Count>39500,"Heights form a continuous volume rather than voxel planes");
        foreach(var law in new[]{PhysicalVertical.Gaussian,PhysicalVertical.SechSquared})
        {
            p.verticalProfile=law;var placement=new PhysicalPositionSampler(shape,grid,null,true);double squared=0,abs=0;
            for(int i=0;i<20000;i++){var random=new PhysicalRandom(202,law.ToString(),i);var q=placement.Sample(shape,ref random);float r=new Vector2(q.x,q.z).magnitude,n=(q.y-p.Midplane(r,Mathf.Atan2(q.z,q.x)))/p.Height(r);squared+=n*n;abs+=Math.Abs(n);}
            double expectedVariance=law==PhysicalVertical.Gaussian?1:Math.PI*Math.PI/12,expectedAbsolute=law==PhysicalVertical.Gaussian?Math.Sqrt(2/Math.PI):Math.Log(2);
            Require(Math.Abs(squared/20000-expectedVariance)<.04&&Math.Abs(abs/20000-expectedAbsolute)<.025,"Continuous "+law+" heights retain their documented scale convention");
        }
    }
    private static GalaxyConfig Config(PhysicalGalaxyConfig c)
    {var g=new GalaxyConfig{physical=c,galaxyRadius=1,objectScale=1,renderScale=1,renderMode=DiskRenderMode.Volumetric};g.volume.rendererVersion=3;return g;}
    private static void CachedMenu()
    {
        HighLogic.LoadedScene=GameScenes.MAINMENU;var c=Small();var cfg=Config(c);var root=new GameObject("menu cache fixture"){layer=10};
        var camera=new GameObject("menu cache camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.aspect=4f/3;camera.fieldOfView=50;camera.nearClipPlane=.01f;camera.farClipPlane=100;camera.allowHDR=true;
        GalacticDiskGenerator.RegenerateDisk(root,cfg);root.GetComponent<GalacticDiskObject>().LateUpdate();var renderer=root.GetComponent<GalacticDiskObject>().physical;float unit=renderer.WorldScale;
        camera.transform.position=new Vector3(0,0,-4)*unit;camera.transform.LookAt(Vector3.zero);
        var first=PhysicalRendererChecks.Capture(camera,192,144);int builds=renderer.FullFrameRenders;
        var second=PhysicalRendererChecks.Capture(camera,192,144);Same(first,second,.000001,"Cached menu image remains exact");Debug.Log("MENU_CACHE_COUNTS: before="+builds+" after="+renderer.FullFrameRenders+" reused="+renderer.CachedFrameReuses);Require(renderer.FullFrameRenders==builds&&renderer.CachedFrameReuses>0,"Stationary menu does not trace volume or stars again");
        var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);cube.layer=10;cube.transform.position=new Vector3(-.35f,0,-2)*unit;cube.transform.localScale=Vector3.one*.5f*unit;var material=new Material(Shader.Find("Unlit/Color"));material.color=new Color(.08f,.2f,.1f,1);cube.GetComponent<Renderer>().sharedMaterial=material;
        var left=PhysicalRendererChecks.Capture(camera,192,144);cube.transform.position=new Vector3(.35f,0,-2)*unit;var right=PhysicalRendererChecks.Capture(camera,192,144);
        var pixel=camera.WorldToViewportPoint(cube.transform.position);int index=Mathf.Clamp((int)(pixel.x*192),0,191)+192*Mathf.Clamp((int)(pixel.y*144),0,143);var opaque=right[index];cube.layer=9;camera.cullingMask=1<<9;var reference=PhysicalRendererChecks.Capture(camera,192,144)[index];cube.layer=10;camera.cullingMask=1<<10;Debug.Log("OPAQUE_REFERENCE: cached="+opaque+" reference="+reference+" material="+material.color);Require(Math.Abs(opaque.r-reference.r)+Math.Abs(opaque.g-reference.g)+Math.Abs(opaque.b-reference.b)<.005,"Cached galaxy cannot paint over an opaque foreground object");
        Require(renderer.FullFrameRenders==builds,"Animated foreground does not invalidate the background image");double difference=0;for(int i=0;i<left.Length;i++)difference+=Math.Abs(left[i].r-right[i].r)+Math.Abs(left[i].g-right[i].g)+Math.Abs(left[i].b-right[i].b);Require(difference>1,"Current foreground depth masks the cached image at its new position");
        var aa=new RenderTexture(192,144,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear){antiAliasing=4};aa.Create();camera.allowMSAA=true;camera.targetTexture=aa;
        var aaScene=AntialiasedCapture(camera,aa)[index];cube.layer=9;camera.cullingMask=1<<9;var aaReference=AntialiasedCapture(camera,aa)[index];cube.layer=10;camera.cullingMask=1<<10;camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(aa);
        Require(Math.Abs(aaScene.r-aaReference.r)+Math.Abs(aaScene.g-aaReference.g)+Math.Abs(aaScene.b-aaReference.b)<.005,"Multisampled foreground remains in front of the cached galaxy");
        camera.transform.position+=Vector3.right*.1f*unit;camera.transform.LookAt(Vector3.zero);PhysicalRendererChecks.Capture(camera,192,144);Require(renderer.FullFrameRenders>builds,"Camera movement rebuilds the actual three-dimensional view");
        UnityEngine.Object.DestroyImmediate(cube);UnityEngine.Object.DestroyImmediate(material);root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);
        Require(PhysicalGalaxyCache.Count==0&&PhysicalStellarCache.Count==0,"Cached targets and shared field ownership released");
        if(SessionState.GetBool("GalacticDisk.StartupV3Checks.benchmark",false)){SessionState.SetBool("GalacticDisk.StartupV3Checks.benchmark",false);V3MilkyWayPerformanceCapture.Run();}
    }
    private static Color[] AntialiasedCapture(Camera camera,RenderTexture target)
    {
        var resolve=RenderTexture.GetTemporary(target.width,target.height,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);var image=new Texture2D(target.width,target.height,TextureFormat.RGBAFloat,false,true);var previous=RenderTexture.active;
        try{camera.Render();Graphics.Blit(target,resolve);RenderTexture.active=resolve;image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();return image.GetPixels();}
        finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(resolve);UnityEngine.Object.DestroyImmediate(image);}
    }
    private static void Same(Color[] a,Color[] b,double tolerance,string message){double delta=0;for(int i=0;i<a.Length;i++)delta+=Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);Require(delta/a.Length<tolerance,message);}
    internal static void Require(bool value,string message){checks++;if(!value)throw new Exception("V3 performance check failed: "+message);}
}
#endif
