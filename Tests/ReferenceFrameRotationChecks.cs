#if UNITY_EDITOR
using System;
using System.IO;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class ReferenceFrameRotationChecks
{
    private const string Key="GalacticDisk.ReferenceFrameRotationChecks";
    private static int checks;
    private static readonly Quaternion[] Frames={Quaternion.identity,Quaternion.Euler(0,83,0),Quaternion.Euler(32,-147,21),Quaternion.Euler(32,-147,21),Quaternion.Euler(-19,9,51),Quaternion.identity};
    static ReferenceFrameRotationChecks(){if(SessionState.GetBool(Key,false))EditorApplication.update+=Wait;}
    public static void Begin(){SessionState.SetBool(Key,true);EditorApplication.update+=Wait;EditorApplication.isPlaying=true;}
    private static void Wait(){if(!Application.isPlaying)return;SessionState.SetBool(Key,false);EditorApplication.update-=Wait;Run();}
    public static void Run()
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.TRACKSTATION;
            Planetarium.fetch=new Planetarium();
            Orientation();
            foreach(bool ring in new[]{false,true})
            {
                Render(ring,0,false);
                Render(ring,0,true);
                Render(ring,1,false);
                if(!ring){Render(false,2,false);Render(false,3,false);}
            }
            Planetarium.Rotation=Quaternion.identity;Planetarium.time=0;
            File.WriteAllText("ReferenceFrameRotation.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\nAutomatic inertial/world correction; frozen and changing nonidentity frames; same-frame render synchronization; configured spin, orbital alignment, intentional body inheritance; scene rebind, menu/absent Planetarium guards.\nGPU frame-equivalence comparisons: native particles, stable particles, rings, V1, V2 and V3, with common frame rotation and floating-origin translation. Actual Unity rendering with KSP API substitutes.\n");
            Debug.Log("GALACTICDISK_REFERENCE_FRAME_ROTATION_PASSED: "+checks);EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static void Orientation()
    {
        var body=new GameObject("Unrelated rotating body").AddComponent<CelestialBody>();body.scaledBody=body.gameObject;
        var root=new GameObject("Frame orientation disk");var owner=root.AddComponent<GalacticDiskObject>();owner.orbitBody=body;
        var c=new GalaxyConfig{rotationX=31,rotationY=24,rotationZ=-17};owner.config=c;
        var configured=Quaternion.Euler(31,24,-17);
        foreach(GameScenes scene in new[]{GameScenes.FLIGHT,GameScenes.TRACKSTATION,GameScenes.SPACECENTER})
        foreach(bool inherited in new[]{false,true})
        foreach(bool ownAxis in new[]{false,true})
        foreach(bool aligned in new[]{false,true})
        foreach(float period in new[]{0f,1000f})
        {
            HighLogic.LoadedScene=scene;c.inheritBodyRotation=inherited;c.spinAroundDiskAxis=ownAxis;c.alignRotationToOrbit=aligned;c.rotationPeriod=period;
            for(int i=0;i<Frames.Length;i++)
            {
                Planetarium.time=i%2==0?0:1000000250d;Planetarium.Rotation=Frames[i];
                var bodyInertial=Quaternion.Euler(7,i*41,13);body.transform.rotation=Frames[i]*bodyInertial;
                owner.LateUpdate();float spin=period==0?0:(float)((Planetarium.time/period%1)*360);
                var n=body.orbit.GetOrbitNormal();var align=Quaternion.FromToRotation(Vector3.up,new Vector3(n.x,n.z,n.y).normalized);
                var local=aligned?(ownAxis?Quaternion.AngleAxis(24,Vector3.up)*align*Quaternion.AngleAxis(spin,Vector3.up):align*Quaternion.Euler(0,24+spin,0)):
                    (ownAxis?configured*Quaternion.AngleAxis(spin,Vector3.up):Quaternion.Euler(31,24+spin,-17));
                Same(root.transform.rotation,Frames[i]*(inherited?bodyInertial*local:local),"Configured rotation maps once into the current world frame");
                // A camera update changes the frame after LateUpdate, within the same frameCount.
                var next=Quaternion.Euler(-12,53+i*7,28);Planetarium.Rotation=next;body.transform.rotation=next*bodyInertial;owner.SyncRotationForRendering();
                Same(root.transform.rotation,next*(inherited?bodyInertial*local:local),"Pre-render sync uses the latest frame, including inherited body rotation");
            }
        }
        c.inheritBodyRotation=false;c.alignRotationToOrbit=false;c.rotationPeriod=0;
        Planetarium.Rotation=Quaternion.Euler(15,75,30);HighLogic.LoadedScene=GameScenes.MAINMENU;owner.LateUpdate();Same(root.transform.rotation,configured,"Main menu remains in menu coordinates");
        HighLogic.LoadedScene=GameScenes.TRACKSTATION;Planetarium.fetch=null;owner.LateUpdate();Same(root.transform.rotation,configured,"No Planetarium during transition is safe");Planetarium.fetch=new Planetarium();
        root.SetActive(false);UnityEngine.Object.Destroy(root);UnityEngine.Object.Destroy(body.gameObject);Planetarium.Rotation=Quaternion.identity;
    }
    private static void Render(bool ring,int version,bool native)
    {
        Planetarium.Rotation=Quaternion.identity;Planetarium.time=0;HighLogic.LoadedScene=GameScenes.TRACKSTATION;
        var c=new GalaxyConfig{planet="Frame body",isRing=ring,innerRingRadius=35,galaxyRadius=100,diskThickness=5,starCount=1500,
            minStarSize=.5f,maxStarSize=1.3f,objectScale=1,renderScale=10000,rotationX=13,rotationY=29,rotationZ=-7,enableDistantDots=false,
            renderMode=version==0?DiskRenderMode.Particles:DiskRenderMode.Volumetric};
        c.volume.rendererVersion=Math.Max(1,version);c.volume.cloudResolution=32;c.volume.enableDustClouds=false;c.volume.enableStarFormation=false;c.volume.enableBar=false;c.volume.volumeSteps=48;
        if(version==3)
        {
            c.starCount=0;var p=new PhysicalGalaxyConfig{resolution=new Vector3(24,24,24),displayExposure=1e10f,rayStepKpc=.04f,haloStepKpc=.1f,maxSteps=256};
            p.populations.Add(new PhysicalPopulation{name="Tilted ellipsoid",profile=PhysicalProfile.Gaussian,axesKpc=new Vector3(.7f,.18f,.4f),ellipsoidCutoff=3,luminositySolar=1000,sampleCount=512,sampledLightFraction=.2f,maxSampleLuminositySolar=10000});c.physical=p;
        }
        var body=new GameObject("Frame body").AddComponent<CelestialBody>();body.scaledBody=body.gameObject;FlightGlobals.Bodies.Add(body);
        var root=new GameObject("Frame rendering"){layer=10};UnityEngine.Random.InitState(1781);GalacticDiskGenerator.RegenerateDisk(root,c);DiskSceneCache.Register(root,body);var owner=root.GetComponent<GalacticDiskObject>();
        if(native){owner.stableParticles.enabled=false;owner.psR.enabled=true;}
        float scale=version==3?owner.physical.WorldScale:1;
        Vector3 origin=new Vector3(3,-2,4)*scale,eye=(version==3?new Vector3(0,2,-5):new Vector3(-60,140,-220))*scale;
        var camera=new GameObject("Frame rendering camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
        camera.fieldOfView=48;camera.nearClipPlane=version==3?1:.1f;camera.farClipPlane=version==3?1e25f:1e7f;
        Color[] baseline=null;double baselineLight=0,maxRelative=0;
        for(int i=0;i<Frames.Length;i++)
        {
            Planetarium.Rotation=Frames[i];var translation=new Vector3(13,-17,4)*scale*i;
            body.transform.position=Frames[i]*origin+translation;body.transform.rotation=Frames[i]*Quaternion.Euler(i*17,i*43,21);
            camera.transform.position=Frames[i]*(origin+eye)+translation;camera.transform.rotation=Frames[i]*Quaternion.LookRotation(-eye.normalized);
            owner.LateUpdate();
            // Interference after LateUpdate is corrected immediately before this camera draws.
            root.transform.rotation=Quaternion.Euler(i*24,7,31);
            var pixels=PhysicalRendererChecks.Capture(camera,256,160);Same(root.transform.rotation,Frames[i]*Quaternion.Euler(13,29,-7),"Actual renderer synchronizes world rotation");
            double light=0,error=0;for(int j=0;j<pixels.Length;j++){light+=pixels[j].r+pixels[j].g+pixels[j].b;if(baseline!=null)error+=Math.Abs(pixels[j].r-baseline[j].r)+Math.Abs(pixels[j].g-baseline[j].g)+Math.Abs(pixels[j].b-baseline[j].b);}
            if(baseline==null){baseline=pixels;baselineLight=light;Require(light>1,"Frame-equivalence reference image is visible");}
            else{double relative=error/Math.Max(1e-9,baselineLight);maxRelative=Math.Max(relative,maxRelative);Require(relative<.03,"Frame-equivalent image differs by less than 3%: "+relative);}
            // Exercise scene cache rebinding at a nonidentity frame, including a frozen frame.
            if(i==2){GameEvents.onGameSceneLoadRequested.Fire(GameScenes.SPACECENTER);HighLogic.LoadedScene=GameScenes.SPACECENTER;GameEvents.onLevelWasLoaded.Fire(GameScenes.SPACECENTER);GameEvents.onLevelWasLoadedGUIReady.Fire(GameScenes.SPACECENTER);}
        }
        Debug.Log("REFERENCE_FRAME_GPU: ring="+ring+" version="+version+" native="+native+" maxRelativeError="+maxRelative);
        root.SetActive(false);DiskSceneCache.Clear();camera.enabled=false;UnityEngine.Object.Destroy(camera.gameObject);FlightGlobals.Bodies.Clear();UnityEngine.Object.Destroy(body.gameObject);GalacticDiskGenerator.disksByPlanet.Clear();
    }
    private static void Same(Quaternion actual,Quaternion expected,string message){var q=Quaternion.Inverse(expected)*actual;Require(new Vector3(q.x,q.y,q.z).sqrMagnitude<1e-8f,message);}
    private static void Require(bool value,string message){checks++;if(!value)throw new InvalidOperationException("Reference frame check failed: "+message);}
}
#endif
