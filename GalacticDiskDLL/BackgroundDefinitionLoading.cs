using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticDisk
{
    public partial class GalacticDiskGenerator
    {
        private sealed class LoadingPlan
        {
            internal GalaxyConfig config;
            internal bool waitForDependencies;
            internal readonly List<BackgroundBakeReader.Request> requests=new List<BackgroundBakeReader.Request>();
        }
        private sealed class StagedDisk {internal GameObject root;internal GalaxyConfig config;}
        private static GalacticDiskGenerator loadingOwner;
        private Coroutine loadingRoutine;
        private BackgroundBakeReader backgroundReader;
        private DeferredGpuUploads scheduledUploads;
        private GameObject loadingStage;
        private readonly List<StagedDisk> stagedDisks=new List<StagedDisk>();
        internal static bool IsDefinitionLoading {get{return loadingOwner!=null;}}
        internal static int LoadingCompleted {get;private set;}
        internal static int LoadingTotal {get;private set;}
        internal static int LastPreparedPayloads {get;private set;}
        internal static long LastPeakPrefetchBytes {get;private set;}
        internal static int LastTypedPayloads {get;private set;}
        internal static int LastScheduledUploads {get;private set;}
        internal static int LastGeneratedPayloads {get;private set;}
        internal static int LastPreparedWrites {get;private set;}
        internal static int LastWriterThreadId {get;private set;}
        internal static string LoadingStatus {get{return "Loading disks: "+LoadingCompleted+" / "+LoadingTotal+". The batch appears when ready.";}}
        private bool TryBeginBackgroundLoading()
        {
            if(!DiskCachePolicy.Settings.backgroundLoading||!Application.isPlaying)return false;
            if(loadingOwner!=null){if(loadingOwner!=this)throw new InvalidOperationException("Another disk batch is still loading.");CancelDefinitionLoading();}
            var nodes=new List<ConfigNode>(GameDatabase.Instance.GetConfigNodes("GalacticDiskDefinition"));nodes.AddRange(GameDatabase.Instance.GetConfigNodes(RingConfig.NodeName));
            // Yielding would let other systems advance Unity's global RNG between
            // classic particle definitions. Preserve that path as one synchronous batch.
            foreach(var node in nodes)
            {
                bool seeded;bool.TryParse(node.GetValue("useParticleSeed"),out seeded);
                if(node.name!=RingConfig.NodeName&&!seeded&&!string.Equals(node.GetValue("renderMode"),"Volumetric",StringComparison.OrdinalIgnoreCase)&&!string.IsNullOrEmpty(node.GetValue("planet"))&&FlightGlobals.GetBodyByName(node.GetValue("planet"))?.scaledBody!=null)
                {Debug.Log("[GalacticDisk] Using synchronous batch loading to preserve classic particle global randomness. Opt those galaxies into useParticleSeed to permit background scheduling.");return false;}
            }
            var bases=new Dictionary<string,PhysicalGalaxyField.SamplingBasis>(StringComparer.Ordinal);var plans=new List<LoadingPlan>();var requests=new List<BackgroundBakeReader.Request>();
            foreach(var node in nodes)
            {
                string parent=node.GetValue("planet");bool silent;bool.TryParse(node.GetValue("silenceNoBodyError"),out silent);
                if(string.IsNullOrEmpty(parent)||FlightGlobals.GetBodyByName(parent)?.scaledBody==null){if(!silent)Debug.LogWarning("[GalacticDisk] Parent '"+parent+"' is unavailable; skipping "+node.name+".");continue;}
                try
                {
                    var plan=new LoadingPlan{config=GalaxyConfig.FromConfigNode(node)};
                    try{CollectRequests(plan,bases);}catch(Exception error){plan.requests.Clear();Debug.LogWarning("[GalacticDisk] Cache read-ahead unavailable for '"+parent+"': "+error.Message+". Normal generation/loading remains available.");}
                    plans.Add(plan);requests.AddRange(plan.requests);
                }
                catch(Exception error){Debug.LogError("[GalacticDisk] Invalid definition for '"+parent+"', skipping: "+error.Message);}
            }
            if(plans.Count==0){LoadingCompleted=LoadingTotal=0;MergerRegistry.LoadDefinitions();Debug.Log("[GalacticDisk] Loaded 0 disks: no valid definitions in the background batch.");return true;}
            LoadingCompleted=0;LoadingTotal=plans.Count;LastPreparedPayloads=LastTypedPayloads=LastScheduledUploads=LastGeneratedPayloads=LastPreparedWrites=LastWriterThreadId=0;LastPeakPrefetchBytes=0;loadingOwner=this;
            try
            {
                DiskSceneCache.HoldVisibility(true);loadingStage=new GameObject("GalacticDisk initial batch"){layer=10};loadingStage.SetActive(false);loadingStage.transform.SetParent(DiskSceneCache.Parent,false);
                backgroundReader=new BackgroundBakeReader(requests,DiskCachePolicy.Settings.prefetchMiB,DiskCachePolicy.Settings.backgroundCacheWrites,(long)DiskCachePolicy.Settings.maxDiskMiB*1048576,DiskCachePolicy.Settings.overlapCacheWrites);
                loadingRoutine=StartCoroutine(LoadBackground(plans,DiskCachePolicy.Settings.uploadBudgetMilliseconds,DiskCachePolicy.Settings.scheduleTextureUploads));return true;
            }
            catch{CancelDefinitionLoading();throw;}
        }
        private static void CollectRequests(LoadingPlan plan,Dictionary<string,PhysicalGalaxyField.SamplingBasis> bases)
        {
            var c=plan.config;
            bool cold=DiskCachePolicy.Settings.backgroundColdGeneration;bool typed=DiskCachePolicy.Settings.backgroundTypedParsing||cold;
            if(c.renderMode==DiskRenderMode.Particles)
            {
                if(c.cacheToDisk)plan.requests.Add(new BackgroundBakeReader.Request(6,ParticleBakeCache.Key(c,default(UnityEngine.Random.State)),typed?ParticleBakeCache.Reader(c):null));return;
            }
            if(c.volume.rendererVersion==3)
            {
                var options=PhysicalObservation.Prepare(c.physical.Snapshot());if(!options.cacheToDisk)return;
                var inputs=cold?PhysicalDensityInput.Sources.Capture(options):null;string key=inputs==null?options.Key:options.KeyFor(inputs.Fingerprint);
                PhysicalGalaxyField.SamplingBasis basis=null;if(cold&&!bases.TryGetValue(key,out basis)){basis=new PhysicalGalaxyField.SamplingBasis();bases.Add(key,basis);}
                plan.requests.Add(new BackgroundBakeReader.Request(1,key,typed?PhysicalGalaxyField.BakeReader(options,cold,basis,inputs):null));
                if(options.populations.Exists(p=>p.sampleCount>0&&p.sampledLightFraction>0&&p.luminositySolar>0)){plan.requests.Add(new BackgroundBakeReader.Request(2,options.StellarKeyFor(key),typed?PhysicalStellarField.CatalogReader(options,basis):null));plan.waitForDependencies=cold;}return;
            }
            var s=VolumeConfig.SettingsFor(c);if(!s.cacheToDisk)return;var extents=VolumetricDiskRenderer.VolumeExtents(s);bool analytic=GalaxyCloudCache.IsAnalyticBulge(s);
            if(!analytic){int height=Mathf.Clamp(Mathf.RoundToInt(s.cloudResolution*extents.y/Mathf.Max(extents.x,extents.z)),32,128);plan.requests.Add(new BackgroundBakeReader.Request(3,GalaxyCloudCache.Key(s,extents),typed?LegacyBakeCache.CloudReader(s,height,extents,cold):null));}
            var metadata=new GalaxyCloudField{regions=analytic?new Vector4[0]:GalaxyCloudField.GenerateRegions(s)};
            plan.requests.Add(new BackgroundBakeReader.Request(4,LegacyBakeCache.StarKey(s,metadata),typed?LegacyBakeCache.StarReader(s.starCount,cold?s:null,metadata):null));
            if(s.rendererVersion==2&&s.enableVolume&&!analytic){int size=Mathf.Clamp(s.cloudResolution*2,256,512);plan.requests.Add(new BackgroundBakeReader.Request(5,GalaxyStructureField.Key(s,extents),typed?LegacyBakeCache.StructureReader(size*size,cold?s:null,extents):null));}
        }
        private IEnumerator LoadBackground(List<LoadingPlan> plans,float budgetMilliseconds,bool sliceUploads)
        {
            var elapsed=System.Diagnostics.Stopwatch.StartNew();var frame=System.Diagnostics.Stopwatch.StartNew();
            try
            {
                yield return null;
                foreach(var plan in plans)
                {
                    while(!UsableLoadingScene()||!backgroundReader.IsReadyFor(plan.requests,plan.waitForDependencies))yield return null;
                    var c=plan.config;var body=FlightGlobals.GetBodyByName(c.planet);GameObject root=null;StagedDisk built=null;
                    try
                    {
                        if(body?.scaledBody!=null)
                        {
                            root=new GameObject("GalacticDisk"){layer=10};root.transform.SetParent(loadingStage.transform,false);root.transform.position=body.scaledBody.transform.position;
                            if(sliceUploads)scheduledUploads=new DeferredGpuUploads(DiskCachePolicy.Settings.splitUploadStages);
                            using(scheduledUploads?.Capture())RegenerateDisk(root,c);built=new StagedDisk{root=root,config=c};stagedDisks.Add(built);root=null;
                        }
                        else if(!c.silenceNoBodyError)Debug.LogWarning("[GalacticDisk] Parent '"+c.planet+"' disappeared during initial loading; skipping disk.");
                    }
                    catch(Exception error){Debug.LogError("[GalacticDisk] Failed to prepare disk for '"+c.planet+"': "+error);}
                    finally {if(root!=null){root.GetComponent<GalacticDiskObject>()?.ReleaseRenderer();GalacticDiskObject.Release(root);}backgroundReader.Discard(plan.requests);}
                    if(scheduledUploads!=null)
                    {
                        if(built!=null&&scheduledUploads.Count>0&&frame.Elapsed.TotalMilliseconds>=budgetMilliseconds){yield return null;frame.Restart();}
                        while(built!=null&&scheduledUploads.Count>0)
                        {
                            while(!UsableLoadingScene())yield return null;
                            try{scheduledUploads.ExecuteOne();}catch(Exception error){Debug.LogError("[GalacticDisk] Initial upload failed for '"+c.planet+"': "+error.Message);}
                            if(frame.Elapsed.TotalMilliseconds>=budgetMilliseconds){yield return null;frame.Restart();}
                        }
                        if(built!=null&&scheduledUploads.Error!=null){stagedDisks.Remove(built);built.root.GetComponent<GalacticDiskObject>().ReleaseRenderer();GalacticDiskObject.Release(built.root);}
                        LastScheduledUploads+=scheduledUploads.Completed;scheduledUploads.Dispose();scheduledUploads=null;
                    }
                    LoadingCompleted++;
                    if(frame.Elapsed.TotalMilliseconds>=budgetMilliseconds){yield return null;frame.Restart();}
                }
                while(!UsableLoadingScene())yield return null;
                int loaded=0;
                foreach(var disk in stagedDisks)
                {
                    var body=FlightGlobals.GetBodyByName(disk.config.planet);
                    if(body?.scaledBody==null){disk.root.GetComponent<GalacticDiskObject>().ReleaseRenderer();GalacticDiskObject.Release(disk.root);continue;}
                    DiskSceneCache.Register(disk.root,body);RememberCachedDisk(disk.root,disk.config);disk.root=null;loaded++;
                }
                stagedDisks.Clear();MergerRegistry.LoadDefinitions();
                Debug.Log("[GalacticDisk] Background initial batch ready: "+loaded+" disks in "+elapsed.Elapsed.TotalSeconds.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" s; "+backgroundReader.Restores+" prepared cache payloads ("+backgroundReader.TypedRestores+" typed, "+backgroundReader.GeneratedRestores+" generated); "+LastScheduledUploads+" scheduled upload steps; "+backgroundReader.PreparedWrites+" worker-prepared writes; peak read-ahead "+(backgroundReader.PeakBufferedBytes/1048576.0).ToString("F1",System.Globalization.CultureInfo.InvariantCulture)+" MiB. Frame budget is cooperative between "+(sliceUploads?(DiskCachePolicy.Settings.splitUploadStages?"native upload stages and disks.":"textures, mesh batches and disks."):"complete disks."));
            }
            finally {FinishDefinitionLoading();}
        }
        private static bool UsableLoadingScene(){return DiskSceneCache.SceneReady&&(HighLogic.LoadedScene==GameScenes.SPACECENTER||HighLogic.LoadedScene==GameScenes.FLIGHT||HighLogic.LoadedScene==GameScenes.TRACKSTATION);}
        private void FinishDefinitionLoading()
        {
            if(backgroundReader!=null){LastPreparedPayloads=backgroundReader.Restores;LastTypedPayloads=backgroundReader.TypedRestores;LastGeneratedPayloads=backgroundReader.GeneratedRestores;LastPreparedWrites=backgroundReader.PreparedWrites;LastWriterThreadId=backgroundReader.WriterThreadId;LastPeakPrefetchBytes=backgroundReader.PeakBufferedBytes;}
            scheduledUploads?.Dispose();scheduledUploads=null;
            backgroundReader?.Dispose();backgroundReader=null;
            foreach(var disk in stagedDisks)if(disk.root!=null){disk.root.GetComponent<GalacticDiskObject>()?.ReleaseRenderer();GalacticDiskObject.Release(disk.root);}stagedDisks.Clear();
            GalacticDiskObject.Release(loadingStage);loadingStage=null;loadingRoutine=null;if(loadingOwner==this)loadingOwner=null;DiskSceneCache.HoldVisibility(false);
        }
        internal void CancelDefinitionLoading()
        {
            if(loadingRoutine!=null){StopCoroutine(loadingRoutine);loadingRoutine=null;}
            if(loadingOwner==this||backgroundReader!=null||loadingStage!=null)FinishDefinitionLoading();
        }
    }
}
