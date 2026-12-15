#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using GalacticDisk;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class BackgroundLoadingChecks
{
    private const string Key="GalacticDisk.BackgroundLoadingChecks";
    private static int checks;
    static BackgroundLoadingChecks(){if(SessionState.GetBool(Key,false))EditorApplication.update+=Wait;}
    public static void BeginOverlap(){BeginMode(true,true,true,true);}
    public static void BeginStaged(){BeginMode(true,true,true);}
    public static void BeginCold(){BeginMode(true,true);}
    public static void BeginTyped(){BeginMode(true);}
    public static void Begin(){BeginMode(false);}
    private static void BeginMode(bool typed,bool cold=false,bool staged=false,bool overlap=false){SessionState.SetBool(Key+".overlap",overlap);SessionState.SetBool(Key+".staged",staged);SessionState.SetBool(Key+".cold",cold);SessionState.SetBool(Key+".typed",typed);EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);SessionState.SetBool(Key,true);EditorApplication.update+=Wait;EditorApplication.isPlaying=true;}
    private static void Wait()
    {
        if(!Application.isPlaying)return;EditorApplication.update-=Wait;SessionState.SetBool(Key,false);
        var driver=new GameObject("Background loading test driver").AddComponent<BackgroundLoadingDriver>();UnityEngine.Object.DontDestroyOnLoad(driver.gameObject);driver.StartCoroutine(Guard(Execute()));
    }
    private static IEnumerator Guard(IEnumerator steps)
    {
        while(true)
        {
            bool more;object current=null;
            try{more=steps.MoveNext();if(more)current=steps.Current;}
            catch(Exception error){Directory.CreateDirectory("BackgroundLoadingVerification");File.WriteAllText("BackgroundLoadingVerification/Failure.txt",error.ToString());Debug.LogException(error);EditorApplication.Exit(1);yield break;}
            if(!more)break;yield return current;
        }
        Directory.CreateDirectory("BackgroundLoadingVerification");File.WriteAllText("BackgroundLoadingVerification/"+(SessionState.GetBool(Key+".overlap",false)?"OverlapScene":SessionState.GetBool(Key+".staged",false)?"StagedScene":SessionState.GetBool(Key+".cold",false)?"ColdLoading":SessionState.GetBool(Key+".typed",false)?"TypedLoading":"Loading")+".txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\nInitial batch stays hidden until all independent disks and mergers are ready. All renderer modes, real worker restores, exact HDR comparison, pause/resume, real scene/asset unload reuse, legacy global-RNG fallback and cancellation cleanup passed. Native Unity rendering with KSP API substitutes.\n");Debug.Log("GALACTICDISK_BACKGROUND_LOADING_PASSED: "+checks);EditorApplication.Exit(0);
    }
    private static IEnumerator Execute()
    {
        KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.SPACECENTER;FlightGlobals.Bodies.Clear();GameDatabase.Instance.nodes.Clear();
        Scene a=SceneManager.CreateScene("Background source scene");SceneManager.SetActiveScene(a);var body=Body(Vector3.zero);var camera=CameraAt(body);
        var manager=new GameObject("Background batch manager").AddComponent<GalacticDiskGenerator>();manager.enabled=false;UnityEngine.Object.DontDestroyOnLoad(manager.gameObject);
        Definitions(body.name);Settings(false);manager.LoadDefinitions();Require(DiskSceneCache.Count==5&&!GalacticDiskGenerator.IsDefinitionLoading,"Default path eagerly creates all five layers synchronously");
        var reference=PhysicalRendererChecks.Capture(camera,128,96);reference=PhysicalRendererChecks.Capture(camera,128,96);double light=0;foreach(var c in reference)light+=c.r+c.g+c.b;Require(light>0,"Synchronous reference actually renders");
        DiskSceneCache.Clear();yield return null;
        if(SessionState.GetBool(Key+".cold",false)){LegacyBakeCache.ClearWeakStars();foreach(string path in Directory.GetFiles(PhysicalBakeStore.Root)){if(!Path.GetFullPath(path).StartsWith(Path.GetFullPath(PhysicalBakeStore.Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new Exception("Invalid fixture cache target");if(path.EndsWith(".gdphysical")||path.EndsWith(".gdstars")||path.EndsWith(".gdlegacycloud")||path.EndsWith(".gdlegacystars")||path.EndsWith(".gdv2structure")||path.EndsWith(".gdparticles"))File.Delete(path);}}
        Settings(true);int startFrame=Time.frameCount;manager.LoadDefinitions();Require(GalacticDiskGenerator.IsDefinitionLoading&&GalacticDiskGenerator.LoadingCompleted==0&&GalacticDiskGenerator.LoadingTotal==5,"Opt-in queues all definitions before creation");Require(DiskSceneCache.VisibilityHeld&&DiskSceneCache.Count==0,"Batch visibility is held during preparation");
        double timeout=Time.realtimeSinceStartup+30;bool paused=false;
        while(GalacticDiskGenerator.IsDefinitionLoading)
        {
            Require(Time.realtimeSinceStartup<timeout,"Initial background batch finishes");Require(DiskSceneCache.Count==0,"No partly loaded batch is published");
            if(!paused&&GalacticDiskGenerator.LoadingCompleted>0)
            {
                int completed=GalacticDiskGenerator.LoadingCompleted;HighLogic.LoadedScene=GameScenes.MAINMENU;GameEvents.onGameSceneLoadRequested.Fire(GameScenes.MAINMENU);GameEvents.onLevelWasLoaded.Fire(GameScenes.MAINMENU);
                yield return null;yield return null;Require(GalacticDiskGenerator.LoadingCompleted==completed&&DiskSceneCache.VisibilityHeld,"Non-game scenes pause uploads without exposing staged disks");
                HighLogic.LoadedScene=GameScenes.SPACECENTER;GameEvents.onLevelWasLoaded.Fire(GameScenes.SPACECENTER);paused=true;
            }
            yield return null;
        }
        Require(paused&&Time.frameCount-startFrame>=5,"Creation yields across frames and resumes");Require(!DiskSceneCache.VisibilityHeld&&DiskSceneCache.Count==5,"Complete batch is published together");Require(GalacticDiskGenerator.LastPreparedPayloads>0&&GalacticDiskGenerator.LastPeakPrefetchBytes<=8*1048576,"Actual cache preparation is used within memory budget");
        if(SessionState.GetBool(Key+".typed",false))Require(GalacticDiskGenerator.LastTypedPayloads>0&&GalacticDiskGenerator.LastScheduledUploads>=10,"Typed cache parsing and per-resource uploads were actually used");
        if(SessionState.GetBool(Key+".cold",false))Require(GalacticDiskGenerator.LastGeneratedPayloads>=5,"Missing legacy and V3 physical payloads generated on worker");
        if(SessionState.GetBool(Key+".staged",false))Require(GalacticDiskGenerator.LastPreparedWrites>0&&GalacticDiskGenerator.LastScheduledUploads>=40,"Worker writes and finer native steps are used");
        if(SessionState.GetBool(Key+".overlap",false))Require(GalacticDiskGenerator.LastWriterThreadId!=0,"Separate file writer actually started");
        yield return null;var actual=PhysicalRendererChecks.Capture(camera,128,96);Require(actual.Length==reference.Length,"Comparison dimensions");for(int i=0;i<actual.Length;i++)Require(actual[i].Equals(reference[i]),"Asynchronous and synchronous HDR pixels match exactly");
        var owners=DiskSceneCache.GetDisks(body.name);var resources=new List<UnityEngine.Object>();foreach(var owner in owners){resources.Add(owner.gameObject);resources.Add(owner.renderRoot);foreach(var filter in owner.GetComponentsInChildren<MeshFilter>(true))resources.Add(filter.sharedMesh);if(owner.physical!=null)resources.Add(owner.physical.Field.emission);}
        int builds=GalaxyCloudCache.BuildCount,physical=PhysicalGalaxyCache.Builds;GameEvents.onGameSceneLoadRequested.Fire(GameScenes.FLIGHT);HighLogic.LoadedScene=GameScenes.FLIGHT;Scene b=SceneManager.CreateScene("Background rebound scene");SceneManager.SetActiveScene(b);var unload=SceneManager.UnloadSceneAsync(a);while(!unload.isDone)yield return null;
        var assets=Resources.UnloadUnusedAssets();while(!assets.isDone)yield return null;foreach(var resource in resources)Require(resource!=null,"Generated resource survives real scene/unused-asset unload");
        FlightGlobals.Bodies.Clear();body=Body(new Vector3(10000,400,-3000));GameEvents.onLevelWasLoaded.Fire(GameScenes.FLIGHT);DiskSceneCache.Tick();foreach(var owner in owners)Require(owner.orbitBody==body&&owner.gameObject.activeInHierarchy,"Published disk rebinds to replacement body");Require(GalaxyCloudCache.BuildCount==builds&&PhysicalGalaxyCache.Builds==physical,"Scene change does not rebuild prepared resources");
        DiskSceneCache.Clear();yield return null;GameDatabase.Instance.nodes.Clear();var classic=new ConfigNode("GalacticDiskDefinition");classic.AddValue("planet",body.name);classic.AddValue("starCount",128);classic.AddValue("renderMode","Particles");GameDatabase.Instance.nodes.Add(classic);Settings(true);manager.LoadDefinitions();Require(!GalacticDiskGenerator.IsDefinitionLoading&&DiskSceneCache.Count==1,"Classic global-RNG galaxy batch preserves synchronous loading");
        DiskSceneCache.Clear();yield return null;GameDatabase.Instance.nodes.Clear();for(int i=0;i<20;i++){var node=Volume(body.name,1,910+i);GameDatabase.Instance.nodes.Add(node);}Settings(true);manager.LoadDefinitions();timeout=Time.realtimeSinceStartup+30;
        while(GalacticDiskGenerator.LoadingCompleted==0){Require(Time.realtimeSinceStartup<timeout,"Cancellation fixture starts preparing");yield return null;}
        if(SessionState.GetBool(Key+".typed",false))
        {
            manager.CancelDefinitionLoading();manager.LoadDefinitions();
            while(true){Require(Time.realtimeSinceStartup<timeout,"Pending-upload cancellation fixture starts");var queue=(DeferredGpuUploads)typeof(GalacticDiskGenerator).GetField("scheduledUploads",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(manager);if(queue!=null&&queue.Count>0){Require(DiskSceneCache.Count==0,"Pending uploads remain unpublished");break;}yield return null;}
        }
        var reader=(BackgroundBakeReader)typeof(GalacticDiskGenerator).GetField("backgroundReader",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(manager);manager.CancelDefinitionLoading();Require(!GalacticDiskGenerator.IsDefinitionLoading&&!DiskSceneCache.VisibilityHeld&&BackgroundBakeReader.Active==null,"Cancellation clears session, UI loading state and visibility hold");Require(reader.WaitForExit(2000)&&reader.BufferedBytes==0,"Cancelled loader closes worker and releases buffers");if(SessionState.GetBool(Key+".staged",false))Require(Directory.GetFiles(PhysicalBakeStore.Root,"*.tmp").Length==0,"Cancelled batch removes all prepared/partial files");yield return null;
        Require(DiskSceneCache.Count==0&&GalaxyCloudCache.ActiveCount==0&&LegacyStarMeshCache.Count==0,"Unpublished cancellation releases staged native resources");
        manager.LoadDefinitions();Require(GalacticDiskGenerator.IsDefinitionLoading,"Reload fixture starts another background batch");Settings(false);manager.LoadDefinitions();Require(!GalacticDiskGenerator.IsDefinitionLoading&&BackgroundBakeReader.Active==null&&DiskSceneCache.Count==20,"Synchronous reload cancels the prior staged batch before creating disks");yield return null;Require(DiskSceneCache.Count==20,"Cancelled coroutine cannot publish duplicate definitions later");DiskSceneCache.Clear();GameDatabase.Instance.nodes.Clear();Settings(true);manager.LoadDefinitions();Require(!GalacticDiskGenerator.IsDefinitionLoading&&BackgroundBakeReader.Active==null&&GalacticDiskGenerator.LoadingTotal==0,"Empty background batch creates no worker or visibility hold");
        DiskSceneCache.Clear();GameDatabase.Instance.nodes.Clear();FlightGlobals.Bodies.Clear();UnityEngine.Object.Destroy(manager.gameObject);yield return null;
    }
    private static void Definitions(string body)
    {
        GameDatabase.Instance.nodes.Add(Volume(body,1,876));GameDatabase.Instance.nodes.Add(Volume(body,2,877));
        var ring=new ConfigNode(RingConfig.NodeName);ring.AddValue("planet",body);ring.AddValue("renderMode","Volumetric");ring.AddValue("cacheToDisk",true);ring.AddValue("particleCount",128);ring.AddValue("innerRingRadius",30);ring.AddValue("ringRadius",100);ring.AddValue("cloudResolution",64);ring.AddValue("dustCloudCount",6);GameDatabase.Instance.nodes.Add(ring);
        var particles=new ConfigNode("GalacticDiskDefinition");particles.AddValue("planet",body);particles.AddValue("renderMode","Particles");particles.AddValue("starCount",256);particles.AddValue("cacheToDisk",true);particles.AddValue("useParticleSeed",true);particles.AddValue("seed",543);particles.AddValue("enableDistantDots",false);GameDatabase.Instance.nodes.Add(particles);
        var p=new PhysicalGalaxyConfig{cacheToDisk=true,resolution=new Vector3(16,16,16),displayExposure=1};p.dust.Add(new PhysicalDust{name="background imported dust",densityField=new PhysicalDensityConfig{path="GalacticDisk/Data/SyntheticSolarNeighborhood.gdd",provenance="Synthetic verification"}});
        p.populations.Add(new PhysicalPopulation{name="background physical",profile=PhysicalProfile.Gaussian,luminositySolar=1e5f,sampleCount=64,sampledLightFraction=.1f});
        var physical=new ConfigNode("GalacticDiskDefinition");physical.AddValue("planet",body);physical.AddValue("renderMode","Volumetric");physical.AddValue("rendererVersion",3);physical.AddNode(p.ToNode());GameDatabase.Instance.nodes.Add(physical);
    }
    private static ConfigNode Volume(string body,int version,int seed)
    {
        var n=new ConfigNode("GalacticDiskDefinition");n.AddValue("planet",body);n.AddValue("renderMode","Volumetric");n.AddValue("rendererVersion",version);n.AddValue("cacheToDisk",true);n.AddValue("starCount",128);n.AddValue("cloudResolution",64);n.AddValue("dustCloudCount",6);n.AddValue("starFormingRegionCount",4);n.AddValue("enableDistantDots",false);n.AddValue("seed",seed);return n;
    }
    private static void Settings(bool background)
    {
        GameDatabase.Instance.nodes.RemoveAll(node=>node.name==DiskCachePolicy.NodeName);var n=new ConfigNode(DiskCachePolicy.NodeName);n.AddValue("backgroundLoading",background);n.AddValue("overlapCacheWrites",SessionState.GetBool(Key+".overlap",false));n.AddValue("backgroundCacheWrites",SessionState.GetBool(Key+".staged",false));n.AddValue("splitUploadStages",SessionState.GetBool(Key+".staged",false));n.AddValue("backgroundColdGeneration",SessionState.GetBool(Key+".cold",false));n.AddValue("backgroundTypedParsing",SessionState.GetBool(Key+".typed",false)&&!SessionState.GetBool(Key+".cold",false));n.AddValue("scheduleTextureUploads",SessionState.GetBool(Key+".typed",false));n.AddValue("prefetchMiB",8);n.AddValue("uploadBudgetMilliseconds",.001f);GameDatabase.Instance.nodes.Add(n);
    }
    private static CelestialBody Body(Vector3 position){var b=new GameObject("BackgroundBody").AddComponent<CelestialBody>();b.scaledBody=b.gameObject;b.transform.position=position;FlightGlobals.Bodies.Add(b);return b;}
    private static Camera CameraAt(CelestialBody b){var c=new GameObject("Background reference camera").AddComponent<Camera>();c.cullingMask=1<<10;c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=Color.black;c.nearClipPlane=.1f;c.farClipPlane=1e25f;c.fieldOfView=45;c.depthTextureMode=DepthTextureMode.Depth;c.transform.position=b.transform.position+new Vector3(-50,100,-160);c.transform.LookAt(b.transform.position);return c;}
    private static void Require(bool value,string text){checks++;if(!value)throw new Exception("Background loading check failed: "+text);}
}
public sealed class BackgroundLoadingDriver:MonoBehaviour { }
#endif
