#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class PhysicalRendererChecks
{
    private static int checks;
    private static readonly StringBuilder report=new StringBuilder();
    private const string Folder="PhysicalVerification";
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.TRACKSTATION;
            report.AppendLine("Device: "+SystemInfo.graphicsDeviceName+"; "+SystemInfo.graphicsDeviceVersion+"; CPU "+SystemInfo.processorType+"; color space "+QualitySettings.activeColorSpace+".");
            Analytic();Geometry();NormalizationAndCache();RenderSlab();MilkyWay();
            Require(PhysicalGalaxyCache.Count==0,"All physical field ownership released");
            File.WriteAllText(Folder+"/Physical.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\n"+report+
                "KSP API substitutes; production DLL built against installed KSP assemblies. Live KSP/camera-stack validation is still required.\n");
            Debug.Log("GALACTICDISK_PHYSICAL_PASSED; "+checks+" checks");
        }
        catch(Exception error){File.WriteAllText(Folder+"/Failure.txt",error+"\n"+report);Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static void Convergence()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.TRACKSTATION;
            var cfg=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV3.txt")).GetNode("GalacticDiskDefinition"));cfg.physical.frameReferenceBody="";cfg.rotationX=cfg.rotationY=cfg.rotationZ=0;
            cfg.physical.rayStepKpc=0.015f;cfg.physical.haloStepKpc=0.1f;cfg.physical.maxSteps=4096;cfg.physical.maxOpticalDepthStep=0.025f;
            var root=new GameObject("Resolution comparison"){layer=10};GalacticDiskGenerator.RegenerateDisk(root,cfg);root.GetComponent<GalacticDiskObject>().LateUpdate();
            var camera=Camera();float scale=root.GetComponent<GalacticDiskObject>().physical.WorldScale;
            string[] names={"FaceOn","Oblique","EdgeOn","SolInward","SolOutward"};
            Vector3[] eye={new Vector3(0,52,0),new Vector3(-25,28,-39),new Vector3(0,1.5f,-52),new Vector3(8.276f,0.0208f,0),new Vector3(8.276f,0.0208f,0)};
            Vector3[] target={Vector3.zero,Vector3.zero,Vector3.zero,Vector3.zero,new Vector3(16.552f,0.0208f,0)};
            var baseline=new Color[5][];
            for(int i=0;i<5;i++){camera.transform.position=eye[i]*scale;camera.transform.LookAt(target[i]*scale,i==0?Vector3.forward:Vector3.up);baseline[i]=Capture(camera,384,256);}
            cfg=cfg.Copy();cfg.physical.resolution=new Vector3(256,192,256);cfg.physical.illuminationResolution=new Vector3(32,28,32);cfg.physical.illuminationDirections=24;cfg.physical.illuminationSteps=256;
            GalacticDiskGenerator.RegenerateDisk(root,cfg);root.GetComponent<GalacticDiskObject>().LateUpdate();var field=root.GetComponent<GalacticDiskObject>().physical.Field;
            var result=new StringBuilder("PASS - finite higher-quality model comparison; NOT a claim of converged transport.\n");
            result.AppendLine("Reference grid 256x192x256, illumination 32x28x32 / 24 directions / 256 steps. Both models use .015 kpc ray steps and a 4096 budget, fixed exposure 200000 and no tone mapping.");
            result.AppendLine("Reference build "+field.buildSeconds.ToString("F2",CultureInfo.InvariantCulture)+" s, textures "+(field.TextureBytes/1048576.0).ToString("F1",CultureInfo.InvariantCulture)+" MiB. Same procedural parameters; density filtering and luminosity normalization rerun at new resolution.");
            for(int i=0;i<5;i++)
            {
                camera.transform.position=eye[i]*scale;camera.transform.LookAt(target[i]*scale,i==0?Vector3.forward:Vector3.up);var reference=Capture(camera,384,256,"FineGrid-"+names[i]);
                double error=LinearDifference(baseline[i],reference)/Math.Max(1e-15,LinearMean(reference));
                Require(Finite((float)error),"Finite spatial/illumination convergence result");
                result.AppendLine(names[i]+": normalized mean LINEAR RGB difference = "+(100*error).ToString("F3",CultureInfo.InvariantCulture)+"%.");
            }
            result.AppendLine("This raises grid and illumination quality together. Differences include spatial reconstruction, filtered dust and angular-illumination error. It is not an independent Monte Carlo solution. Large differences indicate the preset is not spatially/illumination converged, even when ray-step convergence is good.");
            Remove(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);Require(PhysicalGalaxyCache.Count==0,"Reference textures released");
            File.WriteAllText(Folder+"/Convergence.txt",result.ToString());Debug.Log("GALACTICDISK_PHYSICAL_CONVERGENCE_PASSED");
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static void Analytic()
    {
        foreach(double opacity in new[]{0.0,1e-12,1e-5,0.1,1.0,100.0})
        {
            double exact=opacity==0?3:(1-Math.Exp(-opacity*3))/opacity;
            if(opacity<1e-8)exact=3*(1-opacity*1.5);
            Require(Math.Abs(PhysicalTransfer.Integral(opacity,3)-exact)<1e-10,"Stable analytic slab integral "+opacity);
            foreach(int steps in new[]{1,7,63,511})
            {
                Vector3 light=Vector3.zero,t=Vector3.one;
                for(int i=0;i<steps;i++)PhysicalTransfer.Segment(ref light,ref t,Vector3.one*2,Vector3.one*(float)opacity,3f/steps);
                Require(Math.Abs(light.x-2*exact)<Math.Max(1e-5,2*exact*4e-5),"Step-independent homogeneous light");
                Require(Math.Abs(t.x-Math.Exp(-opacity*3))<4e-5,"Beer-Lambert transmission");
            }
        }
        // Nonconstant emitter has an independent closed form integral.
        double expected=2*(1-4*Math.Exp(-3));double previous=double.MaxValue;
        foreach(int n in new[]{8,32,128,512})
        {
            double sum=0,ds=3.0/n;for(int i=0;i<n;i++){double x=(i+0.5)*ds;sum+=2*x*Math.Exp(-x)*ds;}
            double error=Math.Abs(sum-expected);Require(error<previous,"Nonuniform midpoint integration converges");previous=error;
        }
        foreach(var vertical in new[]{PhysicalVertical.Exponential,PhysicalVertical.SechSquared,PhysicalVertical.Gaussian})
        {
            double sum=0;int n=20000;for(int i=0;i<n;i++)sum+=PhysicalShape.Vertical(-12+24f*(i+0.5f)/n,vertical)*24/n;
            double normalization=vertical==PhysicalVertical.Gaussian?Math.Sqrt(2*Math.PI):2;
            Require(Math.Abs(sum/normalization-1)<0.0001,"Vertical convention normalizes: "+vertical);
        }
        foreach(double g in new[]{0.0,0.45,0.8})
        {
            double sum=0;int n=100000;for(int i=0;i<n;i++)sum+=PhysicalTransfer.Phase(g,-1+2.0*(i+0.5)/n)*4*Math.PI/n;
            Require(Math.Abs(sum-1)<1e-6,"HG phase normalization");
        }
        report.AppendLine("Analytic zero/thin/thick absorption, homogeneous step invariance, nonuniform-emission convergence, vertical integrals and HG normalization passed.");
        Require((PhysicalSchema.Fractions(Vector3.one*1e38f)-Vector3.one/3).magnitude<1e-6f,"Large finite band weights normalize without overflow");
    }
    private static PhysicalGalaxyConfig Small()
    {
        var c=new PhysicalGalaxyConfig{resolution=new Vector3(32,32,32),displayExposure=200000};
        c.populations.Add(new PhysicalPopulation{name="disk",luminositySolar=1e8f,outerRadiusKpc=6,radialScaleKpc=2,scaleHeightKpc=0.2f});return c;
    }
    private static void Geometry()
    {
        var c=Small();var p=c.populations[0];p.warpOnsetKpc=2;p.warpReferenceRadiusKpc=6;p.warpAmplitudeKpc=1;p.warpPhaseDegrees=0;p.flareOnsetKpc=2;p.flareRatePerKpc=0.4f;
        p.rotationDegrees=new Vector3(25,30,12);p.positionKpc=new Vector3(3,-2,1);
        var model=new PhysicalGalaxyModel(c);var shape=model.stars[0];var matrix=Matrix4x4.TRS(p.positionKpc,p.Rotation,Vector3.one);
        Require(Mathf.Abs(p.Midplane(5,Mathf.PI/2))>0.5f,"Actual azimuth-dependent warp");
        Require(p.Height(5)>2*p.Height(1),"Actual population flare");
        for(int i=0;i<200;i++)
        {
            float phi=i*2.39996323f,r=5.9f;Vector3 local=new Vector3(r*Mathf.Cos(phi),p.Midplane(r,phi),r*Mathf.Sin(phi));
            Vector3 world=matrix.MultiplyPoint3x4(local);Require(shape.bounds.Contains(world),"Warped oriented midplane inside bounds");
            Require(shape.Stellar(world)>shape.Stellar(world+matrix.MultiplyVector(Vector3.up)*p.Height(r)*3),"Emission follows warped midplane");
        }
        var a=new PhysicalArm{name="shared",kind=PhysicalArmKind.Spline,widthKpc=0.2f};a.knots.Add(new Vector3(1,0,0));a.knots.Add(new Vector3(3,0.1f,0));a.knots.Add(new Vector3(5,0.2f,1));
        var s=Small();s.arms.Add(a);s.populations[0].arms="shared";s.populations[0].interarmFraction=0;
        s.dust.Add(new PhysicalDust{name="dust",arms="shared",interarmFraction=0,outerRadiusKpc=6,referenceRadiusKpc=3,structureStrength=0});
        var shared=new PhysicalGalaxyModel(s);Require(ReferenceEquals(shared.stars[0].arms,shared.dust[0].arms),"Stellar and dust arm definitions share one field");
        Require(shared.stars[0].arms.Sample(3,0).x>shared.stars[0].arms.Sample(3,2).x,"Spline centerline enhancement");
        var ring=new PhysicalArm{name="arc",kind=PhysicalArmKind.Ring,referenceRadiusKpc=3,startAngleDegrees=0,endAngleDegrees=90,widthKpc=0.15f};
        var af=new PhysicalArmField(new List<PhysicalArm>{ring},6,256);Require(af.Sample(2.12f,2.12f).x>af.Sample(-2.12f,-2.12f).x+0.1f,"Individual ring arcs have angular extents");
        var dust=new PhysicalDust{name="cavity",outerRadiusKpc=6,structureStrength=0};dust.cavities.Add(new PhysicalCavity{positionKpc=new Vector3(2,0,0),axesKpc=Vector3.one*0.5f,remainingFraction=0.05f});
        var with=new PhysicalShape(dust,null);float cut=with.Dust(new Vector3(2,0,0),0.01f);dust.cavities.Clear();var without=new PhysicalShape(dust,null);
        Require(Mathf.Abs(cut/without.Dust(new Vector3(2,0,0),0.01f)-0.05f)<1e-5,"Positioned cavity removes only dust");
        report.AppendLine("Warp/flare, oriented conservative bounds, shared spline arms, ring arcs and positioned dust cavities passed.");
    }
    private static double Luminosity(PhysicalGalaxyField f)
    {
        double sum=0;for(int z=0;z<f.grid.nz;z++)for(int y=0;y<f.grid.ny;y++)for(int x=0;x<f.grid.nx;x++)
        {var e=f.emissionData[x+f.grid.nx*(y+f.grid.ny*z)];sum+=(e.r+e.g+e.b)*(double)f.grid.dx*f.grid.dz*f.grid.dy[y]*4*Math.PI;}return sum;
    }
    private static void NormalizationAndCache()
    {
        var c=Small();double[] luminosity=new double[2];Vector3[] ray=new Vector3[2];
        for(int i=0;i<2;i++)
        {
            c.resolution=Vector3.one*(i==0?32:64);
            using(var field=new PhysicalGalaxyField(c,true))
            {
                luminosity[i]=Luminosity(field);Require(Math.Abs(luminosity[i]/1e8-1)<1e-5,"Rasterized total luminosity independent of resolution");
                Vector3 t;ray[i]=field.Integrate(new Vector3(2,10,0),Vector3.down,0.01f,out t);Require(t==Vector3.one,"Stellar emission has no self-extinction");
            }
        }
        Require(Math.Abs(ray[0].x/ray[1].x-1)<0.05,"Local surface brightness converges under resolution doubling");
        c=Small();var a=PhysicalGalaxyCache.Acquire(c);var display=c.Snapshot();display.displayExposure*=2;display.rayStepKpc*=0.5f;
        var b=PhysicalGalaxyCache.Acquire(display);Require(ReferenceEquals(a.field,b.field),"Exposure and integration changes reuse physical cache");
        var different=c.Snapshot();different.populations[0].warpAmplitudeKpc=1;Require(different.Key!=c.Key,"Warp invalidates physical cache");
        different=c.Snapshot();different.populations[0].luminositySolar*=2;Require(different.Key!=c.Key,"Luminosity invalidates physical cache");
        different=c.Snapshot();different.illuminationTerminationTransmission*=2;Require(different.Key!=c.Key,"Illumination bake termination invalidates physical cache");
        different=c.Snapshot();different.terminationTransmission*=2;Require(different.Key==c.Key,"Camera ray termination reuses physical cache");
        c.populations.Add(new PhysicalPopulation{name="other",luminositySolar=2e7f});var ordered=c.Snapshot();c.populations.Reverse();
        Require(c.Snapshot().Key==ordered.Key,"Component order has canonical cache identity");
        using(var first=new PhysicalGalaxyField(ordered,true))using(var second=new PhysicalGalaxyField(c.Snapshot(),true))
        {
            bool equal=first.emissionData.Length==second.emissionData.Length;
            for(int i=0;equal&&i<first.emissionData.Length;i++)equal=first.emissionData[i]==second.emissionData[i];
            Require(equal,"Reordered populations produce identical physical emissivity voxels");
        }
        PhysicalGalaxyCache.Release(a);Require(b.field.emission!=null,"Shared owner retains textures");PhysicalGalaxyCache.Release(b);
        // Config editing must retain nested components, including save/load and errors.
        var body=new GameObject("PhysicalTest").AddComponent<CelestialBody>();body.scaledBody=body.gameObject;FlightGlobals.Bodies.Add(body);
        var cfg=Config(c);var ui=new GalacticDiskToolbar();Invoke(ui,"PopulateFieldsFromConfig",cfg);
        string text=(string)Invoke(ui,"GenerateConfigText",cfg,"PhysicalTest");var parsed=ConfigEditor.Read(text);
        Require(parsed.IsValid,"Nested physical model parses in config editor: "+string.Join(";",parsed.errors.ToArray()));
        Require(parsed.config.physical.Key==cfg.physical.Snapshot().Key,"Editor export retains all physical settings");
        Require(!ConfigEditor.Read(text.Replace("radialScaleKpc = 2.6","radialScaleKpc = NaN")).IsValid,"Nonfinite nested values diagnosed");
        Require(!ConfigEditor.Read(text.Replace("radialScaleKpc = 2.6","radialScaleTypo = 2.6")).IsValid,"Unknown physical fields diagnosed");
        var duplicate=Small().ToNode();duplicate.AddValue("displayExposure",1);bool rejected=false;try{PhysicalGalaxyConfig.Read(duplicate);}catch(ArgumentException){rejected=true;}Require(rejected,"Duplicate physical fields diagnosed");
        FlightGlobals.Bodies.Remove(body);UnityEngine.Object.DestroyImmediate(body.gameObject);
        report.AppendLine("Luminosities at 32^3 / 64^3: "+luminosity[0].ToString("R",CultureInfo.InvariantCulture)+" / "+luminosity[1].ToString("R",CultureInfo.InvariantCulture)+" Lsun. Cache ownership/invalidation and nested editor roundtrip passed.");
    }
    private static GalaxyConfig Config(PhysicalGalaxyConfig c){var cfg=new GalaxyConfig{planet="PhysicalTest",physical=c,renderMode=DiskRenderMode.Volumetric,starCount=0,objectScale=1,renderScale=1,enableDistantDots=false};cfg.volume.rendererVersion=3;return cfg;}
    private static Camera Camera()
    {
        var camera=new GameObject("Physical camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
        camera.farClipPlane=1e20f;camera.nearClipPlane=1;camera.fieldOfView=50;camera.allowHDR=true;return camera;
    }
    internal static Color[] Capture(Camera camera,int w,int h,string filename=null)
    {
        var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);var previous=RenderTexture.active;
        var image=new Texture2D(w,h,TextureFormat.RGBAFloat,false,true);
        try
        {
            camera.targetTexture=target;
            foreach(var r in UnityEngine.Object.FindObjectsOfType<PhysicalDiskRenderer>())Invoke(r,"PrepareCamera",camera);
            foreach(var r in UnityEngine.Object.FindObjectsOfType<VolumetricDiskRenderer>())Invoke(r,"PrepareCamera",camera);
            foreach(var r in UnityEngine.Object.FindObjectsOfType<StableParticleRenderer>())Invoke(r,"PrepareCamera",camera);
            camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,w,h),0,0);image.Apply();var pixels=image.GetPixels();
            bool finite=true;for(int i=0;i<pixels.Length;i++)finite&=Finite(pixels[i].r)&&Finite(pixels[i].g)&&Finite(pixels[i].b);
            Require(finite,"Finite HDR image");
            if(filename!=null)
            {
                Save(pixels,w,h,filename);
            }
            return pixels;
        }
        finally{camera.targetTexture=null;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.DestroyImmediate(image);}
    }
    internal static void Save(Color[] pixels,int w,int h,string filename,string outputFolder=Folder)
    {
        var display=new Texture2D(w,h,TextureFormat.RGB24,false);var hdr=new Texture2D(w,h,TextureFormat.RGBAFloat,false,true);
        var mapped=new Color[pixels.Length];var linear=new Color[pixels.Length];
        for(int i=0;i<pixels.Length;i++){var p=pixels[i];mapped[i]=QualitySettings.activeColorSpace==ColorSpace.Linear?p.gamma:p;linear[i]=QualitySettings.activeColorSpace==ColorSpace.Gamma?p.linear:p;}
        display.SetPixels(mapped);display.Apply();File.WriteAllBytes(outputFolder+"/"+filename+".png",display.EncodeToPNG());
        hdr.SetPixels(linear);hdr.Apply();File.WriteAllBytes(outputFolder+"/"+filename+".exr",hdr.EncodeToEXR(Texture2D.EXRFlags.OutputAsFloat|Texture2D.EXRFlags.CompressZIP));
        UnityEngine.Object.DestroyImmediate(display);UnityEngine.Object.DestroyImmediate(hdr);
    }
    private static void RenderSlab()
    {
        var c=Small();c.populations.Clear();c.populations.Add(new PhysicalPopulation{name="slab",profile=PhysicalProfile.Gaussian,axesKpc=Vector3.one,ellipsoidCutoff=1,luminositySolar=1});
        c.displayExposure=1e11f;c.rayStepKpc=0.03f;c.haloStepKpc=0.03f;c.cacheMainMenuFrames=false;
        HighLogic.LoadedScene=GameScenes.MAINMENU;
        var slabConfig=Config(c);slabConfig.galaxyRadius=1;
        var root=new GameObject("Physical slab"){layer=10};GalacticDiskGenerator.RegenerateDisk(root,slabConfig);root.GetComponent<GalacticDiskObject>().LateUpdate();
        var renderer=root.GetComponent<GalacticDiskObject>().physical;var material=(Material)typeof(PhysicalDiskRenderer).GetField("volume",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(renderer);
        var camera=Camera();camera.nearClipPlane=0.1f;camera.farClipPlane=100;float scale=renderer.WorldScale;camera.transform.position=new Vector3(0,0,-5)*scale;camera.transform.rotation=Quaternion.identity;
        camera.orthographic=true;camera.orthographicSize=0.01f*scale;var textures=new List<Texture3D>();
        foreach(float k in new[]{0f,0.0000001f,0.3f,8f})
        {
            Vector3 e=new Vector3(1,1.5f,2),opacity=new Vector3(k,k*1.3f,k*1.7f);
            foreach(string name in new[]{"_PhysicalEmission","_PhysicalExtinction"})
            {
                Vector3 value=name=="_PhysicalEmission"?e:opacity;var t=new Texture3D(2,2,2,TextureFormat.RGBAFloat,false){wrapMode=TextureWrapMode.Clamp};var values=new Color[8];for(int i=0;i<8;i++)values[i]=new Color(value.x,value.y,value.z,0);t.SetPixels(values);t.Apply();textures.Add(t);material.SetTexture(name,t);
            }
            var rendered=Capture(camera,8,8)[4+8*4];
            for(int channel=0;channel<3;channel++)
            {
                double expected=e[channel]*PhysicalTransfer.Integral(opacity[channel],2)*PhysicalGalaxyModel.RadianceToSI*c.displayExposure;
                float actual=QualitySettings.activeColorSpace==ColorSpace.Gamma?Mathf.GammaToLinearSpace(rendered[channel]):rendered[channel];
                Require(Math.Abs(actual-expected)<Math.Max(0.002,expected*0.025),"GPU analytic slab channel "+channel+" k="+k+" actual="+actual+" expected="+expected);
            }
        }
        // Correct colored foreground attenuation of a nonblack scene background.
        camera.backgroundColor=new Color(0.4f,0.5f,0.6f);var dark=new Texture3D(2,2,2,TextureFormat.RGBAFloat,false);dark.SetPixels(new Color[8]);dark.Apply();textures.Add(dark);material.SetTexture("_PhysicalEmission",dark);
        var attenuated=Capture(camera,8,8)[36];Require(attenuated.r<0.01f&&attenuated.b<0.01f,"Foreground optically thick dust attenuates background");
        var gray=new Texture3D(2,2,2,TextureFormat.RGBAFloat,false);var grayPixels=new Color[8];for(int i=0;i<8;i++)grayPixels[i]=new Color(0.2f,0.4f,0.8f,0);gray.SetPixels(grayPixels);gray.Apply();textures.Add(gray);material.SetTexture("_PhysicalExtinction",gray);
        var colored=Capture(camera,8,8)[36];
        for(int channel=0;channel<3;channel++)
        {
            double source=camera.backgroundColor[channel];if(QualitySettings.activeColorSpace==ColorSpace.Gamma)source=Mathf.GammaToLinearSpace((float)source);
            double expected=source*Math.Exp(-grayPixels[0][channel]*2);float actual=QualitySettings.activeColorSpace==ColorSpace.Gamma?Mathf.GammaToLinearSpace(colored[channel]):colored[channel];
            Require(Math.Abs(expected-actual)<0.004,"Colored background extinction channel "+channel);
        }
        // Extinction-only coverage in transparent captures, with additive light alpha-free.
        camera.backgroundColor=Color.clear;var coverage=Capture(camera,8,8)[36];
        double expectedAlpha=1-(0.2126*Math.Exp(-0.4)+0.7152*Math.Exp(-0.8)+0.0722*Math.Exp(-1.6));Require(Math.Abs(coverage.a-expectedAlpha)<0.002,"Transparent captures preserve absorption coverage");
        root.transform.position=Vector3.right*(5*scale);camera.transform.position=Vector3.zero;camera.transform.rotation=Quaternion.identity;
        camera.worldToCameraMatrix=Matrix4x4.Scale(new Vector3(1,1,-1))*Matrix4x4.Rotate(Quaternion.LookRotation(Vector3.right)).inverse;
        var custom=Capture(camera,8,8)[36];Require(Math.Abs(custom.a-coverage.a)<0.002,"Custom-view/cubemap camera uses its actual view matrix");
        camera.ResetWorldToCameraMatrix();root.transform.position=Vector3.zero;camera.transform.position=new Vector3(0,0,-5)*scale;
        var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);blocker.layer=10;blocker.transform.position=new Vector3(0,0,-3)*scale;blocker.transform.localScale=Vector3.one*scale;
        var blockerMaterial=new Material(Shader.Find("Standard"));blockerMaterial.color=Color.cyan;blockerMaterial.EnableKeyword("_EMISSION");blockerMaterial.SetColor("_EmissionColor",Color.cyan);blocker.GetComponent<Renderer>().sharedMaterial=blockerMaterial;
        renderer.enabled=false;var opaque=Capture(camera,8,8)[36];renderer.enabled=true;
        var blocked=Capture(camera,8,8)[36];Require(Mathf.Abs(blocked.g-opaque.g)<0.01f&&Mathf.Abs(blocked.b-opaque.b)<0.01f&&opaque.g>0.1f,"Opaque foreground depth clips volume absorption: "+blocked+" / "+opaque);
        blocker.transform.position=Vector3.zero;
        renderer.enabled=false;opaque=Capture(camera,8,8)[36];renderer.enabled=true;
        blocked=Capture(camera,8,8)[36];
        for(int channel=1;channel<3;channel++)
        {
            float source=opaque[channel],actual=blocked[channel];if(QualitySettings.activeColorSpace==ColorSpace.Gamma){source=Mathf.GammaToLinearSpace(source);actual=Mathf.GammaToLinearSpace(actual);}
            Require(Math.Abs(source*Math.Exp(-grayPixels[0][channel]*0.5)-actual)<0.012,"Orthographic depth retains dust IN FRONT of embedded opaque geometry");
        }
        camera.orthographic=false;camera.fieldOfView=1;
        renderer.enabled=false;opaque=Capture(camera,8,8)[36];renderer.enabled=true;blocked=Capture(camera,8,8)[36];
        for(int channel=1;channel<3;channel++)
        {
            float source=opaque[channel],actual=blocked[channel];if(QualitySettings.activeColorSpace==ColorSpace.Gamma){source=Mathf.GammaToLinearSpace(source);actual=Mathf.GammaToLinearSpace(actual);}
            Require(Math.Abs(source*Math.Exp(-grayPixels[0][channel]*0.5)-actual)<0.012,"Perspective foreground depth agrees with orthographic transfer");
        }
        UnityEngine.Object.DestroyImmediate(blocker);UnityEngine.Object.DestroyImmediate(blockerMaterial);
        camera.backgroundColor=Color.clear;camera.orthographic=true;
        // A uniform isotropic radiation bath is invariant under normalized HG scattering.
        var scatteringTexture=new Texture3D(2,2,2,TextureFormat.RGBAFloat,false);var incidentTexture=new Texture3D(2,2,2,TextureFormat.RGBAFloat,false);var ss=new Color[8];var incoming=new Color[8];
        for(int i=0;i<8;i++){ss[i]=new Color(0.1f,0.2f,0.3f,0.45f*0.6f);incoming[i]=new Color(2,1,0.5f,0);}scatteringTexture.SetPixels(ss);scatteringTexture.Apply();incidentTexture.SetPixels(incoming);incidentTexture.Apply();textures.Add(scatteringTexture);textures.Add(incidentTexture);
        material.SetTexture("_PhysicalScattering",scatteringTexture);material.SetTexture("_PhysicalIllumination",incidentTexture);material.SetInt("_PhysicalDirectionCount",6);material.SetVector("_PhysicalIlluminationSize",Vector3.one);
        var directions=new Vector4[32];directions[0]=Vector3.right;directions[1]=Vector3.left;directions[2]=Vector3.up;directions[3]=Vector3.down;directions[4]=Vector3.forward;directions[5]=Vector3.back;material.SetVectorArray("_PhysicalDirections",directions);
        var lit=Capture(camera,8,8)[36];
        for(int channel=0;channel<3;channel++)
        {
            double expected=ss[0][channel]*incoming[0][channel]*PhysicalTransfer.Integral(grayPixels[0][channel],2)*PhysicalGalaxyModel.RadianceToSI*c.displayExposure;
            float actual=QualitySettings.activeColorSpace==ColorSpace.Gamma?Mathf.GammaToLinearSpace(lit[channel]):lit[channel];Require(Math.Abs(expected-actual)<0.002,"GPU isotropic single-scattering source "+channel);
        }
        Remove(root);foreach(var t in textures)UnityEngine.Object.DestroyImmediate(t);UnityEngine.Object.DestroyImmediate(camera.gameObject);
        HighLogic.LoadedScene=GameScenes.TRACKSTATION;
        report.AppendLine("Actual GPU MRT/composite: zero/thin/thick uniform slabs agree with analytic three-band transfer within 2.5% or 0.002 absolute; foreground dust attenuates scene background.");
    }
    private static void MilkyWay()
    {
        var cfg=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV3.txt")).GetNode("GalacticDiskDefinition"));cfg.physical.frameReferenceBody="";cfg.rotationX=cfg.rotationY=cfg.rotationZ=0;
        var root=new GameObject("Milky Way V3"){layer=10};var timer=System.Diagnostics.Stopwatch.StartNew();GalacticDiskGenerator.RegenerateDisk(root,cfg);root.GetComponent<GalacticDiskObject>().LateUpdate();
        var renderer=root.GetComponent<GalacticDiskObject>().physical;root.transform.rotation=Quaternion.identity;var field=renderer.Field;
        report.AppendLine("Milky Way 192x128x192 field + scattering atlas build: "+field.buildSeconds.ToString("F2",CultureInfo.InvariantCulture)+" s; texture allocation "+(field.TextureBytes/1048576.0).ToString("F1",CultureInfo.InvariantCulture)+" MiB. Includes runtime upload, excludes scene startup.");
        Require(root.GetComponentsInChildren<ParticleSystem>().Length==0&&root.GetComponent<GalacticDiskObject>().volume==null,"V3 emits one integrated volume with no pseudo-star pass");
        var camera=Camera();float scale=renderer.WorldScale;camera.fieldOfView=50;
        string[] names={"FaceOn","Oblique","EdgeOn","SolInward","SolOutward"};
        Vector3[] eye={new Vector3(0,52,0),new Vector3(-25,28,-39),new Vector3(0,1.5f,-52),new Vector3(8.276f,0.0208f,0),new Vector3(8.276f,0.0208f,0)};
        Vector3[] target={Vector3.zero,Vector3.zero,Vector3.zero,Vector3.zero,new Vector3(16.552f,0.0208f,0)};
        var material=(Material)typeof(PhysicalDiskRenderer).GetField("volume",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(renderer);
        for(int view=0;view<names.Length;view++)
        {
            camera.transform.position=eye[view]*scale;camera.transform.LookAt(target[view]*scale,view==0?Vector3.forward:Vector3.up);
            var start=System.Diagnostics.Stopwatch.StartNew();var pixels=Capture(camera,384,256);start.Stop();Save(pixels,384,256,"V3-"+names[view]);
            Require(Sum(pixels)>0.01,"Visible "+names[view]);
            Require(Difference(pixels,Capture(camera,384,256))<1e-8,"Deterministic fixed view "+names[view]);
            // Same density field, more integration samples: isolates ray error from grid error.
            material.SetFloat("_PhysicalFineStep",0.015f);material.SetFloat("_PhysicalHaloStep",0.1f);material.SetFloat("_PhysicalTauStep",0.025f);material.SetInt("_PhysicalMaxSteps",4096);
            var reference=Capture(camera,384,256,"Reference-"+names[view]);double error=Difference(pixels,reference)/Math.Max(1e-10,Sum(reference)/reference.Length/3);
            report.AppendLine(names[view]+": one cold render+float readback/finite check "+start.Elapsed.TotalMilliseconds.ToString("F1",CultureInfo.InvariantCulture)+" ms (image encoding excluded); normalized mean RGB difference from finer-ray reference "+(100*error).ToString("F3",CultureInfo.InvariantCulture)+"%.");
            Require(error<0.12,"Default rays reasonably converge to reference "+names[view]+" error="+error);
            material.SetFloat("_PhysicalFineStep",cfg.physical.rayStepKpc);material.SetFloat("_PhysicalHaloStep",cfg.physical.haloStepKpc);material.SetFloat("_PhysicalTauStep",cfg.physical.maxOpticalDepthStep);material.SetInt("_PhysicalMaxSteps",cfg.physical.maxSteps);
        }
        // Artist star count cannot alter integrated V3 population luminosity.
        var same=cfg.Copy();same.starCount=240000;var other=new GameObject("Sample-independent V3"){layer=10};GalacticDiskGenerator.RegenerateDisk(other,same);
        Require(ReferenceEquals(renderer.Field,other.GetComponent<GalacticDiskObject>().physical.Field),"Legacy starCount does not affect V3 luminosity or density cache");Remove(other);
        camera.orthographic=true;camera.orthographicSize=25*scale;camera.transform.position=new Vector3(0,0,-52)*scale;camera.transform.LookAt(Vector3.zero);
        Require(Sum(Capture(camera,96,64))>0,"Astronomical orthographic map view visible");camera.orthographic=false;
        // Float world positions may already be quantized by Unity; local subtraction must stay finite.
        root.transform.position=new Vector3(1e25f,0,0);camera.transform.position=root.transform.position+new Vector3(0,0,-52)*scale;camera.transform.LookAt(root.transform.position);
        Require(Sum(Capture(camera,96,64))>0,"Extreme translated galaxy remains finite and visible");root.transform.position=Vector3.zero;
        Remove(root);
        // Render the existing V2 visual definition at the same physical footprint, exposure=1.
        if(File.Exists("MilkyWayV2.txt"))
        {
            var old=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV2.txt")).GetNode("GalacticDiskDefinition"));
            old.objectScale=scale*0.2f;old.renderScale=1;old.rotationX=old.rotationY=old.rotationZ=0;old.insideOpacityMultiplier=old.atmosphereOpacityMultiplier=old.atmosphereNightOpacityMultiplier=1;old.enableDistantDots=false;
            var legacy=new GameObject("Milky Way existing V2"){layer=10};GalacticDiskGenerator.RegenerateDisk(legacy,old);legacy.GetComponent<GalacticDiskObject>().LateUpdate();
            for(int view=0;view<names.Length;view++){camera.transform.position=eye[view]*scale;camera.transform.LookAt(target[view]*scale,view==0?Vector3.forward:Vector3.up);Capture(camera,384,256,"V2-"+names[view]);}
            Remove(legacy);
            report.AppendLine("V2 comparison: original visual density settings, artist inside/atmosphere fades disabled, physical radius rescaled to 20 kpc and orientation aligned for comparison. V2 exposure stays at its supplied value; V3 uses one fixed physical exposure in all views. The different radiometric systems cannot share a calibrated exposure value.");
        }
        UnityEngine.Object.DestroyImmediate(camera.gameObject);
        report.AppendLine("Five camera positions in kpc: (0,52,0),(-25,28,-39),(0,1.5,-52),(8.276,.0208,0) inward/outward. Perspective vertical FOV=50deg, 384x256, fixed exposure=200000, no V3 tone mapping. PNGs clip HDR for display. Reference uses same grid and atlas, 0.015kpc fine step / 4096 budget; it is not an independent radiative-transfer solution.");
    }
    private static bool Finite(float v){return !float.IsNaN(v)&&!float.IsInfinity(v);}
    private static double Sum(Color[] pixels){double sum=0;foreach(var p in pixels)sum+=p.r+p.g+p.b;return sum;}
    private static double Difference(Color[] a,Color[] b){double sum=0;for(int i=0;i<a.Length;i++)sum+=Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);return sum/(a.Length*3);}
    private static double LinearDifference(Color[] a,Color[] b){double sum=0;for(int i=0;i<a.Length;i++){Color x=QualitySettings.activeColorSpace==ColorSpace.Gamma?a[i].linear:a[i],y=QualitySettings.activeColorSpace==ColorSpace.Gamma?b[i].linear:b[i];sum+=Math.Abs(x.r-y.r)+Math.Abs(x.g-y.g)+Math.Abs(x.b-y.b);}return sum/(a.Length*3);}
    private static double LinearMean(Color[] a){double sum=0;foreach(var value in a){Color x=QualitySettings.activeColorSpace==ColorSpace.Gamma?value.linear:value;sum+=x.r+x.g+x.b;}return sum/(a.Length*3);}
    private static void Remove(GameObject root){root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);}
    private static object Invoke(object target,string name,params object[] args){return target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).Invoke(target,args);}
    private static void Require(bool condition,string message){checks++;if(!condition)throw new InvalidOperationException("Physical check failed: "+message);}
}
#endif
