#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class PhysicalPersistenceChecks
{
    private const string Folder="PhysicalPersistenceVerification";
    private static int checks;
    private static readonly StringBuilder report=new StringBuilder();
    internal static PhysicalGalaxyConfig Config()
    {
        var c=new PhysicalGalaxyConfig{cacheToDisk=true,resolution=new Vector3(32,32,32),singleScattering=true,illuminationResolution=new Vector3(4,4,4),illuminationDirections=6,illuminationSteps=16};
        c.populations.Add(new PhysicalPopulation{name="source",profile=PhysicalProfile.Gaussian,axesKpc=Vector3.one*.4f,ellipsoidCutoff=3,luminositySolar=1000,sampleCount=512,sampledLightFraction=.4f,association="complexes",associationFraction=.5f});
        c.associations.Add(new PhysicalAssociationConfig{name="complexes",sourcePopulation="source",count=12,minSigmaKpc=.04f,maxSigmaKpc=.08f,placementResolution=new Vector3(16,16,16)});
        c.dust.Add(new PhysicalDust{name="dust",outerRadiusKpc=2,referenceRadiusKpc=0,scaleHeightKpc=.2f,extinctionPerKpc=Vector3.one*.2f});
        c.localVolumes.Add(new PhysicalLocalVolumeConfig{name="local",resolution=new Vector3(16,16,16),illuminationResolution=new Vector3(4,4,4),illuminationSteps=32});return c.Snapshot();
    }
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");var c=Config();Delete(1,c.Key);Delete(2,c.StellarKey);
            var disabled=c.Snapshot();disabled.cacheToDisk=false;Require(disabled.Key==c.Key&&disabled.StellarKey==c.StellarKey,"Persistence preference changes no physical/sampling identity");
            using(var cold=new PhysicalGalaxyField(c,true))using(var coldStars=new PhysicalStellarField(c,cold,true))
            {
                Require(!cold.loadedFromDisk&&!coldStars.loadedFromDisk,"Cold cache builds normally");
                Require(File.Exists(PhysicalBakeStore.PathFor(1,c.Key))&&File.Exists(PhysicalBakeStore.PathFor(2,c.StellarKey)),"Both persistent payloads created");
                using(var warm=new PhysicalGalaxyField(c,true))using(var warmStars=new PhysicalStellarField(c,warm,true))
                {
                    Require(warm.loadedFromDisk&&warmStars.loadedFromDisk,"Independent instances restore from disk");Same(cold.emissionData,warm.emissionData,"Emission");Same(cold.extinctionData,warm.extinctionData,"Extinction");Same(cold.scatteringData,warm.scatteringData,"Scattering");Same(cold.illuminationData,warm.illuminationData,"Radiation");
                    Same(coldStars.partitionData,warmStars.partitionData,"Stellar partition");Same(cold.localVolumes[0].extinctionData,warm.localVolumes[0].extinctionData,"Local extinction");Same(cold.localVolumes[0].illuminationData,warm.localVolumes[0].illuminationData,"Local radiation");
                    for(int i=0;i<coldStars.samples.Length;i++){var a=coldStars.samples[i];var b=warmStars.samples[i];Require(a.position==b.position&&a.bandLuminosity==b.bandLuminosity&&a.radiusKpc==b.radiusKpc&&a.type==b.type&&a.population==b.population,"Stellar samples restore exactly");}
                    for(int i=0;i<cold.model.stars.Count;i++)Require(cold.model.stars[i].normalization==warm.model.stars[i].normalization&&cold.model.stars[i].baseNormalization==warm.model.stars[i].baseNormalization&&cold.model.stars[i].associationNormalization==warm.model.stars[i].associationNormalization,"Population normalizations restore exactly");
                    report.AppendLine("Small fixture physical cold/warm="+cold.buildSeconds.ToString("F3")+"/"+warm.buildSeconds.ToString("F3")+" s; stellar="+coldStars.buildSeconds.ToString("F3")+"/"+warmStars.buildSeconds.ToString("F3")+" s; equality is bit-exact, not tolerance based.");
                }
            }
            string path=PhysicalBakeStore.PathFor(1,c.Key);using(var stream=File.Open(path,FileMode.Open,FileAccess.ReadWrite)){stream.Position=stream.Length-1;int b=stream.ReadByte();stream.Position--;stream.WriteByte((byte)(b^1));}
            using(var repair=new PhysicalGalaxyField(c)){Require(!repair.loadedFromDisk,"Checksum failure regenerates instead of using damaged fields");}
            using(var repaired=new PhysicalGalaxyField(c)){Require(repaired.loadedFromDisk,"Damaged file replaced atomically with a valid bake");}
            path=PhysicalBakeStore.PathFor(2,c.StellarKey);using(var file=File.OpenWrite(path))file.SetLength(12);
            using(var field=new PhysicalGalaxyField(c))using(var repair=new PhysicalStellarField(c,field)){Require(!repair.loadedFromDisk,"Truncated catalog regenerates");}
            var edit=c.Snapshot();edit.populations[0].luminositySolar*=2;Require(PhysicalBakeStore.PathFor(1,edit.Key)!=PhysicalBakeStore.PathFor(1,c.Key),"Physical edit selects another persistent key");edit=c.Snapshot();edit.populations[0].sampleCount++;Require(edit.Key==c.Key&&edit.StellarKey!=c.StellarKey,"Sampling edit retains physical bake and invalidates catalog");
            int writes=PhysicalBakeStore.Writes;using(var none=new PhysicalGalaxyField(disabled))Require(!none.loadedFromDisk,"Disabled persistence never reads disk");Require(PhysicalBakeStore.Writes==writes,"Disabled persistence never writes disk");
            // Simulate an unwritable location without relying on the account's ACLs.
            string saved=KSPUtil.ApplicationRootPath,blocked=Path.GetFullPath(Folder+"/BlockedRoot");File.WriteAllText(blocked,"fixture");KSPUtil.ApplicationRootPath=blocked;
            using(var fallback=new PhysicalGalaxyField(c))Require(!fallback.loadedFromDisk&&fallback.emission!=null,"Unwritable cache does not prevent rendering");KSPUtil.ApplicationRootPath=saved;
            File.WriteAllText(Folder+"/Persistence.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\n"+report+"Global/local float fields, radiation atlases, normalizations and weighted samples restore exactly. Corruption/truncation/unwritable fallback passed. KSP API substitutes.\n");Debug.Log("GALACTICDISK_PERSISTENCE_PASSED: "+checks);
        }
        catch(Exception e){Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/Failure.txt",e.ToString());Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void WarmProcess()
    {
        try{KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");var c=Config();using(var f=new PhysicalGalaxyField(c))using(var s=new PhysicalStellarField(c,f)){Require(f.loadedFromDisk&&s.loadedFromDisk,"Fresh Unity process restores persisted fields/catalog");File.WriteAllText(Folder+"/WarmProcess.txt","PASS - fresh Unity process loaded both cache payloads.\nPhysical "+f.buildSeconds.ToString("F3")+" s; stellar "+s.buildSeconds.ToString("F3")+" s.\n");}Debug.Log("GALACTICDISK_PERSISTENCE_PROCESS_PASSED");}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void BenchCold(){Benchmark(false);}
    public static void BenchWarm(){Benchmark(true);}
    private static void Benchmark(bool warm)
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");var cfg=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV3Spectral.txt")).GetNode("GalacticDiskDefinition"));var c=PhysicalObservation.Prepare(cfg.physical);c.cacheToDisk=true;
            if(!warm){Delete(1,c.Key);Delete(2,c.StellarKey);}
            using(var field=new PhysicalGalaxyField(c))using(var stars=new PhysicalStellarField(c,field))
            {
                Require(field.loadedFromDisk==warm&&stars.loadedFromDisk==warm,"Full Milky Way fixture follows cold/warm path");long bytes=new FileInfo(PhysicalBakeStore.PathFor(1,c.Key)).Length+new FileInfo(PhysicalBakeStore.PathFor(2,c.StellarKey)).Length;
                File.WriteAllText(Folder+(warm?"/MilkyWayWarm.txt":"/MilkyWayCold.txt"),"PASS - "+(warm?"fresh-process warm restore":"cold bake and persistence")+".\nPhysical="+field.buildSeconds.ToString("F3")+" s; stellar="+stars.buildSeconds.ToString("F3")+" s; files="+(bytes/1048576.0).ToString("F1")+" MiB; GPU graphics resources="+((field.TextureBytes+stars.TextureBytes+stars.MeshBytes)/1048576.0).ToString("F1")+" MiB. CPU/import/camera allocations additional.\n");
            }
            Debug.Log("GALACTICDISK_PERSISTENCE_BENCH_PASSED");
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static void Delete(int kind,string key){string path=Path.GetFullPath(PhysicalBakeStore.PathFor(kind,key));if(!path.StartsWith(Path.GetFullPath(PhysicalBakeStore.Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new Exception("Invalid test cache target");if(File.Exists(path))File.Delete(path);}
    private static void Same(Color[] a,Color[] b,string name){Require(a.Length==b.Length,name+" length");for(int i=0;i<a.Length;i++)Require(a[i].r.Equals(b[i].r)&&a[i].g.Equals(b[i].g)&&a[i].b.Equals(b[i].b)&&a[i].a.Equals(b[i].a),name+" exact coefficients");}
    private static void Require(bool value,string message){checks++;if(!value)throw new InvalidOperationException("Persistence check failed: "+message);}
}
#endif
