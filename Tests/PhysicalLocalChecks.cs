#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Text;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class PhysicalLocalChecks
{
    private const string Folder="PhysicalLocalVerification";
    private static int checks;
    private static readonly StringBuilder report=new StringBuilder();
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");
            Imports();Refinement();Render();
            Require(PhysicalGalaxyCache.Count==0&&PhysicalStellarCache.Count==0,"All refinement caches released");
            File.WriteAllText(Folder+"/Local.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\n"+report+"KSP APIs are substitutes; production DLL uses installed KSP assemblies.\n");Debug.Log("GALACTICDISK_PHYSICAL_LOCAL_PASSED: "+checks);
        }
        catch(Exception error){Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/Failure.txt",error+"\n"+report);Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static string Write(string name,int nx,int ny,int nz,Func<int,int,int,float> value)
    {
        string relative="GalacticDisk/LocalTests/"+name+".gdd",path=PhysicalDensityInput.Resolve(relative);Directory.CreateDirectory(Path.GetDirectoryName(path));
        using(var writer=new BinaryWriter(File.Create(path))){writer.Write(0x31444447u);writer.Write(nx);writer.Write(ny);writer.Write(nz);for(int z=0;z<nz;z++)for(int y=0;y<ny;y++)for(int x=0;x<nx;x++)writer.Write(value(x,y,z));}return relative;
    }
    private static PhysicalGalaxyConfig Small()
    {
        var c=new PhysicalGalaxyConfig{resolution=new Vector3(24,24,24),rayStepKpc=0.02f,haloStepKpc=0.04f,maxSteps=2048,displayExposure=1e10f};
        c.populations.Add(new PhysicalPopulation{name="light",profile=PhysicalProfile.Gaussian,axesKpc=Vector3.one,ellipsoidCutoff=1,luminositySolar=0});
        c.dust.Add(new PhysicalDust{name="dust",outerRadiusKpc=2,referenceRadiusKpc=0,radialScaleKpc=1000,scaleHeightKpc=0.1f,structureStrength=0,extinctionPerKpc=Vector3.zero});
        return c;
    }
    private static void Imports()
    {
        string path=Write("gradient",8,8,8,(x,y,z)=>2+(x+0.5f)/8-0.5f);
        var cfg=new PhysicalDensityConfig{path=path,provenance="Synthetic test gradient",featherKpc=0.05f,positionKpc=new Vector3(1,2,3),rotationDegrees=new Vector3(0,90,0)};cfg.Validate();
        var input=new PhysicalDensityInput(cfg);Vector3 point=Matrix4x4.TRS(cfg.positionKpc,Quaternion.Euler(cfg.rotationDegrees),Vector3.one).MultiplyPoint3x4(new Vector3(0.2f,0,0));
        Near(input.Blend(point,7),2.2,0.00001,"Imported center-sampled gradient and orientation");Near(input.Blend(new Vector3(100,0,0),7),7,0,"Outside coverage retains procedural density");
        cfg=new PhysicalDensityConfig{path=Write("unknown",2,2,2,(x,y,z)=>x==0?4:-1),provenance="Synthetic mask test",featherKpc=0.02f};
        Near(new PhysicalDensityInput(cfg).Blend(Vector3.zero,3),3.5,0.00001,"Unknown cells blend procedural fallback instead of zero");
        cfg.path=Write("zero",2,2,2,(x,y,z)=>0);Near(new PhysicalDensityInput(cfg).Blend(Vector3.zero,3),0,0,"Known empty cells represent a cavity");
        cfg.path=Write("invalid",2,2,2,(x,y,z)=>float.NaN);bool rejected=false;try{new PhysicalDensityInput(cfg);}catch(ArgumentException){rejected=true;}Require(rejected,"Nonfinite imported density is rejected");
        var model=Small();model.dust[0].densityField=new PhysicalDensityConfig{path=path,provenance="Synthetic cache fixture"};string key=model.Key;string full=PhysicalDensityInput.Resolve(path);DateTime stamp=File.GetLastWriteTimeUtc(full);
        Write("gradient",8,8,8,(x,y,z)=>3+(x+0.5f)/8-0.5f);File.SetLastWriteTimeUtc(full,stamp);Require(model.Key!=key,"Cache fingerprint sees changed contents even with preserved timestamp/length");
        var roundtrip=PhysicalGalaxyConfig.Read(ConfigNode.Parse(model.Export(0)).GetNode(PhysicalGalaxyConfig.NodeName));Require(roundtrip.dust[0].densityField.provenance==model.dust[0].densityField.provenance&&roundtrip.Key==model.Key,"Import metadata survives config roundtrip");
        foreach(string bad in new[]{"../outside.gdd","C:/outside.gdd"}){rejected=false;try{PhysicalDensityInput.Resolve(bad);}catch(ArgumentException){rejected=true;}Require(rejected,"Imports stay inside GameData");}
        string broken=Write("broken",2,2,2,(x,y,z)=>0);using(var stream=File.OpenWrite(PhysicalDensityInput.Resolve(broken)))stream.SetLength(20);
        rejected=false;try{PhysicalDensityInput.HeaderCount(broken);}catch(ArgumentException){rejected=true;}Require(rejected,"Truncated input fails before texture allocation");
        var editorModel=model.Snapshot();editorModel.localVolumes.Add(new PhysicalLocalVolumeConfig{name="editor region",resolution=new Vector3(16,16,16)});
        var body=new GameObject("LocalTest").AddComponent<CelestialBody>();body.scaledBody=body.gameObject;FlightGlobals.Bodies.Add(body);
        var ui=new GalacticDiskToolbar();string exported=(string)Invoke(ui,"GenerateConfigText",Config(editorModel),"LocalTest");var parsed=ConfigEditor.Read(exported);
        Require(parsed.IsValid&&parsed.config.physical.Key==editorModel.Snapshot().Key,"Config editor retains nested imported/local settings");
        Require(!ConfigEditor.Read(exported.Replace("rayStepKpc = 0.005","rayStepKpc = NaN")).IsValid,"Invalid local integration is diagnosed in editor");
        Require(!ConfigEditor.Read(exported.Replace(path,"GalacticDisk/missing.gdd")).IsValid,"Missing import is diagnosed in editor before applying");
        FlightGlobals.Bodies.Remove(body);UnityEngine.Object.DestroyImmediate(body.gameObject);
        report.AppendLine("GDD1 parsing, transformed coordinates, explicit unknown/empty coverage, nonfinite rejection, content-addressed invalidation and config metadata roundtrip passed.");
    }
    private static void Fill(Color[] data,Color value){for(int i=0;i<data.Length;i++)data[i]=value;}
    private static void Refinement()
    {
        var c=Small();c.localVolumes.Add(new PhysicalLocalVolumeConfig{name="fine",sizeKpc=Vector3.one,resolution=new Vector3(32,32,32),featherKpc=0.1f,rayStepKpc=0.001f});
        c.localVolumes.Add(new PhysicalLocalVolumeConfig{name="coarse",sizeKpc=Vector3.one,resolution=new Vector3(16,16,16),featherKpc=0.1f,rayStepKpc=0.003f});
        using(var f=new PhysicalGalaxyField(c.Snapshot(),true))
        {
            Fill(f.extinctionData,Color.white);Fill(f.localVolumes[0].extinctionData,new Color(2,2,2));Fill(f.localVolumes[1].extinctionData,new Color(3,3,3));
            Near(f.SampleExtinction(Vector3.zero).r,3,0,"Finest core replaces coarse extinction without doubling");Near(f.SampleExtinction(new Vector3(.5f,0,0)).r,1,0.00001,"Boundary returns continuously to coarse medium");
            float previous=1;for(int i=0;i<=100;i++){float value=f.SampleExtinction(new Vector3(0.5f-i*.001f,0,0)).r;Require(value>=previous-1e-5&&value<=3.0001f,"Overlap feather remains bounded and smooth");previous=value;}
            Vector3 origin=new Vector3(0,0,-2),direction=Vector3.forward;float t=0,min=float.MaxValue;int count=0;
            while(t<4&&count<2048){float ds=f.RefinedStep(origin,direction,t,4,0.02f,2048-count);if(t>1.5f&&t<2.5f)min=Mathf.Min(min,ds);Require(ds>0&&ds<=4-t+1e-6f,"Refined schedule advances finitely");t+=ds;count++;}
            Near(t,4,0.00001,"Budgeted schedule covers complete ray");Require(min<0.0011f,"Local requested step survives a long ray's global budget");
        }
        var lit=Small();lit.singleScattering=true;lit.illuminationResolution=new Vector3(4,4,4);lit.illuminationDirections=6;lit.illuminationSteps=16;lit.populations[0].luminositySolar=100;
        lit.dust[0].extinctionPerKpc=Vector3.one*0.2f;lit.localVolumes.Add(new PhysicalLocalVolumeConfig{name="lighting",sizeKpc=Vector3.one,resolution=new Vector3(16,16,16),illuminationResolution=new Vector3(4,4,4),illuminationSteps=64});
        using(var f=new PhysicalGalaxyField(lit,true))
        {
            var local=f.localVolumes[0];Require(local.illumination!=null&&local.illuminationGrid.nx==4,"Local radiation atlas is built");Vector3 transmission;f.Integrate(new Vector3(0,0,-3),Vector3.forward,0.01f,out transmission);Require(transmission.x>0&&transmission.x<1,"CPU reference uses refined extinction");
            var g=local.illuminationGrid;int x=2,y=2,z=2,d=0;Vector3 origin=g.Point(x,y,z),direction=f.directions[d];float first,last;PhysicalGalaxyField.Intersect(f.model.bounds,origin,direction,out first,out last);
            Vector3 reference=Vector3.zero,t=Vector3.one;const int steps=8192;float ds=last/steps;
            for(int i=0;i<steps;i++){Vector3 p=origin+direction*((i+0.5f)*ds);Color e=f.grid.Sample(f.emissionData,p),a=f.SampleExtinction(p);PhysicalTransfer.Segment(ref reference,ref t,new Vector3(e.r,e.g,e.b),new Vector3(a.r,a.g,a.b),ds);}
            var actual=local.illuminationData[x+d*g.nx+g.nx*f.directions.Length*(y+g.ny*z)];Near(actual.r/reference.x,1,0.02,"Local direct-light cache agrees with independent fine-step reference");
        }
        lit.localVolumes.Add(new PhysicalLocalVolumeConfig{name="second",positionKpc=new Vector3(.2f,0,0),sizeKpc=Vector3.one,resolution=new Vector3(16,16,16),illuminationResolution=new Vector3(4,4,4),illuminationSteps=64});
        lit=lit.Snapshot();var reversed=lit.Snapshot();reversed.localVolumes.Reverse();reversed=reversed.Snapshot();Require(lit.Key==reversed.Key,"Definition order does not change refinement/cache identity");
        using(var uploaded=new PhysicalGalaxyField(lit,false))
        {
            Require(uploaded.localVolumes.Count==2&&uploaded.localVolumes[0].illumination!=null&&uploaded.localVolumes[1].illumination!=null,"Both light atlases build before CPU extinction is discarded");
            foreach(var patch in uploaded.localVolumes)Require(patch.extinctionData==null&&patch.scatteringData==null,"Production refinement releases temporary medium arrays");
        }
        using(var original=new PhysicalGalaxyField(lit,true))
        {
            var coarse=lit.Snapshot();coarse.localVolumes.Clear();using(var baseField=new PhysicalGalaxyField(coarse,true))
            {
                Require(baseField.emissionData.Length==original.emissionData.Length,"Pure dust refinement keeps emissivity grid unchanged");
                for(int i=0;i<original.emissionData.Length;i++)Require(original.emissionData[i]==baseField.emissionData[i],"Dust refinement preserves every stellar emission cell/luminosity");
            }
        }
        var changed=lit.Snapshot();changed.localVolumes[0].rayStepKpc*=0.5f;Require(changed.Key!=lit.Key,"Local quality change invalidates the physical cache");
        var thin=Small();thin.dust[0].extinctionPerKpc=Vector3.one;
        thin.dust[0].densityField=new PhysicalDensityConfig{path=Write("thin-cloud",64,2,128,(x,y,z)=>{float p=(z+0.5f)/128-0.5f;return 8*Mathf.Exp(-0.5f*p*p/(0.012f*0.012f));}),provenance="Synthetic narrow analytic cloud"};
        thin.localVolumes.Add(new PhysicalLocalVolumeConfig{name="thin cloud",sizeKpc=Vector3.one,resolution=new Vector3(32,32,128),rayStepKpc=0.002f});
        using(var fine=new PhysicalGalaxyField(thin.Snapshot(),true))
        {
            double reference=0,coarseColumn=0,fineColumn=0;const int count=8192;float step=0.8f/count;
            for(int i=0;i<count;i++){Vector3 p=new Vector3(0,0,-0.4f+(i+0.5f)*step),k,s;float g;fine.model.Extinction(p,0.001f,out k,out s,out g);reference+=k.x*step;coarseColumn+=fine.grid.Sample(fine.extinctionData,p).r*step;fineColumn+=fine.SampleExtinction(p).r*step;}
            Require(reference>0.1&&Math.Abs(fineColumn-reference)<Math.Abs(coarseColumn-reference)*0.1,"Local density grid reduces thin imported-cloud column error by over 10x");
            report.AppendLine("Thin imported cloud optical depth: direct field "+reference.ToString("G6")+", coarse grid "+coarseColumn.ToString("G6")+", local grid "+fineColumn.ToString("G6")+" (same coefficients/observer ray).");
        }
        report.AppendLine("Coarse-to-fine replacement, bounded feathering, full-ray coverage, local-step reservation and higher-spatial-resolution direct illumination passed.");
    }
    private static GalaxyConfig Config(PhysicalGalaxyConfig c){var result=new GalaxyConfig{planet="LocalTest",renderMode=DiskRenderMode.Volumetric,physical=c,objectScale=1,renderScale=1,galaxyRadius=1,starCount=0};result.volume.rendererVersion=3;return result;}
    private static Color[] Capture(Camera camera,PhysicalDiskRenderer renderer)
    {
        const int size=96;camera.aspect=1;var target=RenderTexture.GetTemporary(size,size,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);var before=RenderTexture.active;var image=new Texture2D(size,size,TextureFormat.RGBAFloat,false,true);
        try{camera.targetTexture=target;Invoke(renderer,"PrepareCamera",camera);camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,size,size),0,0);image.Apply();var values=image.GetPixels();bool finite=true;for(int i=0;i<values.Length;i++){finite&=!float.IsNaN(values[i].r)&&!float.IsInfinity(values[i].r);if(QualitySettings.activeColorSpace==ColorSpace.Gamma)values[i]=values[i].linear;}Require(finite,"Finite local-volume HDR frame");return values;}
        finally{camera.targetTexture=null;RenderTexture.active=before;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.DestroyImmediate(image);}
    }
    private static void Render()
    {
        HighLogic.LoadedScene=GameScenes.MAINMENU;var c=Small();c.localVolumes.Add(new PhysicalLocalVolumeConfig{name="slab",sizeKpc=Vector3.one*2,resolution=new Vector3(32,32,32),featherKpc=0.2f,rayStepKpc=0.002f});
        var root=new GameObject("Local slab"){layer=10};GalacticDiskGenerator.RegenerateDisk(root,Config(c));root.GetComponent<GalacticDiskObject>().LateUpdate();var renderer=root.GetComponent<GalacticDiskObject>().physical;var local=renderer.Field.localVolumes[0];
        var k=new Color(3,2,1,0);var values=new Color[local.grid.Count];Fill(values,k);var texture=new Texture3D(local.grid.nx,local.grid.ny,local.grid.nz,TextureFormat.RGBAFloat,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};texture.SetPixels(values);texture.Apply();
        ((Material)Get(renderer,"volume")).SetTexture("_PhysicalLocalExt0",texture);
        var camera=new GameObject("Local camera").AddComponent<Camera>();float scale=renderer.WorldScale;camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.white;camera.nearClipPlane=0.001f;camera.farClipPlane=100;camera.orthographic=true;camera.orthographicSize=0.001f*scale;camera.transform.position=new Vector3(0,0,-5)*scale;
        var pixel=Capture(camera,renderer)[48+96*48];for(int channel=0;channel<3;channel++)Near(pixel[channel],Math.Exp(-k[channel]*1.8),0.004,"GPU refined slab matches analytic feathered optical depth");
        // Inside/outside views use the same three-dimensional volume, without a boundary pop.
        camera.transform.position=new Vector3(0,0,0)*scale;pixel=Capture(camera,renderer)[48+96*48];for(int channel=0;channel<3;channel++)Near(pixel[channel],Math.Exp(-k[channel]*0.9),0.004,"Internal observer sees half the slab optical depth");
        var material=(Material)Get(renderer,"volume");var globalK=Constant(new Color(.3f,.3f,.3f,0));var scatter=Constant(new Color(.2f,.2f,.2f,0));var globalLight=Constant(new Color(20,20,20,0));var localLight=Constant(new Color(50,50,50,0));
        material.SetTexture("_PhysicalExtinction",globalK);material.SetTexture("_PhysicalScattering",scatter);material.SetTexture("_PhysicalLocalExt0",globalK);material.SetTexture("_PhysicalLocalScatter0",scatter);material.SetTexture("_PhysicalIllumination",globalLight);material.SetTexture("_PhysicalLocalIllum0",localLight);
        material.SetInt("_PhysicalDirectionCount",6);material.SetVector("_PhysicalIlluminationSize",Vector3.one);material.SetVectorArray("_PhysicalLocalIllumSize",new[]{new Vector4(1,1,1,0),Vector4.one});material.SetVectorArray("_PhysicalLocalInfo",new[]{new Vector4(.2f,.002f,1,0),Vector4.zero});
        var directions=new Vector4[32];directions[0]=Vector3.right;directions[1]=Vector3.left;directions[2]=Vector3.up;directions[3]=Vector3.down;directions[4]=Vector3.forward;directions[5]=Vector3.back;material.SetVectorArray("_PhysicalDirections",directions);
        camera.backgroundColor=Color.black;camera.transform.position=new Vector3(0,0,-5)*scale;pixel=Capture(camera,renderer)[48+96*48];double referenceLight=0;const int referenceSteps=40000;
        for(int i=0;i<referenceSteps;i++){double z=-2+4.0*(i+.5)/referenceSteps;float w=GalaxyStructureV2.Smooth(0,.2f,(float)(1-Math.Abs(z)));referenceLight+=.2*(20+30*w)*Math.Exp(-.3*(z+2))*4/referenceSteps;}
        Near(pixel.r/(referenceLight*PhysicalGalaxyModel.RadianceToSI*1e10),1,.03,"Local radiation replaces coarse radiation without double counting");
        foreach(var temp in new[]{globalK,scatter,globalLight,localLight})UnityEngine.Object.DestroyImmediate(temp);
        c.populations[0].luminositySolar=1000;c.populations[0].sampleCount=256;c.populations[0].sampledLightFraction=1;c.stellarExtinctionSteps=512;
        GalacticDiskGenerator.RegenerateDisk(root,Config(c));root.GetComponent<GalacticDiskObject>().LateUpdate();renderer=root.GetComponent<GalacticDiskObject>().physical;
        var volume=(Material)Get(renderer,"volume");var stars=(Material)Get(renderer,"stellarMaterial");volume.SetTexture("_PhysicalLocalExt0",texture);stars.SetTexture("_PhysicalLocalExt0",texture);volume.SetTexture("_PhysicalEmission",renderer.Stars.partition);
        camera.backgroundColor=Color.black;camera.orthographicSize=1.5f*scale;camera.transform.position=new Vector3(0,0,-5)*scale;
        var image=Capture(camera,renderer);Vector3 sum=Vector3.zero;foreach(var color in image)sum+=new Vector3(color.r,color.g,color.b);sum*=(float)(9.0/(96*96)*4*Math.PI/(PhysicalGalaxyModel.RadianceToSI*1e10));
        Vector3 expected=Vector3.zero;foreach(var star in renderer.Stars.samples)
        {
            int steps=2048;float ds=(star.position.z+1)/steps;double column=0;
            for(int i=0;i<steps;i++){float z=-1+(i+0.5f)*ds,edge=Mathf.Min(1-Mathf.Abs(star.position.x),1-Mathf.Abs(star.position.y),1-Mathf.Abs(z));column+=GalaxyStructureV2.Smooth(0,0.2f,edge)*ds;}
            for(int channel=0;channel<3;channel++)expected[channel]+=star.bandLuminosity[channel]*(float)Math.Exp(-k[channel]*column);
        }
        for(int channel=0;channel<3;channel++)Near(sum[channel]/expected[channel],1,0.04,"Stellar attenuation samples the identical refined medium");
        root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);UnityEngine.Object.DestroyImmediate(texture);HighLogic.LoadedScene=GameScenes.TRACKSTATION;
        report.AppendLine("Actual GPU: analytic external/internal RGB slabs (.004 absolute linear tolerance), replacement lighting without double counting, and per-star refined attenuation agree with reference calculations.");
    }
    private static Texture3D Constant(Color value){var t=new Texture3D(2,2,2,TextureFormat.RGBAFloat,false){wrapMode=TextureWrapMode.Clamp};var data=new Color[8];Fill(data,value);t.SetPixels(data);t.Apply();return t;}
    private static object Invoke(object target,string name,params object[] args){return target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).Invoke(target,args);}
    private static object Get(object target,string name){return target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(target);}
    private static void Near(double value,double expected,double tolerance,string message){Require(Math.Abs(value-expected)<=tolerance,message+" actual="+value+" expected="+expected);}
    private static void Require(bool value,string message){checks++;if(!value)throw new InvalidOperationException("Physical local check failed: "+message);}
}
#endif
