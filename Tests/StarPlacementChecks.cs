#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class StarPlacementChecks
{
    private static int checks;
    public static void Run()
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame"); HighLogic.LoadedScene=GameScenes.SPACECENTER;
            foreach(float radius in new[] {0.5f,100f,1000f})
            foreach(float fraction in new[] {0.05f,0.32f,1f,10f})
            {
                var c=new GalaxyConfig {galaxyRadius=radius,diskScaleLengthFraction=fraction,armCount=0,bulgeFraction=0};
                UnityEngine.Random.InitState(53483); double mean=0; int central=0;
                for(int i=0;i<20000;i++)
                {
                    bool between; Vector3 p=GalacticDiskGenerator.GenerateDiskStar(c,out between);
                    float r=new Vector2(p.x,p.z).magnitude/radius;
                    Check(r>0 && r<=1.00001f,"Particle radius stays positive and bounded"); mean+=r;
                    if(r<0.01f) central++;
                }
                Check(Math.Abs(mean/20000-ExpectedMean(fraction))<0.015,"Particle disk has an area-weighted exponential profile");
                if(fraction>=0.32f) Check(central<50,"Particle stars do not form a central needle");
            }
            var settings=new GalaxySettings {rendererVersion=2,starCount=100000,bulgeFraction=0,enableStarFormation=false,armCount=0};
            var stars=GalaxyStarGenerator.Generate(settings,null); int zero=0, near=0; double total=0;
            foreach(var star in stars)
            {
                float r=new Vector2(star.position.x,star.position.z).magnitude/settings.galaxyRadius;
                if(r==0) zero++; if(r<0.01f) near++; total+=r;
            }
            Check(zero==0 && near<200,"V2 stars do not stack on the vertical axis");
            Check(Math.Abs(total/stars.Length-ExpectedMean(settings.diskScaleLengthFraction))<0.008,"V2 stars follow the same surface-density profile");
            var repeated=GalaxyStarGenerator.Generate(settings,null);
            for(int i=0;i<100;i++) Check(stars[i].position==repeated[i].position,"Fixed-seed V2 generation stays repeatable");
            GrainChecks();
            Directory.CreateDirectory("StarPlacementVerification");
            File.WriteAllText("StarPlacementVerification/StarPlacement.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checks.\n"+
                "Particle/V2 radial distributions, tiny/large radii and scale lengths, no exact-axis stack, seed repeatability;\n"+
                "close top/bottom views match disabled grain exactly, distant grain remains visible. KSP APIs are substitutes.\n");
            Debug.Log("GALACTICDISK_STAR_PLACEMENT_PASSED: "+checks);
        }
        catch(Exception error) {Debug.LogException(error); EditorApplication.Exit(1);}
    }
    private static double ExpectedMean(double f)
    {
        double b=1/f, e=Math.Exp(-b);
        return 2*f*(1-e*(1+b+b*b/2))/(1-e*(1+b));
    }
    private static void GrainChecks()
    {
        Directory.CreateDirectory("StarPlacementVerification"); Directory.CreateDirectory("RendererV2Verification");
        var c=RendererVersionChecks.LegacyConfig("Spiral"); c.volume.rendererVersion=2; c.starCount=0;
        c.rotationX=c.rotationY=c.rotationZ=0; c.insideOpacityMultiplier=1;
        var root=new GameObject("Grain close view"){layer=10}; GalacticDiskGenerator.RegenerateDisk(root,c);
        var owner=root.GetComponent<GalacticDiskObject>(); owner.LateUpdate();
        var material=(Material)typeof(VolumetricDiskRenderer).GetField("volumeMaterial",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(owner.volume);
        var camera=new GameObject("Grain camera").AddComponent<Camera>(); camera.cullingMask=1<<10;
        camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.black; camera.farClipPlane=1000;
        camera.orthographic=true; camera.orthographicSize=8;
        foreach(bool below in new[] {false,true})
        {
            camera.transform.position=new Vector3(0,below?-30:30,0); camera.transform.LookAt(Vector3.zero,Vector3.forward);
            camera.name=below?"Close-bottom-plain":"Close-top-plain";
            material.SetFloat("_GrainStrength",0); var plain=RendererVersionChecks.Capture(camera,600,400);
            camera.name=below?"Close-bottom-grain":"Close-top-grain";
            material.SetFloat("_GrainStrength",1); var grain=RendererVersionChecks.Capture(camera,600,400);
            long error=0, light=0; for(int i=0;i<plain.Length;i++) {error+=Math.Abs(plain[i]-grain[i]); light+=plain[i];}
            Check(light>10000,"Close view actually renders the galaxy");
            Check(error==0,"Close "+(below?"bottom":"top")+" view has no flat dot carpet");
        }
        camera.orthographic=false; camera.fieldOfView=48; camera.transform.position=new Vector3(-70,140,-190); camera.transform.LookAt(Vector3.zero);
        camera.name="Exterior-plain";
        material.SetFloat("_GrainStrength",0); var distantPlain=RendererVersionChecks.Capture(camera,960,640);
        camera.name="Exterior-grain";
        material.SetFloat("_GrainStrength",1); var distantGrain=RendererVersionChecks.Capture(camera,960,640);
        long difference=0; for(int i=0;i<distantPlain.Length;i++) difference+=Math.Abs(distantPlain[i]-distantGrain[i]);
        Check(difference>10000,"Unresolved grain still works in an exterior view");
        owner.ReleaseRenderer(); UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(camera.gameObject);
    }
    private static void Check(bool value,string message) {checks++; if(!value) throw new Exception("Star placement check failed: "+message);}
}
#endif
