using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace GalacticDisk
{
    // Begin at Instant, but never bake unpatched templates. Numeric production
    // overlaps later KSP loaders; the final LoadingSystem waits cooperatively.
    [KSPAddon(KSPAddon.Startup.Instantly,true)]
    public sealed class PhysicalStartupLoading:MonoBehaviour
    {
        private sealed class Plan
        {
            internal PhysicalGalaxyConfig options;internal bool menu;
            internal BackgroundBakeReader.Request field,stars;
        }
        private sealed class Warm
        {internal PhysicalGalaxyCache.Entry field;internal PhysicalStellarCache.Entry stars;}
        internal static PhysicalStartupLoading Active{get;private set;}
        internal static bool IsBusy{get{return Active!=null&&!Active.Finished;}}
        internal bool Finished{get;private set;}
        internal int Total{get;private set;}
        internal int Completed{get;private set;}
        internal string Status{get{return "GalacticDisk V3: "+Completed+" / "+Total;}}
        private readonly List<Warm> warmed=new List<Warm>();
        private readonly HashSet<string> preparedKeys=new HashSet<string>(StringComparer.Ordinal);
        internal static bool Prepared(string key){return Active!=null&&Active.preparedKeys.Contains(key);}
        private BackgroundBakeReader reader;private DeferredGpuUploads uploads;private Coroutine routine;
        private GalacticDiskLoadingGate loadingGate;
        public void Start()
        {
            try{ConfigFiles.EnsureDirectory();}catch(Exception e){Debug.LogWarning("[GalacticDisk] Could not create SavedConfigs: "+e.Message);}

            if(Active!=null&&Active!=this){Destroy(gameObject);return;}
            Active=this;DontDestroyOnLoad(gameObject);routine=StartCoroutine(Bootstrap());
        }
        private static bool PatchedDatabaseReady()
        {
            if(GameDatabase.Instance==null||!GameDatabase.Instance.IsReady())return false;
            foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type=assembly.GetType("ModuleManager.PostPatchLoader",false);if(type==null)continue;
                var property=type.GetProperty("Instance",BindingFlags.Public|BindingFlags.Static);var loader=property==null?null:property.GetValue(null,null) as LoadingSystem;
                return loader!=null&&loader.IsReady();
            }
            return true;
        }
        private IEnumerator Bootstrap()
        {
            // Waiting never blocks Unity, GameDatabase, ModuleManager or PartLoader.
            while(!PatchedDatabaseReady())
            {
                AttachGate();yield return null;
            }
            AttachGate();DiskCachePolicy.Configure(ConfigFiles.ActiveNodes(DiskCachePolicy.NodeName));
            if(!DiskCachePolicy.Settings.preloadV3AtStartup){Finished=true;yield break;}
            List<Plan> plans=null;try{plans=Plans();}catch(Exception e){Debug.LogWarning("[GalacticDisk] Startup V3 planning failed: "+e.Message);}
            if(plans==null||plans.Count==0){Finished=true;yield break;}
            var load=Load(plans);
            while(true){bool next=false;try{next=load.MoveNext();}catch(Exception e){Debug.LogWarning("[GalacticDisk] V3 startup preparation stopped safely: "+e.Message);}if(!next)break;yield return load.Current;}
            (load as IDisposable)?.Dispose();Finished=true;routine=null;
        }
        private void AttachGate()
        {
            var screen=LoadingScreen.Instance;if(screen==null||screen.loaders==null||loadingGate!=null)return;
            loadingGate=gameObject.AddComponent<GalacticDiskLoadingGate>();loadingGate.owner=this;
            screen.loaders.Add(loadingGate);
        }
        private List<Plan> Plans()
        {
            var result=new List<Plan>();var keys=new HashSet<string>(StringComparer.Ordinal);var bases=new Dictionary<string,PhysicalGalaxyField.SamplingBasis>(StringComparer.Ordinal);var selected=MainMenuGalaxy.ChooseAtStartup();
            var definitions=new List<ConfigNode>(ConfigFiles.ActiveNodes("GalacticDiskDefinition"));definitions.AddRange(ConfigFiles.ActiveNodes(RingConfig.NodeName));
            definitions.Sort((a,b)=>a==b?0:a==selected?-1:b==selected?1:0);
            int workers=Math.Max(1,Math.Min(DiskCachePolicy.Settings.startupWorkers,Environment.ProcessorCount-1));
            foreach(var node in definitions)
            {
                if(node.GetValue("rendererVersion")!="3"||string.Equals(node.GetValue("renderMode"),"Particles",StringComparison.OrdinalIgnoreCase))continue;
                try
                {
                    var config=GalaxyConfig.FromConfigNode(node);if(config.physical==null)continue;
                    var c=PhysicalObservation.Prepare(config.physical.Snapshot());c.cacheToDisk=true;
                    string key=c.Key;if(!keys.Add(c.StellarKey))continue;PhysicalGalaxyField.SamplingBasis basis;if(!bases.TryGetValue(key,out basis)){basis=new PhysicalGalaxyField.SamplingBasis();bases.Add(key,basis);}
                    var field=new BackgroundBakeReader.Request(1,key,StartupBakePolicy.Throttle(PhysicalGalaxyField.BakeReader(c,true,basis,null,true),workers));
                    BackgroundBakeReader.Request stars=null;
                    if(c.populations.Exists(p=>p.sampleCount>0&&p.sampledLightFraction>0&&p.luminositySolar>0))stars=new BackgroundBakeReader.Request(2,c.StellarKey,StartupBakePolicy.Throttle(PhysicalStellarField.CatalogReader(c,basis),workers));
                    result.Add(new Plan{options=c,menu=node==selected,field=field,stars=stars});
                }
                catch(Exception error){Debug.LogWarning("[GalacticDisk] Skipping invalid V3 startup definition: "+error.Message);}
            }
            return result;
        }
        private IEnumerator Load(List<Plan> plans)
        {
            var requests=new List<BackgroundBakeReader.Request>();foreach(var p in plans){requests.Add(p.field);if(p.stars!=null)requests.Add(p.stars);}
            Total=requests.Count;long gpuBytes=0;var timer=System.Diagnostics.Stopwatch.StartNew();var frame=System.Diagnostics.Stopwatch.StartNew();
            try
            {
                reader=new BackgroundBakeReader(requests,DiskCachePolicy.Settings.startupWorkingMiB,true,DiskCachePolicy.Settings.maxDiskMiB==0?0:(long)DiskCachePolicy.Settings.maxDiskMiB*1048576);
                foreach(var plan in plans)
                {
                    while(!reader.IsReady(plan.field))yield return null;
                    Warm warm=null;var shared=PhysicalGalaxyCache.PeekEntry(plan.field.key);bool prepared=reader.HasPrepared(plan.field)||shared!=null;long estimate=EstimateGpuBytes(plan.options)-(shared==null?0:shared.field.TextureBytes);
                    bool retain=gpuBytes+estimate<=(long)DiskCachePolicy.Settings.startupGpuMiB*1048576;
                    if(shared!=null&&retain){warm=new Warm{field=PhysicalGalaxyCache.Acquire(plan.options)};warmed.Add(warm);gpuBytes+=estimate;}
                    else if(reader.HasPrepared(plan.field))
                    {
                        try
                        {
                            if(retain){uploads=new DeferredGpuUploads(true);using(uploads.Capture())warm=new Warm{field=PhysicalGalaxyCache.Acquire(plan.options)};warmed.Add(warm);gpuBytes+=estimate;}
                            else Consume(plan.field);
                        }
                        catch(Exception e){Debug.LogWarning("[GalacticDisk] V3 startup GPU preparation failed: "+e.Message);}
                    }
                    else Debug.LogWarning("[GalacticDisk] V3 startup payload was not prepared; normal loading will retry. Increase startupWorkingMiB for a definition larger than that budget.");
                    reader.Discard(new[]{plan.field});Completed++;
                    while(uploads!=null&&uploads.Count>0){try{uploads.ExecuteOne();}catch(Exception e){Debug.LogWarning("[GalacticDisk] V3 startup upload: "+e.Message);if(warm!=null){ReleaseWarm(warm);warm=null;gpuBytes-=estimate;}break;}if(frame.Elapsed.TotalMilliseconds>=DiskCachePolicy.Settings.uploadBudgetMilliseconds){yield return null;frame.Restart();}}
                    uploads?.Dispose();uploads=null;
                    if(prepared)preparedKeys.Add(plan.field.key);
                    if(plan.stars!=null)
                    {
                        while(!reader.IsReady(plan.stars))yield return null;
                        if(reader.HasPrepared(plan.stars))try{if(warm!=null){uploads=new DeferredGpuUploads(true);using(uploads.Capture())warm.stars=PhysicalStellarCache.Acquire(plan.options,warm.field.field);}else Consume(plan.stars);}catch(Exception e){Debug.LogWarning("[GalacticDisk] V3 startup star preparation: "+e.Message);}
                        reader.Discard(new[]{plan.stars});Completed++;
                        while(uploads!=null&&uploads.Count>0){try{uploads.ExecuteOne();}catch(Exception e){Debug.LogWarning("[GalacticDisk] V3 startup star upload: "+e.Message);if(warm!=null){ReleaseWarm(warm);warm=null;gpuBytes-=estimate;}break;}if(frame.Elapsed.TotalMilliseconds>=DiskCachePolicy.Settings.uploadBudgetMilliseconds){yield return null;frame.Restart();}}
                        uploads?.Dispose();uploads=null;
                    }
                    yield return null;frame.Restart();
                }
                Debug.Log("[GalacticDisk] Startup V3 preparation finished: "+plans.Count+" definitions in "+timer.Elapsed.TotalSeconds.ToString("F2")+" s; "+reader.GeneratedRestores+" cold payloads, "+reader.TypedRestores+" typed payloads; bounded GPU warm cache "+(gpuBytes/1048576d).ToString("F1")+" MiB. Other KSP loaders continued concurrently.");
            }
            finally{uploads?.Dispose();uploads=null;reader?.Dispose();reader=null;}
        }
        private static void Consume(BackgroundBakeReader.Request request){PhysicalBakeStore.Read(request.kind,request.key,r=>request.parser.read(r));}
        private void ReleaseWarm(Warm warm){if(warm==null)return;PhysicalStellarCache.Release(warm.stars);PhysicalGalaxyCache.Release(warm.field);warmed.Remove(warm);}
        private static long EstimateGpuBytes(PhysicalGalaxyConfig c)
        {
            Func<Vector3,long> cells=v=>(long)v.x*(long)v.y*(long)v.z;
            long n=cells(c.resolution)*2+cells(c.EmissionResolution);if(c.singleScattering&&c.dust.Count>0)n+=cells(c.illuminationResolution)*c.illuminationDirections;
            foreach(var v in c.localVolumes){n+=cells(v.resolution)*2;if(c.singleScattering&&v.illuminationResolution!=Vector3.zero)n+=cells(v.illuminationResolution)*c.illuminationDirections;}
            if(c.populations.Exists(p=>p.sampleCount>0&&p.sampledLightFraction>0)){n+=cells(c.EmissionResolution);}
            long stars=0;foreach(var p in c.populations)stars+=p.sampleCount;return n*16+stars*38;
        }
        private void OnDestroy()
        {
            if(routine!=null)StopCoroutine(routine);uploads?.Dispose();reader?.Dispose();foreach(var warm in warmed){PhysicalStellarCache.Release(warm.stars);PhysicalGalaxyCache.Release(warm.field);}warmed.Clear();preparedKeys.Clear();Finished=true;if(Active==this)Active=null;
        }
    }
    public sealed class GalacticDiskLoadingGate:LoadingSystem
    {
        internal PhysicalStartupLoading owner;
        public override bool IsReady(){return owner==null||owner.Finished;}
        public override float LoadWeight(){return 1;}
        public override float ProgressFraction(){return owner==null||owner.Finished?1:owner.Total==0?0:owner.Completed/(float)owner.Total;}
        public override string ProgressTitle(){return owner==null?"GalacticDisk V3":owner.Status;}
        public override void StartLoad(){}
    }
}
