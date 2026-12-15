#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class ParticlePersistenceChecks
{
    private const string Folder="ParticlePersistenceVerification";
    private static int checks;
    private static readonly StringBuilder report=new StringBuilder();
    private static GalaxyConfig Config(bool seeded=false,bool ring=false)
    {
        var c=new GalaxyConfig{planet="ParticleCache",renderMode=DiskRenderMode.Particles,starCount=8193,cacheToDisk=true,useParticleSeed=seeded,isRing=ring,innerRingRadius=30,renderScale=1e8f,objectScale=1,enableDistantDots=false};
        c.volume.seed=376149;c.colorBulge=new Color(.9f,.75f,.55f,.7f);c.colorArms=new Color(.55f,.7f,1,.45f);c.colorInterarm=new Color(.7f,.65f,.5f,.35f);return c;
    }
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);
            foreach(var c in new[]{Config(),Config(true),Config(false,true)})Exact(c);
            Recovery();Rendering();Quota();
            File.WriteAllText(Folder+"/Particles.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\n"+report+"Native Unity particles, meshes and HDR rendering; KSP APIs are substitutes.\n");Debug.Log("GALACTICDISK_PARTICLE_PERSISTENCE_PASSED: "+checks);
        }
        catch(Exception error){Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/Failure.txt",error.ToString());Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static ParticleSystem SystemFor(GalaxyConfig c)
    {
        var ps=new GameObject("Particle cache numeric fixture").AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);var main=ps.main;main.maxParticles=Math.Max(1,c.starCount);main.playOnAwake=false;return ps;
    }
    private static void Exact(GalaxyConfig c)
    {
        var ps=SystemFor(c);UnityEngine.Random.InitState(819245);var before=UnityEngine.Random.state;string key=ParticleBakeCache.Key(c,before);Delete(key);
        if(c.useParticleSeed&&!c.isRing)UnityEngine.Random.InitState(c.volume.seed);
        var expected=GalacticDiskGenerator.GenerateGalaxyUncached(ps,c);var after=UnityEngine.Random.state;
        if(c.useParticleSeed&&!c.isRing)after=before;
        UnityEngine.Random.state=before;int hits=ParticleBakeCache.Hits;var cold=GalacticDiskGenerator.GenerateGalaxy(ps,c);Require(ParticleBakeCache.Hits==hits,"First load generates normally");Same(expected,cold,"Cold particle data");Require(State()==ParticleBakeCache.StateText(after),"Cold generation preserves exact expected outgoing Unity RNG state");
        UnityEngine.Random.state=before;var warm=GalacticDiskGenerator.GenerateGalaxy(ps,c);Require(ParticleBakeCache.Hits==hits+1,"Matching load restores disk payload");Same(expected,warm,"Warm particle data");Require(State()==ParticleBakeCache.StateText(after),"Warm restore advances/preserves Unity RNG identically");
        UnityEngine.Random.state=after;var sequence=new float[64];for(int i=0;i<sequence.Length;i++)sequence[i]=UnityEngine.Random.value;
        UnityEngine.Random.state=before;GalacticDiskGenerator.GenerateGalaxy(ps,c);for(int i=0;i<sequence.Length;i++)Require(sequence[i].Equals(UnityEngine.Random.value),"Subsequent users see the same global random stream");
        if(!c.isRing)
        {
            UnityEngine.Random.InitState(5412);var otherState=UnityEngine.Random.state;
            Require((ParticleBakeCache.Key(c,otherState)==key)==c.useParticleSeed,"Only opt-in seeded mode ignores incoming RNG state");
            var changed=c.Copy();changed.volume.seed++;Require((ParticleBakeCache.Key(changed,before)!=key)==c.useParticleSeed,"Legacy global mode does not silently adopt seed");
            changed=c.Copy();changed.colorInterarm.a*=.5f;Require(ParticleBakeCache.Key(changed,before)!=key,"RGBA edits invalidate baked colors");changed=c.Copy();changed.objectScale*=2;Require(ParticleBakeCache.Key(changed,before)==key,"World placement/scale reuses normalized particle data");changed.renderScale*=2;Require(ParticleBakeCache.Key(changed,before)!=key,"Render-scale rounding participates in particle identity");
            if(c.useParticleSeed)
            {
                var data=GalacticDiskGenerator.GenerateGalaxy(ps,c);Same(expected,data,"Seeded reuse across unrelated caller states");Require(State()==ParticleBakeCache.StateText(otherState),"Seeded cache hit leaves unrelated caller state untouched");
                c.cacheToDisk=false;data=GalacticDiskGenerator.GenerateGalaxy(ps,c);Same(expected,data,"Seeded generation independent of persistence");Require(State()==ParticleBakeCache.StateText(otherState),"Uncached seeded generation also leaves caller state untouched");c.cacheToDisk=true;
            }
        }
        var disabled=c.Copy();disabled.cacheToDisk=false;disabled.useParticleSeed=false;UnityEngine.Random.state=before;var original=GalacticDiskGenerator.GenerateGalaxy(ps,disabled);
        UnityEngine.Random.state=before;var raw=GalacticDiskGenerator.GenerateGalaxyUncached(ps,disabled);Same(original,raw,"Default path is the original generator");
        if(c.isRing){UnityEngine.Random.InitState(819245);Require(ParticleBakeCache.Key(c,UnityEngine.Random.state)==key,"Ring identity is deterministic without a new seed option");}
        GalacticDiskObject.Release(ps.gameObject);report.AppendLine((c.isRing?"Seeded ring":c.useParticleSeed?"Isolated seeded galaxy":"Original global-RNG galaxy")+": exact particle fields, RGBA, native lifetimes and outgoing/next random values passed.");
    }
    private static void Recovery()
    {
        var c=Config(true);c.starCount=128;var ps=SystemFor(c);UnityEngine.Random.InitState(12);var before=UnityEngine.Random.state;string key=ParticleBakeCache.Key(c,before);Delete(key);var expected=GalacticDiskGenerator.GenerateGalaxy(ps,c);
        File.WriteAllBytes(PhysicalBakeStore.PathFor(6,key),new byte[]{1,2,3});int hits=ParticleBakeCache.Hits;Same(expected,GalacticDiskGenerator.GenerateGalaxy(ps,c),"Corrupt payload regenerates");Require(ParticleBakeCache.Hits==hits&&State()==ParticleBakeCache.StateText(before),"Corrupt seeded cache does not alter caller state");
        PhysicalBakeStore.Write(6,key,w=>{w.Write(false);w.Write(c.starCount);var floats=new float[c.starCount*4];floats[0]=float.NaN;var bytes=new byte[floats.Length*4];Buffer.BlockCopy(floats,0,bytes,0,bytes.Length);w.Write(bytes);w.Write(new byte[c.starCount*4]);});
        Same(expected,GalacticDiskGenerator.GenerateGalaxy(ps,c),"Checksummed nonfinite data regenerates");Require(ParticleBakeCache.Hits==hits,"Checksummed invalid numeric data is not accepted");
        string saved=KSPUtil.ApplicationRootPath;string blocked=Path.GetFullPath(Folder+"/BlockedRoot");if(!File.Exists(blocked))File.WriteAllText(blocked,"file, not directory");KSPUtil.ApplicationRootPath=blocked;
        try{Same(expected,GalacticDiskGenerator.GenerateGalaxy(ps,c),"Unwritable cache falls back");Require(State()==ParticleBakeCache.StateText(before),"Failed save still preserves caller state");}finally{KSPUtil.ApplicationRootPath=saved;}
        c.starCount=0;var zero=GalacticDiskGenerator.GenerateGalaxy(ps,c);Require(zero.Length==0&&GalacticDiskGenerator.GenerateGalaxy(ps,c).Length==0,"Empty disks cache correctly");
        c.cacheToDisk=false;bool failed=false;try{GalacticDiskGenerator.GenerateGalaxy(null,c);}catch(NullReferenceException){failed=true;}Require(failed&&State()==ParticleBakeCache.StateText(before),"Seed isolation restores caller state even when generation fails");
        var legacy=Config();legacy.starCount=128;UnityEngine.Random.InitState(19);before=UnityEngine.Random.state;key=ParticleBakeCache.Key(legacy,before);Delete(key);GalacticDiskGenerator.GenerateGalaxy(ps,legacy);string after=State();
        PhysicalBakeStore.Write(6,key,w=>{w.Write(true);byte[] invalid=Encoding.UTF8.GetBytes(ParticleBakeCache.StateText(default(UnityEngine.Random.State)));w.Write(invalid.Length);w.Write(invalid);w.Write(legacy.starCount);});
        UnityEngine.Random.state=before;GalacticDiskGenerator.GenerateGalaxy(ps,legacy);Require(State()==after,"Invalid saved RNG state regenerates without poisoning the global stream");
        GalacticDiskObject.Release(ps.gameObject);report.AppendLine("Corruption, valid-checksum invalid coefficients/RNG state, blocked writes and zero-star fallback passed.");
    }
    private static void Rendering()
    {
        HighLogic.LoadedScene=GameScenes.TRACKSTATION;var c=Config(true);c.starCount=17003;c.cacheToDisk=false;var root=new GameObject("Uncached seeded particles"){layer=10};GalacticDiskGenerator.RegenerateDisk(root,c);root.GetComponent<GalacticDiskObject>().LateUpdate();
        var camera=new GameObject("Particle persistence camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.nearClipPlane=.1f;camera.farClipPlane=1000;camera.fieldOfView=45;camera.transform.position=new Vector3(-50,100,-160);camera.transform.LookAt(Vector3.zero);
        var reference=PhysicalRendererChecks.Capture(camera,192,128);double light=0;foreach(var pixel in reference)light+=pixel.r+pixel.g+pixel.b;Require(light>0,"Uncached particle reference actually renders");c.cacheToDisk=true;GalacticDiskGenerator.RegenerateDisk(root,c);root.GetComponent<GalacticDiskObject>().LateUpdate();var cached=PhysicalRendererChecks.Capture(camera,192,128);Require(reference.Length==cached.Length,"HDR capture size");for(int i=0;i<reference.Length;i++)Require(reference[i].Equals(cached[i]),"Shared/uncached particle HDR pixels match exactly");
        var other=new GameObject("Second cached particle owner"){layer=10};GalacticDiskGenerator.RegenerateDisk(other,c.Copy());var a=(LegacyStarMeshCache.Entry)Get(root.GetComponent<GalacticDiskObject>().stableParticles,"sharedStars");var b=(LegacyStarMeshCache.Entry)Get(other.GetComponent<GalacticDiskObject>().stableParticles,"sharedStars");Require(ReferenceEquals(a,b)&&a.users==2&&a.meshes.Count==2,"Equivalent particle owners share both native mesh batches");
        root.GetComponent<GalacticDiskObject>().ReleaseRenderer();Require(b.users==1&&b.meshes[0]!=null,"One owner cannot destroy another's particle buffers");other.GetComponent<GalacticDiskObject>().ReleaseRenderer();Require(LegacyStarMeshCache.Count==0,"Final particle owner releases shared meshes");
        var body=new GameObject("ParticleCache").AddComponent<CelestialBody>();body.scaledBody=body.gameObject;FlightGlobals.Bodies.Add(body);var toolbar=new GalacticDiskToolbar();Invoke(toolbar,"PopulateFieldsFromConfig",c);var fieldResult=ConfigEditor.ReadValues(false,(Dictionary<string,string>)Invoke(toolbar,"CaptureFieldValues"),true);Require(fieldResult.IsValid,"Seed/cache fields validate");string text=(string)Invoke(toolbar,"GenerateConfigText",fieldResult.config,c.planet);var parsed=ConfigEditor.Read(text);Require(parsed.IsValid&&parsed.config.cacheToDisk&&parsed.config.useParticleSeed&&parsed.config.volume.seed==c.volume.seed,"Seed/cache fields survive editable config and toolbar roundtrip");
        Require(!new GalaxyConfig().cacheToDisk&&!new GalaxyConfig().useParticleSeed,"New behavior remains opt-in");FlightGlobals.Bodies.Remove(body);
        foreach(var obj in new[]{root,other,camera.gameObject,body.gameObject})GalacticDiskObject.Release(obj);
        report.AppendLine("Actual HDR pixels are exactly equal with persistence/shared meshes enabled; multi-batch refcount disposal and editor roundtrip passed.");
    }
    private static void Quota()
    {
        string saved=KSPUtil.ApplicationRootPath;KSPUtil.ApplicationRootPath=Path.GetFullPath(Folder+"/QuotaGame");var node=new ConfigNode(DiskCachePolicy.NodeName);node.AddValue("maxDiskMiB",1);DiskCachePolicy.Configure(new[]{node});Directory.CreateDirectory(PhysicalBakeStore.Root);string authored=Path.Combine(PhysicalBakeStore.Root,"KeepMe.cfg"),shortTemp=Path.Combine(PhysicalBakeStore.Root,".tmp");File.WriteAllText(authored,"keep");File.WriteAllText(shortTemp,"unrelated short filename");
        for(int i=0;i<3;i++){string key="particle quota "+i;var data=new byte[700*1024];new System.Random(i+14).NextBytes(data);PhysicalBakeStore.Write(6,key,w=>w.Write(data));Require(File.Exists(PhysicalBakeStore.PathFor(6,key)),"Newest particle cache retained under quota");long total=0;foreach(string file in Directory.GetFiles(PhysicalBakeStore.Root,"*.gdparticles"))total+=new FileInfo(file).Length;Require(total<=1048576,"Particle format participates in shared quota eviction");}
        Require(File.Exists(authored),"Particle cache eviction preserves authored files");Require(File.Exists(shortTemp),"Cleanup safely ignores unrelated short temporary filenames");KSPUtil.ApplicationRootPath=saved;DiskCachePolicy.Configure(new ConfigNode[0]);report.AppendLine("New particle format is covered by shared storage quota and authored-file exclusion, including unrelated short temporary filenames.");
    }
    public static void WarmProcess()
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");foreach(var c in new[]{Config(),Config(true),Config(false,true)})
            {
                var ps=SystemFor(c);UnityEngine.Random.InitState(819245);var before=UnityEngine.Random.state;if(c.useParticleSeed&&!c.isRing)UnityEngine.Random.InitState(c.volume.seed);var expected=GalacticDiskGenerator.GenerateGalaxyUncached(ps,c);var after=c.useParticleSeed&&!c.isRing?before:UnityEngine.Random.state;
                UnityEngine.Random.state=before;int hits=ParticleBakeCache.Hits;Same(expected,GalacticDiskGenerator.GenerateGalaxy(ps,c),"Fresh process exact particle records");Require(ParticleBakeCache.Hits==hits+1&&State()==ParticleBakeCache.StateText(after),"Fresh process restores payload and expected RNG state");GalacticDiskObject.Release(ps.gameObject);
            }
            File.WriteAllText(Folder+"/WarmProcess.txt","PASS - fresh Unity process restored classic global-state, opt-in seeded and ring particle payloads with exact records and RNG state.\n");Debug.Log("GALACTICDISK_PARTICLE_WARM_PASSED");
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static string State(){return ParticleBakeCache.StateText(UnityEngine.Random.state);}
    private static void Delete(string key){string path=PhysicalBakeStore.PathFor(6,key);if(File.Exists(path))File.Delete(path);}
    private static void Same(ParticleSystem.Particle[] a,ParticleSystem.Particle[] b,string message){Require(a.Length==b.Length,message+" count");for(int i=0;i<a.Length;i++)Require(a[i].Equals(b[i]),message+" exact full particle struct");}
    private static object Get(object target,string name){return target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(target);}
    private static object Invoke(object target,string name,params object[] args){return target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).Invoke(target,args);}
    private static void Require(bool value,string message){checks++;if(!value)throw new InvalidOperationException("Particle persistence check failed: "+message);}
}
#endif
