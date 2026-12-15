#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using GalacticDisk;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;

// Separate editor processes keep the numeric cache key fixed and discard managed/native state.
public static class LegacyCacheBenchmark
{
    public static void Cold(){Run(false);}
    public static void Warm(){Run(true);}
    private static void Run(bool warm)
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);
            var s=new GalaxySettings{cacheToDisk=true,rendererVersion=2,seed=825471,cloudResolution=128,dustCloudCount=450,starFormingRegionCount=180,starCount=50000};s.Validate();
            var e=new Vector3(120,30,120);var text=new StringBuilder("PASS - "+(warm?"fresh-process warm":"cold generation and persistence")+" V2 benchmark; Unity "+Application.unityVersion+".\n");
            if(!warm)Delete(3,GalaxyCloudCache.Key(s,e));
            int hits=PhysicalBakeStore.Hits;var watch=Stopwatch.StartNew();var field=GalaxyCloudField.Build(s,e);watch.Stop();double cloud=watch.Elapsed.TotalSeconds;
            string starKey=LegacyBakeCache.StarKey(s,field);if(!warm)Delete(4,starKey);
            watch.Restart();var stars=LegacyBakeCache.Stars(s,field);watch.Stop();double catalog=watch.Elapsed.TotalSeconds;
            // Discover the unchanged profile key, then ensure its cold path is measured too.
            var profile=GalaxyStructureField.Acquire(s,e);string profileKey=profile.key;GalaxyStructureField.Release(profile);if(!warm)Delete(5,profileKey);
            watch.Restart();profile=GalaxyStructureField.Acquire(s,e);watch.Stop();double structure=watch.Elapsed.TotalSeconds;
            watch.Restart();var mesh=LegacyStarMeshCache.Acquire(starKey,stars,e,s.maxStarSize,1);watch.Stop();double upload=watch.Elapsed.TotalSeconds;
            if(warm&&(!field.loadedFromDisk||PhysicalBakeStore.Hits-hits<3))throw new Exception("Fresh process failed to restore all three numeric payloads.");
            long bytes=0;foreach(var path in new[]{PhysicalBakeStore.PathFor(3,GalaxyCloudCache.Key(s,e)),PhysicalBakeStore.PathFor(4,starKey),PhysicalBakeStore.PathFor(5,profileKey)})bytes+=new FileInfo(path).Length;
            text.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,"Cloud generate/read + texture upload: {0:F4} s\nSeeded layout generate/read: {1:F4} s\nV2 profile generate/read + upload: {2:F4} s\nGPU star mesh create/upload: {3:F4} s\nMeasured pipeline total: {4:F4} s\nThree compressed files: {5:F3} MiB\n",cloud,catalog,structure,upload,cloud+catalog+structure+upload,bytes/1048576d);
            LegacyStarMeshCache.Release(mesh);GalaxyStructureField.Release(profile);GalacticDiskObject.Release(field.texture);
            var spheroid=new GalaxySettings{rendererVersion=2,cacheToDisk=true,starCount=2000,seed=65971,bulgeFraction=1,armCount=0,enableDustClouds=false,enableStarFormation=false};spheroid.Validate();
            var rows=LegacyBakeCache.Stars(spheroid,null);string sharedKey=LegacyBakeCache.StarKey(spheroid,null);var owners=new LegacyStarMeshCache.Entry[1000];watch.Restart();
            for(int i=0;i<owners.Length;i++)owners[i]=LegacyStarMeshCache.Acquire(sharedKey,rows,e,spheroid.maxStarSize,1);watch.Stop();
            if(LegacyStarMeshCache.Count!=1||owners[0].users!=1000)throw new Exception("Equivalent mesh sharing failed.");
            text.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,"1000 equivalent 2000-star mesh owners: {0:F4} s; {1:F3} MiB estimated GPU vertex/index storage vs {2:F1} MiB without sharing.\n",watch.Elapsed.TotalSeconds,LegacyStarMeshCache.Bytes/1048576d,LegacyStarMeshCache.Bytes*1000/1048576d);
            foreach(var owner in owners)LegacyStarMeshCache.Release(owner);
            text.AppendLine("Local Unity microbenchmark, not KSP startup or FPS. Mesh-owner test excludes per-disk objects/materials/culling/draw calls. Sharing requires identical seeded geometry/colors, bounds and render scale; different seeds cannot share meshes. CPU memory and camera buffers are additional.");
            Directory.CreateDirectory("LegacyPersistenceVerification");File.WriteAllText("LegacyPersistenceVerification/Benchmark"+(warm?"Warm":"Cold")+".txt",text.ToString());Debug.Log("GALACTICDISK_LEGACY_BENCHMARK_PASSED");
        }
        catch(Exception ex){Debug.LogException(ex);EditorApplication.Exit(1);}
    }
    private static void Delete(int kind,string key){string path=PhysicalBakeStore.PathFor(kind,key);if(File.Exists(path))File.Delete(path);}
}
#endif
