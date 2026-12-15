#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class PhysicalObservationChecks
{
    private const string Folder="PhysicalObservationVerification";
    private static int checks;
    private static readonly StringBuilder report=new StringBuilder();
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");
            Spectra();Distances();Preparation();Rendered();RedshiftRendered();ExtremeZoom();Examples();
            Require(PhysicalGalaxyCache.Count==0&&PhysicalStellarCache.Count==0,"All observation resources released");
            File.WriteAllText(Folder+"/Observation.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\n"+report+"Production DLL uses KSP assemblies; harness KSP APIs are substitutes.\n");Debug.Log("GALACTICDISK_PHYSICAL_OBSERVATION_PASSED: "+checks);
        }
        catch(Exception error){Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/Failure.txt",error+"\n"+report);Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static void Spectra()
    {
        foreach(double temperature in new[]{100.0,5772,10000000})Near(PhysicalSpectrum.BlackbodyFraction(temperature,0.0000001,1e12),1,2e-7,"Planck integral recovers bolometric power");
        double sun=PhysicalSpectrum.BlackbodyFraction(5772,500,600),reference=0;const int count=32768;double step=100.0/count;
        // Independent direct-wavelength Planck integral with Stefan-Boltzmann normalization.
        for(int i=0;i<count;i++){double lambda=(500+(i+.5)*step)*1e-9,x=.014387768775039337/(lambda*5772);reference+=Math.Pow(.014387768775039337/5772,4)/(Math.Pow(Math.PI,4)/15)/(Math.Pow(lambda,5)*(Math.Exp(x)-1))*step*1e-9;}
        Near(sun,reference,2e-9,"Log-coordinate Planck quadrature matches independent wavelength integral");
        var table=new PhysicalSpectrum{kind=PhysicalSpectrumKind.Tabulated};table.points.Add(new PhysicalSpectralPoint{wavelengthNm=100,relativePerNm=0});table.points.Add(new PhysicalSpectralPoint{wavelengthNm=200,relativePerNm=2});table.points.Add(new PhysicalSpectralPoint{wavelengthNm=300,relativePerNm=0});table=PhysicalSpectrum.Read(table.ToNode());
        Near(table.Fraction(100,200),.5,1e-12,"Tabulated triangular half integral");Near(table.Fraction(150,250),.75,1e-12,"Tabulated interpolation integrated exactly");Near(table.Fraction(1,1000),1,1e-12,"Tabulated template normalization");Near(table.Fraction(400,500),0,0,"Tabulated spectrum has no invented extrapolation");
        var line=new PhysicalSpectrum{kind=PhysicalSpectrumKind.Lines};line.lines.Add(new PhysicalSpectralLine{wavelengthNm=500,sigmaNm=.5f});line=PhysicalSpectrum.Read(line.ToNode());Near(line.Fraction(499.5,500.5),.682689492,2e-7,"Gaussian emission-line band integral");
        var optics=new PhysicalDustOptics();optics.points.Add(new PhysicalDustOpticalPoint{wavelengthNm=100,extinctionPerKpc=1,albedo=.2f,asymmetry=-.2f});optics.points.Add(new PhysicalDustOpticalPoint{wavelengthNm=300,extinctionPerKpc=3,albedo=.8f,asymmetry=.6f});optics=PhysicalDustOptics.Read(optics.ToNode());
        double k,s,g;optics.Average(100,300,out k,out s,out g);Near(k,2,1e-7,"Band-averaged extinction");double sr=0,gr=0;
        for(int i=0;i<count;i++){double t=(i+.5)/count,v=(1+2*t)*(.2+.6*t);sr+=v/count;gr+=v*(-.2+.8*t)/count;}Near(s,sr,1e-7,"Extinction-weighted band albedo integral");Near(g,gr,1e-7,"Scattering-weighted HG moment integral");
        bool invalid=false;try{optics.Average(99,300,out k,out s,out g);}catch(ArgumentException){invalid=true;}Require(invalid,"Dust extrapolation outside supplied spectral coverage is rejected");
        report.AppendLine("Bolometric Planck normalization and independent 32768-step wavelength reference, exact triangular tabulated spectra, Gaussian emission lines and polynomial spectral dust integrals passed.");
    }
    private static void Distances()
    {
        foreach(float z in new[]{.00001f,.1f,1f,3f,10f,30f})foreach(float omega in new[]{0f,1f})
        {
            var o=new PhysicalObservation{distanceMode=PhysicalDistanceMode.FlatLambdaCDM,redshift=z,omegaMatter=omega,gameReferenceDistanceMpc=1000,spectralRendering=true};double da,dl;o.Distances(out da,out dl);
            double exact=299792.458/70*(omega==0?z:2*(1-1/Math.Sqrt(1.0+z)))/(1.0+z);Near(da/exact,1,1e-7,"FLRW matter/vacuum analytic distance");Near(dl/da,Math.Pow(1.0+z,2),1e-8,"Luminosity/angular distance reciprocity");Near(o.RadianceScale,1/Math.Pow(1.0+z,4),1e-12,"Tolman dimming applied once");
            o.input=PhysicalObservationInput.AlreadyObserved;Near(o.RadianceScale,1,0,"Already-observed input is not dimmed again");
        }
        var local=new PhysicalObservation();Near(local.GeometryScale,1,0,"Default geometry is unchanged");Near(local.RadianceScale,1,0,"Default radiance is unchanged");
        var explicitDistances=new PhysicalObservation{distanceMode=PhysicalDistanceMode.Explicit,angularDiameterDistanceMpc=100,luminosityDistanceMpc=400,gameReferenceDistanceMpc=1000};Near(explicitDistances.GeometryScale,10,0,"Independent game/angular distances remap size only");Near(explicitDistances.RadianceScale,1.0/16,0,"Independent luminosity distance controls flux");
        report.AppendLine("Analytic flat matter/vacuum cosmologies through z=30, distance reciprocity, independent size/brightness distances, default identity and already-observed no-double-dimming passed.");
    }
    private static PhysicalGalaxyConfig Small(bool spectral=false)
    {
        var c=new PhysicalGalaxyConfig{resolution=new Vector3(32,32,32),displayExposure=1e10f,rayStepKpc=.01f,haloStepKpc=.04f,maxSteps=2048};
        var p=new PhysicalPopulation{name="light",profile=PhysicalProfile.Gaussian,axesKpc=Vector3.one*.18f,ellipsoidCutoff=3,luminositySolar=1000,sampledLightFraction=1,sampleCount=0,maxSampleLuminositySolar=100000};c.populations.Add(p);
        if(spectral){c.observation=new PhysicalObservation{spectralRendering=true};p.spectrum=new PhysicalSpectrum{bolometricLuminositySolar=1000,temperatureKelvin=5772};}return c;
    }
    private static void Preparation()
    {
        var original=Small();Require(ReferenceEquals(original,PhysicalObservation.Prepare(original)),"No observation uses the original physical path");var identity=original.Snapshot();identity.observation=new PhysicalObservation();Require(identity.Key==original.Key&&identity.StellarKey==original.StellarKey,"Identity observation reuses original caches");
        var c=Small(true).Snapshot();string text=c.Export(0);var prepared=PhysicalObservation.Prepare(c);Require(c.Export(0)==text,"Spectral preparation does not mutate authoring config");
        double total=0;for(int channel=0;channel<3;channel++){double lo,hi;c.observation.Band(c.bandWavelengthNm,channel,out lo,out hi);double expected=1000*c.populations[0].spectrum.Fraction(lo,hi);double actual=prepared.populations[0].luminositySolar*PhysicalSchema.Fractions(prepared.populations[0].bandFractions)[channel];Near(actual,expected,expected*1e-6,"Prepared population has correct observed-filter rest power");total+=actual;}Require(total>0&&total<1000,"Disjoint filters retain bolometric energy budget");
        prepared.populations[0].sampleCount=1024;using(var field=new PhysicalGalaxyField(prepared,true))using(var stars=new PhysicalStellarField(prepared,field,true))
        {
            Vector3 sum=Vector3.zero;foreach(var star in stars.samples)sum+=star.bandLuminosity;Vector3 expected=PhysicalSchema.Fractions(prepared.populations[0].bandFractions)*prepared.populations[0].luminositySolar;
            for(int channel=0;channel<3;channel++)Near(sum[channel]/expected[channel],1,.0001,"Spectral sampled/continuous luminosity partition");
        }
        var shifted=c.Snapshot();shifted.observation.redshift=1;Require(PhysicalObservation.Prepare(shifted).Key!=prepared.Key,"Redshifted spectral power invalidates physical lighting");
        var mixture=Small(true);mixture.populations[0].spectrum.kind=PhysicalSpectrumKind.StellarMixture;mixture.populations[0].sampleCount=8192;
        mixture.populations[0].stellarTypes.Add(new PhysicalStellarType{name="cool",numberWeight=.9f,luminositySolar=.1f,temperatureKelvin=3500});mixture.populations[0].stellarTypes.Add(new PhysicalStellarType{name="hot",numberWeight=.1f,luminositySolar=10,temperatureKelvin=15000});mixture=mixture.Snapshot();var projected=PhysicalObservation.Prepare(mixture);
        Vector3 cool=PhysicalObservation.StellarBands(mixture.populations[0].stellarTypes[0],projected.populations[0],projected),hot=PhysicalObservation.StellarBands(mixture.populations[0].stellarTypes[1],projected.populations[0],projected);
        Require(cool.x+cool.y+cool.z<1&&hot.x+hot.y+hot.z<1,"Stellar spectra retain their captured fraction of bolometric power");
        for(int channel=0;channel<3;channel++)Near(projected.populations[0].luminositySolar*PhysicalSchema.Fractions(projected.populations[0].bandFractions)[channel],1000*(.09*cool[channel]+hot[channel])/1.09,.0001,"Continuous mixture and discrete class spectra share one luminosity model");
        using(var field=new PhysicalGalaxyField(projected,true))using(var stars=new PhysicalStellarField(projected,field,true))
        {
            double coolPower=0;foreach(var star in stars.samples)if(star.type==0)coolPower+=star.bandLuminosity.x+star.bandLuminosity.y+star.bandLuminosity.z;
            double expected=1000*.09*(cool.x+cool.y+cool.z)/1.09;Near(coolPower/expected,1,.04,"Bolometric mixture importance sampling preserves relative class optical luminosities");
        }
        var distances=c.Snapshot();distances.observation.distanceMode=PhysicalDistanceMode.Explicit;distances.observation.angularDiameterDistanceMpc=100;distances.observation.gameReferenceDistanceMpc=100;Require(PhysicalObservation.Prepare(distances).Key==PhysicalObservation.Prepare(c).Key,"Distance-only changes reuse baked coefficients");
        var narrow=Small(true);narrow.bandWavelengthNm=new Vector3(1000,2000,3000);narrow.observation.bandWidthsNm=Vector3.one*4;narrow.populations[0].spectrum=new PhysicalSpectrum{kind=PhysicalSpectrumKind.Lines,bolometricLuminositySolar=1000};narrow.populations[0].spectrum.lines.Add(new PhysicalSpectralLine{wavelengthNm=500,sigmaNm=.5f});
        var absent=PhysicalObservation.Prepare(narrow.Snapshot());Near(absent.populations[0].luminositySolar,0,0,"Out-of-band line contributes no invented light");
        narrow.observation.redshift=1;var present=PhysicalObservation.Prepare(narrow.Snapshot());Near(present.populations[0].luminositySolar,954.499736,.002,"Redshift moves the emission line into the observer filter with correct captured power");Require(present.populations[0].bandFractions.y==0&&present.populations[0].bandFractions.z==0,"Line colors follow observed filters");
        var body=new GameObject("ObservationTest").AddComponent<CelestialBody>();body.scaledBody=body.gameObject;FlightGlobals.Bodies.Add(body);var ui=new GalacticDiskToolbar();string exported=(string)Invoke(ui,"GenerateConfigText",Config(c),"ObservationTest");var parsed=ConfigEditor.Read(exported);
        Require(parsed.IsValid&&parsed.config.physical.Export()==c.Export(),"Observation and spectra survive config editor export/read");Require(!ConfigEditor.Read(exported.Replace("redshift = 0","redshift = NaN")).IsValid,"Nonfinite observation is diagnosed");Require(!ConfigEditor.Read(exported.Replace("input = Intrinsic","input = AlreadyObserved")).IsValid,"Already-observed spectra cannot be redshifted again");
        FlightGlobals.Bodies.Remove(body);UnityEngine.Object.DestroyImmediate(body.gameObject);
        report.AppendLine("No-mutation projection, exact per-band source power, bolometric budget, sampled-light partition, spectral/cache invalidation and nested config diagnostics passed.");
    }
    private static GalaxyConfig Config(PhysicalGalaxyConfig c){var cfg=new GalaxyConfig{planet="ObservationTest",physical=c,renderMode=DiskRenderMode.Volumetric,galaxyRadius=1,objectScale=1,renderScale=1,starCount=0,enableDistantDots=false};cfg.volume.rendererVersion=3;return cfg;}
    private static Vector3 Flux(Color[] pixels,Camera camera,out double moment)
    {
        const int size=192;double[] sum=new double[3];double weight=0,variance=0;double px=camera.projectionMatrix.m00,py=camera.projectionMatrix.m11;
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            var c=pixels[x+size*y];if(QualitySettings.activeColorSpace==ColorSpace.Gamma)c=c.linear;
            double tx=(2*(x+.5)/size-1)/px,ty=(2*(y+.5)/size-1)/py,omega=4/(px*py*size*size*Math.Pow(1+tx*tx+ty*ty,1.5));for(int channel=0;channel<3;channel++)sum[channel]+=c[channel]*omega;
            weight+=c.r;variance+=c.r*((x+.5-size*.5)*(x+.5-size*.5)+(y+.5-size*.5)*(y+.5-size*.5));
        }
        moment=variance/weight;return new Vector3((float)sum[0],(float)sum[1],(float)sum[2])/(float)(PhysicalGalaxyModel.RadianceToSI*1e10);
    }
    private static void Rendered()
    {
        HighLogic.LoadedScene=GameScenes.TRACKSTATION;var source=Small();source.observation=new PhysicalObservation{distanceMode=PhysicalDistanceMode.Explicit,angularDiameterDistanceMpc=.020f,luminosityDistanceMpc=.020f,gameReferenceDistanceMpc=.020f};source=source.Snapshot();
        var retained=PhysicalGalaxyCache.Acquire(source);var root=new GameObject("Observation photometry"){layer=10};var camera=new GameObject("Observation camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;camera.aspect=1;camera.fieldOfView=25;camera.nearClipPlane=1;camera.farClipPlane=1e25f;camera.allowHDR=true;
        float physicalScale=(float)(PhysicalGalaxyModel.KpcMetres/6000);camera.transform.position=new Vector3(0,0,-20)*physicalScale;
        foreach(float sampled in new[]{0f,.5f,1f})
        {
            var a=source.Snapshot();a.populations[0].sampleCount=sampled==0?0:1024;a.populations[0].sampledLightFraction=sampled;GalacticDiskGenerator.RegenerateDisk(root,Config(a));root.GetComponent<GalacticDiskObject>().LateUpdate();var r=root.GetComponent<GalacticDiskObject>().physical;Require(ReferenceEquals(retained.field,r.Field),"Observation shares physical field across sample/distance settings");
            double momentA,momentB;Vector3 first=Flux(PhysicalRendererChecks.Capture(camera,192,192),camera,out momentA);
            var b=a.Snapshot();b.observation.angularDiameterDistanceMpc=.040f;b.observation.luminosityDistanceMpc=.080f;GalacticDiskGenerator.RegenerateDisk(root,Config(b));root.GetComponent<GalacticDiskObject>().LateUpdate();r=root.GetComponent<GalacticDiskObject>().physical;
            Vector3 second=Flux(PhysicalRendererChecks.Capture(camera,192,192),camera,out momentB);for(int channel=0;channel<3;channel++)Near(second[channel]/first[channel],1.0/16,.003,"Rendered flux follows luminosity distance, mix="+sampled);
            Near(r.WorldScale/physicalScale,.5,1e-6,"Rendered physical size follows angular distance");if(sampled==0)Near(momentB/momentA,.25,.03,"Image angular-area moment follows angular distance squared");
            b.observation.input=PhysicalObservationInput.AlreadyObserved;GalacticDiskGenerator.RegenerateDisk(root,Config(b));root.GetComponent<GalacticDiskObject>().LateUpdate();Vector3 observed=Flux(PhysicalRendererChecks.Capture(camera,192,192),camera,out momentB);for(int channel=0;channel<3;channel++)Near(observed[channel]/second[channel],4,.04,"Already-observed image skips additional dimming (1% Gamma-workflow tolerance)");
            report.AppendLine("Sampled fraction "+sampled+": F(new)/F(old)="+(second.x/first.x).ToString("G7")+", angular moment ratio="+(momentB/momentA).ToString("G7")+", observed/intrinsic="+(observed.x/second.x).ToString("G7"));
        }
        root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);PhysicalGalaxyCache.Release(retained);
        report.AppendLine("Real GPU perspective photometry: 0/50/100% stellar mixtures obey independent angular-size and luminosity distances; already-observed mode avoids additional dimming; camera images remain finite. Shared HDR composite applies the factor once to volume and stars.");
    }
    private static void RedshiftRendered()
    {
        var source=Small(true);source.populations[0].spectrum=new PhysicalSpectrum{kind=PhysicalSpectrumKind.Tabulated,bolometricLuminositySolar=1000};source.populations[0].spectrum.points.Add(new PhysicalSpectralPoint{wavelengthNm=100,relativePerNm=1});source.populations[0].spectrum.points.Add(new PhysicalSpectralPoint{wavelengthNm=2000,relativePerNm=1});
        var root=new GameObject("Spectral redshift photometry"){layer=10};var camera=new GameObject("Redshift camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;camera.aspect=1;camera.fieldOfView=25;camera.nearClipPlane=1;camera.farClipPlane=1e25f;camera.allowHDR=true;camera.transform.position=new Vector3(0,0,-20)*(float)(PhysicalGalaxyModel.KpcMetres/6000);
        foreach(float mix in new[]{0f,.5f,1f})
        {
            source.populations[0].sampleCount=mix==0?0:1024;source.populations[0].sampledLightFraction=mix;source.observation.redshift=0;GalacticDiskGenerator.RegenerateDisk(root,Config(source));root.GetComponent<GalacticDiskObject>().LateUpdate();double moment;Vector3 rest=Flux(PhysicalRendererChecks.Capture(camera,192,192),camera,out moment);
            source.observation.redshift=1;GalacticDiskGenerator.RegenerateDisk(root,Config(source));root.GetComponent<GalacticDiskObject>().LateUpdate();Vector3 shifted=Flux(PhysicalRendererChecks.Capture(camera,192,192),camera,out moment);
            for(int channel=0;channel<3;channel++)Near(shifted[channel]/rest[channel],1.0/32,.0006,"Flat L_lambda fixed-band flux includes redshifted bandwidth and (1+z)^-4, mix="+mix);
        }
        root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);
        report.AppendLine("Actual GPU spectral K-correction: flat L_lambda at z=1 yields 1/32 observed fixed-band flux at fixed angular distance, for 0/50/100% stellar mixtures (2% tolerance including Gamma readback).");
    }
    private static void ExtremeZoom()
    {
        var c=Small();c.observation=new PhysicalObservation{exactSrgbConversion=true,boundedRayCoordinates=true};var root=new GameObject("Bounded ray test"){layer=10};GalacticDiskGenerator.RegenerateDisk(root,Config(c));root.GetComponent<GalacticDiskObject>().LateUpdate();
        var camera=new GameObject("Astronomical zoom camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;camera.aspect=1;camera.nearClipPlane=1;camera.farClipPlane=1e30f;camera.allowHDR=true;
        Color[] first=null;float scale=(float)(PhysicalGalaxyModel.KpcMetres/6000);
        foreach(float distance in new[]{1048576f,67108864f})
        {
            camera.transform.position=new Vector3(0,0,-distance)*scale;var p=Matrix4x4.Perspective(25,1,1,1e30f);p.m00*=distance/20;p.m11*=distance/20;camera.projectionMatrix=p;
            var pixels=PhysicalRendererChecks.Capture(camera,192,192);double total=0,error=0;for(int i=0;i<pixels.Length;i++){var value=QualitySettings.activeColorSpace==ColorSpace.Gamma?pixels[i].linear:pixels[i];total+=value.r;if(first!=null){var reference=QualitySettings.activeColorSpace==ColorSpace.Gamma?first[i].linear:first[i];error+=Math.Abs(reference.r-value.r);}}
            Require(total>0.001,"Diffuse source remains visible under extreme astronomical magnification");if(first!=null)Require(error/total<.005,"Bounded volume view is stable when distance and magnification increase 64x");first=pixels;
        }
        root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);
        report.AppendLine("Real GPU astronomical zoom: diffuse image remains finite/nonzero and within .5% integrated absolute difference at 2^20 and 2^26 kpc with matching angular framing. Rays sample bounded source coordinates, avoiding camera-plus-entry cancellation.");
    }
    private static void Examples()
    {
        var previous=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV3LocalISM.txt")).GetNode("GalacticDiskDefinition"));var spectral=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV3Spectral.txt")).GetNode("GalacticDiskDefinition"));var prepared=PhysicalObservation.Prepare(spectral.physical);
        foreach(var population in previous.physical.populations){var current=prepared.populations.Find(p=>p.name==population.name);Near(current.luminositySolar/population.luminositySolar,1,2e-6,"New example retains each population's previous total optical luminosity");}
        var compact=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("CompactHostV3.txt")).GetNode("GalacticDiskDefinition"));Require(compact.physical.arms.Count==0&&compact.physical.observation.presentation==PhysicalPresentation.InfraredFalseColor,"Compact high-redshift example needs no mature spiral");PhysicalObservation.Prepare(compact.physical);
        report.AppendLine("Both complete examples parse; spectral Milky Way retains prior per-population total optical budgets and the compact z6 host remains independently specified.");
    }
    public static void CompactPreview()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.TRACKSTATION;
            var cfg=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("CompactHostV3.txt")).GetNode("GalacticDiskDefinition"));var root=new GameObject("Compact host preview"){layer=10};GalacticDiskGenerator.RegenerateDisk(root,cfg);root.GetComponent<GalacticDiskObject>().LateUpdate();var r=root.GetComponent<GalacticDiskObject>().physical;
            var camera=new GameObject("Compact host observer").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.aspect=1.5f;camera.nearClipPlane=1;camera.farClipPlane=1e30f;camera.allowHDR=true;
            float gameKpc=cfg.physical.observation.gameReferenceDistanceMpc*1000,baseScale=(float)(PhysicalGalaxyModel.KpcMetres/6000);camera.transform.position=new Vector3(0,0,-gameKpc)*baseScale;
            var projection=Matrix4x4.Perspective(50,1.5f,1,1e30f);float magnification=gameKpc*baseScale/r.WorldScale/5;projection.m00*=magnification;projection.m11*=magnification;camera.projectionMatrix=projection;
            var timer=System.Diagnostics.Stopwatch.StartNew();var pixels=PhysicalRendererChecks.Capture(camera,384,256);timer.Stop();PhysicalRendererChecks.Save(pixels,384,256,"CompactHost-FalseColor",Folder);double total=0;foreach(var pixel in pixels)total+=pixel.r+pixel.g+pixel.b;Require(total>0,"Cosmological compact host remains visible with extreme magnification");
            double da,dl;cfg.physical.observation.Distances(out da,out dl);File.WriteAllText(Folder+"/Compact.txt","PASS - hypothetical compact z6 host, infrared false color; no claimed measured morphology.\nDA="+da.ToString("G9")+" Mpc; DL="+dl.ToString("G9")+" Mpc; radiance factor="+cfg.physical.observation.RadianceScale.ToString("G9")+".\nBuild="+r.Field.buildSeconds.ToString("F2")+" s; textures="+(r.Field.TextureBytes/1048576.0).ToString("F1")+" MiB; capture/readback="+timer.Elapsed.TotalMilliseconds.ToString("F1")+" ms; not live KSP FPS.\nObserver game distance 10000 Mpc; actual projection magnification="+magnification.ToString("G9")+". Exposure=200000, 384x256, FOV50/magnification.\n");
            root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);Debug.Log("GALACTICDISK_COMPACT_HOST_PASSED");
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static object Invoke(object target,string name,params object[] args){return target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).Invoke(target,args);}
    private static void Near(double actual,double expected,double tolerance,string label){Require(Math.Abs(actual-expected)<=tolerance,label+" actual="+actual.ToString("G9",CultureInfo.InvariantCulture)+" expected="+expected.ToString("G9",CultureInfo.InvariantCulture));}
    private static void Require(bool ok,string label){checks++;if(!ok)throw new InvalidOperationException("Observation check failed: "+label);}
}
#endif
