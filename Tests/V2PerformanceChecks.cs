#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class V2PerformanceChecks
{
    public static void Baseline() { Execute(true); }
    public static void Run() { Execute(false); }
    private static void Execute(bool baseline)
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame"); HighLogic.LoadedScene=GameScenes.SPACECENTER;
            string folder=baseline?"V2PerformanceBaseline":"V2PerformanceVerification"; Directory.CreateDirectory(folder);
            var rows=new List<string>();
            var camera=new GameObject("V2 performance camera").AddComponent<Camera>(); camera.cullingMask=1<<10;
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.black; camera.fieldOfView=60; camera.farClipPlane=10000;
            var roots=new List<GameObject>();
            for(int i=0;i<5;i++)
            {
                var c=RendererVersionChecks.LegacyConfig("Spiral"); c.volume.rendererVersion=2; c.starCount=1;
                c.volume.cloudResolution=128; c.volume.dustCloudCount=80; c.volume.starFormingRegionCount=40; c.volume.volumeSteps=192;
                c.rotationX=0; c.rotationY=0; c.insideOpacityMultiplier=1;
                var root=new GameObject("Performance galaxy "+i) {layer=10}; root.transform.position=new Vector3(i*5,0,i*4);
                GalacticDiskGenerator.RegenerateDisk(root,c); root.GetComponent<GalacticDiskObject>().LateUpdate(); roots.Add(root);
            }
            if(!baseline) RendererVersionChecks.Require(GalaxyStructureField.ActiveCount==1,"Five matching galaxies share one cached light profile");
            foreach(int count in new[] {1,5})
            foreach(bool inside in new[] {false,true})
            {
                for(int i=0;i<roots.Count;i++) roots[i].SetActive(i<count);
                camera.transform.position=inside?new Vector3(0,0.2f,15):new Vector3(0,150,-210);
                camera.transform.rotation=inside?Quaternion.Euler(0,20,0):Quaternion.LookRotation(-camera.transform.position);
                string name=count+"-"+(inside?"inside":"outside");
                var image=RendererVersionChecks.Capture(camera,480,320); File.WriteAllBytes(folder+"/"+name+".rgb",image);
                long brightness=0; foreach(byte value in image) brightness+=value;
                RendererVersionChecks.Require(brightness>10000,"Stress view renders: "+name);
                double time=Measure(camera); rows.Add(name+"="+time.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                if(!baseline)
                {
                    var expected=File.ReadAllLines("V2PerformanceBaseline/Timing.txt");
                    double before=0;
                    foreach(string row in expected) if(row.StartsWith(name+"=")) before=double.Parse(row.Substring(name.Length+1),System.Globalization.CultureInfo.InvariantCulture);
                    rows.Add(name+"-speedup="+(before/time).ToString("F2",System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            if(!baseline)
            {
                foreach(var root in roots) root.GetComponent<GalacticDiskObject>().config.insideOpacityMultiplier=0;
                camera.transform.position=new Vector3(0,0.2f,15); camera.transform.rotation=Quaternion.Euler(0,20,0);
                var hidden=RendererVersionChecks.Capture(camera,480,320);
                long sum=0; foreach(byte value in hidden) sum+=value;
                RendererVersionChecks.Require(sum==0 && DiskRenderOrder.Stats(camera).detailDraws==0,"Fully faded inside views submit no detailed draws");
            }
            foreach(var root in roots) { root.GetComponent<GalacticDiskObject>().ReleaseRenderer(); UnityEngine.Object.DestroyImmediate(root); }
            if(!baseline) RendererVersionChecks.Require(GalaxyStructureField.ActiveCount==0,"Stress cases release cached profiles");
            UnityEngine.Object.DestroyImmediate(camera.gameObject);
            File.WriteAllLines(folder+"/Timing.txt",rows);
            File.WriteAllText(folder+"/Performance.txt","PASS - Unity "+Application.unityVersion+".\nOne/five overlapping V2 galaxies at 960x540, outside and inside; three warm synchronous render/readback samples.\nShader quality: 192 maximum steps, 128 cloud resolution. No PNG encoding or generation in timings.\nKSP APIs are substitutes. This is not a live KSP FPS benchmark.\n");
            Debug.Log(baseline?"GALACTICDISK_V2_PERFORMANCE_BASELINE_SAVED":"GALACTICDISK_V2_PERFORMANCE_PASSED");
        }
        catch(Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
    private static double Measure(Camera camera)
    {
        var target=RenderTexture.GetTemporary(960,540,24,RenderTextureFormat.ARGB32); var old=RenderTexture.active;
        var image=new Texture2D(960,540,TextureFormat.RGB24,false);
        try
        {
            camera.targetTexture=target;
            foreach(var volume in UnityEngine.Object.FindObjectsOfType<VolumetricDiskRenderer>()) RendererVersionChecks.Invoke(volume,"PrepareCamera",camera);
            camera.Render(); RenderTexture.active=target; image.ReadPixels(new Rect(0,0,960,540),0,0);
            var timer=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<3;i++) { camera.Render(); RenderTexture.active=target; image.ReadPixels(new Rect(0,0,960,540),0,0); }
            timer.Stop(); return timer.Elapsed.TotalMilliseconds/3;
        }
        finally { camera.targetTexture=null; RenderTexture.active=old; RenderTexture.ReleaseTemporary(target); UnityEngine.Object.DestroyImmediate(image); }
    }
}
#endif
