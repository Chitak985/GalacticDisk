#if UNITY_EDITOR
using System;
using System.IO;
using GalacticDisk;
using UnityEngine;
using UnityEditor;

public static class PhysicalMenuDepthChecks
{
    public static void Run()
    {
        Material material=null;Texture2D radiance=null,transmission=null,depth=null,background=null,read=null;RenderTexture target=null;
        var previous=RenderTexture.active;var z=Shader.GetGlobalVector("_ZBufferParams");var projection=Shader.GetGlobalVector("_ProjectionParams");
        try
        {
            KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");Shader volume,composite;GalaxyShaderAssets.LoadPhysical(out volume,out composite);material=new Material(composite);
            radiance=Pixel(new Color(.2f,.1f,.05f,0));transmission=Pixel(Color.white);depth=Pixel(Color.clear);background=Pixel(new Color(.08f,.2f,.1f,1));
            material.SetTexture("_GDPhysicalRadiance",radiance);material.SetTexture("_GDPhysicalTransmission",transmission);material.SetTexture("_GDPhysicalSceneDepth",depth);material.SetFloat("_GDPhysicalMaskForeground",1);material.SetFloat("_GDPhysicalVisibility",1);material.SetFloat("_GDPhysicalExposure",1);material.SetFloat("_GDPhysicalRadianceToSI",1);material.SetFloat("_GDPhysicalExactColorConversion",1);
            material.SetVector("_GDPhysicalDisplayR",Vector3.right);material.SetVector("_GDPhysicalDisplayG",Vector3.up);material.SetVector("_GDPhysicalDisplayB",Vector3.forward);
            target=RenderTexture.GetTemporary(1,1,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);read=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);
            // A full-screen blit can see another camera's depth reconstruction
            // parameters while its clip range belongs to the landscape camera.
            // Menu coverage needs the raw clear value, not reconstructed distance.
            foreach(float raw in new[]{0f,1f,.5f})
            {
                depth.SetPixel(0,0,new Color(raw,raw,raw,raw));depth.Apply();Shader.SetGlobalVector("_ZBufferParams",new Vector4(99,1,.99f,.01f));Shader.SetGlobalVector("_ProjectionParams",new Vector4(1,.3f,200000,1f/200000));
                Graphics.Blit(background,target,material,0);RenderTexture.active=target;read.ReadPixels(new Rect(0,0,1,1),0,0);read.Apply();var result=read.GetPixel(0,0);
                if(raw==.5f){if(Math.Abs(result.r-.08f)+Math.Abs(result.g-.2f)+Math.Abs(result.b-.1f)>.001)throw new Exception("Opaque menu foreground was modified");}
                else if(result.r<.3f)throw new Exception("Cleared menu depth was incorrectly treated as foreground: raw="+raw+", result="+result);
            }
            Directory.CreateDirectory("V3MainMenuVerification");File.WriteAllText("V3MainMenuVerification/Depth.txt","PASS - 3 native GPU cases. Both raw depth-clear endpoints preserve galaxy emission despite mismatched camera reconstruction parameters; an opaque depth sample preserves original foreground color.\n");Debug.Log("GALACTICDISK_MENU_DEPTH_PASSED: 3");
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
        finally
        {
            RenderTexture.active=previous;Shader.SetGlobalVector("_ZBufferParams",z);Shader.SetGlobalVector("_ProjectionParams",projection);if(target!=null)RenderTexture.ReleaseTemporary(target);
            foreach(var item in new UnityEngine.Object[]{material,radiance,transmission,depth,background,read})if(item!=null)UnityEngine.Object.DestroyImmediate(item);
        }
    }
    private static Texture2D Pixel(Color color){var texture=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);texture.SetPixel(0,0,color);texture.Apply();return texture;}
}
#endif
