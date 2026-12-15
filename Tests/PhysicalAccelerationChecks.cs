#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using GalacticDisk;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class PhysicalAccelerationChecks
{
    private const string Key="GalacticDisk.AccelerationChecks";
    private static int checks;
    static PhysicalAccelerationChecks(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Begin(){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);SessionState.SetBool(Key,true);SessionState.SetBool(Key+".failed",false);EditorApplication.isPlaying=true;}
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)EditorApplication.delayCall+=Run;
        else if(state==PlayModeStateChange.EnteredEditMode){SessionState.SetBool(Key,false);EditorApplication.Exit(SessionState.GetBool(Key+".failed",false)?1:0);}
    }
    private static void Run()
    {
        GameObject root=null,blocker=null;Camera camera=null;Material opaque=null;PhysicalGalaxyCache.Entry field=null;PhysicalStellarCache.Entry stars=null;
        Directory.CreateDirectory("PhysicalAccelerationVerification");
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.TRACKSTATION;
            var p=PhysicalPerformanceChecks.Small();p.volumeRenderScale=1;p.adaptiveVolumeResolution=false;p.singleScattering=true;p.illuminationResolution=Vector3.one*6;p.illuminationDirections=6;p.illuminationSteps=24;
            p.dust.Add(new PhysicalDust{name="forward",outerRadiusKpc=1.8f,radialScaleKpc=1,scaleHeightKpc=.25f,referenceRadiusKpc=.8f,structureStrength=0,asymmetry=.5f});
            p.dust.Add(new PhysicalDust{name="backward",outerRadiusKpc=1.5f,radialScaleKpc=.8f,scaleHeightKpc=.4f,referenceRadiusKpc=.6f,structureStrength=0,asymmetry=-.2f});p=p.Snapshot();
            var alternative=p.Snapshot();alternative.cacheViewScattering=alternative.cacheStellarExtinction=alternative.adaptiveVolumeResolution=false;alternative.minimumVolumeRenderScale=.4f;alternative.scatteringCacheTilePixels=8;alternative.scatteringCacheDepth=96;
            Require(alternative.Key==p.Key&&alternative.StellarKey==p.StellarKey,"Rendering controls preserve physical and stellar bake identity");
            var roundtrip=PhysicalGalaxyConfig.Read(alternative.ToNode());Require(!roundtrip.cacheViewScattering&&!roundtrip.cacheStellarExtinction&&!roundtrip.adaptiveVolumeResolution&&roundtrip.minimumVolumeRenderScale==.4f&&roundtrip.scatteringCacheDepth==96,"New controls round-trip through config");
            field=PhysicalGalaxyCache.Acquire(p);stars=PhysicalStellarCache.Acquire(p,field.field);
            root=new GameObject("acceleration fixture"){layer=10};camera=new GameObject("acceleration camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.fieldOfView=50;camera.aspect=4f/3;camera.nearClipPlane=1;camera.farClipPlane=1e20f;camera.allowHDR=true;camera.allowMSAA=false;
            var config=new GalaxyConfig{physical=p,renderMode=DiskRenderMode.Volumetric,objectScale=1,renderScale=1,enableDistantDots=false};config.volume.rendererVersion=3;
            PhysicalDiskRenderer renderer=Generate(root,config,false,false);float unit=renderer.WorldScale;camera.orthographicSize=.7f*unit;
            Vector3[] eyes={new Vector3(0,.2f,-2),new Vector3(0,.2f,-2),new Vector3(.05f,.2f,-2),new Vector3(.05f,.2f,-2),new Vector3(.05f,.2f,-2)};
            Vector3[] looks={Vector3.zero,new Vector3(.4f,0,0),new Vector3(.4f,0,0),Vector3.zero,new Vector3(-.2f,0,0)};
            var reference=new Color[eyes.Length][];
            for(int i=0;i<eyes.Length;i++){Pose(camera,eyes[i],looks[i],unit,i>=3);reference[i]=PhysicalRendererChecks.Capture(camera,128,96);}
            renderer=Generate(root,config,true,false);int generation=0;
            for(int i=0;i<eyes.Length;i++)
            {
                Pose(camera,eyes[i],looks[i],unit,i>=3);var actual=PhysicalRendererChecks.Capture(camera,128,96);Same(reference[i],actual,1e-6,"Exact cached stellar attenuation pose "+i);
                object state=State(renderer,camera);int next=(int)Get(state,"starGeneration");Require(i==1?next==generation:next>generation,"Perspective rotation reuses attenuation; eye and orthographic direction invalidate it, pose "+i);generation=next;
                int updates=renderer.StellarCacheUpdates;var stable=PhysicalRendererChecks.Capture(camera,128,96);Require(renderer.StellarCacheUpdates==updates,"Stationary camera reuses stellar extinction pose "+i);Same(actual,stable,1e-7,"Cached frame deterministic pose "+i);
            }
            renderer=Generate(root,config,true,true);Pose(camera,eyes[0],looks[0],unit,false);
            var both=PhysicalRendererChecks.Capture(camera,128,96);Same(reference[0],both,.08,"Mixed dust phase functions retain image quality");Require(renderer.ScatteringCacheUpdates>0&&renderer.AccelerationBytes>0,"Near observer allocates scattering and stellar caches");
            int scattering=renderer.ScatteringCacheUpdates;PhysicalRendererChecks.Capture(camera,128,96);Require(renderer.ScatteringCacheUpdates==scattering,"Stationary camera reuses directional lighting");
            object cachedState=State(renderer,camera);int oldGeneration=(int)Get(cachedState,"starGeneration");camera.fieldOfView=55;PhysicalRendererChecks.Capture(camera,160,120);Require(renderer.ScatteringCacheUpdates>scattering&&(int)Get(cachedState,"starGeneration")==oldGeneration,"Zoom and resize refresh view lighting while retaining observer attenuation");
            // Command recording can be replaced before the camera actually executes.
            camera.transform.position+=Vector3.right*.01f*unit;Invoke(renderer,"PrepareCamera",camera);Invoke(renderer,"PrepareCamera",camera);Require(!(bool)Get(cachedState,"incomingValid")&&(bool)Get(cachedState,"incomingPending"),"Unexecuted lighting commands never become a valid cache");
            renderer.SuppressIndependent(true);Require(!(bool)Get(cachedState,"incomingPending"),"Suppression cancels pending acceleration");renderer.SuppressIndependent(false);PhysicalRendererChecks.Capture(camera,160,120);Require((bool)Get(cachedState,"incomingValid")&&(bool)Get(cachedState,"starViewValid"),"Executed camera completes pending caches after suppression");
            camera.orthographic=true;camera.orthographicSize=.7f*unit;camera.transform.LookAt(Vector3.zero);var cachedOrtho=PhysicalRendererChecks.Capture(camera,128,96);renderer=Generate(root,config,false,false);Same(cachedOrtho,PhysicalRendererChecks.Capture(camera,128,96),.08,"Orthographic view-aligned incoming light agrees with direct integration");
            Pose(camera,eyes[0],looks[0],unit,false);blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);blocker.layer=10;blocker.transform.position=new Vector3(0,.1f,-1)*unit;blocker.transform.localScale=Vector3.one*.3f*unit;opaque=new Material(Shader.Find("Unlit/Color"));opaque.color=Color.green;blocker.GetComponent<Renderer>().sharedMaterial=opaque;
            var directBlocked=PhysicalRendererChecks.Capture(camera,128,96);renderer=Generate(root,config,true,false);Same(directBlocked,PhysicalRendererChecks.Capture(camera,128,96),1e-6,"Foreground geometry still clips cached stars and volume");
            renderer=Generate(root,config,false,true);PhysicalRendererChecks.Capture(camera,128,96);Require(renderer.AccelerationBytes>0,"Scattering-only cache created");Pose(camera,new Vector3(0,0,-100),Vector3.zero,unit,false);PhysicalRendererChecks.Capture(camera,128,96);Require(renderer.AccelerationBytes==0,"Distant scattering-only camera releases its acceleration allocation");
            renderer.DisposeResources();Require(renderer.AccelerationBytes==0,"Renderer disposal releases all per-camera GPU resources");Require(ReferenceEquals(field.field,PhysicalGalaxyCache.Acquire(p).field),"Runtime controls do not rebake the physical field");PhysicalGalaxyCache.Release(field); // Balance the extra Acquire; retain the original owner for finally.
            File.WriteAllText("PhysicalAccelerationVerification/Checks.txt","PASS - "+checks+" checks; Unity "+Application.unityVersion+" / "+SystemInfo.graphicsDeviceName+". Config roundtrip, physical/stars cache keys, exact star attenuation for perspective rotation/translation and orthographic cameras, warm reuse, mixed dust phase functions, incoming-light approximation, resize/zoom invalidation, canceled command recording, suppression, foreground opaque occlusion, far fallback and GPU cleanup. Native Unity rendering with KSP substitutes.\n");Debug.Log("GALACTICDISK_PHYSICAL_ACCELERATION_PASSED: "+checks);
        }
        catch(Exception error){File.WriteAllText("PhysicalAccelerationVerification/Failure.txt",error.ToString());Debug.LogException(error);SessionState.SetBool(Key+".failed",true);}
        finally
        {
            if(root!=null){root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);}if(blocker!=null)UnityEngine.Object.DestroyImmediate(blocker);if(opaque!=null)UnityEngine.Object.DestroyImmediate(opaque);if(camera!=null)UnityEngine.Object.DestroyImmediate(camera.gameObject);PhysicalStellarCache.Release(stars);PhysicalGalaxyCache.Release(field);EditorApplication.isPlaying=false;
        }
    }
    private static PhysicalDiskRenderer Generate(GameObject root,GalaxyConfig config,bool stars,bool scattering)
    {var c=config.Copy();c.physical.cacheStellarExtinction=stars;c.physical.cacheViewScattering=scattering;GalacticDiskGenerator.RegenerateDisk(root,c);root.GetComponent<GalacticDiskObject>().LateUpdate();return root.GetComponent<GalacticDiskObject>().physical;}
    private static void Pose(Camera camera,Vector3 eye,Vector3 target,float scale,bool orthographic){camera.orthographic=orthographic;camera.transform.position=eye*scale;camera.transform.LookAt(target*scale);}
    private static object State(PhysicalDiskRenderer renderer,Camera camera){return ((IDictionary)Get(renderer,"cameras"))[camera];}
    private static object Get(object instance,string name){return instance.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(instance);}
    private static void Invoke(object instance,string name,Camera camera){instance.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(instance,new object[]{camera});}
    private static void Same(Color[] a,Color[] b,double tolerance,string message){double difference=0,power=0;for(int i=0;i<a.Length;i++){difference+=Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);power+=a[i].r+a[i].g+a[i].b;}double error=difference/Math.Max(1e-10,power);Require(!double.IsNaN(error)&&!double.IsInfinity(error)&&error<tolerance,message+": "+error);}
    private static void Require(bool condition,string message){checks++;if(!condition)throw new Exception("V3 acceleration check failed: "+message);}
}
#endif
