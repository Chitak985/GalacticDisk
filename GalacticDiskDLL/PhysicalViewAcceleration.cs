using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace GalacticDisk
{
    internal sealed partial class PhysicalDiskRenderer
    {
        private sealed partial class CameraState
        {
            internal RenderTexture incoming,starTransmission;
            internal ComputeBuffer starGenerations;
            internal bool incomingValid,starEyeValid,starViewValid,incomingPending,starPending;
            internal Matrix4x4 incomingView,incomingProjection,starView,starProjection;
            internal Vector4 incomingDepth;
            internal Vector3 starEye,starForward;
            internal bool starOrthographic;
            internal int starGeneration,starPixelsX,starPixelsY;
        }
        private ComputeShader acceleration;
        private bool accelerationUnavailable,accelerationBindingsReady;
        private int scatteringKernel,starKernel;
        private readonly Vector4[] accelerationDirections=new Vector4[32],accelerationLocalMin=new Vector4[2],accelerationLocalSize=new Vector4[2],accelerationLocalMap=new Vector4[2],accelerationLocalInfo=new Vector4[2],accelerationLocalLightSize=new Vector4[2];
        private Bounds integrationBounds;
        private Vector2 uniformAsymmetry;
        internal int ScatteringCacheUpdates{get;private set;}
        internal int StellarCacheUpdates{get;private set;}
        internal long AccelerationBytes
        {
            get{long bytes=0;foreach(var s in cameras.Values){if(s.incoming!=null)bytes+=(long)s.incoming.width*s.incoming.height*s.incoming.volumeDepth*16;if(s.starTransmission!=null)bytes+=(long)s.starTransmission.width*s.starTransmission.height*16;if(s.starGenerations!=null)bytes+=(long)s.starGenerations.count*4;}return bytes;}
        }
        private void AccelerationBindings()
        {
            if(accelerationBindingsReady)return;var f=entry.field;var locals=f.localVolumes;
            for(int i=0;i<f.directions.Length;i++)accelerationDirections[i]=f.directions[i];
            for(int i=0;i<2;i++)
            {
                accelerationLocalLightSize[i]=Vector3.one;
                if(i>=locals.Count)continue;var v=locals[i];accelerationLocalMin[i]=v.grid.bounds.min;accelerationLocalSize[i]=v.grid.bounds.size;accelerationLocalMap[i]=new Vector4(v.grid.yScale,v.grid.yLog,v.grid.bounds.center.y,0);
                accelerationLocalInfo[i]=new Vector4(v.config.featherKpc,v.config.rayStepKpc,v.illumination==null?0:1,0);accelerationLocalLightSize[i]=v.illuminationGrid==null?Vector3.one:new Vector3(v.illuminationGrid.nx,v.illuminationGrid.ny,v.illuminationGrid.nz);
            }
            integrationBounds=f.model.fineBounds.Count==0?f.model.bounds:f.model.fineBounds[0];for(int i=1;i<f.model.fineBounds.Count;i++)integrationBounds.Encapsulate(f.model.fineBounds[i]);
            if(options.dust.Count>0){uniformAsymmetry=new Vector2(1,options.dust[0].asymmetry);foreach(var d in options.dust)if(d.asymmetry!=uniformAsymmetry.y)uniformAsymmetry.x=0;}
            accelerationBindingsReady=true;
        }
        private float EffectiveVolumeScale(Camera camera,Vector3 offset,Quaternion rotation)
        {
            if(!options.adaptiveVolumeResolution)return options.volumeRenderScale;
            AccelerationBindings();var view=DiskCamera.Rotation(camera)*Matrix4x4.TRS(offset,rotation,Vector3.one);Vector3 c=view.MultiplyPoint3x4(integrationBounds.center),e=integrationBounds.extents;double radius=Math.Max(e.x,Math.Max(e.y,e.z));var p=camera.projectionMatrix;
            double factor=Math.Max(Math.Abs(p.m00)*camera.pixelWidth,Math.Abs(p.m11)*camera.pixelHeight)/Math.Max(1,Math.Min(camera.pixelWidth,camera.pixelHeight));
            double coverage=camera.orthographic?radius*factor*WorldScale:-c.z<=radius?4:radius*factor/(-c.z-radius);
            float amount=GalaxyStructureV2.Smooth(1.25f,2.5f,(float)Math.Min(4,coverage));
            float scale=Mathf.Lerp(options.volumeRenderScale,Mathf.Min(options.volumeRenderScale,options.minimumVolumeRenderScale),amount);
            // Stable menu target sizes avoid reallocations for imperceptible bob.
            return HighLogic.LoadedScene==GameScenes.MAINMENU?Mathf.Min(options.volumeRenderScale,Mathf.Ceil(scale*16)/16):scale;
        }
        private bool UseIncomingCache(Vector3 eye)
        {
            if(!options.cacheViewScattering||entry.field.directions.Length==0)return false;
            foreach(var shape in entry.field.model.dust)
            {
                var b=shape.bounds;var e=b.extents;double r=3*Math.Max(e.x,Math.Max(e.y,e.z));double x=(double)eye.x-b.center.x,y=(double)eye.y-b.center.y,z=(double)eye.z-b.center.z;
                if(x*x+y*y+z*z<=r*r)return true;
            }
            return false;
        }
        private static RenderTexture AccelerationTarget(int width,int height,int depth,string name)
        {
            var rt=new RenderTexture(width,height,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear){name=name,hideFlags=HideFlags.HideAndDontSave,enableRandomWrite=true,filterMode=depth>1?FilterMode.Bilinear:FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            if(depth>1){rt.dimension=TextureDimension.Tex3D;rt.volumeDepth=depth;}
            try{if(!rt.Create())throw new NotSupportedException("V3 GPU cache allocation failed.");return rt;}catch{GalacticDiskObject.Release(rt);throw;}
        }
        private static void ReleaseAcceleration(CameraState state)
        {
            GalacticDiskObject.Release(state.incoming);GalacticDiskObject.Release(state.starTransmission);state.starGenerations?.Release();state.incoming=state.starTransmission=null;state.starGenerations=null;state.incomingValid=state.starEyeValid=state.starViewValid=state.incomingPending=state.starPending=false;
        }
        private static void CancelRecordedAcceleration(CameraState state)
        {if(state.incomingPending)state.incomingValid=false;if(state.starPending)state.starViewValid=false;state.incomingPending=state.starPending=false;}
        private void BindAcceleration(CommandBuffer commands,int kernel,Camera camera,Matrix4x4 view,Vector3 eye,Vector3 forward)
        {
            var f=entry.field;var g=f.grid;var m=f.model.bounds;var light=f.illuminationGrid;
            commands.SetComputeVectorParam(acceleration,"_PhysicalMin",m.min);commands.SetComputeVectorParam(acceleration,"_PhysicalSize",m.size);commands.SetComputeVectorParam(acceleration,"_PhysicalYMap",new Vector4(g.yScale,g.yLog,m.center.y,0));
            commands.SetComputeVectorParam(acceleration,"_PhysicalCamera",eye);commands.SetComputeVectorParam(acceleration,"_PhysicalForward",forward);commands.SetComputeMatrixParam(acceleration,"_PhysicalToView",view);commands.SetComputeMatrixParam(acceleration,"_PhysicalProjection",camera.projectionMatrix);
            commands.SetComputeFloatParam(acceleration,"_PhysicalOrthographic",camera.orthographic?1:0);commands.SetComputeFloatParam(acceleration,"_PhysicalWorldScale",WorldScale);commands.SetComputeFloatParam(acceleration,"_PhysicalFineStep",options.rayStepKpc);commands.SetComputeFloatParam(acceleration,"_PhysicalTauStep",options.maxOpticalDepthStep);commands.SetComputeFloatParam(acceleration,"_PhysicalTermination",options.terminationTransmission);
            commands.SetComputeIntParam(acceleration,"_PhysicalLocalCount",f.localVolumes.Count);commands.SetComputeIntParam(acceleration,"_PhysicalDirectionCount",f.directions.Length);commands.SetComputeVectorArrayParam(acceleration,"_PhysicalDirections",accelerationDirections);
            commands.SetComputeVectorParam(acceleration,"_PhysicalIlluminationSize",light==null?Vector3.one:new Vector3(light.nx,light.ny,light.nz));
            commands.SetComputeVectorArrayParam(acceleration,"_PhysicalLocalMin",accelerationLocalMin);commands.SetComputeVectorArrayParam(acceleration,"_PhysicalLocalSize",accelerationLocalSize);commands.SetComputeVectorArrayParam(acceleration,"_PhysicalLocalYMap",accelerationLocalMap);commands.SetComputeVectorArrayParam(acceleration,"_PhysicalLocalInfo",accelerationLocalInfo);commands.SetComputeVectorArrayParam(acceleration,"_PhysicalLocalIllumSize",accelerationLocalLightSize);
            commands.SetComputeTextureParam(acceleration,kernel,"_PhysicalExtinction",f.extinction);
            if(kernel==scatteringKernel)
            {
                commands.SetComputeTextureParam(acceleration,kernel,"_PhysicalScattering",f.scattering);commands.SetComputeTextureParam(acceleration,kernel,"_PhysicalIllumination",f.illumination);
            }
            for(int i=0;i<2;i++)
            {
                var local=i<f.localVolumes.Count?f.localVolumes[i]:null;commands.SetComputeTextureParam(acceleration,kernel,"_PhysicalLocalExt"+i,local==null?f.extinction:local.extinction);
                if(kernel==scatteringKernel){commands.SetComputeTextureParam(acceleration,kernel,"_PhysicalLocalScatter"+i,local==null?f.scattering:local.scattering);commands.SetComputeTextureParam(acceleration,kernel,"_PhysicalLocalIllum"+i,local==null||local.illumination==null?f.illumination:local.illumination);}
            }
        }
        private void PrepareAcceleration(Camera camera,CameraState state,MaterialPropertyBlock properties,float detail,Vector3 offset,Quaternion rotation,bool menuCache)
        {
            properties.SetFloat("_PhysicalUseIncomingCache",0);properties.SetFloat("_PhysicalUseStarCache",0);
            if(accelerationUnavailable||!SystemInfo.supportsComputeShaders)return;
            Vector3 eye=Quaternion.Inverse(rotation)*-offset,forward=Quaternion.Inverse(rotation)*DiskCamera.Forward(camera);var view=DiskCamera.Rotation(camera)*Matrix4x4.TRS(offset,rotation,Vector3.one);var projection=camera.projectionMatrix;var commands=state.commands;
            bool incoming=UseIncomingCache(eye),stars=options.cacheStellarExtinction&&stellarEntry!=null&&detail>0&&stellarEntry.field.samples.Length<=2000000;
            if(!incoming&&!stars){ReleaseAcceleration(state);return;}
            try
            {
                if(acceleration==null){acceleration=GalaxyShaderAssets.LoadPhysicalAcceleration();scatteringKernel=acceleration.FindKernel("CacheScattering");starKernel=acceleration.FindKernel("CacheStars");}
                AccelerationBindings();
                if(incoming)
                {
                    int width=Mathf.Clamp(Mathf.CeilToInt(camera.pixelWidth/(float)options.scatteringCacheTilePixels),4,512),height=Mathf.Clamp(Mathf.CeilToInt(camera.pixelHeight/(float)options.scatteringCacheTilePixels),4,512),depth=options.scatteringCacheDepth;
                    if((long)width*height*depth>8388608)incoming=false; // Avoid an unbounded per-camera allocation; direct integration remains available.
                    else if(state.incoming==null||state.incoming.width!=width||state.incoming.height!=height||state.incoming.volumeDepth!=depth){GalacticDiskObject.Release(state.incoming);state.incoming=AccelerationTarget(width,height,depth,"GalacticDisk view-dependent scattering");state.incomingValid=false;}
                }
                if(stars&&state.starTransmission==null)
                {
                    int count=stellarEntry.field.samples.Length,width=Mathf.NextPowerOfTwo(Mathf.CeilToInt(Mathf.Sqrt(count))),height=(count+width-1)/width;
                    stellarEntry.field.GpuPositions();state.starTransmission=AccelerationTarget(width,height,1,"GalacticDisk stellar extinction cache");state.starGenerations=new ComputeBuffer(count,4);state.starGenerations.SetData(new uint[count]);
                }
            }
            catch(Exception error){accelerationUnavailable=true;ReleaseAcceleration(state);Debug.LogWarning("[GalacticDisk] V3 GPU acceleration unavailable; using direct integration: "+error.Message);return;}
            if(incoming)
            {
                double nearest=double.PositiveInfinity,farthest=0;double padding=2*Math.Max(entry.field.grid.dx,entry.field.grid.dz);
                foreach(var shape in entry.field.model.dust)
                {
                    var b=shape.bounds;double x=Math.Abs((double)eye.x-b.center.x),y=Math.Abs((double)eye.y-b.center.y),z=Math.Abs((double)eye.z-b.center.z);var e=b.extents;
                    double dx=Math.Max(0,x-e.x),dy=Math.Max(0,y-e.y),dz=Math.Max(0,z-e.z);nearest=Math.Min(nearest,Math.Sqrt(dx*dx+dy*dy+dz*dz));farthest=Math.Max(farthest,Math.Sqrt(x*x+y*y+z*z)+e.magnitude);
                }
                float near=(float)Math.Max(.0005,nearest-padding),far=(float)Math.Max(near*2,farthest+padding);var depth=new Vector4(near,1/Mathf.Log(far/near),far,0);
                if(!state.incomingValid||!SameMatrix(view,state.incomingView)||!SameMatrix(projection,state.incomingProjection))
                {
                    BindAcceleration(commands,scatteringKernel,camera,view,eye,forward);commands.SetComputeMatrixParam(acceleration,"_PhysicalInverseProjection",projection.inverse);commands.SetComputeMatrixParam(acceleration,"_PhysicalViewToModel",(DiskCamera.Rotation(camera)*Matrix4x4.Rotate(rotation)).transpose);
                    commands.SetComputeVectorParam(acceleration,"_PhysicalUniformG",uniformAsymmetry);commands.SetComputeVectorParam(acceleration,"_PhysicalIncomingDepth",depth);commands.SetComputeVectorParam(acceleration,"_PhysicalIncomingDimensions",new Vector4(state.incoming.width,state.incoming.height,state.incoming.volumeDepth,0));commands.SetComputeTextureParam(acceleration,scatteringKernel,"_PhysicalIncomingOutput",state.incoming);commands.DispatchCompute(acceleration,scatteringKernel,(state.incoming.width+3)/4,(state.incoming.height+3)/4,(state.incoming.volumeDepth+3)/4);
                    state.incomingPending=true;state.incomingView=view;state.incomingProjection=projection;state.incomingDepth=depth;ScatteringCacheUpdates++;
                }
                properties.SetFloat("_PhysicalUseIncomingCache",1);properties.SetTexture("_PhysicalIncomingCache",state.incoming);properties.SetVector("_PhysicalIncomingDepth",state.incomingDepth);
            }
            else if(state.incoming!=null){GalacticDiskObject.Release(state.incoming);state.incoming=null;state.incomingValid=false;}
            if(stars)
            {
                bool changed=!state.starEyeValid||!eye.Equals(state.starEye)||camera.orthographic!=state.starOrthographic||(camera.orthographic&&!forward.Equals(state.starForward));
                if(changed){state.starGeneration++;state.starEye=eye;state.starForward=forward;state.starOrthographic=camera.orthographic;state.starEyeValid=true;}
                if(state.starGeneration>=8388607){state.starGeneration=1;state.starGenerations.SetData(new uint[stellarEntry.field.samples.Length]);}
                var size=new Vector4(state.starTransmission.width,state.starTransmission.height,1f/state.starTransmission.width,1f/state.starTransmission.height);
                if(changed||!state.starViewValid||!SameMatrix(view,state.starView)||!SameMatrix(projection,state.starProjection)||state.starPixelsX!=camera.pixelWidth||state.starPixelsY!=camera.pixelHeight)
                {
                    BindAcceleration(commands,starKernel,camera,view,eye,forward);commands.SetComputeIntParam(acceleration,"_PhysicalStellarSteps",options.stellarExtinctionSteps);commands.SetComputeFloatParam(acceleration,"_PhysicalPointSpread",options.stellarPointSpreadPixels);commands.SetComputeVectorParam(acceleration,"_PhysicalPixelSize",new Vector4(camera.pixelWidth,camera.pixelHeight,0,0));commands.SetComputeVectorParam(acceleration,"_PhysicalStarCacheSize",size);commands.SetComputeIntParam(acceleration,"_PhysicalStarCacheGeneration",state.starGeneration);commands.SetComputeIntParam(acceleration,"_PhysicalStarCount",stellarEntry.field.samples.Length);commands.SetComputeBufferParam(acceleration,starKernel,"_PhysicalStarPositions",stellarEntry.field.GpuPositions());commands.SetComputeBufferParam(acceleration,starKernel,"_PhysicalStarGenerations",state.starGenerations);commands.SetComputeTextureParam(acceleration,starKernel,"_PhysicalStarTransmissionOutput",state.starTransmission);commands.DispatchCompute(acceleration,starKernel,(stellarEntry.field.samples.Length+63)/64,1,1);
                    state.starPending=true;state.starView=view;state.starProjection=projection;state.starPixelsX=camera.pixelWidth;state.starPixelsY=camera.pixelHeight;StellarCacheUpdates++;
                }
                properties.SetFloat("_PhysicalUseStarCache",1);properties.SetFloat("_PhysicalStarCacheGeneration",state.starGeneration);properties.SetTexture("_PhysicalStarTransmissionCache",state.starTransmission);properties.SetVector("_PhysicalStarCacheSize",size);
            }
        }
    }
}
