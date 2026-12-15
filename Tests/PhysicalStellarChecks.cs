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

public static class PhysicalStellarChecks
{
    private static int checks;
    private const string Folder="PhysicalStellarVerification";
    private static readonly StringBuilder report=new StringBuilder();
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");
            Associations();Catalogs();RenderedFlux();
            Require(PhysicalGalaxyCache.Count==0&&PhysicalStellarCache.Count==0,"All cache ownership released");
            File.WriteAllText(Folder+"/Stellar.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\n"+report+"Production C# uses installed KSP assemblies; harness KSP APIs are substitutes.\n");
            Debug.Log("GALACTICDISK_PHYSICAL_STELLAR_PASSED; "+checks+" checks");
        }
        catch(Exception error){Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/Failure.txt",error+"\n"+report);Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static PhysicalGalaxyConfig Small()
    {
        var c=new PhysicalGalaxyConfig{resolution=new Vector3(32,32,32),displayExposure=1e10f,rayStepKpc=0.015f,haloStepKpc=0.03f,stellarExtinctionSteps=256};
        c.populations.Add(new PhysicalPopulation{name="population",profile=PhysicalProfile.Gaussian,axesKpc=Vector3.one,ellipsoidCutoff=1,luminositySolar=1000,sampleCount=2048,sampledLightFraction=1,maxSampleLuminositySolar=100000});return c;
    }
    private static Vector3 Integrate(PhysicalGrid grid,Color[] values)
    {
        double[] sum=new double[3];for(int z=0;z<grid.nz;z++)for(int y=0;y<grid.ny;y++)for(int x=0;x<grid.nx;x++)
        {var c=values[x+grid.nx*(y+grid.ny*z)];double vol=(double)grid.dx*grid.dz*grid.dy[y]*4*Math.PI;sum[0]+=c.r*vol;sum[1]+=c.g*vol;sum[2]+=c.b*vol;}return new Vector3((float)sum[0],(float)sum[1],(float)sum[2]);
    }
    private static void Associations()
    {
        var c=Small();var p=c.populations[0];p.profile=PhysicalProfile.Disk;p.outerRadiusKpc=4;p.edgeWidthKpc=0.5f;p.scaleHeightKpc=0.08f;p.warpOnsetKpc=1;p.warpReferenceRadiusKpc=4;p.warpAmplitudeKpc=0.3f;p.association="complexes";p.associationFraction=0.6f;
        c.associations.Add(new PhysicalAssociationConfig{name="complexes",sourcePopulation=p.name,count=40,minSigmaKpc=0.01f,maxSigmaKpc=0.08f,placementResolution=new Vector3(48,48,48)});
        var hii=new PhysicalPopulation{name="HII",profile=PhysicalProfile.Disk,outerRadiusKpc=4,scaleHeightKpc=0.08f,luminositySolar=100,association="complexes",associationFraction=1,bandFractions=new Vector3(0.9f,0.08f,0.02f)};c.populations.Add(hii);c=c.Snapshot();
        var a=new PhysicalGalaxyModel(c);var finer=c.Snapshot();finer.resolution=new Vector3(64,64,64);var b=new PhysicalGalaxyModel(finer);
        var regions=a.associations["complexes"].regions;for(int i=0;i<regions.Length;i++){Require(regions[i].position==b.associations["complexes"].regions[i].position,"Association centers independent of density resolution");Require(a.bounds.Contains(regions[i].position+Vector3.one*(4*regions[i].sigma)),"Association tails included in model bounds");}
        Require(ReferenceEquals(a.stars[0].associationSet,a.stars[1].associationSet),"Young stars and line emission share association centers");
        for(int size=32;size<=64;size*=2)
        {
            var model=c.Snapshot();model.resolution=Vector3.one*size;
            using(var field=new PhysicalGalaxyField(model,true))
            {
                Vector3 expected=Vector3.zero;foreach(var pop in c.populations)expected+=PhysicalSchema.Fractions(pop.bandFractions)*pop.luminositySolar;
                Near(Integrate(field.grid,field.emissionData),expected,0.00002,"Sub-grid complexes conserve band luminosity at "+size);
                using(var stars=new PhysicalStellarField(model,field,true))
                {
                    var summed=Sum(stars.samples);Near(Integrate(field.grid,stars.partitionData),summed,0.00002,"Association partition matches sampled luminosity");
                    int near=0;foreach(var star in stars.samples){bool close=false;foreach(var r in field.model.associations["complexes"].regions)if((star.position-r.position).magnitude<3*r.sigma){close=true;break;}if(close)near++;}
                    Require(near>stars.samples.Length*0.4,"Stellar positions follow shared association mixture");
                }
            }
        }
        report.AppendLine("Association placement is resolution independent; common young/HII centers, warped source placement, extended bounds, cell-integrated Gaussian luminosity at 32^3/64^3 and stellar clustering passed.");
        var wide=new PhysicalGrid(new Bounds(Vector3.zero,Vector3.one*2),new Vector3(16,16,16),0.2f);
        var thin=new PhysicalShape(new PhysicalPopulation{name="thin fallback",outerRadiusKpc=1,scaleHeightKpc=0.0001f,positionKpc=new Vector3(0,wide.ys[8],0)},null);
        var sampler=new PhysicalPositionSampler(thin,wide);int snapped=0;
        for(int i=0;i<1000;i++){var random=new PhysicalRandom(431,"thin test",i);var point=sampler.Sample(thin,ref random);if(point.y==wide.ys[8])snapped++;Require(thin.BaseStellar(point)>0,"Thin fallback stays within actual support");}
        Require(snapped<4,"Difficult thin-cell placement does not fall back to a flat grid");
    }
    private static void Catalogs()
    {
        var c=Small();var p=c.populations[0];p.stellarTypes.Add(new PhysicalStellarType{name="cool",numberWeight=0.95f,luminositySolar=0.2f,temperatureKelvin=3500,radiusSolar=0.5f});p.stellarTypes.Add(new PhysicalStellarType{name="giant",numberWeight=0.05f,luminositySolar=100,temperatureKelvin=5000,radiusSolar=20});c=c.Snapshot();
        var entry=PhysicalGalaxyCache.Acquire(c);
        using(var low=new PhysicalStellarField(c,entry.field,true))
        {
            Near(Sum(low.samples),PhysicalSchema.Fractions(p.bandFractions)*p.luminositySolar,0.00002,"Importance-weighted catalog preserves all band budgets");
            double giants=0;foreach(var star in low.samples)if(star.type==1)giants++;
            double q=0.05*Math.Sqrt(100)/(0.95*Math.Sqrt(0.2)+0.05*Math.Sqrt(100));Require(Math.Abs(giants/low.samples.Length-q)<0.04,"Luminosity importance changes class frequencies correctly");
            var highConfig=c.Snapshot();highConfig.populations[0].sampleCount*=2;
            Require(highConfig.Key==c.Key&&highConfig.StellarKey!=c.StellarKey,"Sample count changes only the stellar cache key");
            var shared=PhysicalGalaxyCache.Acquire(highConfig);Require(ReferenceEquals(entry.field,shared.field),"Sample count reuses the physical illumination field");PhysicalGalaxyCache.Release(shared);
            using(var high=new PhysicalStellarField(highConfig,entry.field,true))
            {
                Near(Sum(high.samples),Sum(low.samples),0.00002,"Doubling sample count preserves integrated luminosity");
                for(int i=0;i<low.samples.Length;i++){Require(low.samples[i].position==high.samples[i].position,"Count increase preserves prior sample positions");Require(low.samples[i].type==high.samples[i].type,"Count increase preserves prior sampled classes");}
            }
            var capped=c.Snapshot();capped.populations[0].maxSampleLuminositySolar=0.1f;
            using(var catalog=new PhysicalStellarField(capped,entry.field,true))
            {
                foreach(var star in catalog.samples)Require(star.bandLuminosity.x+star.bandLuminosity.y+star.bandLuminosity.z<=0.100001f,"Representative source cap respected");
                Vector3 moved=Sum(catalog.samples);Require(moved.x+moved.y+moved.z<p.luminositySolar*0.3f,"Capped luminosity stays in unresolved component");Near(Integrate(entry.field.grid,catalog.partitionData),moved,0.00002,"Only actually sampled light is removed");
            }
        }
        PhysicalGalaxyCache.Release(entry);
        var cold=PhysicalStellarMath.Bands(new PhysicalStellarType{temperatureKelvin=3500},p,c.bandWavelengthNm);var hot=PhysicalStellarMath.Bands(new PhysicalStellarType{temperatureKelvin=15000},p,c.bandWavelengthNm);
        Require(cold.x/cold.z>hot.x/hot.z,"Planck-band approximation has the correct temperature/color trend");
        var longWave=PhysicalStellarMath.Bands(new PhysicalStellarType{temperatureKelvin=6000},p,new Vector3(1e18f,2e18f,3e18f));Require(Finite(longWave.x)&&Mathf.Abs(longWave.x+longWave.y+longWave.z-1)<1e-6f,"Long-wavelength Planck evaluation remains finite");
        var quality=c.Snapshot();quality.stellarPointSpreadPixels=1;quality.stellarExtinctionSteps=64;quality.stellarDetailFullPixels=128;
        Require(quality.Key==c.Key&&quality.StellarKey==c.StellarKey,"Camera quality controls reuse both caches");
        var body=new GameObject("StellarTest").AddComponent<CelestialBody>();body.scaledBody=body.gameObject;FlightGlobals.Bodies.Add(body);
        var toolbar=new GalacticDiskToolbar();Invoke(toolbar,"PopulateFieldsFromConfig",Config(c));string exported=(string)Invoke(toolbar,"GenerateConfigText",Config(c),"StellarTest");var parsed=ConfigEditor.Read(exported);
        Require(parsed.IsValid&&parsed.config.physical.StellarKey==c.StellarKey,"Nested stellar types and sampling fields survive config editor export/read");
        Require(!ConfigEditor.Read(exported.Replace("sampleCount = 2048","sampleCount = -1")).IsValid,"Invalid nested sample count is diagnosed");
        Require(!ConfigEditor.Read(exported.Replace("temperatureKelvin = 3500","temperatureKelvin = NaN")).IsValid,"Invalid nested stellar spectrum is diagnosed");
        FlightGlobals.Bodies.Remove(body);UnityEngine.Object.DestroyImmediate(body.gameObject);
        report.AppendLine("Deterministic count-prefix positions/classes, luminosity-weighted type frequencies, exact per-band sample budgets, overflow caps, sampling-only cache invalidation and temperature/color trend passed.");
    }
    private static GalaxyConfig Config(PhysicalGalaxyConfig c){var cfg=new GalaxyConfig{planet="StellarTest",physical=c,renderMode=DiskRenderMode.Volumetric,starCount=0,galaxyRadius=1,objectScale=1,renderScale=1,enableDistantDots=false};cfg.volume.rendererVersion=3;return cfg;}
    private static Color[] Capture(Camera camera,PhysicalDiskRenderer renderer)
    {
        const int size=192;var target=RenderTexture.GetTemporary(size,size,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);var before=RenderTexture.active;var image=new Texture2D(size,size,TextureFormat.RGBAFloat,false,true);
        try
        {
            camera.targetTexture=target;Invoke(renderer,"PrepareCamera",camera);camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,size,size),0,0);image.Apply();var pixels=image.GetPixels();bool finite=true;
            for(int i=0;i<pixels.Length;i++){var p=pixels[i];finite&=Finite(p.r)&&Finite(p.g)&&Finite(p.b);if(QualitySettings.activeColorSpace==ColorSpace.Gamma)pixels[i]=p.linear;}
            Require(finite,"Finite stellar HDR frame");return pixels;
        }
        finally{camera.targetTexture=null;RenderTexture.active=before;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.DestroyImmediate(image);}
    }
    private static Vector3 Flux(Color[] pixels,Camera camera,PhysicalDiskRenderer renderer)
    {
        Vector3 sum=Vector3.zero;foreach(var p in pixels)sum+=new Vector3(p.r,p.g,p.b);
        double area=4.0/(Math.Abs(camera.projectionMatrix.m00*renderer.WorldScale)*Math.Abs(camera.projectionMatrix.m11*renderer.WorldScale)*192*192);
        return sum*(float)(area*4*Math.PI/(PhysicalGalaxyModel.RadianceToSI*1e10));
    }
    private static void RenderedFlux()
    {
        HighLogic.LoadedScene=GameScenes.MAINMENU;var config=Config(Small());var root=new GameObject("Physical stellar photometry"){layer=10};GalacticDiskGenerator.RegenerateDisk(root,config);root.GetComponent<GalacticDiskObject>().LateUpdate();
        var renderer=root.GetComponent<GalacticDiskObject>().physical;var camera=new GameObject("Physical stellar camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;camera.nearClipPlane=0.1f;camera.farClipPlane=100;camera.orthographic=true;camera.orthographicSize=1.5f;camera.transform.position=new Vector3(0,0,-5);
        camera.aspect=1;
        var first=Capture(camera,renderer);Vector3 expected=Sum(renderer.Stars.samples);Near(Flux(first,camera,renderer),expected,0.035,"Rendered pixel-integrated stellar PSF conserves flux");
        double[] offsets={0.001,0.003,0.007};foreach(double offset in offsets){camera.transform.position=new Vector3((float)offset,0,-5);Near(Flux(Capture(camera,renderer),camera,renderer),expected,0.035,"Subpixel motion does not change integrated flux");}camera.transform.position=new Vector3(0,0,-5);
        var stellarField=renderer.Stars;var physicalField=renderer.Field;int builds=PhysicalStellarCache.Builds;
        foreach(float mix in new[]{0f,0.5f,1f})
        {
            var changed=config.Copy();float diameter=(float)(Math.Sqrt(3)*192/1.5);
            if(mix==0){changed.physical.stellarDetailStartPixels=500;changed.physical.stellarDetailFullPixels=1000;}
            if(mix==0.5f){changed.physical.stellarDetailStartPixels=0;changed.physical.stellarDetailFullPixels=2*diameter;}
            GalacticDiskGenerator.RegenerateDisk(root,changed);root.GetComponent<GalacticDiskObject>().LateUpdate();renderer=root.GetComponent<GalacticDiskObject>().physical;
            Require(ReferenceEquals(stellarField,renderer.Stars)&&ReferenceEquals(physicalField,renderer.Field)&&PhysicalStellarCache.Builds==builds,"LOD changes reuse both caches");
            Near(Flux(Capture(camera,renderer),camera,renderer),expected,0.04,"Resolved/unresolved mixture conserves total flux at "+mix);
            if(mix==0)Require(DiskRenderOrder.Stats(camera).detailDraws==2,"Faded samples submit no stellar draws");
        }
        // Override only the medium with a homogeneous slab. Full and assigned emitter
        // textures are identical so all direct light is in known point locations.
        var volume=(Material)Get(renderer,"volume");var stars=(Material)Get(renderer,"stellarMaterial");volume.SetTexture("_PhysicalEmission",renderer.Stars.partition);
        var extinction=new Texture3D(2,2,2,TextureFormat.RGBAFloat,false){wrapMode=TextureWrapMode.Clamp};var values=new Color[8];for(int i=0;i<8;i++)values[i]=new Color(0.2f,0.4f,0.8f,0);extinction.SetPixels(values);extinction.Apply();volume.SetTexture("_PhysicalExtinction",extinction);stars.SetTexture("_PhysicalExtinction",extinction);
        Vector3 attenuated=Vector3.zero;foreach(var star in renderer.Stars.samples)for(int channel=0;channel<3;channel++)attenuated[channel]+=star.bandLuminosity[channel]*Mathf.Exp(-values[0][channel]*(star.position.z+1));
        Near(Flux(Capture(camera,renderer),camera,renderer),attenuated,0.035,"Embedded stars receive their own foreground colored attenuation");
        for(int i=0;i<values.Length;i++)values[i]=Color.clear;extinction.SetPixels(values);extinction.Apply();
        camera.orthographic=false;camera.fieldOfView=50;
        Near(PerspectiveFlux(Capture(camera,renderer),camera),Apparent(renderer.Stars.samples,new Vector3(0,0,-5)),0.035,"Perspective source flux obeys inverse-square law");
        root.transform.position=new Vector3(1e25f,0,0);camera.transform.position=new Vector3(1e25f,0,-5);
        Near(PerspectiveFlux(Capture(camera,renderer),camera),Apparent(renderer.Stars.samples,new Vector3(0,0,-5)),0.035,"Astronomical translation preserves stellar photometry");
        root.transform.position=Vector3.right*5;camera.transform.position=Vector3.zero;
        camera.worldToCameraMatrix=Matrix4x4.Scale(new Vector3(1,1,-1))*Matrix4x4.Rotate(Quaternion.LookRotation(Vector3.right)).inverse;
        Near(PerspectiveFlux(Capture(camera,renderer),camera),Apparent(renderer.Stars.samples,Vector3.left*5),0.035,"Custom camera matrix preserves stellar photometry");
        camera.ResetWorldToCameraMatrix();root.transform.position=Vector3.zero;camera.transform.position=new Vector3(0,0,-5);
        var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);blocker.layer=10;blocker.transform.position=new Vector3(0,0,-2);blocker.transform.localScale=new Vector3(4,4,1);
        var blockerMaterial=new Material(Shader.Find("Standard"));blockerMaterial.color=Color.black;blocker.GetComponent<Renderer>().sharedMaterial=blockerMaterial;
        renderer.enabled=false;var reference=Capture(camera,renderer);renderer.enabled=true;var blocked=Capture(camera,renderer);double error=0;for(int i=0;i<blocked.Length;i++)error+=Math.Abs(reference[i].r-blocked[i].r)+Math.Abs(reference[i].g-blocked[i].g)+Math.Abs(reference[i].b-blocked[i].b);
        Require(error/blocked.Length<0.0001,"Opaque foreground masks stars before their optical PSF");UnityEngine.Object.DestroyImmediate(blocker);UnityEngine.Object.DestroyImmediate(blockerMaterial);
        // Stellar point meshes never write fake opaque depth.
        Require(root.GetComponentsInChildren<ParticleSystem>().Length==0,"V3 stars use meshes without ParticleSystem");
        UnityEngine.Object.DestroyImmediate(extinction);root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);HighLogic.LoadedScene=GameScenes.TRACKSTATION;
        report.AppendLine("Real SM4 point-mesh/geometry shader: integrated PSF flux, subpixel motion, 0/50/100% continuous-to-stellar mixtures, zero-detail draw suppression and per-source analytic colored dust slabs passed (3.5–4% photometric tolerance, including Gamma-workflow conversion). No particle system is used.");
    }
    private static Vector3 PerspectiveFlux(Color[] pixels,Camera camera)
    {
        double[] sum=new double[3];double px=camera.projectionMatrix.m00,py=camera.projectionMatrix.m11;
        for(int y=0;y<192;y++)for(int x=0;x<192;x++)
        {
            double tx=(2*(x+0.5)/192-1)/px,ty=(2*(y+0.5)/192-1)/py,omega=4/(px*py*192*192*Math.Pow(1+tx*tx+ty*ty,1.5));
            var value=pixels[x+192*y];for(int c=0;c<3;c++)sum[c]+=value[c]*omega/(PhysicalGalaxyModel.RadianceToSI*1e10);
        }
        return new Vector3((float)sum[0],(float)sum[1],(float)sum[2]);
    }
    private static Vector3 Apparent(PhysicalStarSample[] samples,Vector3 observer)
    {
        Vector3 total=Vector3.zero;foreach(var star in samples){Vector3 d=star.position-observer;total+=star.bandLuminosity/(4*Mathf.PI*d.sqrMagnitude);}return total;
    }
    public static void Preview(){PreviewConfig(false,false);}
    public static void LocalPreview(){PreviewConfig(true,false);}
    public static void SpectralPreview(){PreviewConfig(true,true);}
    private static void PreviewConfig(bool local,bool spectral)
    {
        string folder=spectral?"PhysicalObservationVerification":local?"PhysicalLocalVerification":Folder;
        try
        {
            Directory.CreateDirectory(folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.TRACKSTATION;
            var cfg=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText(spectral?"MilkyWayV3Spectral.txt":local?"MilkyWayV3LocalISM.txt":"MilkyWayV3Stellar.txt")).GetNode("GalacticDiskDefinition"));cfg.physical.frameReferenceBody="";cfg.rotationX=cfg.rotationY=cfg.rotationZ=0;
            var root=new GameObject("Detailed Milky Way preview"){layer=10};GalacticDiskGenerator.RegenerateDisk(root,cfg);root.GetComponent<GalacticDiskObject>().LateUpdate();var renderer=root.GetComponent<GalacticDiskObject>().physical;
            var camera=new GameObject("Detailed Milky Way camera").AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.cullingMask=1<<10;camera.aspect=1.5f;camera.fieldOfView=50;camera.nearClipPlane=1;camera.farClipPlane=1e20f;camera.allowHDR=true;
            string[] names={"FaceOn","Oblique","EdgeOn","SolInward","SolOutward"};Vector3[] eyes={new Vector3(0,52,0),new Vector3(-25,28,-39),new Vector3(0,1.5f,-52),new Vector3(8.276f,.0208f,0),new Vector3(8.276f,.0208f,0)};
            Vector3[] targets={Vector3.zero,Vector3.zero,Vector3.zero,Vector3.zero,new Vector3(16.552f,.0208f,0)};float scale=renderer.WorldScale;
            var result=new StringBuilder("PASS - finite deterministic fixed-exposure stellar/association preview.\n");
            result.AppendLine("Device "+SystemInfo.graphicsDeviceName+" / "+Application.unityVersion+". KSP APIs are test substitutes.");
            result.AppendLine("Density + lighting build "+renderer.Field.buildSeconds.ToString("F2",CultureInfo.InvariantCulture)+" s; stellar build "+renderer.Stars.buildSeconds.ToString("F2",CultureInfo.InvariantCulture)+" s, "+renderer.Stars.samples.Length+" weighted samples.");
            result.AppendLine("GPU textures/point meshes: physical "+(renderer.Field.TextureBytes/1048576.0).ToString("F1",CultureInfo.InvariantCulture)+" MiB + stellar "+((renderer.Stars.TextureBytes+renderer.Stars.MeshBytes)/1048576.0).ToString("F1",CultureInfo.InvariantCulture)+" MiB; excludes transient CPU/camera buffers.");
            foreach(var pair in renderer.Stars.luminosities){var power=pair.Value;result.AppendLine(pair.Key+": sampled three-band luminosity "+(power.x+power.y+power.z).ToString("G7",CultureInfo.InvariantCulture)+" solar-power units; excess remains continuous.");}
            for(int i=0;i<names.Length;i++)
            {
                camera.transform.position=eyes[i]*scale;camera.transform.LookAt(targets[i]*scale,i==0?Vector3.forward:Vector3.up);
                var timer=System.Diagnostics.Stopwatch.StartNew();var pixels=PhysicalRendererChecks.Capture(camera,384,256);timer.Stop();PhysicalRendererChecks.Save(pixels,384,256,names[i],folder);
                var repeat=PhysicalRendererChecks.Capture(camera,384,256);double difference=0;for(int p=0;p<pixels.Length;p++)difference+=Math.Abs(pixels[p].r-repeat[p].r)+Math.Abs(pixels[p].g-repeat[p].g)+Math.Abs(pixels[p].b-repeat[p].b);Require(difference/pixels.Length<1e-7,"Stable stationary detailed view");
                result.AppendLine(names[i]+": render + synchronous readback/finite check "+timer.Elapsed.TotalMilliseconds.ToString("F1",CultureInfo.InvariantCulture)+" ms, PNG/EXR encoding excluded. Not a KSP FPS/GPU-only benchmark.");
            }
            var continuous=cfg.Copy();if(spectral)continuous.physical.observation.spectralRendering=false;else if(local)continuous.physical.localVolumes.Clear();else foreach(var p in continuous.physical.populations)p.sampleCount=0;
            var sameField=renderer.Field;GalacticDiskGenerator.RegenerateDisk(root,continuous);root.GetComponent<GalacticDiskObject>().LateUpdate();renderer=root.GetComponent<GalacticDiskObject>().physical;
            if(!local)Require(ReferenceEquals(sameField,renderer.Field)&&renderer.Stars==null,"Continuous comparison reuses the identical physical lighting");
            else result.AppendLine((spectral?"Fixed-band comparison (same geometry/imported density, total optical luminosity budgets, samples and exposure; fixed colors/optical coefficients versus spectral preparation). Build ":"Coarse-field comparison (same imported model, with local patches removed). Build ")+renderer.Field.buildSeconds.ToString("F2",CultureInfo.InvariantCulture)+" s.");
            for(int i=0;i<names.Length;i++)
            {
                camera.transform.position=eyes[i]*scale;camera.transform.LookAt(targets[i]*scale,i==0?Vector3.forward:Vector3.up);
                var pixels=PhysicalRendererChecks.Capture(camera,384,256);PhysicalRendererChecks.Save(pixels,384,256,(spectral?"FixedBands-":local?"Coarse-":"Continuous-")+names[i],folder);
            }
            if(!local)result.AppendLine("Continuous-* comparison images use the IDENTICAL new physical model/luminosity/complexes with all sample counts zero; shared lighting is reused. Foundation comparison differs in both population luminosity partition and complex geometry.");
            root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);Require(PhysicalGalaxyCache.Count==0&&PhysicalStellarCache.Count==0,"Preview releases resources");
            File.WriteAllText(folder+"/Preview.txt",result+"Fixed exposure 200000, FOV50deg, matching foundation camera positions, 384x256. PNGs clip HDR; EXRs retain linear display radiance. Stellar types, complex sizes, and changed luminosity partitions are illustrative, not a fitted catalog.\n");Debug.Log(spectral?"GALACTICDISK_PHYSICAL_SPECTRAL_PREVIEW_PASSED":local?"GALACTICDISK_PHYSICAL_LOCAL_PREVIEW_PASSED":"GALACTICDISK_PHYSICAL_STELLAR_PREVIEW_PASSED");
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static Vector3 Sum(PhysicalStarSample[] samples){double[] sum=new double[3];foreach(var star in samples)for(int c=0;c<3;c++)sum[c]+=star.bandLuminosity[c];return new Vector3((float)sum[0],(float)sum[1],(float)sum[2]);}
    private static void Near(Vector3 actual,Vector3 expected,double relative,string message){for(int c=0;c<3;c++)Require(Math.Abs(actual[c]-expected[c])<=Math.Max(1e-6,Math.Abs(expected[c])*relative),message+" channel="+c+" actual="+actual[c]+" expected="+expected[c]);}
    private static bool Finite(float f){return !float.IsNaN(f)&&!float.IsInfinity(f);}
    private static object Get(object target,string name){return target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(target);}
    private static object Invoke(object target,string name,params object[] args){return target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).Invoke(target,args);}
    private static void Require(bool value,string message){checks++;if(!value)throw new InvalidOperationException("Physical stellar check failed: "+message);}
}
#endif
