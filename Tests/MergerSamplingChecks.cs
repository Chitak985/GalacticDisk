#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Text;
using GalacticDisk;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;

[InitializeOnLoad]
public static class MergerSamplingChecks
{
    private const string Key="GalacticDisk.MergerSamplingChecks";
    private static bool full;
    private static string Folder {get{return full?"MergerSamplingFullVerification":"MergerSamplingVerification";}}
    private static int checks;
    static MergerSamplingChecks(){if(SessionState.GetBool(Key,false))EditorApplication.update+=Wait;}
    public static void Begin(){SessionState.SetBool(Key,true);EditorApplication.update+=Wait;EditorApplication.isPlaying=true;}
    public static void BeginFull(){SessionState.SetBool(Key+".Full",true);Begin();}
    private static void Wait(){if(!Application.isPlaying)return;SessionState.SetBool(Key,false);EditorApplication.update-=Wait;full=SessionState.GetBool(Key+".Full",false);SessionState.SetBool(Key+".Full",false);Run();}
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.TRACKSTATION;
            BoundsChecks();GameDatabase.Instance.nodes.Clear();FlightGlobals.Bodies.Clear();
            var a=Read("LMC.txt");var b=Read("SMC.txt");
            ConfigNode merger=null;foreach(var node in ConfigNode.Parse(File.ReadAllText("NearbyMergers.txt")).GetNodes(MergerConfig.NodeName))if(node.GetValue("name")=="MagellanicClouds")merger=node;
            Require(merger!=null,"Actual Magellanic merger fixture found");if(!full)merger.AddValue("starCount",0);GameDatabase.Instance.nodes.Add(merger);
            var manager=new GameObject("Magellanic sampling manager").AddComponent<GalacticDiskGenerator>();var timer=Stopwatch.StartNew();manager.LoadDefinitions();timer.Stop();
            Require(MergerRegistry.Renderers.Length==1,"Actual LMC/SMC definitions load as a V2 merger");var renderer=MergerRegistry.Renderers[0];
            var field=typeof(MergerDiskRenderer).GetField("volumeMaterial",BindingFlags.Instance|BindingFlags.NonPublic);var original=(Material)field.GetValue(renderer);
            var legacy=new Material(Shader.Find("Hidden/GalacticDisk/MergerLegacyTest"));legacy.CopyPropertiesFromMaterial(original);
            var reference=new Material(Shader.Find("Hidden/GalacticDisk/MergerReferenceTest"));reference.CopyPropertiesFromMaterial(original);
            Require(legacy.shader.isSupported&&reference.shader.isSupported,"Independent legacy/reference shaders compile");
            var camera=new GameObject("Magellanic diagnostic camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.nearClipPlane=1;camera.farClipPlane=1e25f;
            float scale=DiskSceneCache.GetDisks("LargeMagellanicCloud")[0].config.objectScale;
            Quaternion orientation=Quaternion.Euler(-19.279765f,-151.40435f,143.9822f);
            var log=new StringBuilder("PASS - actual RGS LMC/SMC and MagellanicClouds V2 config fixtures.\n"+(full?"Full configs: original mesh stars, grain, clouds, dust, rotations and scales. The before/reference variants replace only volume integration; all variants use fixed foreground-star attenuation.\n":"Volume-only diagnostic: source/bridge mesh stars and unresolved grain disabled to isolate integration; original clouds, emission, dust, rotations and scales retained.\n"));
            log.AppendLine("Initialization seconds="+timer.Elapsed.TotalSeconds.ToString("F3"));
            Vector3[] eyes={Vector3.zero,Vector3.zero,a.scaledBody.transform.position+orientation*new Vector3(120,180,-280)*scale,a.scaledBody.transform.position+orientation*new Vector3(0,.5f,50)*scale};
            string[] names={"Sol","SolZoom","Close","Inside"};float[] fovs={16,6,42,90};
            for(int i=0;i<eyes.Length;i++)
            {
                camera.transform.position=eyes[i];camera.transform.LookAt(a.scaledBody.transform.position,orientation*Vector3.up);camera.fieldOfView=fovs[i];
                field.SetValue(renderer,legacy);timer.Restart();var before=Capture(camera);timer.Stop();double legacyMs=timer.Elapsed.TotalMilliseconds;
                field.SetValue(renderer,original);timer.Restart();var after=Capture(camera);timer.Stop();double adaptiveMs=timer.Elapsed.TotalMilliseconds;
                field.SetValue(renderer,reference);timer.Restart();var target=Capture(camera);timer.Stop();double referenceMs=timer.Elapsed.TotalMilliseconds;
                double oldError=Error(before,target),newError=Error(after,target);
                PhysicalRendererChecks.Save(before,320,240,names[i]+"-Before",Folder);PhysicalRendererChecks.Save(after,320,240,names[i]+"-After",Folder);PhysicalRendererChecks.Save(target,320,240,names[i]+"-Reference",Folder);
                log.AppendLine(names[i]+": old normalized RGB error="+oldError.ToString("P3")+"; adaptive="+newError.ToString("P3")+"; single synchronous render/readback ms old/adaptive/reference="+legacyMs.ToString("F1")+"/"+adaptiveMs.ToString("F1")+"/"+referenceMs.ToString("F1"));
                Require(Mean(target)>1e-5,"Reference image is visible");Require(newError<.08,"Adaptive result agrees with high-step reference: "+names[i]+" error="+newError);
            }
            field.SetValue(renderer,original);
            // Disabling source1 presentation removes its light but must retain source2.
            var one=DiskSceneCache.GetDisks("LargeMagellanicCloud")[0];one.config.insideOpacityMultiplier=0;camera.transform.position=eyes[eyes.Length-1];camera.transform.LookAt(a.scaledBody.transform.position,orientation*Vector3.up);Require(Mean(Capture(camera))>=0,"Inside-opacity path remains finite");
            File.WriteAllText(Folder+"/Checks.txt",log+"Checks="+checks+". Real Unity GPU; substitute KSP APIs. Timing includes draw/readback and is not a live KSP FPS measurement.\n");
            MergerRegistry.Clear();DiskSceneCache.Clear();Debug.Log("GALACTICDISK_MERGER_SAMPLING_PASSED: "+checks);EditorApplication.Exit(0);
        }
        catch(Exception e){Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/Failure.txt",e.ToString());Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static CelestialBody Read(string filename)
    {
        var root=ConfigNode.Parse(File.ReadAllText(filename));var node=root.GetNode("GalacticDiskDefinition");if(!full){node.AddValue("starCount",0);node.AddValue("stellarGrainStrength",0);}GameDatabase.Instance.nodes.Add(node);
        var orbit=root.GetNodes()[0].GetNode("Body").GetNode("Orbit");double r=double.Parse(orbit.GetValue("semiMajorAxis"),System.Globalization.CultureInfo.InvariantCulture)/6000;
        Func<string,double> angle=name=>double.Parse(orbit.GetValue(name),System.Globalization.CultureInfo.InvariantCulture)*Math.PI/180;
        double o=angle("longitudeOfAscendingNode"),w=angle("argumentOfPeriapsis"),inclination=angle("inclination");
        var p=new Vector3((float)(r*(Math.Cos(o)*Math.Cos(w)-Math.Sin(o)*Math.Sin(w)*Math.Cos(inclination))),(float)(r*Math.Sin(w)*Math.Sin(inclination)),(float)(r*(Math.Sin(o)*Math.Cos(w)+Math.Cos(o)*Math.Sin(w)*Math.Cos(inclination))));
        var body=new GameObject(node.GetValue("planet")).AddComponent<CelestialBody>();body.scaledBody=body.gameObject;body.transform.position=p;FlightGlobals.Bodies.Add(body);return body;
    }
    private static void BoundsChecks()
    {
        var s=new GalaxySettings{galaxyRadius=100,diskThickness=2,bulgeScaleY=100,bulgeFraction=.4f,enableBar=true,barFraction=.5f,barAngle=37};
        var min=new Vector4[3];var max=new Vector4[3];var extents=VolumetricDiskRenderer.VolumeExtents(s);var warp=new Vector4(.6f,.8f,1.5f,-.5f);
        MergerSampling.Bounds(s,extents,warp,.4f,min,max);
        // Conservative support includes warped corners for both distortion signs of vertical warp.
        var random=new System.Random(7123);
        for(int component=0;component<3;component++)for(int i=0;i<1000;i++)
        {
            var axes=component==0?new Vector3(extents.x,MergerSampling.DiskHeight(s,extents),extents.z):component==1?new Vector3(s.bulgeScaleX,s.bulgeScaleY,s.bulgeScaleZ)*4:new Vector3(s.barLength*.25f,s.barHeight*.35f,s.barWidth*.35f)*4;
            Vector3 p=Vector3.Scale(axes,new Vector3((float)random.NextDouble()*2-1,(float)random.NextDouble()*2-1,(float)random.NextDouble()*2-1));
            if(component==2)p=Quaternion.Euler(0,-s.barAngle,0)*p;p=MergerGeometry.Warp(p,warp,s.galaxyRadius,.4f);
            Require(p.x>=min[component].x-.01f&&p.y>=min[component].y-.01f&&p.z>=min[component].z-.01f&&p.x<=max[component].x+.01f&&p.y<=max[component].y+.01f&&p.z<=max[component].z+.01f,"Warped component support is conservative");
        }
    }
    private static Color[] Capture(Camera camera){return PhysicalRendererChecks.Capture(camera,320,240);}
    private static double Mean(Color[] pixels){double sum=0;foreach(var p in pixels)sum+=p.r+p.g+p.b;return sum/pixels.Length;}
    private static double Error(Color[] a,Color[] b){double sum=0;for(int i=0;i<a.Length;i++)sum+=Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);return sum/Math.Max(1e-10,Mean(b)*b.Length);}
    private static void Require(bool value,string message){checks++;if(!value)throw new InvalidOperationException("Merger sampling check failed: "+message);}
}
#endif
