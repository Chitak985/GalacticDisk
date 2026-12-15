#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class PhysicalLightingChecks
{
    private const string Folder="PhysicalLightingVerification";
    private static int checks;
    private static readonly StringBuilder report=new StringBuilder();
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Folder);if(File.Exists(Folder+"/Failure.txt"))File.Delete(Folder+"/Failure.txt");KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");DiskCachePolicy.Configure(new ConfigNode[0]);
            SpectralCalibration();AngularAtlas();Scattering();LocalLight();WorkerPersistence();Example();
            File.WriteAllText(Folder+"/Lighting.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\n"+report+"Native Unity resources; KSP APIs are substitutes.\n");Debug.Log("GALACTICDISK_PHYSICAL_LIGHTING_PASSED: "+checks);
        }
        catch(Exception e){BackgroundBakeReader.Active?.Dispose();Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/Failure.txt",e+"\n"+report);Debug.LogException(e);EditorApplication.Exit(1);}
    }
    internal static PhysicalGalaxyConfig Small()
    {
        var c=new PhysicalGalaxyConfig{resolution=new Vector3(24,24,24),singleScattering=true,illuminationResolution=new Vector3(4,4,4),illuminationDirections=6,illuminationSteps=32};
        c.populations.Add(new PhysicalPopulation{name="stars",profile=PhysicalProfile.Gaussian,axesKpc=Vector3.one*.4f,ellipsoidCutoff=3,luminositySolar=100});
        c.dust.Add(new PhysicalDust{name="dust",outerRadiusKpc=2,referenceRadiusKpc=0,radialScaleKpc=1000,scaleHeightKpc=.4f,structureStrength=0,extinctionPerKpc=Vector3.one*.3f,albedo=Vector3.one*.5f});return c;
    }
    internal static PhysicalGalaxyConfig Calibrated()
    {
        var c=Small();c.observation=new PhysicalObservation{spectralRendering=true};c.bandWavelengthNm=new Vector3(650,550,450);c.observation.bandWidthsNm=Vector3.one*100;
        var p=c.populations[0];p.spectrum=new PhysicalSpectrum{kind=PhysicalSpectrumKind.StellarMixture};p.calibration=new PhysicalStellarCalibration{totalStarCount=1000000,provenance="Synthetic two-bin luminosity function for validation, not survey data"};
        var table=new PhysicalSpectrum{kind=PhysicalSpectrumKind.Tabulated,representedBolometricFraction=.6f,provenance="Synthetic triangular atmosphere template"};
        table.points.Add(new PhysicalSpectralPoint{wavelengthNm=300,relativePerNm=0});table.points.Add(new PhysicalSpectralPoint{wavelengthNm=500,relativePerNm=2});table.points.Add(new PhysicalSpectralPoint{wavelengthNm=900,relativePerNm=0});
        p.stellarTypes.Add(new PhysicalStellarType{name="template",numberWeight=.8f,luminositySolar=.2f,radiusSolar=.5f,spectrum=table});p.stellarTypes.Add(new PhysicalStellarType{name="blackbody",numberWeight=.2f,luminositySolar=5,temperatureKelvin=7000,radiusSolar=2});
        p.sampleCount=512;p.sampledLightFraction=.4f;p.maxSampleLuminositySolar=1e8f;
        var optics=new PhysicalDustOptics();foreach(float w in new[]{200f,1000f})optics.points.Add(new PhysicalDustOpticalPoint{wavelengthNm=w,extinctionPerKpc=.3f,albedo=.5f,asymmetry=.3f});c.dust[0].spectralOptics=optics;return c;
    }
    private static void SpectralCalibration()
    {
        var source=Calibrated().Snapshot();string text=source.Export(0);var c=PhysicalObservation.Prepare(source);Require(source.Export(0)==text,"Projection preserves authoring model");
        var p=c.populations[0];Near(p.spectrum.bolometricLuminositySolar,1160000,.2,"Number function calibrates bolometric luminosity");
        Vector3 expected=Vector3.zero;for(int j=0;j<3;j++){double lo,hi;c.observation.Band(c.bandWavelengthNm,j,out lo,out hi);foreach(var t in p.stellarTypes)expected[j]+=(float)(1000000*t.numberWeight*t.luminositySolar*t.Fraction(lo,hi));}
        Vector3 actual=PhysicalSchema.Fractions(p.bandFractions)*p.luminositySolar;for(int j=0;j<3;j++)Near(actual[j]/expected[j],1,2e-6,"Shared mixture uses atmosphere templates and absolute number normalization");
        var template=p.stellarTypes.Find(t=>t.spectrum!=null);Near(template.Fraction(1,100000),.6,1e-7,"Partial spectral template carries only its supplied bolometric fraction");Near(template.Fraction(1000,2000),0,0,"No invented flux outside template coverage");
        using(var field=new PhysicalGalaxyField(c,true))foreach(int count in new[]{512,2048})
        {
            var sampled=c.Snapshot();sampled.populations[0].sampleCount=count;using(var catalog=new PhysicalStellarField(sampled,field,true))
            {Vector3 sum=Vector3.zero;foreach(var star in catalog.samples)sum+=star.bandLuminosity;for(int j=0;j<3;j++)Near(sum[j]/(expected[j]*.4),1,.0001,"Sample count preserves total calibrated band luminosity");}
        }
        var other=source.Snapshot();other.populations[0].stellarTypes.Find(t=>t.spectrum!=null).spectrum.points[1].wavelengthNm=520;Require(PhysicalObservation.Prepare(other.Snapshot()).Key!=c.Key,"Atmosphere spectrum changes invalidate physical lighting");
        other=source.Snapshot();other.populations[0].calibration.totalStarCount*=2;var twice=PhysicalObservation.Prepare(other.Snapshot());Near(twice.populations[0].luminositySolar/p.luminositySolar,2,1e-6,"Physical count doubles intrinsic power");Require(twice.Key!=c.Key,"Calibration invalidates physical and dependent caches");
        Require(source.Snapshot().Export(0)==text,"Nested atmosphere/calibration roundtrip is canonical");
        Invalid(source.Export(0).Replace("representedBolometricFraction = 0.6","representedBolometricFraction = 1.1"),"Invalid template energy fraction rejected");Invalid(source.Export(0).Replace("spectralRendering = True","spectralRendering = False").Replace("spectralRendering = true","spectralRendering = false"),"Calibrated spectra require spectral rendering");
        Invalid(Small().Export(0).Replace("scatteringOrders = 1","scatteringOrders = 9"),"Order limit enforced");Invalid(Small().Export(0).Replace("singleScattering = True","singleScattering = False").Replace("singleScattering = true","singleScattering = false").Replace("scatteringOrders = 1","scatteringOrders = 2"),"Multiple scattering cannot silently run with scattering disabled");
        report.AppendLine("Nested stellar spectra, partial bolometric coverage, calibrated absolute power, stable sampled-light partition, canonical schema and cache invalidation passed. Calibration fixture is synthetic, not a fitted Milky Way luminosity function.");
    }
    private static void Invalid(string text,string message){bool invalid=false;try{PhysicalGalaxyConfig.Read(ConfigNode.Parse(text).GetNode("PhysicalGalaxy"));}catch(ArgumentException){invalid=true;}Require(invalid,message);}
    private static void Example()
    {
        var next=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV3Lighting.txt")).GetNode("GalacticDiskDefinition"));var old=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV3Spectral.txt")).GetNode("GalacticDiskDefinition"));
        Require(next.physical.scatteringOrders==3&&next.physical.localVolumes.TrueForAll(v=>v.refineStellarIllumination),"Separate Milky Way example opts into three orders and refined local source lighting");
        var a=PhysicalObservation.Prepare(next.physical);var b=PhysicalObservation.Prepare(old.physical);foreach(var p in a.populations){var previous=b.populations.Find(v=>v.name==p.name);Near(p.luminositySolar/previous.luminositySolar,1,2e-6,"Example count normalization retains previous illustrative optical power");}
        report.AppendLine("Complete opt-in Milky Way example parses and retains earlier intrinsic optical budgets; inferred counts are explicitly labeled model assumptions.");
    }
    public static void Preview()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.TRACKSTATION;
            var cfg=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV3Lighting.txt")).GetNode("GalacticDiskDefinition"));cfg.physical.frameReferenceBody="";cfg.rotationX=cfg.rotationY=cfg.rotationZ=0;cfg.physical.cacheToDisk=false;
            cfg.physical.resolution=new Vector3(64,48,64);cfg.physical.illuminationResolution=new Vector3(8,6,8);cfg.physical.illuminationDirections=12;cfg.physical.illuminationSteps=64;
            foreach(var local in cfg.physical.localVolumes){local.resolution=Vector3.one*32;local.illuminationResolution=Vector3.one*4;local.illuminationSteps=128;}
            foreach(var p in cfg.physical.populations)p.sampleCount=Math.Min(p.sampleCount,2048);
            var root=new GameObject("Lighting comparison"){layer=10};var camera=new GameObject("Lighting camera").AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.cullingMask=1<<10;camera.aspect=1.5f;camera.fieldOfView=50;camera.nearClipPlane=1;camera.farClipPlane=1e20f;camera.allowHDR=true;
            string[] names={"FaceOn","Oblique","EdgeOn","SolInward","SolOutward"};Vector3[] eyes={new Vector3(0,52,0),new Vector3(-25,28,-39),new Vector3(0,1.5f,-52),new Vector3(8.276f,.0208f,0),new Vector3(8.276f,.0208f,0)};
            Vector3[] targets={Vector3.zero,Vector3.zero,Vector3.zero,Vector3.zero,new Vector3(16.552f,.0208f,0)};var result=new StringBuilder("PASS - fixed-exposure native HDR comparison.\n");
            result.AppendLine("Unity "+Application.unityVersion+" / "+SystemInfo.graphicsDeviceName+". Resolution 64x48x64, radiation 8x6x8, 12 directions/64 steps, local 32-cubed dust and 4-cubed/128-step radiation, <=2048 samples per population. Reduced-quality demonstration, not a maximum-quality convergence result.");
            for(int mode=0;mode<2;mode++)
            {
                var current=cfg.Copy();if(mode==0){current.physical.scatteringOrders=1;foreach(var local in current.physical.localVolumes)local.refineStellarIllumination=false;}
                GalacticDiskGenerator.RegenerateDisk(root,current);root.GetComponent<GalacticDiskObject>().LateUpdate();var r=root.GetComponent<GalacticDiskObject>().physical;
                result.AppendLine((mode==0?"Earlier lighting":"Three-order/local source lighting")+": field build "+r.Field.buildSeconds.ToString("F4")+" s; final physical GPU textures "+(r.Field.TextureBytes/1048576d).ToString("F3")+" MiB; stellar textures/meshes "+((r.Stars.TextureBytes+r.Stars.MeshBytes)/1048576d).ToString("F3")+" MiB. Transient CPU/camera/driver memory excluded.");
                for(int i=0;i<names.Length;i++)
                {
                    camera.transform.position=eyes[i]*r.WorldScale;camera.transform.LookAt(targets[i]*r.WorldScale,i==0?Vector3.forward:Vector3.up);
                    var clock=System.Diagnostics.Stopwatch.StartNew();var pixels=PhysicalRendererChecks.Capture(camera,384,256);clock.Stop();PhysicalRendererChecks.Save(pixels,384,256,(mode==0?"Earlier-":"Updated-")+names[i],Folder);
                    var repeated=PhysicalRendererChecks.Capture(camera,384,256);double error=0,power=0;for(int p=0;p<pixels.Length;p++){error+=Math.Abs(pixels[p].r-repeated[p].r)+Math.Abs(pixels[p].g-repeated[p].g)+Math.Abs(pixels[p].b-repeated[p].b);power+=pixels[p].r+pixels[p].g+pixels[p].b;}Require(error/pixels.Length<1e-7&&power>0,"Finite, visible, deterministic internal/external lighting view");
                    result.AppendLine((mode==0?"Earlier-":"Updated-")+names[i]+": render + synchronous readback "+clock.Elapsed.TotalMilliseconds.ToString("F2")+" ms; not GPU-only timing or live KSP FPS.");
                }
            }
            root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);Require(PhysicalGalaxyCache.Count==0&&PhysicalStellarCache.Count==0,"Preview releases shared resources");
            result.AppendLine("Same geometry, physical luminosity, sample detail, exposure 200000, FOV50, camera positions and 384x256 output for every matched pair. PNGs clip HDR; EXRs retain linear display radiance. Stellar bins, counts and structure placement remain illustrative.");
            File.WriteAllText(Folder+"/Preview.txt",result.ToString());Debug.Log("GALACTICDISK_PHYSICAL_LIGHTING_PREVIEW_PASSED");
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static void AngularAtlas()
    {
        var g=new PhysicalGrid(new Bounds(Vector3.zero,Vector3.one*2),new Vector3(4,4,4),.2f);const int count=6;var data=new Color[g.Count*count];
        for(int z=0;z<g.nz;z++)for(int y=0;y<g.ny;y++)for(int x=0;x<g.nx;x++)for(int d=0;d<count;d++)data[x+d*g.nx+g.nx*count*(y+g.ny*z)]=new Color(d+g.xs[x],d+g.U(g.ys[y]),d+g.zs[z],0);
        for(int d=0;d<count;d++){var p=new Vector3(.1f,.03f,-.15f);Color v=PhysicalGalaxyField.SampleAngularAtlas(g,data,p,d,count);Near(v.r,d+p.x,1e-6,"Atlas X interpolation and slice isolation");Near(v.g,d+g.U(p.y),1e-6,"Nonuniform Y interpolation");Near(v.b,d+p.z,1e-6,"Atlas Z interpolation");}
        report.AppendLine("Packed angular atlas interpolation matches an independent linear field and does not bleed between direction slices.");
    }
    private static void Fill(Color[] data,Color value){for(int i=0;i<data.Length;i++)data[i]=value;}
    private static void ResetBath(PhysicalGalaxyField f,int orders,float albedo=.5f)
    {
        f.model.config.scatteringOrders=orders;Fill(f.illuminationData,new Color(3,2,1,0));Fill(f.extinctionData,new Color(.7f,.7f,.7f,0));float s=.7f*albedo;Fill(f.scatteringData,new Color(s,s,s,.6f*3*s));
        GalacticDiskObject.Release(f.illumination);f.illumination=null;Invoke(f,"BakeScatteredIllumination");
    }
    private static double BathSecond(Bounds b,Vector3 p,Vector3 ray,Vector3[] directions)
    {
        float first,last;PhysicalGalaxyField.Intersect(b,p,ray,out first,out last);double value=0;const int steps=8192;double ds=last/(double)steps;
        for(int i=0;i<steps;i++)
        {
            Vector3 point=p+ray*(float)((i+.5)*ds);double source=0,norm=0;
            foreach(var d in directions){float a,l;PhysicalGalaxyField.Intersect(b,point,d,out a,out l);double weight=PhysicalTransfer.Phase(.6,Vector3.Dot(d,ray));source+=weight*.5*(1-Math.Exp(-.7*l));norm+=weight;}
            value+=Math.Exp(-.7*(i+.5)*ds)*.35*source/norm*ds;
        }
        return 1+.5*(1-Math.Exp(-.7*last))+value;
    }
    private static void Scattering()
    {
        var c=Small();c.illuminationResolution=Vector3.one*4;c.illuminationSteps=128;
        using(var f=new PhysicalGalaxyField(c,true))
        {
            ResetBath(f,2);var g=f.illuminationGrid;double worst=0;
            for(int z=0;z<g.nz;z++)for(int y=0;y<g.ny;y++)for(int x=0;x<g.nx;x++)for(int d=0;d<f.directions.Length;d++)
            {float a,l;PhysicalGalaxyField.Intersect(f.model.bounds,g.Point(x,y,z),f.directions[d],out a,out l);double expected=3*(1+.5*(1-Math.Exp(-.7*l)));double actual=f.illuminationData[x+d*g.nx+g.nx*f.directions.Length*(y+g.ny*z)].r;worst=Math.Max(worst,Math.Abs(actual/expected-1));}
            Require(worst<.00002,"One propagated scattering order matches homogeneous source/absorption analytic solution");
            ResetBath(f,8,0);Require(f.bakedScatteringOrders==2,"Zero albedo terminates when the incremental field is identically zero");foreach(var v in f.illuminationData)Require(v.r==3&&v.g==2&&v.b==1,"Zero scattering retains direct radiation exactly");
            f.model.config.scatteringRelativeTolerance=.1f;ResetBath(f,8,.01f);Require(f.bakedScatteringOrders<8,"Opt-in relative contribution tolerance terminates weak higher orders");
        }
        double coarse=0,fine=0;
        foreach(int n in new[]{4,12})
        {
            var test=Small();test.illuminationResolution=Vector3.one*n;test.illuminationSteps=128;
            using(var f=new PhysicalGalaxyField(test,true))
            {
                ResetBath(f,3);Vector3 p=f.model.bounds.center,ray=f.directions[0];double expected=BathSecond(f.model.bounds,p,ray,f.directions),actual=PhysicalGalaxyField.SampleAngularAtlas(f.illuminationGrid,f.illuminationData,p,0,f.directions.Length).r/3;
                double error=Math.Abs(actual/expected-1);if(n==4)coarse=error;else fine=error;Require(actual>=1&&actual<=2,"Passive higher orders stay positive and bounded in finite homogeneous test");
            }
        }
        Require(fine<coarse&&fine<.02,"Radiation-grid refinement converges toward independent 8192-step two-order reference");report.AppendLine("Homogeneous attenuation/scattering analytic case, anisotropic normalized phase weights, zero-albedo identity and opt-in contribution stopping passed. Second propagated-order relative errors: coarse="+coarse.ToString("G5")+", refined="+fine.ToString("G5")+" (independent 8192-step reference on the same angular quadrature).");
    }
    private static void LocalLight()
    {
        var c=Small();c.populations[0].axesKpc=Vector3.one*.12f;c.localVolumes.Add(new PhysicalLocalVolumeConfig{name="source refinement",sizeKpc=Vector3.one*.8f,resolution=Vector3.one*16,featherKpc=.05f,rayStepKpc=.001f,illuminationResolution=Vector3.one*4,illuminationSteps=1024,refineStellarIllumination=true});
        using(var f=new PhysicalGalaxyField(c.Snapshot(),true))
        {
            var center=f.model.Emission(Vector3.zero);var fine=f.RefinedIlluminationEmission(Vector3.zero);Near(fine.r/center.x,1,1e-6,"Local source core uses shared analytic stellar/association geometry");
            var edge=new Vector3(.4f,0,0);Near(f.RefinedIlluminationEmission(edge).r,f.grid.Sample(f.emissionData,edge).r,1e-6,"Local source feather returns to coarse boundary");
            var local=f.localVolumes[0];var g=local.illuminationGrid;Vector3 origin=g.Point(2,2,2),direction=f.directions[0];float a,last;PhysicalGalaxyField.Intersect(f.model.bounds,origin,direction,out a,out last);
            Vector3 light=Vector3.zero,t=Vector3.one;const int count=16384;float ds=last/count;
            for(int i=0;i<count;i++){Vector3 p=origin+direction*((i+.5f)*ds);Color e=f.RefinedIlluminationEmission(p),k=f.SampleExtinction(p);PhysicalTransfer.Segment(ref light,ref t,new Vector3(e.r,e.g,e.b),new Vector3(k.r,k.g,k.b),ds);}
            double actual=local.illuminationData[2+g.nx*f.directions.Length*(2+g.ny*2)].r;Near(actual/light.x,1,.005,"Refined local direct radiation matches independent 16384-step reference");
            Require(c.Key!=Small().Key,"Refinement participates in field identity");
        }
        report.AppendLine("Local analytic stellar source refinement, continuous feathering and a 16384-step direct-light reference passed. Refinement changes illumination only; volume/star light partition is unchanged.");
    }
    private static void WorkerPersistence()
    {
        var c=Calibrated();c.scatteringOrders=3;c.cacheToDisk=true;c.localVolumes.Add(new PhysicalLocalVolumeConfig{name="worker local",sizeKpc=Vector3.one,resolution=Vector3.one*16,illuminationResolution=Vector3.one*4,illuminationSteps=32,refineStellarIllumination=true});c.localVolumes.Add(new PhysicalLocalVolumeConfig{name="overlapping patch",positionKpc=new Vector3(.15f,0,0),sizeKpc=Vector3.one*.8f,resolution=Vector3.one*16,illuminationResolution=Vector3.one*4,illuminationSteps=32,refineStellarIllumination=true});c=PhysicalObservation.Prepare(c.Snapshot());var reordered=c.Snapshot();reordered.localVolumes.Reverse();reordered.populations[0].stellarTypes.Reverse();Require(reordered.Snapshot().Key==c.Key&&reordered.Snapshot().StellarKey==c.StellarKey,"Overlapping patch and stellar-bin input order is canonical");Delete(1,c.Key);Delete(2,c.StellarKey);
        using(var f=new PhysicalGalaxyField(c,true))using(var stars=new PhysicalStellarField(c,f,true))
        {
            byte[] physical=File.ReadAllBytes(PhysicalBakeStore.PathFor(1,c.Key)),catalog=File.ReadAllBytes(PhysicalBakeStore.PathFor(2,c.StellarKey));Delete(1,c.Key);Delete(2,c.StellarKey);
            var basis=new PhysicalGalaxyField.SamplingBasis();var requests=new[]{new BackgroundBakeReader.Request(1,c.Key,PhysicalGalaxyField.BakeReader(c,true,basis)),new BackgroundBakeReader.Request(2,c.StellarKey,PhysicalStellarField.CatalogReader(c,basis))};
            int textures=Resources.FindObjectsOfTypeAll<Texture3D>().Length;
            using(var reader=new BackgroundBakeReader(requests,16,true,0,true))
            {
                Wait(()=>reader.IsReady(requests[1]));Require(Resources.FindObjectsOfTypeAll<Texture3D>().Length==textures,"Multi-order worker creates no native textures");
                using(var restored=new PhysicalGalaxyField(c,true))using(var sampled=new PhysicalStellarField(c,restored,true))
                {
                    Same(f.illuminationData,restored.illuminationData);for(int i=0;i<f.localVolumes.Count;i++)Same(f.localVolumes[i].illuminationData,restored.localVolumes[i].illuminationData);Same(stars.partitionData,sampled.partitionData);Require(stars.samples.Length==sampled.samples.Length,"Worker catalog length exact");for(int i=0;i<stars.samples.Length;i++)Require(stars.samples[i].position==sampled.samples[i].position&&stars.samples[i].bandLuminosity==sampled.samples[i].bandLuminosity,"Worker calibrated samples exact");
                }
                Require(reader.GeneratedRestores==2&&reader.PreparedWrites==2&&reader.BufferedBytes==0&&reader.WaitForExit(2000),"Both generated results and private writes consumed safely");
            }
            Bytes(physical,File.ReadAllBytes(PhysicalBakeStore.PathFor(1,c.Key)));Bytes(catalog,File.ReadAllBytes(PhysicalBakeStore.PathFor(2,c.StellarKey)));
            using(var warm=new PhysicalGalaxyField(c,true))Require(warm.loadedFromDisk,"Multi-order radiation restores without recomputation");
        }
        int visits=0;bool cancelled=false;try{PhysicalGalaxyField.BakeReader(c,true).generate(()=>{if(Interlocked.Increment(ref visits)>=200)throw new OperationCanceledException();});}catch(OperationCanceledException){cancelled=true;}Require(cancelled&&visits>=200,"Cancellation remains cooperative during higher-order numeric generation");
        report.AppendLine("Three-order global/local lighting and calibrated template catalogs match synchronous fields, samples and complete cache bytes on overlapping workers; warm restore and ownership checks passed.");
    }
    private static void Same(Color[] a,Color[] b){Require(a.Length==b.Length,"Array length exact");for(int i=0;i<a.Length;i++)Require(a[i].Equals(b[i]),"Array value exact");}
    private static void Bytes(byte[] a,byte[] b){Require(a.Length==b.Length,"Cache size exact");for(int i=0;i<a.Length;i++)Require(a[i]==b[i],"Cache byte exact");}
    private static void Delete(int kind,string key){string path=PhysicalBakeStore.PathFor(kind,key);if(File.Exists(path))File.Delete(path);}
    private static object Invoke(object value,string method){try{return value.GetType().GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(value,null);}catch(TargetInvocationException e){throw e.InnerException;}}
    private static void Wait(Func<bool> condition){var clock=System.Diagnostics.Stopwatch.StartNew();while(!condition()){if(clock.Elapsed.TotalSeconds>90)throw new Exception("Lighting worker timed out");Thread.Sleep(1);}}
    private static void Near(double actual,double expected,double tolerance,string message){Require(!double.IsNaN(actual)&&!double.IsInfinity(actual)&&Math.Abs(actual-expected)<=tolerance,message+" actual="+actual+", expected="+expected);}
    private static void Require(bool value,string message){checks++;if(!value)throw new Exception("Physical lighting check failed: "+message);}
}
#endif
