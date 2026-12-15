#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Reflection;
using GalacticDisk;
using UnityEngine;
using UnityEditor;

public static class PhysicalCloseProfile
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static readonly string[] Names={"ThreeRadii","OneAndHalfRadii","AboveDisk","SolInward","SolOutward"};
    private static readonly Vector3[] Eyes={new Vector3(0,10,-60),new Vector3(0,4,-30),new Vector3(0,3,0),new Vector3(8.276f,.0208f,0),new Vector3(8.276f,.0208f,0)};
    public static void Run()
    {
        string folder="PhysicalCloseProfile";Directory.CreateDirectory(folder);var report=new StringBuilder();GameObject root=null;Camera camera=null;Texture2D probe=null;RenderTexture target=null;PhysicalStellarCache.Entry stars=null;PhysicalDiskRenderer renderer=null;
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");HighLogic.LoadedScene=GameScenes.TRACKSTATION;
            var config=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV3Gaia.txt")).GetNode("GalacticDiskDefinition"));config.physical.frameReferenceBody="";config.physical.cacheToDisk=false;config.rotationX=config.rotationY=config.rotationZ=0;config.enableDistantDots=false;
            root=new GameObject("Close V3 profile"){layer=10};GalacticDiskGenerator.RegenerateDisk(root,config);root.GetComponent<GalacticDiskObject>().LateUpdate();renderer=root.GetComponent<GalacticDiskObject>().physical;
            var volume=(Material)typeof(PhysicalDiskRenderer).GetField("volume",Flags).GetValue(renderer);var starMaterial=(Material)typeof(PhysicalDiskRenderer).GetField("stellarMaterial",Flags).GetValue(renderer);stars=(PhysicalStellarCache.Entry)typeof(PhysicalDiskRenderer).GetField("stellarEntry",Flags).GetValue(renderer);
            camera=new GameObject("Close profile camera").AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.cullingMask=1<<10;camera.fieldOfView=50;camera.aspect=1.5f;camera.nearClipPlane=1;camera.farClipPlane=1e20f;camera.allowHDR=true;camera.allowMSAA=false;
            target=new RenderTexture(960,640,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);target.Create();probe=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);
            report.AppendLine("Unity "+Application.unityVersion+" / "+SystemInfo.graphicsDeviceName+" / "+SystemInfo.graphicsDeviceVersion+"; balanced Gaia preset; 960x640, FOV50, volumeRenderScale="+config.physical.volumeRenderScale+". Render + synchronous one-pixel readback, three warmed frames; not KSP FPS.");
            float unit=renderer.WorldScale;var timer=new System.Diagnostics.Stopwatch();
            for(int pose=0;pose<Names.Length;pose++)
            {
                camera.transform.position=Eyes[pose]*unit;camera.transform.LookAt((pose==4?new Vector3(16.552f,.0208f,0):Vector3.zero)*unit,pose==2?Vector3.forward:Vector3.up);
                for(int mode=0;mode<4;mode++)
                {
                    string label=mode==0?"Complete":mode==1?"NoMeshStars":mode==2?"NoScatteredLight":"NoLocalRefinement";
                    typeof(PhysicalDiskRenderer).GetField("stellarEntry",Flags).SetValue(renderer,mode==1?null:stars);volume.SetInt("_PhysicalDirectionCount",mode==2?0:renderer.Field.directions.Length);volume.SetInt("_PhysicalLocalCount",mode==3?0:renderer.Field.localVolumes.Count);starMaterial.SetInt("_PhysicalLocalCount",mode==3?0:renderer.Field.localVolumes.Count);
                    camera.targetTexture=target;Render(camera,target,probe);timer.Restart();for(int frame=0;frame<3;frame++)Render(camera,target,probe);timer.Stop();
                    report.AppendLine(Names[pose]+" / "+label+" = "+(timer.Elapsed.TotalMilliseconds/3).ToString("F3")+" ms");Debug.Log("CLOSE_PROFILE: "+Names[pose]+" / "+label);
                    if(mode==0){camera.targetTexture=null;var pixels=PhysicalRendererChecks.Capture(camera,960,640);PhysicalRendererChecks.Save(pixels,960,640,"Baseline-"+Names[pose],folder);}
                }
            }
            report.AppendLine("Profiling omissions are diagnostic only. NoMeshStars also skips the resolved-light partition fetch. NoLocalRefinement removes local transport refinement from both paths. These are not alternate quality presets.");File.WriteAllText(folder+"/Profile.txt",report.ToString());Debug.Log("GALACTICDISK_CLOSE_PROFILE_PASSED");
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
        finally
        {
            if(renderer!=null)typeof(PhysicalDiskRenderer).GetField("stellarEntry",Flags).SetValue(renderer,stars);if(camera!=null)camera.targetTexture=null;RenderTexture.active=null;if(root!=null){root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);}if(camera!=null)UnityEngine.Object.DestroyImmediate(camera.gameObject);if(target!=null)UnityEngine.Object.DestroyImmediate(target);if(probe!=null)UnityEngine.Object.DestroyImmediate(probe);
        }
    }
    private static void Render(Camera camera,RenderTexture target,Texture2D probe)
    {typeof(PhysicalDiskRenderer).GetMethod("PrepareCamera",Flags).Invoke(UnityEngine.Object.FindObjectOfType<PhysicalDiskRenderer>(),new object[]{camera});camera.Render();RenderTexture.active=target;probe.ReadPixels(new Rect(0,0,1,1),0,0);probe.Apply();}
}
#endif
