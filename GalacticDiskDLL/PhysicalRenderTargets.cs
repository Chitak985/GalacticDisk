using UnityEngine;
using UnityEngine.Rendering;

namespace GalacticDisk
{
    internal sealed partial class PhysicalDiskRenderer
    {
        internal int FullFrameRenders{get;private set;}
        internal int CachedFrameReuses{get;private set;}
        private static bool SameMatrix(Matrix4x4 a,Matrix4x4 b)
        {for(int i=0;i<16;i++)if(Mathf.Abs(a[i]-b[i])>1e-6f*Mathf.Max(1,Mathf.Abs(a[i]),Mathf.Abs(b[i])))return false;return true;}
        private static RenderTexture Target(int w,int h,int depth,string name)
        {
            var rt=new RenderTexture(w,h,depth,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear){name=name,hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            if(!rt.Create()){GalacticDiskObject.Release(rt);throw new System.NotSupportedException("Cannot allocate the V3 menu render cache.");}return rt;
        }
        private static void ReleaseCachedTargets(CameraState state)
        {GalacticDiskObject.Release(state.cachedRadiance);GalacticDiskObject.Release(state.cachedTransmission);GalacticDiskObject.Release(state.cachedStars);state.cachedRadiance=state.cachedTransmission=state.cachedStars=null;state.valid=state.pending=false;}
        private void FinishCachedCamera(Camera camera)
        {CameraState state;if(cameras.TryGetValue(camera,out state)){if(state.pending){state.valid=true;state.pending=false;}if(state.incomingPending){state.incomingValid=true;state.incomingPending=false;}if(state.starPending){state.starViewValid=true;state.starPending=false;}}}
        private int PrepareRenderTargets(Camera camera,CameraState state,MaterialPropertyBlock p,float detail,Vector3 offset,Quaternion rotation)
        {
            float scale=EffectiveVolumeScale(camera,offset,rotation);int width=Mathf.Max(1,camera.pixelWidth),height=Mathf.Max(1,camera.pixelHeight),w=Mathf.Max(1,Mathf.CeilToInt(width*scale)),h=Mathf.Max(1,Mathf.CeilToInt(height*scale));
            bool cache=HighLogic.LoadedScene==GameScenes.MAINMENU&&options.cacheMainMenuFrames;
            if(cache&&camera.targetTexture==null&&!camera.forceIntoRenderTexture){camera.forceIntoRenderTexture=true;state.forcedTarget=true;}
            bool split=(w!=width||h!=height)&&stellarEntry!=null;
            state.temporaryStars=split&&!cache;
            var view=DiskCamera.Rotation(camera)*Matrix4x4.TRS(offset,rotation,Vector3.one);var projection=camera.projectionMatrix;
            if(cache&&(state.cachedRadiance==null||state.width!=width||state.height!=height||state.cachedRadiance.width!=w||state.cachedRadiance.height!=h||(split!=(state.cachedStars!=null))))
            {ReleaseCachedTargets(state);state.cachedRadiance=Target(w,h,24,"GalacticDisk cached menu radiance");state.cachedTransmission=Target(w,h,0,"GalacticDisk cached menu transmission");if(split)state.cachedStars=Target(width,height,24,"GalacticDisk cached menu stars");state.width=width;state.height=height;}
            if(!cache&&state.cachedRadiance!=null)ReleaseCachedTargets(state);
            bool draw=!cache||!state.valid||!SameMatrix(view,state.view)||!SameMatrix(projection,state.projection);
            var commands=state.commands;
            // Copy the actual opaque Z buffer, including materials without a
            // ShadowCaster pass. Unity's generated camera-depth texture can omit
            // those materials (notably menu scenery and modded scaled bodies).
            commands.GetTemporaryRT(state.sceneDepth,width,height,0,FilterMode.Point,RenderTextureFormat.RFloat,RenderTextureReadWrite.Linear);
            if(camera.targetTexture!=null||camera.forceIntoRenderTexture)commands.SetGlobalTexture("_GDPhysicalRenderedDepth",BuiltinRenderTextureType.CameraTarget,RenderTextureSubElement.Depth);
            else commands.SetGlobalTexture("_GDPhysicalRenderedDepth",BuiltinRenderTextureType.Depth);
            commands.Blit(BuiltinRenderTextureType.CameraTarget,state.sceneDepth,composite,1);
            commands.SetGlobalTexture("_GDPhysicalSceneDepth",state.sceneDepth);
            commands.GetTemporaryRT(state.background,width,height,0,FilterMode.Bilinear,RenderTextureFormat.DefaultHDR,RenderTextureReadWrite.Linear);commands.Blit(BuiltinRenderTextureType.CameraTarget,state.background);
            RenderTargetIdentifier radiance=cache?new RenderTargetIdentifier(state.cachedRadiance):new RenderTargetIdentifier(state.radiance);
            RenderTargetIdentifier transmission=cache?new RenderTargetIdentifier(state.cachedTransmission):new RenderTargetIdentifier(state.transmission);
            RenderTargetIdentifier stars=split?(cache?new RenderTargetIdentifier(state.cachedStars):new RenderTargetIdentifier(state.stars)):radiance;
            // The compositor performs depth-aware interpolation explicitly. Hardware
            // bilinear filtering would mix depth/black foreground before rejection.
            if(!cache){commands.GetTemporaryRT(state.radiance,w,h,24,FilterMode.Point,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);commands.GetTemporaryRT(state.transmission,w,h,0,FilterMode.Point,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);if(split)commands.GetTemporaryRT(state.stars,width,height,24,FilterMode.Bilinear,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);}
            int draws=1;
            if(draw)
            {
                PrepareAcceleration(camera,state,p,detail,offset,rotation,cache);
                FullFrameRenders++;state.valid=false;state.pending=cache;state.view=view;state.projection=projection;
                // Cache the galaxy independently of animated foreground scenery.
                // The current opaque depth mask is applied at composition time.
                p.SetFloat("_PhysicalUseDepth",cache?0:1);
                commands.SetRenderTarget(radiance);commands.ClearRenderTarget(false,true,Color.clear);
                commands.SetRenderTarget(transmission);commands.ClearRenderTarget(false,true,Color.white);
                commands.SetRenderTarget(new[]{radiance,transmission},radiance);commands.DrawMesh(cube,Matrix4x4.identity,volume,0,0,p);draws++;
                if(detail>0&&stellarEntry!=null){commands.SetRenderTarget(stars);if(split)commands.ClearRenderTarget(false,true,Color.clear);int offsetIndex=0;foreach(var mesh in stellarEntry.field.meshes){p.SetFloat("_PhysicalStarOffset",offsetIndex);commands.DrawMesh(mesh,Matrix4x4.identity,stellarMaterial,0,0,p);offsetIndex+=mesh.vertexCount;draws++;}}
            }
            else CachedFrameReuses++;
            commands.SetGlobalTexture("_GDPhysicalRadiance",radiance);commands.SetGlobalTexture("_GDPhysicalTransmission",transmission);
            if(split)commands.SetGlobalTexture("_GDPhysicalStars",stars);
            commands.SetGlobalFloat("_GDPhysicalSeparateStars",split?1:0);commands.SetGlobalFloat("_GDPhysicalMaskForeground",cache?1:0);
            commands.SetGlobalFloat("_GDPhysicalLowResolution",(!cache&&(w!=width||h!=height))?1:0);
            commands.SetGlobalVector("_GDPhysicalDepthParams",new Vector4(camera.nearClipPlane,camera.farClipPlane,camera.orthographic?1:0,SystemInfo.usesReversedZBuffer?1:0));
            commands.SetGlobalVector("_GDPhysicalVolumeSize",new Vector4(w,h,1f/w,1f/h));
            return draws;
        }
        private static void ReleaseTemporaryTargets(CameraState state,CommandBuffer commands)
        {
            if(state.cachedRadiance==null){commands.ReleaseTemporaryRT(state.radiance);commands.ReleaseTemporaryRT(state.transmission);if(state.temporaryStars)commands.ReleaseTemporaryRT(state.stars);}
            commands.ReleaseTemporaryRT(state.background);
            commands.ReleaseTemporaryRT(state.sceneDepth);
        }
    }
}
