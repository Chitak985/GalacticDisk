#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Reflection;
using GalacticDisk;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

[InitializeOnLoad]
public static class PhysicalCloseBenchmark
{
    private const string Key="GalacticDisk.CloseBenchmark";
    private static readonly string[] Views={"ThreeRadii","OneAndHalfRadii","AboveDisk","SolInward","SolOutward"};
    private static readonly Vector3[] Eyes={new Vector3(0,10,-60),new Vector3(0,4,-30),new Vector3(0,3,0),new Vector3(8.276f,.0208f,0),new Vector3(8.276f,.0208f,0)};
    static PhysicalCloseBenchmark(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Begin(){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);SessionState.SetBool(Key,true);SessionState.SetBool(Key+".failed",false);EditorApplication.isPlaying=true;}
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)EditorApplication.delayCall+=Run;
        else if(state==PlayModeStateChange.EnteredEditMode){SessionState.SetBool(Key,false);EditorApplication.Exit(SessionState.GetBool(Key+".failed",false)?1:0);}
    }
    private static void Run()
    {
        const string folder="PhysicalCloseBenchmark";Directory.CreateDirectory(folder);var report=new StringBuilder();GameObject root=null;Camera camera=null;RenderTexture target=null;Texture2D probe=null;PhysicalGalaxyCache.Entry field=null;PhysicalStellarCache.Entry stars=null;
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.TRACKSTATION;
            var original=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV3Gaia.txt")).GetNode("GalacticDiskDefinition"));original.physical.frameReferenceBody="";original.physical.cacheToDisk=false;original.rotationX=original.rotationY=original.rotationZ=0;original.enableDistantDots=false;
            var options=PhysicalObservation.Prepare(original.physical.Snapshot());field=PhysicalGalaxyCache.Acquire(options);stars=PhysicalStellarCache.Acquire(options,field.field);
            camera=new GameObject("Close benchmark camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.fieldOfView=50;camera.aspect=1.5f;camera.nearClipPlane=1;camera.farClipPlane=1e20f;camera.allowHDR=true;camera.allowMSAA=false;
            target=new RenderTexture(960,640,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);target.Create();probe=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);root=new GameObject("Close benchmark galaxy"){layer=10};
            report.AppendLine("Unity "+Application.unityVersion+" / "+SystemInfo.graphicsDeviceName+" / "+SystemInfo.graphicsDeviceVersion+"; 960x640, FOV50, matching Gaia physical field/176000 stellar samples/exposure200000. Three warmed renders + one-pixel synchronous readback; not live KSP FPS.");
            var reference=new Color[Views.Length][];var timer=new System.Diagnostics.Stopwatch();
            for(int mode=0;mode<4;mode++)
            {
                string label=mode==0?"Direct":mode==1?"StellarCache":mode==2?"BothCaches":"AdaptiveBoth";var config=original.Copy();config.physical.cacheStellarExtinction=mode>0;config.physical.cacheViewScattering=mode>1;config.physical.adaptiveVolumeResolution=mode>2;
                GalacticDiskGenerator.RegenerateDisk(root,config);root.GetComponent<GalacticDiskObject>().LateUpdate();var renderer=root.GetComponent<GalacticDiskObject>().physical;float unit=renderer.WorldScale;if(!ReferenceEquals(renderer.Field,field.field)||!ReferenceEquals(renderer.Stars,stars.field))throw new Exception("Rendering switches changed the physical cache identity");
                for(int i=0;i<Views.Length;i++)
                {
                    Vector3 look=i==4?new Vector3(16.552f,.0208f,0):Vector3.zero;camera.transform.position=Eyes[i]*unit;camera.transform.LookAt(look*unit,i==2?Vector3.forward:Vector3.up);camera.targetTexture=target;
                    timer.Restart();Render(camera,target,probe);timer.Stop();double cold=timer.Elapsed.TotalMilliseconds;timer.Restart();for(int frame=0;frame<3;frame++)Render(camera,target,probe);timer.Stop();double warm=timer.Elapsed.TotalMilliseconds/3;
                    report.AppendLine(label+" / "+Views[i]+": first="+cold.ToString("F3")+" ms; warm="+warm.ToString("F3")+" ms; view cache="+(renderer.AccelerationBytes/1048576d).ToString("F2")+" MiB; shared positions="+(renderer.Stars.GpuPositionBytes/1048576d).ToString("F2")+" MiB; dispatch preparations="+renderer.ScatteringCacheUpdates+" / "+renderer.StellarCacheUpdates);
                    camera.targetTexture=null;var pixels=PhysicalRendererChecks.Capture(camera,960,640);PhysicalRendererChecks.Save(pixels,960,640,label+"-"+Views[i],folder);
                    if(mode==0)reference[i]=pixels;else
                    {
                        double difference=0,power=0,absolute=0;for(int p=0;p<pixels.Length;p++){var a=QualitySettings.activeColorSpace==ColorSpace.Gamma?pixels[p].linear:pixels[p];var b=QualitySettings.activeColorSpace==ColorSpace.Gamma?reference[i][p].linear:reference[i][p];difference+=Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b);power+=b.r+b.g+b.b;absolute+=Math.Abs(pixels[p].r-reference[i][p].r)+Math.Abs(pixels[p].g-reference[i][p].g)+Math.Abs(pixels[p].b-reference[i][p].b);}
                        report.AppendLine(label+" / "+Views[i]+": relative displayed-linear L1="+(difference/Math.Max(1e-20,power)).ToString("G8")+"; display-channel MAE="+(absolute/(3*pixels.Length)).ToString("G8"));
                        double error=difference/Math.Max(1e-20,power),limit=mode==1?1e-6:mode==2?.03:.06;if(double.IsNaN(error)||double.IsInfinity(error)||error>limit)throw new Exception(label+" quality regression in "+Views[i]+": "+error+" > "+limit);
                    }
                    camera.targetTexture=target;timer.Restart();for(int frame=0;frame<3;frame++){camera.transform.position=(Eyes[i]+new Vector3(.0001f*(frame+1),0,0))*unit;Render(camera,target,probe);}timer.Stop();report.AppendLine(label+" / "+Views[i]+": moving observer="+(timer.Elapsed.TotalMilliseconds/3).ToString("F3")+" ms");Debug.Log("CLOSE_BENCHMARK: "+label+" / "+Views[i]);
                }
            }
            camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(target);target=new RenderTexture(1920,1080,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);target.Create();camera.aspect=1920f/1080;
            report.AppendLine("1920x1080, FOV50: same model and exposure; three warmed renders and three moving-eye renders. Resolution changes projection/aspect, so compare only matching 1080p pairs.");
            for(int mode=0;mode<2;mode++)
            {
                string label=mode==0?"Direct1080":"AdaptiveBoth1080";var config=original.Copy();config.physical.cacheStellarExtinction=config.physical.cacheViewScattering=config.physical.adaptiveVolumeResolution=mode>0;
                GalacticDiskGenerator.RegenerateDisk(root,config);root.GetComponent<GalacticDiskObject>().LateUpdate();var renderer=root.GetComponent<GalacticDiskObject>().physical;float unit=renderer.WorldScale;
                for(int i=0;i<Views.Length;i++)
                {
                    camera.transform.position=Eyes[i]*unit;camera.transform.LookAt((i==4?new Vector3(16.552f,.0208f,0):Vector3.zero)*unit,i==2?Vector3.forward:Vector3.up);camera.targetTexture=target;Render(camera,target,probe);
                    timer.Restart();for(int frame=0;frame<3;frame++)Render(camera,target,probe);timer.Stop();double warm=timer.Elapsed.TotalMilliseconds/3;
                    timer.Restart();for(int frame=0;frame<3;frame++){camera.transform.position=(Eyes[i]+new Vector3(.0001f*(frame+1),0,0))*unit;Render(camera,target,probe);}timer.Stop();
                    report.AppendLine(label+" / "+Views[i]+": warm="+warm.ToString("F3")+" ms; moving="+(timer.Elapsed.TotalMilliseconds/3).ToString("F3")+" ms; view cache="+(renderer.AccelerationBytes/1048576d).ToString("F2")+" MiB; shared positions="+(renderer.Stars.GpuPositionBytes/1048576d).ToString("F2")+" MiB");Debug.Log("CLOSE_BENCHMARK: "+label+" / "+Views[i]);
                }
            }
            File.WriteAllText(folder+"/Results.txt",report.ToString());Debug.Log("GALACTICDISK_CLOSE_BENCHMARK_PASSED");
        }
        catch(Exception error){File.WriteAllText(folder+"/Failure.txt",error+"\n"+report);Debug.LogException(error);SessionState.SetBool(Key+".failed",true);}
        finally
        {
            if(camera!=null)camera.targetTexture=null;RenderTexture.active=null;if(root!=null){root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);}if(camera!=null)UnityEngine.Object.DestroyImmediate(camera.gameObject);if(target!=null)UnityEngine.Object.DestroyImmediate(target);if(probe!=null)UnityEngine.Object.DestroyImmediate(probe);PhysicalStellarCache.Release(stars);PhysicalGalaxyCache.Release(field);EditorApplication.isPlaying=false;
        }
    }
    private static void Render(Camera camera,RenderTexture target,Texture2D probe)
    {camera.Render();RenderTexture.active=target;probe.ReadPixels(new Rect(0,0,1,1),0,0);probe.Apply();}
}
#endif
