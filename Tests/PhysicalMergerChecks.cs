#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using GalacticDisk;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

[InitializeOnLoad]
public static class PhysicalMergerChecks
{
    private const string Folder="PhysicalMergerVerification",PlayKey="GalacticDisk.PhysicalMergerChecks";
    private static int checks;
    static PhysicalMergerChecks(){if(SessionState.GetBool(PlayKey,false))EditorApplication.update+=Wait;}
    public static void Begin(){SessionState.SetBool(PlayKey,true);EditorApplication.update+=Wait;EditorApplication.isPlaying=true;}
    public static void BeginPreview(){SessionState.SetBool(PlayKey+".preview",true);Begin();}
    private static void Wait(){if(!Application.isPlaying)return;SessionState.SetBool(PlayKey,false);EditorApplication.update-=Wait;bool preview=SessionState.GetBool(PlayKey+".preview",false);SessionState.SetBool(PlayKey+".preview",false);if(preview)Preview();else Run();}
    private static GalaxyConfig Source(string name,bool screen)
    {
        var p=new PhysicalGalaxyConfig{resolution=new Vector3(40,40,40),displayExposure=1e10f,rayStepKpc=.01f,haloStepKpc=.02f,maxSteps=2048};
        p.populations.Add(new PhysicalPopulation{name="population",profile=PhysicalProfile.Gaussian,axesKpc=Vector3.one*.3f,ellipsoidCutoff=3,luminositySolar=screen?0:1000,sampleCount=screen?0:512,sampledLightFraction=1,maxSampleLuminositySolar=10000});
        if(screen)p.dust.Add(new PhysicalDust{name="screen",positionKpc=Vector3.zero,radialScaleKpc=1000,referenceRadiusKpc=0,outerRadiusKpc=1,edgeWidthKpc=.1f,scaleHeightKpc=10,extinctionPerKpc=new Vector3(1,2,3),albedo=Vector3.zero,structureStrength=0});
        var c=new GalaxyConfig{planet=name,renderMode=DiskRenderMode.Volumetric,physical=p,rotationPeriod=0,inheritBodyRotation=false,objectScale=1,renderScale=1,starCount=0,enableDistantDots=false};c.volume.rendererVersion=3;return c;
    }
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.TRACKSTATION;
            var a=Source("A",false);var b=Source("B",true);var m=new MergerConfig{name="physical test",rendererVersion=3,mergerBody1="A",mergerBody2="B",physical=new PhysicalGalaxyConfig{resolution=new Vector3(48,48,48),displayExposure=1e10f,rayStepKpc=.01f,haloStepKpc=.02f,maxSteps=2048}};
            string originalA=a.physical.Export(),originalB=b.physical.Export();var merged=PhysicalMergerModel.Build(m,a,b,new Vector3(0,0,-2),Quaternion.identity,Quaternion.identity);
            Require(a.physical.Export()==originalA&&b.physical.Export()==originalB,"Merging does not mutate source definitions");Require(merged.physical.populations.Count==2&&merged.physical.dust.Count==1,"Sources enter one common physical model");
            using(var field=new PhysicalGalaxyField(merged.physical,true))
            {
                var reversed=merged.physical.Snapshot();reversed.populations.Reverse();reversed.dust.Reverse();reversed=reversed.Snapshot();Require(reversed.Key==merged.physical.Key,"Component order has identical common cache identity");
                using(var other=new PhysicalGalaxyField(reversed,true)){for(int i=0;i<field.grid.Count;i++)Require(field.emissionData[i].r.Equals(other.emissionData[i].r)&&field.extinctionData[i].b.Equals(other.extinctionData[i].b),"Reordered shared medium is identical");}
                Require(field.SampleExtinction(new Vector3(0,0,-2)).b>2.5,"Foreground dust exists in the transformed second body frame");
            }
            var root=new GameObject("Physical merger photometry"){layer=10};GalacticDiskGenerator.RegenerateDisk(root,merged);root.GetComponent<GalacticDiskObject>().LateUpdate();var r=root.GetComponent<GalacticDiskObject>().physical;
            var camera=new GameObject("Merger photometry camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;camera.nearClipPlane=1;camera.farClipPlane=1e25f;camera.orthographic=true;camera.orthographicSize=1.3f*r.WorldScale;camera.transform.position=new Vector3(0,0,-8)*r.WorldScale;
            var actual=PhysicalRendererChecks.Capture(camera,192,192);double red=0,blue=0;foreach(var pixel in actual){var value=QualitySettings.activeColorSpace==ColorSpace.Gamma?pixel.linear:pixel;red+=value.r;blue+=value.b;}Require(red>0&&blue/red<.25,"Stars of body A receive colored foreground attenuation from body B");
            root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.Destroy(root);UnityEngine.Object.Destroy(camera.gameObject);
            // Actual registry lifecycle and scene-rebinding paths.
            GameDatabase.Instance.nodes.Clear();FlightGlobals.Bodies.Clear();float scale=(float)(PhysicalGalaxyModel.KpcMetres/6000);Planetarium.Rotation=Quaternion.Euler(23,-47,16);var bodyA=Body("A",Vector3.zero);var bodyB=Body("B",Planetarium.Rotation*(new Vector3(2,0,0)*scale));
            a.rotationX=27;a.rotationY=31;b.rotationY=-43;b.rotationZ=13;GameDatabase.Instance.nodes.Add(Node(a));GameDatabase.Instance.nodes.Add(Node(b));var mergerNode=new ConfigNode(MergerConfig.NodeName);mergerNode.AddValue("name","physical registry");mergerNode.AddValue("rendererVersion",3);mergerNode.AddValue("mergerBody1","A");mergerNode.AddValue("mergerBody2","B");mergerNode.AddNode(m.physical.ToNode());GameDatabase.Instance.nodes.Add(mergerNode);
            var manager=new GameObject("Physical merger manager").AddComponent<GalacticDiskGenerator>();manager.LoadDefinitions();Require(MergerRegistry.Count==1&&MergerRegistry.PhysicalRenderers.Length==1,"V3 registry constructs one shared merger");
            var group=MergerRegistry.PhysicalRenderers[0];var first=DiskSceneCache.GetDisks("A")[0];var second=DiskSceneCache.GetDisks("B")[0];Require(first.physical.IndependentSuppressed&&second.physical.IndependentSuppressed,"Standalone source draw paths are suppressed");
            camera=new GameObject("Shared group camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.fieldOfView=45;camera.nearClipPlane=1;camera.farClipPlane=1e25f;camera.transform.position=new Vector3(1,3,-8)*scale;camera.transform.LookAt(new Vector3(1,0,0)*scale);
            PhysicalRendererChecks.Capture(camera,384,256);Require(camera.GetCommandBuffers(DiskRenderOrder.DrawEvent).Length==1,"One shared camera composite replaces both independent volumes");
            int fieldId=group.Combined.physical.Field.emission.GetInstanceID();
            for(int frameIndex=0;frameIndex<128;frameIndex++)
            {
                var frame=frameIndex==127?Quaternion.identity:Quaternion.Euler(-17+frameIndex*3,82-frameIndex*7,41+frameIndex*11);Planetarium.Rotation=frame;bodyB.scaledBody.transform.position=frame*(new Vector3(2,0,0)*scale);
                Invoke(group,"LateUpdate");group.Combined.SyncRotationForRendering();
                Require(group.Combined.physical.enabled&&first.physical.IndependentSuppressed&&second.physical.IndependentSuppressed,"Common world-frame rotation preserves the static shared merger");
                Require(group.Combined.physical.Field.emission.GetInstanceID()==fieldId,"World-frame change does not rebuild the shared physical field");
                Require(Quaternion.Angle(group.Combined.transform.rotation,frame)<.05f,"Combined merger follows the current reference frame exactly once");
            }
            GameEvents.onGameSceneLoadRequested.Fire(GameScenes.SPACECENTER);HighLogic.LoadedScene=GameScenes.SPACECENTER;Invoke(group,"LateUpdate");Require(!group.Combined.physical.enabled,"Scene transition hides shared draw resources without destroying the controller");
            GameEvents.onLevelWasLoaded.Fire(GameScenes.SPACECENTER);GameEvents.onLevelWasLoadedGUIReady.Fire(GameScenes.SPACECENTER);Invoke(group,"LateUpdate");Require(group.Combined.physical.enabled&&group.Combined.physical.Field.emission.GetInstanceID()==fieldId,"Shared field survives scene rebind without rebuilding");
            GalacticDiskGenerator.RegenerateDisk(first.gameObject,a);first.LateUpdate();group.BindSources(first,second);Require(group.Combined!=null&&group.Combined.physical.IsReady&&first.physical.IndependentSuppressed&&second.physical.IndependentSuppressed,"Explicit source Apply rebuilds the shared model and restores ownership");
            PhysicalRendererChecks.Capture(camera,192,192);Require(camera.GetCommandBuffers(DiskRenderOrder.DrawEvent).Length==1,"Source Apply leaves one shared composite without stale buffers");
            bodyB.scaledBody.transform.position+=Vector3.right*scale;second.SyncScenePosition();Invoke(group,"LateUpdate");Require(!group.Combined.physical.enabled&&!first.physical.IndependentSuppressed&&!second.physical.IndependentSuppressed,"Changing a static pair safely restores the original disks");
            MergerRegistry.Clear();DiskSceneCache.Clear();UnityEngine.Object.Destroy(manager.gameObject);UnityEngine.Object.Destroy(camera.gameObject);UnityEngine.Object.Destroy(bodyA.gameObject);UnityEngine.Object.Destroy(bodyB.gameObject);FlightGlobals.Bodies.Clear();GameDatabase.Instance.nodes.Clear();
            File.WriteAllText(Folder+"/Merger.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\nShared normalized source components, canonical order, actual GPU cross-body colored stellar attenuation, one composite, persistent scene rebind and safe static-pair fallback passed. KSP API substitutes.\n");Debug.Log("GALACTICDISK_PHYSICAL_MERGER_PASSED: "+checks);EditorApplication.Exit(0);
        }
        catch(Exception e){Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/Failure.txt",e.ToString());Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static ConfigNode Node(GalaxyConfig c){var n=new ConfigNode("GalacticDiskDefinition");n.AddValue("planet",c.planet);n.AddValue("renderMode","Volumetric");n.AddValue("rendererVersion",3);n.AddValue("rotationPeriod",0);n.AddValue("inheritBodyRotation",false);n.AddValue("starCount",0);n.AddValue("rotationX",c.rotationX);n.AddValue("rotationY",c.rotationY);n.AddValue("rotationZ",c.rotationZ);n.AddNode(c.physical.ToNode());return n;}
    private static void Preview()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.TRACKSTATION;GameDatabase.Instance.nodes.Clear();FlightGlobals.Bodies.Clear();
            var parsed=ConfigNode.Parse(File.ReadAllText("V3MergerExample.txt"));foreach(var node in parsed.GetNodes("GalacticDiskDefinition"))GameDatabase.Instance.nodes.Add(node);GameDatabase.Instance.nodes.Add(parsed.GetNode(MergerConfig.NodeName));float scale=(float)(PhysicalGalaxyModel.KpcMetres/6000);Body("MergerA",Vector3.left*12*scale);Body("MergerB",Vector3.right*12*scale);
            var timer=System.Diagnostics.Stopwatch.StartNew();var manager=new GameObject("Physical merger preview manager").AddComponent<GalacticDiskGenerator>();manager.LoadDefinitions();timer.Stop();Require(MergerRegistry.PhysicalRenderers.Length==1,"Complete physical merger example loads");var group=MergerRegistry.PhysicalRenderers[0];
            var camera=new GameObject("Physical merger comparison camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.nearClipPlane=1;camera.farClipPlane=1e25f;camera.fieldOfView=50;camera.aspect=1.5f;
            string[] views={"FaceOn","Oblique","EdgeOn"};Vector3[] eyes={new Vector3(0,65,0),new Vector3(-28,38,-58),new Vector3(0,2,-70)};
            foreach(var pair in new[]{true,false})
            {
                group.enabled=pair;group.Combined.physical.enabled=pair;foreach(string body in new[]{"MergerA","MergerB"})DiskSceneCache.GetDisks(body)[0].physical.SuppressIndependent(pair);
                for(int i=0;i<views.Length;i++){camera.transform.position=eyes[i]*scale;camera.transform.LookAt(Vector3.zero,i==0?Vector3.forward:Vector3.up);var image=PhysicalRendererChecks.Capture(camera,600,400);PhysicalRendererChecks.Save(image,600,400,(pair?"Shared-":"Independent-")+views[i],Folder);}
            }
            File.WriteAllText(Folder+"/Preview.txt","PASS - complete optional V3 merger, two existing-body stand-ins, 24 kpc separation.\nTotal source+shared initialization="+timer.Elapsed.TotalSeconds.ToString("F2")+" s; combined physical="+group.Combined.physical.Field.buildSeconds.ToString("F2")+" s; combined graphics="+((group.Combined.physical.Field.TextureBytes+group.Combined.physical.Stars.TextureBytes+group.Combined.physical.Stars.MeshBytes)/1048576.0).ToString("F1")+" MiB. Original-source resources remain for safe fallback and are additional.\nFixed exposure=200000; 600x400, FOV50. Shared includes explicit tidal structures; Independent is the two original sources, so this is an illustrative before/after, not an isolated scattering comparison. KSP API substitutes.\n");
            Debug.Log("GALACTICDISK_PHYSICAL_MERGER_PREVIEW_PASSED");EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static CelestialBody Body(string name,Vector3 p){var go=new GameObject(name){layer=10};go.transform.position=p;var body=go.AddComponent<CelestialBody>();body.scaledBody=go;FlightGlobals.Bodies.Add(body);return body;}
    private static void Invoke(object target,string name){target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(target,null);}
    private static void Require(bool value,string message){checks++;if(!value)throw new InvalidOperationException("Physical merger check failed: "+message);}
}
#endif
