#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using GalacticDisk;
using UnityEngine;

public static class V3MilkyWayPerformanceCapture
{
    public static void Run()
    {
        const string folder="V3MilkyWayPerformance";Directory.CreateDirectory(folder);var report=new StringBuilder();
        var original=GalaxyConfig.FromConfigNode(ConfigNode.Parse(File.ReadAllText("MilkyWayV3Gaia.txt")).GetNode("GalacticDiskDefinition"));
        var options=PhysicalObservation.Prepare(original.physical.Snapshot());options.cacheToDisk=false;
        var clock=System.Diagnostics.Stopwatch.StartNew();var field=PhysicalGalaxyCache.Acquire(options);var stars=PhysicalStellarCache.Acquire(options,field.field);clock.Stop();
        report.AppendLine("PASS - full balanced Milky Way preset, Unity "+Application.unityVersion+" / "+SystemInfo.graphicsDeviceName+" / "+SystemInfo.graphicsDeviceVersion);
        report.AppendLine("Cold generation and resource setup="+clock.Elapsed.TotalSeconds.ToString("F3")+" s; field="+(field.field.TextureBytes/1048576d).ToString("F2")+" MiB; stars="+((stars.field.TextureBytes+stars.field.MeshBytes)/1048576d).ToString("F2")+" MiB; managed heap after generation="+(GC.GetTotalMemory(false)/1048576d).ToString("F1")+" MiB. Camera buffers, transient peaks and driver allocation are additional; Mono's process working-set counter is unavailable on this test host.");
        var camera=new GameObject("Milky Way benchmark camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.aspect=16f/9;camera.fieldOfView=60;camera.nearClipPlane=.1f;camera.farClipPlane=1e7f;camera.allowHDR=true;camera.allowMSAA=false;
        var root=new GameObject("Milky Way benchmark"){layer=10};HighLogic.LoadedScene=GameScenes.MAINMENU;
        var target=new RenderTexture(1920,1080,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);target.Create();var probe=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);Color[] reference=null;
        try
        {
            foreach(int mode in new[]{0,1,2})
            {
                string label=mode==0?"FullResolution":mode==1?"BalancedUncached":"BalancedCached";var cfg=MainMenuGalaxy.PresentationConfig(original);cfg.physical.cacheToDisk=false;cfg.physical.volumeRenderScale=mode==0?1:.5f;cfg.physical.cacheMainMenuFrames=mode==2;
                root.transform.position=original.mainMenuPosition;GalacticDiskGenerator.RegenerateDisk(root,cfg);root.GetComponent<GalacticDiskObject>().LateUpdate();var renderer=root.GetComponent<GalacticDiskObject>().physical;
                camera.targetTexture=target;camera.Render();RenderTexture.active=target;probe.ReadPixels(new Rect(0,0,1,1),0,0);probe.Apply();
                clock.Restart();for(int frame=0;frame<6;frame++){camera.Render();RenderTexture.active=target;probe.ReadPixels(new Rect(0,0,1,1),0,0);probe.Apply();}clock.Stop();
                report.AppendLine(label+": 1920x1080 render + 1-pixel synchronous GPU readback mean="+(clock.Elapsed.TotalMilliseconds/6).ToString("F3")+" ms; prepared draws="+renderer.FullFrameRenders+"; cache reuses="+renderer.CachedFrameReuses+". Not live KSP FPS.");
                camera.targetTexture=null;var pixels=PhysicalRendererChecks.Capture(camera,960,540);PhysicalRendererChecks.Save(pixels,960,540,label,folder);
                if(mode==0)reference=pixels;else{double residual=0,power=0;for(int i=0;i<pixels.Length;i++){var a=QualitySettings.activeColorSpace==ColorSpace.Gamma?pixels[i].linear:pixels[i];var b=QualitySettings.activeColorSpace==ColorSpace.Gamma?reference[i].linear:reference[i];residual+=Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b);power+=b.r+b.g+b.b;}report.AppendLine(label+": relative linear HDR L1 vs full-resolution volume="+(residual/Math.Max(1e-30,power)).ToString("G8")+". Both use the balanced physical field, full-resolution stars and identical cameras.");}
            }
            report.AppendLine("Only the volume ray pass is downsampled; resolved stars remain full resolution. Cached mode traces once for a stationary menu camera and copies current foreground depth on subsequent frames. The physical preset uses lower bake grids and fewer weighted tracers than the previous high-quality model, with unchanged component luminosities and physical scale heights. This comparison isolates render resolution/caching, not convergence of the coarser physical bake.");
            HighLogic.LoadedScene=GameScenes.TRACKSTATION;var live=original.Copy();live.physical.cacheToDisk=false;live.physical.frameReferenceBody="";live.rotationX=live.rotationY=live.rotationZ=0;live.enableDistantDots=false;root.transform.position=Vector3.zero;
            GalacticDiskGenerator.RegenerateDisk(root,live);root.GetComponent<GalacticDiskObject>().LateUpdate();float unit=root.GetComponent<GalacticDiskObject>().physical.WorldScale;camera.fieldOfView=50;camera.aspect=1.5f;camera.farClipPlane=1e20f;camera.nearClipPlane=1;
            string[] names={"FaceOn","Oblique","EdgeOn","SolInward","SolOutward"};Vector3[] eye={new Vector3(0,52,0),new Vector3(-25,28,-39),new Vector3(0,1.5f,-52),new Vector3(8.276f,.0208f,0),new Vector3(8.276f,.0208f,0)};
            for(int i=0;i<names.Length;i++)
            {
                camera.transform.position=eye[i]*unit;camera.transform.LookAt((i==4?new Vector3(16.552f,.0208f,0):Vector3.zero)*unit,i==0?Vector3.forward:Vector3.up);clock.Restart();var view=PhysicalRendererChecks.Capture(camera,960,640);clock.Stop();
                double power=0;foreach(var pixel in view)power+=pixel.r+pixel.g+pixel.b;if(power<=0)throw new Exception("Empty balanced V3 view: "+names[i]);PhysicalRendererChecks.Save(view,960,640,"Balanced-"+names[i],folder);
                report.AppendLine("Balanced live "+names[i]+": 960x640 first render/full readback "+clock.Elapsed.TotalMilliseconds.ToString("F2")+" ms; finite and visible; fixed exposure 200000, original physical scale heights, half-size volume/full-size stars. Not live KSP FPS.");
            }
            File.WriteAllText(folder+"/Benchmark.txt",report.ToString());Debug.Log("GALACTICDISK_V3_MILKYWAY_BENCHMARK_PASSED");
        }
        finally{camera.targetTexture=null;RenderTexture.active=null;root.GetComponent<GalacticDiskObject>().ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(probe);PhysicalStellarCache.Release(stars);PhysicalGalaxyCache.Release(field);}
    }
}
#endif
