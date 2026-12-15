#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using GalacticDisk;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;

public static class ParticleCacheBenchmark
{
    public static void Cold(){Run(false);}
    public static void Warm(){Run(true);}
    private static void Run(bool warm)
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);var report=new StringBuilder("PASS - "+(warm?"fresh-process warm":"cold")+" particle benchmark; Unity "+Application.unityVersion+".\n");
            foreach(int mode in new[]{0,1,2})
            {
                var c=new GalaxyConfig{starCount=200000,cacheToDisk=false,useParticleSeed=mode==1,isRing=mode==2,innerRingRadius=30,objectScale=1,renderScale=1e8f,enableDistantDots=false};c.volume.seed=145913;
                var ps=new GameObject("Particle benchmark").AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);var main=ps.main;main.maxParticles=c.starCount;
                UnityEngine.Random.InitState(149125);var before=UnityEngine.Random.state;var watch=Stopwatch.StartNew();var original=GalacticDiskGenerator.GenerateGalaxy(ps,c);watch.Stop();double uncached=watch.Elapsed.TotalSeconds;
                UnityEngine.Random.state=before;c.cacheToDisk=true;string key=ParticleBakeCache.Key(c,before),path=PhysicalBakeStore.PathFor(6,key);if(!warm&&File.Exists(path))File.Delete(path);
                int hits=ParticleBakeCache.Hits;watch.Restart();var restored=GalacticDiskGenerator.GenerateGalaxy(ps,c);watch.Stop();double cached=watch.Elapsed.TotalSeconds;
                if(warm&&ParticleBakeCache.Hits!=hits+1)throw new Exception("Benchmark did not hit persistent particle data.");
                if(original.Length!=restored.Length)throw new Exception("Benchmark counts differ.");for(int i=0;i<original.Length;i++)if(!original[i].Equals(restored[i]))throw new Exception("Benchmark particle records differ.");
                report.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,"{0}, {1} particles: original generation/native SetParticles {2:F4} s; {3} {4:F4} s; on disk {5:F3} MiB.\n",mode==0?"Global RNG galaxy":mode==1?"Isolated seeded galaxy":"Seeded ring",c.starCount,uncached,warm?"persistent restore/native SetParticles":"generation/save/native SetParticles",cached,new FileInfo(path).Length/1048576d);
                GalacticDiskObject.Release(ps.gameObject);
            }
            var disk=new GalaxyConfig{starCount=200000,cacheToDisk=true,useParticleSeed=true,objectScale=1,renderScale=1e8f,enableDistantDots=false};disk.volume.seed=145913;
            var root=new GameObject("First cached particle mesh owner"){layer=10};var other=new GameObject("Second identical particle mesh owner"){layer=10};var clock=Stopwatch.StartNew();GalacticDiskGenerator.RegenerateDisk(root,disk);clock.Stop();double first=clock.Elapsed.TotalSeconds;
            clock.Restart();GalacticDiskGenerator.RegenerateDisk(other,disk.Copy());clock.Stop();double second=clock.Elapsed.TotalSeconds;
            if(LegacyStarMeshCache.Count!=1||LegacyStarMeshCache.Hits==0)throw new Exception("Benchmark did not share native meshes.");
            report.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,"Full particle renderer from warm numeric data: first owner {0:F4} s; second equivalent owner with shared meshes {1:F4} s. Shared GPU vertex/index storage {2:F3} MiB (native particles, managed records, materials/textures and camera buffers additional).\n",first,second,LegacyStarMeshCache.Bytes/1048576d);
            root.GetComponent<GalacticDiskObject>().ReleaseRenderer();other.GetComponent<GalacticDiskObject>().ReleaseRenderer();GalacticDiskObject.Release(root);GalacticDiskObject.Release(other);
            report.AppendLine("Local Unity microbenchmark, not KSP startup/FPS. Cold caching includes checksum/write cost; particle files use plain numeric blocks. Global-state hits require identical incoming RNG; seeded opt-in changes the random realization. GPU uploads remain synchronous. Different settings/seeds cannot share meshes.");
            Directory.CreateDirectory("ParticlePersistenceVerification");File.WriteAllText("ParticlePersistenceVerification/Benchmark"+(warm?"Warm":"Cold")+".txt",report.ToString());Debug.Log("GALACTICDISK_PARTICLE_BENCHMARK_PASSED");
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
#endif
