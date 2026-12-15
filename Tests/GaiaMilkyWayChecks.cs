#if UNITY_EDITOR
using System;
using System.IO;
using System.Threading;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class GaiaMilkyWayChecks
{
    private static int checks;
    public static void Run()
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);
            Geometry();AssociationIndex();Grids();Example();
            Directory.CreateDirectory("GaiaVerification");File.WriteAllText("GaiaVerification/Checks.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\nIndependent emission/extinction grids, luminosity and sample partitions, cold/warm/worker cache identity, bar scale conventions, exponential flare, warp/bounds, exact association index and sourced preset budgets. Native Unity resources, KSP API substitutes.\n");
            Debug.Log("GALACTICDISK_GAIA_CHECKS_PASSED: "+checks);
        }
        catch(Exception e){BackgroundBakeReader.Active?.Dispose();Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static void Geometry()
    {
        var p=new PhysicalPopulation{profile=PhysicalProfile.Bar,axesKpc=new Vector3(5,1,.65f),scaleHeightKpc=.18f,verticalProfile=PhysicalVertical.Exponential,rotationDegrees=new Vector3(0,-30,0)};
        var shape=new PhysicalShape(p,null);Vector3 along=p.Rotation*Vector3.right;
        Near(shape.BaseStellar(along*2+Vector3.up*.18f)/shape.BaseStellar(along*2),Math.Exp(-1),1e-6,"Bar vertical size is exponential h, independent of planar half length");
        Require(shape.BaseStellar(along*5.01f)==0&&shape.BaseStellar(along*4.9f)>0,"Bar horizontal semiaxis cutoff");
        Require(shape.bounds.Contains(along*4.9f+Vector3.up*1.4f),"Rotated bar bounds contain its exponential support");
        p=new PhysicalPopulation{scaleHeightKpc=.077f,flareProfile=PhysicalFlareProfile.Exponential,flareReferenceRadiusKpc=8.276f,flareOnsetKpc=4,flareRatePerKpc=1/3.5f,warpOnsetKpc=7.72f,warpReferenceRadiusKpc=20,warpAmplitudeKpc=1.6857186f,warpPower=1.33f,warpPhaseDegrees=17.5f};
        Near(p.Height(8.276f),.077,1e-7,"Flare reference height");Near(p.Height(11.776f)/p.Height(8.276f),Math.E,1e-6,"Exponential flare length");Near(p.Height(0),p.Height(4),0,"Inner flare plateau");
        Near(p.Midplane(20,(17.5f+90)*Mathf.Deg2Rad),.060*Math.Pow(20-7.72,1.33),2e-6,"Chen power-law amplitude conversion");
        shape=new PhysicalShape(p,null);for(int i=0;i<36;i++){float a=i*Mathf.PI/18,r=19.9f;Require(shape.bounds.Contains(new Vector3(r*Mathf.Cos(a),p.Midplane(r,a)+7.99f*p.Height(r),r*Mathf.Sin(a))),"Warped flared support stays within bounds");}
        var c=new PhysicalGalaxyConfig();c.populations.Add(p);c.Snapshot();p.flareRatePerKpc=5;Invalid(()=>c.Snapshot(),"Overflowing exponential flare rejected");
    }
    private static void AssociationIndex()
    {
        var g=new PhysicalPopulation{profile=PhysicalProfile.Gaussian,axesKpc=Vector3.one*.3f,ellipsoidCutoff=3};
        var set=new PhysicalAssociationSet(new PhysicalAssociationConfig{name="index",count=64,minSigmaKpc=.01f,maxSigmaKpc=.05f,placementResolution=Vector3.one*24},new PhysicalShape(g,null));
        var random=new PhysicalRandom(120,"queries");
        for(int i=0;i<2048;i++)SameDensity(set,new Vector3(random.Normal(),random.Normal(),random.Normal())*.5f);
        foreach(var r in set.regions)for(int axis=0;axis<3;axis++)foreach(float edge in new[]{-4f,-3.99999f,0,3.99999f,4}){var q=r.position;q[axis]+=r.sigma*edge;SameDensity(set,q);}
        SameDensity(set,new Vector3(1e30f,-1e30f,1e30f));
    }
    private static void SameDensity(PhysicalAssociationSet set,Vector3 point)
    {
        double total=0;foreach(var r in set.regions){var q=(point-r.position)/r.sigma;if(Mathf.Abs(q.x)>4||Mathf.Abs(q.y)>4||Mathf.Abs(q.z)>4)continue;total+=r.weight*Math.Exp(-.5*q.sqrMagnitude)/(15.7496099457*r.sigma*r.sigma*r.sigma);}
        Require(set.Density(point)==(float)total,"Indexed density equals original ascending brute-force sum exactly");
    }
    private static void Grids()
    {
        var c=PhysicalPersistenceChecks.Config();c.resolution=Vector3.one*16;c.emissionResolution=new Vector3(32,20,28);c=c.Snapshot();
        string key=c.Key;var basis=new PhysicalGalaxyField.SamplingBasis();
        using(var f=new PhysicalGalaxyField(c,true))using(var stars=new PhysicalStellarField(c,f,true))
        {
            Require(f.emission.width==32&&f.emission.height==20&&f.extinction.width==16,"Distinct GPU texture dimensions");Require(stars.partition.width==32&&stars.partitionData.Length==f.emissionData.Length,"Sample partition follows emission grid");
            double sum=0;for(int z=0;z<f.emissionGrid.nz;z++)for(int y=0;y<f.emissionGrid.ny;y++)for(int x=0;x<f.emissionGrid.nx;x++){int i=x+f.emissionGrid.nx*(y+f.emissionGrid.ny*z);var e=f.emissionData[i];var s=stars.partitionData[i];Require(s.r<=e.r*1.000001f&&s.g<=e.g*1.000001f&&s.b<=e.b*1.000001f,"Sample partition cannot create negative unresolved light");sum+=(e.r+e.g+e.b)*(double)f.emissionGrid.dx*f.emissionGrid.dz*f.emissionGrid.dy[y]*4*Math.PI;}
            Near(sum,1000,.002,"Emission-grid integral conserves physical luminosity");
            using(var warm=new PhysicalGalaxyField(c,true))using(var ws=new PhysicalStellarField(c,warm,true)){Require(warm.loadedFromDisk&&ws.loadedFromDisk,"Mixed-grid warm restore");Same(f.emissionData,warm.emissionData);Same(stars.partitionData,ws.partitionData);}
            var coarse=c.Snapshot();coarse.emissionResolution=Vector3.zero;coarse.cacheToDisk=false;
            using(var old=new PhysicalGalaxyField(coarse,true)){Require(ReferenceEquals(old.grid,old.emissionGrid),"Default shares the original grid");Same(f.extinctionData,old.extinctionData);Same(f.scatteringData,old.scatteringData);}
            Vector3 transmission;var light=f.Integrate(new Vector3(0,0,-4),Vector3.forward,.01f,out transmission);Require(light.x>0&&transmission.x>0&&transmission.x<=1,"Mixed-grid ray integration remains finite and attenuated");
        }
        // Read immutable DTOs on the worker, then cold-generate the same payload.
        var request=new BackgroundBakeReader.Request(1,key,PhysicalGalaxyField.BakeReader(c,true,basis));
        object expected=null;PhysicalBakeStore.Decode(request.path,request.kind,request.digest,s=>{using(var r=new BinaryReader(s))expected=request.parser.read(r);});File.Delete(request.path);
        using(var reader=new BackgroundBakeReader(new[]{request},16))
        {
            var timeout=DateTime.UtcNow.AddSeconds(30);while(!reader.IsReady(request)&&DateTime.UtcNow<timeout)Thread.Sleep(5);Require(reader.IsReady(request),"Mixed-grid cold worker completes");
            var actual=PhysicalBakeStore.Read(1,key,r=>request.parser.read(r));TypedLoadingChecks.Same(expected,actual);Require(reader.BufferedBytes==0&&reader.GeneratedRestores==1,"Worker reservation released after consumption");
        }
        // A dependent cold catalog must use the fine-grid sampling basis as well.
        var catalog=new BackgroundBakeReader.Request(2,c.StellarKey,PhysicalStellarField.CatalogReader(c,basis));
        object expectedStars=null;PhysicalBakeStore.Decode(catalog.path,2,catalog.digest,s=>{using(var r=new BinaryReader(s))expectedStars=catalog.parser.read(r);});File.Delete(catalog.path);
        using(var reader=new BackgroundBakeReader(new[]{catalog},16))
        {
            var timeout=DateTime.UtcNow.AddSeconds(30);while(!reader.IsReady(catalog)&&DateTime.UtcNow<timeout)Thread.Sleep(5);Require(reader.IsReady(catalog),"Mixed-grid dependent catalog completes");var actual=PhysicalBakeStore.Read(2,c.StellarKey,r=>catalog.parser.read(r));TypedLoadingChecks.Same(expectedStars,actual);
        }
        var edit=c.Snapshot();edit.emissionResolution.x+=1;Require(edit.Key!=c.Key&&edit.StellarKey!=c.StellarKey,"Fine-grid edit invalidates both caches");
        edit=c.Snapshot();edit.emissionResolution.x=16.5f;Invalid(()=>edit.Snapshot(),"Fractional dimensions rejected");edit=c.Snapshot();edit.emissionResolution=Vector3.one*512;Invalid(()=>edit.Snapshot(),"Oversized fine grid rejected");
        edit=c.Snapshot();edit.emissionResolution=new Vector3(.000001f,0,0);Invalid(()=>edit.Snapshot(),"Only exact zero selects the default emission grid");
    }
    private static void Example()
    {
        var cfg=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV3Gaia.txt")).GetNode("GalacticDiskDefinition"));var c=PhysicalObservation.Prepare(cfg.physical);
        Require(c.populations.Count==8&&c.arms.Count==7&&c.associations[0].count==1600,"New preset shared components parse");int count=0;double green=0;foreach(var p in c.populations){count+=p.sampleCount;if(p.name!="UnresolvedHII")green+=p.luminositySolar*PhysicalSchema.Fractions(p.bandFractions).y;}
        Require(count==176000,"Balanced preset uses 176000 tracers with the same intrinsic light budget");double expected=Math.Pow(10,(4.83+21.37)/2.5)*PhysicalSpectrum.BlackbodyFraction(5772,500,600);Near(green/expected,1,2e-6,"Global V-proxy calibration independent of exposure/sample count");
        var young=c.populations.Find(p=>p.name=="YoungDisk");Near(young.Height(8.276f),.077,1e-7,"Published young-giant scale height retained");
        Require(c.dust[0].spectralOptics.points.Count==26&&c.dust[0].densityField==null,"Published optics, no fabricated measured density import");Near(c.dust[0].extinctionPerKpc.y,.7,.02,"Band-averaged V-region opacity normalization");
        var patch=ConfigNode.Parse(File.ReadAllText("MilkyWayV3GaiaOverride.txt"));Require(patch.GetNodes("GalacticDiskDefinition").Length==0,"Override cannot silently add a duplicate disk");
    }
    private static void Same(Color[] a,Color[] b){Require(a.Length==b.Length,"Float-array dimensions agree");for(int i=0;i<a.Length;i++)Require(a[i].Equals(b[i]),"Float-array records agree exactly");}
    private static void Invalid(Action action,string message){bool failed=false;try{action();}catch(ArgumentException){failed=true;}Require(failed,message);}
    private static void Near(double a,double b,double tolerance,string message){Require(Math.Abs(a-b)<=tolerance,message+" ("+a+" / "+b+")");}
    private static void Require(bool condition,string message){checks++;if(!condition)throw new Exception("Gaia check failed: "+message);}
}
#endif
