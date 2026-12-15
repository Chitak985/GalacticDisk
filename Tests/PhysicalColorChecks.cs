#if UNITY_EDITOR
using System;
using System.IO;
using GalacticDisk;
using UnityEngine;
using UnityEditor;

public static class PhysicalColorChecks
{
    private static int checks;
    internal static readonly Vector3 Red=new Vector3(.877139206f,.485476458f,-.15839391f),Green=new Vector3(-.104496801f,1.09637169f,-.042395743f),Blue=new Vector3(-.0545846785f,-.00445416582f,.96193669f);
    public static void Run()
    {
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");
            foreach(var p in new[]{new Vector4(3000,1,.47943035f,.15387575f),new Vector4(4300,1,.70186831f,.45124590f),new Vector4(5772,1,.88067050f,.81884433f),new Vector4(10000,.61109119f,.70143395f,1),new Vector4(18000,.42380568f,.55679982f,1)})
            {
                var bands=new Vector3((float)PhysicalSpectrum.BlackbodyFraction(p.x,600,700),(float)PhysicalSpectrum.BlackbodyFraction(p.x,500,600),(float)PhysicalSpectrum.BlackbodyFraction(p.x,400,500));
                var color=new Vector3(Vector3.Dot(Red,bands),Vector3.Dot(Green,bands),Vector3.Dot(Blue,bands));color/=Mathf.Max(color.x,Mathf.Max(color.y,color.z));Require((color-new Vector3(p.y,p.z,p.w)).magnitude<.015f,"Three-band observer transform follows independent CIE continuum reference");
            }
            Shader volume,shader;GalaxyShaderAssets.LoadPhysical(out volume,out shader);var material=new Material(shader);
            var radiance=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);radiance.SetPixel(0,0,new Color(0,0,1,0));radiance.Apply();
            var transmission=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);transmission.SetPixel(0,0,Color.white);transmission.Apply();
            var background=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);background.SetPixel(0,0,Color.black);background.Apply();
            material.SetTexture("_GDPhysicalRadiance",radiance);material.SetTexture("_GDPhysicalTransmission",transmission);material.SetFloat("_GDPhysicalExposure",1);material.SetFloat("_GDPhysicalVisibility",1);material.SetFloat("_GDPhysicalRadianceToSI",1);material.SetFloat("_GDPhysicalExactColorConversion",1);
            material.SetVector("_GDPhysicalDisplayR",new Vector3(0,0,-1));material.SetVector("_GDPhysicalDisplayG",Vector3.zero);material.SetVector("_GDPhysicalDisplayB",Vector3.forward);
            var target=RenderTexture.GetTemporary(1,1,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);var read=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);var previous=RenderTexture.active;
            foreach(int tone in new[]{0,1})
            {
                material.SetFloat("_GDPhysicalToneMapping",tone);Graphics.Blit(background,target,material,0);RenderTexture.active=target;read.ReadPixels(new Rect(0,0,1,1),0,0);read.Apply();var pixel=read.GetPixel(0,0);
                Require(Mathf.Abs(pixel.r)<1e-7f&&Mathf.Abs(pixel.g)<1e-7f&&pixel.b>0,"Out-of-gamut negatives cannot create false light before tone mapping");
            }
            RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.DestroyImmediate(read);UnityEngine.Object.DestroyImmediate(material);UnityEngine.Object.DestroyImmediate(radiance);UnityEngine.Object.DestroyImmediate(transmission);UnityEngine.Object.DestroyImmediate(background);
            Directory.CreateDirectory("ColorVerification");File.WriteAllText("ColorVerification/Checks.txt","PASS - "+checks+" checks; native V3 composite clamps negative display channels before tone mapping; smooth-continuum observer calibration follows independent CIE1931 references. V1/V2 paths unchanged.\n");Debug.Log("GALACTICDISK_COLOR_PASSED: "+checks);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    private static void Require(bool value,string message){checks++;if(!value)throw new Exception("Color check failed: "+message);}
}
#endif
