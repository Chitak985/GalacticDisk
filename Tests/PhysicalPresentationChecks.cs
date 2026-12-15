#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using GalacticDisk;
using UnityEngine;
using UnityEditor;

public static class PhysicalPresentationChecks
{
    private static int checks;
    private const string Folder="PhysicalPresentationVerification";
    public static void Run()
    {
        try{Directory.CreateDirectory(Folder);KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");Opacity();Edges();File.WriteAllText(Folder+"/Checks.txt","PASS - "+checks+" native Unity checks. Live V3 inside/day/night fades, atmosphere outside disk, whole-image volume+star fading, warped/flared and dust-only membership, ring-hole membership, planet-edge upsampling with invalid central neighbors, opaque preservation and camera-specific perspective/orthographic depth.\n");Debug.Log("GALACTICDISK_V3_PRESENTATION_PASSED: "+checks);}
        catch(Exception error){File.WriteAllText(Folder+"/Failure.txt",error.ToString());Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static void Opacity()
    {
        HighLogic.LoadedScene=GameScenes.TRACKSTATION;FlightGlobals.Bodies=new List<CelestialBody>();
        var p=PhysicalPerformanceChecks.Small();p.volumeRenderScale=1;p.adaptiveVolumeResolution=false;p.cacheStellarExtinction=false;p.cacheViewScattering=false;
        var c=new GalaxyConfig{physical=p,renderMode=DiskRenderMode.Volumetric,enableDistantDots=false};c.volume.rendererVersion=3;
        var root=new GameObject("V3 opacity fixture"){layer=10};var camera=new GameObject("V3 opacity camera").AddComponent<Camera>();camera.cullingMask=1<<10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.nearClipPlane=1;camera.farClipPlane=1e20f;camera.allowHDR=true;
        GalacticDiskGenerator.RegenerateDisk(root,c);root.GetComponent<GalacticDiskObject>().LateUpdate();var owner=root.GetComponent<GalacticDiskObject>();var r=owner.physical;c=owner.config;
        Near(r.PresentationOpacity(camera,Vector3.zero),1,"Neutral default");double normal=Power(PhysicalRendererChecks.Capture(camera,96,64));Require(normal>0,"Inside volume and stars render");
        c.insideOpacityMultiplier=.2f;Near(r.PresentationOpacity(camera,Vector3.zero),.2f,"Live inside multiplier");double faded=Power(PhysicalRendererChecks.Capture(camera,96,64));Require(faded>0&&faded<normal*.4,"Volume and mesh-star image fades together");
        c.insideOpacityMultiplier=0;Require(Power(PhysicalRendererChecks.Capture(camera,96,64))==0,"Zero inside opacity removes all V3 emission");Near(r.PresentationOpacity(camera,Vector3.one*100),1,"Outside returns to full opacity");
        c.insideOpacityMultiplier=.2f;var planet=new GameObject("Atmosphere").AddComponent<CelestialBody>();planet.position=new Vector3d(-600000,0,0);planet.Radius=600000;planet.atmosphere=true;planet.atmosphereDepth=70000;var star=new GameObject("Daylight").AddComponent<CelestialBody>();star.isStar=true;star.position=new Vector3d(1e12,0,0);FlightGlobals.Bodies.Add(planet);FlightGlobals.Bodies.Add(star);
        c.atmosphereOpacityMultiplier=.01f;c.atmosphereNightOpacityMultiplier=.65f;Near(r.PresentationOpacity(camera,Vector3.zero),.002f,"Live day fade stacks with inside");Near(r.PresentationOpacity(camera,Vector3.one*100),.01f,"Atmosphere also fades outside disk");
        star.position=new Vector3d(-1e12,0,0);Near(r.PresentationOpacity(camera,Vector3.zero),.13f,"Live night fade stacks with inside");star.position=new Vector3d(0,1e12,0);float twilight=r.PresentationOpacity(camera,Vector3.zero);Require(twilight>.002f&&twilight<.13f,"Twilight blends continuously");
        planet.atmosphere=false;Near(r.PresentationOpacity(camera,Vector3.zero),.2f,"Airless space retains inside fade");
        FlightGlobals.Bodies.Clear();UnityEngine.Object.DestroyImmediate(planet.gameObject);UnityEngine.Object.DestroyImmediate(star.gameObject);owner.ReleaseRenderer();
        p=new PhysicalGalaxyConfig{resolution=Vector3.one*16};p.populations.Add(new PhysicalPopulation{name="unlit halo",profile=PhysicalProfile.Halo,luminositySolar=0,axesKpc=Vector3.one*5});p.dust.Add(new PhysicalDust{name="warped dust",outerRadiusKpc=10,scaleHeightKpc=.1f,warpOnsetKpc=2,warpReferenceRadiusKpc=10,warpAmplitudeKpc=1,flareOnsetKpc=2,flareRatePerKpc=.1f});c=new GalaxyConfig{physical=p,renderMode=DiskRenderMode.Volumetric,insideOpacityMultiplier=.2f};c.volume.rendererVersion=3;GalacticDiskGenerator.RegenerateDisk(root,c);owner=root.GetComponent<GalacticDiskObject>();owner.LateUpdate();r=owner.physical;
        var dust=p.dust[0];var inside=new Vector3(0,dust.Midplane(7,Mathf.PI*.5f),7);Near(r.PresentationOpacity(camera,inside),.2f,"Dust-only volume follows warped midplane");Near(r.PresentationOpacity(camera,inside+Vector3.up*dust.Height(7)*5),1,"Fade ends above local flared disk");
        owner.ReleaseRenderer();p=new PhysicalGalaxyConfig{resolution=Vector3.one*16};p.populations.Add(new PhysicalPopulation{name="ring",profile=PhysicalProfile.Ring,ringRadiusKpc=4,ringSigmaKpc=.3f,outerRadiusKpc=8,innerHoleKpc=2});c.physical=p;GalacticDiskGenerator.RegenerateDisk(root,c);owner=root.GetComponent<GalacticDiskObject>();owner.LateUpdate();r=owner.physical;Near(r.PresentationOpacity(camera,Vector3.zero),1,"Ring hole is outside");Near(r.PresentationOpacity(camera,Vector3.right*4),.2f,"Ring material is inside");
        owner.ReleaseRenderer();UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);
    }
    private static void Edges()
    {
        Shader volume,shader;GalaxyShaderAssets.LoadPhysical(out volume,out shader);var material=new Material(shader);Texture2D radiance=Texture(8,8),transmission=Texture(8,8),depth=Texture(64,64),background=Texture(64,64);radiance.filterMode=transmission.filterMode=depth.filterMode=FilterMode.Point;var read=Texture(64,64);var target=RenderTexture.GetTemporary(64,64,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);var previous=RenderTexture.active;
        try
        {
            material.SetTexture("_GDPhysicalRadiance",radiance);material.SetTexture("_GDPhysicalTransmission",transmission);material.SetTexture("_GDPhysicalSceneDepth",depth);material.SetFloat("_GDPhysicalLowResolution",1);material.SetVector("_GDPhysicalVolumeSize",new Vector4(8,8,1f/8,1f/8));material.SetFloat("_GDPhysicalVisibility",1);material.SetFloat("_GDPhysicalExposure",1);material.SetFloat("_GDPhysicalRadianceToSI",1);material.SetFloat("_GDPhysicalExactColorConversion",1);material.SetVector("_GDPhysicalDisplayR",Vector3.right);material.SetVector("_GDPhysicalDisplayG",Vector3.up);material.SetVector("_GDPhysicalDisplayB",Vector3.forward);
            foreach(bool orthographic in new[]{false,true})foreach(bool reversed in new[]{false,true})
            {
                float clear=reversed?0:1;for(int y=0;y<8;y++)for(int x=0;x<8;x++){bool planet=x>=3&&x<=4&&y>=3&&y<=4;radiance.SetPixel(x,y,planet?new Color(0,0,0,.5f):new Color(.2f,.1f,.05f,clear));transmission.SetPixel(x,y,Color.white);}radiance.Apply();transmission.Apply();
                for(int y=0;y<64;y++)for(int x=0;x<64;x++){bool planet=x>=24&&x<40&&y>=24&&y<40&&!(x==32&&y==32);depth.SetPixel(x,y,new Color(planet?.5f:clear,0,0));background.SetPixel(x,y,new Color(.08f,.2f,.1f,1));}depth.Apply();background.Apply();
                material.SetVector("_GDPhysicalDepthParams",new Vector4(.3f,200000,orthographic?1:0,reversed?1:0));Graphics.Blit(background,target,material,0);RenderTexture.active=target;read.ReadPixels(new Rect(0,0,64,64),0,0);read.Apply();Color hole=read.GetPixel(32,32),opaque=read.GetPixel(27,27);Require(hole.r>.3f,"A sky gap with all four central samples occluded is repaired: "+orthographic+"/"+reversed);Require(Math.Abs(opaque.r-.08f)+Math.Abs(opaque.g-.2f)+Math.Abs(opaque.b-.1f)<.002,"Opaque planet remains unchanged: "+orthographic+"/"+reversed);
            }
            PhysicalRendererChecks.Save(read.GetPixels(),64,64,"PlanetEdgeRepair",Folder);
        }
        finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);foreach(var item in new UnityEngine.Object[]{material,radiance,transmission,depth,background,read})UnityEngine.Object.DestroyImmediate(item);}
    }
    private static Texture2D Texture(int w,int h){return new Texture2D(w,h,TextureFormat.RGBAFloat,false,true){filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};}
    private static double Power(Color[] pixels){double power=0;foreach(var p in pixels){var c=QualitySettings.activeColorSpace==ColorSpace.Gamma?p.linear:p;power+=c.r+c.g+c.b;}return power;}
    private static void Near(float actual,float expected,string message){Require(Math.Abs(actual-expected)<.00001,message+": "+actual+" / "+expected);}
    private static void Require(bool value,string message){checks++;if(!value)throw new Exception("V3 presentation check failed: "+message);}
}
#endif



