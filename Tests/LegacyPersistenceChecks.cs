#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Text;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class LegacyPersistenceChecks
{
    private const string Folder="LegacyPersistenceVerification";
    private static int checks;
    private static readonly StringBuilder report=new StringBuilder();
    private static GalaxySettings Settings(int version,bool ring=false)
    {
        var s=new GalaxySettings{rendererVersion=version,cacheToDisk=true,starCount=2000,cloudResolution=64,dustCloudCount=12,starFormingRegionCount=6,seed=2901+version+(ring?100:0)};
        if(ring){s.isRing=true;s.innerRingRadius=30;s.armCount=0;s.enableStarFormation=false;}s.Validate();return s;
    }
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);
            foreach(var s in new[]{Settings(1),Settings(2),Settings(1,true)})Data(s);
            RenderAndShare();Quota();
            File.WriteAllText(Folder+"/Legacy.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\n"+report+"KSP APIs are substitutes; native Unity textures/meshes/rendering are real.\n");Debug.Log("GALACTICDISK_LEGACY_PERSISTENCE_PASSED: "+checks);
        }
        catch(Exception e){Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/Failure.txt",e.ToString());Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static void Data(GalaxySettings s)
    {
        var extents=new Vector3(120,30,120);string key=GalaxyCloudCache.Key(s,extents);Delete(PhysicalBakeStore.PathFor(3,key));LegacyBakeCache.ClearWeakStars();var reference=new GalaxyCloudField();var expected=GalaxyCloudField.GeneratePixels(s,extents,reference);
        var cold=GalaxyCloudField.Build(s,extents);Require(!cold.loadedFromDisk,"Legacy cold cloud builds normally");var warm=GalaxyCloudField.Build(s,extents);Require(warm.loadedFromDisk,"Legacy warm cloud loads from disk");
        GalaxyCloudField restored;Color[] pixels;Require(LegacyBakeCache.RestoreCloud(s,extents,32,out restored,out pixels),"Cloud metadata/float payload restores");Same(expected,pixels,"Legacy density pixels");Require(restored.dustMass.Equals(reference.dustMass)&&restored.nebulaMass.Equals(reference.nebulaMass)&&restored.youngGlowMass.Equals(reference.youngGlowMass),"Accumulated density masses preserve exact values");
        Require(restored.regions.Length==reference.regions.Length,"Region count preserved");for(int i=0;i<restored.regions.Length;i++)Require(restored.regions[i].Equals(reference.regions[i]),"Region centers/sizes preserved");
        string starKey=LegacyBakeCache.StarKey(s,reference);Delete(PhysicalBakeStore.PathFor(4,starKey));var expectedStars=GalaxyStarGenerator.Generate(s,reference);var first=LegacyBakeCache.Stars(s,reference);LegacyBakeCache.ClearWeakStars();int before=LegacyBakeCache.StarHits;var second=LegacyBakeCache.Stars(s,restored);Require(LegacyBakeCache.StarHits==before+1,"Warm seeded layout is a disk hit");
        for(int i=0;i<expectedStars.Length;i++){var a=expectedStars[i];var b=first[i];var c=second[i];Require(a.position.Equals(b.position)&&b.position.Equals(c.position)&&a.size.Equals(c.size)&&a.color.Equals(c.color),"Seeded star rows preserve positions, sizes and RGBA exactly");}
        var edit=s.Snapshot();edit.seed++;Require(LegacyBakeCache.StarKey(edit,reference)!=starKey,"Seed edits invalidate star layouts");edit=s.Snapshot();edit.colorArms.a*=.5f;Require(LegacyBakeCache.StarKey(edit,reference)!=starKey,"RGBA opacity edits invalidate baked star colors");
        edit=s.Snapshot();edit.starBrightness*=2;edit.volumeExposure*=.5f;edit.dustOpacity*=.8f;Require(LegacyBakeCache.StarKey(edit,reference)==starKey,"Display/foreground quality edits reuse unchanged stellar geometry");
        if(s.rendererVersion==2)
        {
            var entry=GalaxyStructureField.Acquire(s,extents);var profile=LegacyBakeCache.Structure(entry.key,256*256);Require(profile!=null,"V2 profile persisted");Same(profile,GalaxyStructureField.GeneratePixels(s,extents,256),"V2 light profile");GalaxyStructureField.Release(entry);
        }
        GalacticDiskObject.Release(cold.texture);GalacticDiskObject.Release(warm.texture);
        report.AppendLine("Version "+s.rendererVersion+(s.isRing?" ring":" galaxy")+": exact cloud channels/masses, region metadata and seeded star records passed.");
    }
    private static void RenderAndShare()
    {
        HighLogic.LoadedScene=GameScenes.TRACKSTATION;var c=new GalaxyConfig{planet="CacheTest",renderMode=DiskRenderMode.Volumetric,starCount=2000,objectScale=1,renderScale=1,enableDistantDots=false};c.volume=Settings(2);c.cacheToDisk=false;
        var root=new GameObject("Legacy reference"){layer=10};GalacticDiskGenerator.RegenerateDisk(root,c);root.GetComponent<GalacticDiskObject>().LateUpdate();var camera=new GameObject("Legacy persistence camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.nearClipPlane=.1f;camera.farClipPlane=1000;camera.fieldOfView=45;camera.transform.position=new Vector3(-50,100,-160);camera.transform.LookAt(Vector3.zero);
        var baseline=PhysicalRendererChecks.Capture(camera,192,128);c.cacheToDisk=true;GalacticDiskGenerator.RegenerateDisk(root,c);root.GetComponent<GalacticDiskObject>().LateUpdate();var cached=PhysicalRendererChecks.Capture(camera,192,128);Same(baseline,cached,"Actual HDR cached/uncached V2 image");
        var other=new GameObject("Equivalent cached disk"){layer=10};GalacticDiskGenerator.RegenerateDisk(other,c.Copy());other.GetComponent<GalacticDiskObject>().LateUpdate();Require(LegacyStarMeshCache.Count==1&&LegacyStarMeshCache.Hits>0,"Equivalent cached disks share one immutable GPU mesh set");
        var x=(LegacyStarMeshCache.Entry)Get(root.GetComponent<GalacticDiskObject>().volume,"sharedStars");var y=(LegacyStarMeshCache.Entry)Get(other.GetComponent<GalacticDiskObject>().volume,"sharedStars");Require(ReferenceEquals(x,y)&&x.users==2,"Shared mesh ownership tracks both renderers");root.GetComponent<GalacticDiskObject>().ReleaseRenderer();Require(y.meshes.Count>0&&y.meshes[0]!=null&&y.users==1,"Releasing one renderer keeps the other renderer's meshes alive");other.GetComponent<GalacticDiskObject>().ReleaseRenderer();Require(LegacyStarMeshCache.Count==0&&LegacyStarMeshCache.Bytes==0,"Final owner releases shared GPU geometry");
        GalacticDiskObject.Release(root);GalacticDiskObject.Release(other);GalacticDiskObject.Release(camera.gameObject);
        var body=new GameObject("CacheTest").AddComponent<CelestialBody>();body.scaledBody=body.gameObject;FlightGlobals.Bodies.Add(body);var toolbar=new GalacticDiskToolbar();string text=(string)Invoke(toolbar,"GenerateConfigText",c,"CacheTest");var parsed=ConfigEditor.Read(text);Require(parsed.IsValid&&parsed.config.cacheToDisk,"Cache flag round-trips through editable config");
        c.isRing=true;var ring=ConfigEditor.Read(RingConfig.Export(c,"CacheTest"));Require(ring.IsValid&&ring.config.cacheToDisk&&ring.config.isRing,"Cache flag round-trips through ring aliases");
        FlightGlobals.Bodies.Remove(body);GalacticDiskObject.Release(body.gameObject);
        Require(!new GalaxyConfig().cacheToDisk&&!new GalaxySettings().cacheToDisk,"Legacy cache preference remains opt-in");
        report.AppendLine("Actual HDR image is exactly equal with caching on/off; equivalent disks share native meshes and final-owner cleanup passes.");
    }
    private static void Quota()
    {
        string saved=KSPUtil.ApplicationRootPath;string root=Path.GetFullPath(Folder+"/QuotaGame");KSPUtil.ApplicationRootPath=root;Directory.CreateDirectory(PhysicalBakeStore.Root);var node=new ConfigNode(DiskCachePolicy.NodeName);node.AddValue("maxDiskMiB",1);DiskCachePolicy.Configure(new[]{node});
        string old=PhysicalBakeStore.PathFor(3,"old fixture"),recent=PhysicalBakeStore.PathFor(4,"recent fixture"),authored=Path.Combine(PhysicalBakeStore.Root,"KeepMe.cfg");
        using(var f=File.Create(old))f.SetLength(700*1024);using(var f=File.Create(recent))f.SetLength(700*1024);File.WriteAllText(authored,"author data");File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddDays(-2));File.SetLastWriteTimeUtc(recent,DateTime.UtcNow.AddDays(-1));DiskCachePolicy.Touch(recent);DiskCachePolicy.Prune(null,true);Require(!File.Exists(old)&&File.Exists(recent)&&File.Exists(authored),"Quota evicts oldest owned cache, preserving recent data and authored files");
        string partial=recent+"."+Guid.NewGuid().ToString("N").Substring(0,16)+".tmp";File.WriteAllText(partial,"interrupted");File.SetLastWriteTimeUtc(partial,DateTime.UtcNow.AddDays(-2));DiskCachePolicy.Prune(null,true);Require(!File.Exists(partial),"Old interrupted cache writes are cleaned up");
        int writes=PhysicalBakeStore.Writes;PhysicalBakeStore.Write(4,"oversize",w=>{var random=new System.Random(54);var bytes=new byte[2*1048576];random.NextBytes(bytes);w.Write(bytes);});Require(PhysicalBakeStore.Writes==writes&&!File.Exists(PhysicalBakeStore.PathFor(4,"oversize")),"Oversized entries stay uncached instead of exceeding the per-file budget");
        for(int i=0;i<3;i++)
        {
            string key="quota publication "+i;var data=new byte[700*1024];new System.Random(i+100).NextBytes(data);PhysicalBakeStore.Write(4,key,w=>w.Write(data));
            long total=0;foreach(string file in Directory.GetFiles(PhysicalBakeStore.Root,"*.gd*"))total+=new FileInfo(file).Length;
            Require(total<=1048576&&File.Exists(PhysicalBakeStore.PathFor(4,key)),"Repeated publications enforce the total quota and retain the newest file");
        }
        Require(File.Exists(authored),"Publication cleanup still preserves authored files");
        KSPUtil.ApplicationRootPath=saved;DiskCachePolicy.Configure(new ConfigNode[0]);report.AppendLine("Quota/LRU timestamps, authored-file exclusion, abandoned-temp cleanup and oversize-entry fallback passed.");
    }
    public static void WarmProcess()
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");foreach(var s in new[]{Settings(1),Settings(2),Settings(1,true)}){var f=GalaxyCloudField.Build(s,new Vector3(120,30,120));Require(f.loadedFromDisk,"Fresh process restores legacy cloud");int hits=LegacyBakeCache.StarHits;LegacyBakeCache.Stars(s,f);Require(LegacyBakeCache.StarHits==hits+1,"Fresh process restores seeded star layout");GalacticDiskObject.Release(f.texture);}
            File.WriteAllText(Folder+"/WarmProcess.txt","PASS - fresh Unity process restored V1/V2/ring clouds and seeded layouts.\n");Debug.Log("GALACTICDISK_LEGACY_WARM_PASSED");
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static void Delete(string p){if(!Path.GetFullPath(p).StartsWith(Path.GetFullPath(PhysicalBakeStore.Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new Exception("Invalid fixture path");if(File.Exists(p))File.Delete(p);}
    private static void Same(Color[] a,Color[] b,string label){Require(a.Length==b.Length,label+" length");for(int i=0;i<a.Length;i++)Require(a[i].Equals(b[i]),label+" exact values");}
    private static object Get(object t,string n){return t.GetType().GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(t);}
    private static object Invoke(object t,string n,params object[] a){return t.GetType().GetMethod(n,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).Invoke(t,a);}
    private static void Require(bool condition,string message){checks++;if(!condition)throw new InvalidOperationException("Legacy persistence check failed: "+message);}
}
#endif
