using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GalacticDisk
{
    // One ray integrates both V2 galaxies and the connecting material. All matrices
    // operate in units of their separation; no astronomical GPU matrix inversions.
    internal sealed class MergerDiskRenderer : MonoBehaviour
    {
        private sealed class CameraDraws
        {
            internal readonly CommandBuffer commands=new CommandBuffer {name="GalacticDisk merger"};
            internal readonly MaterialPropertyBlock properties=new MaterialPropertyBlock();
            internal readonly DistantGalaxy.View distant=new DistantGalaxy.View();
        }
        private readonly Dictionary<Camera,CameraDraws> cameras=new Dictionary<Camera,CameraDraws>();
        private readonly List<Camera> stale=new List<Camera>();
        private readonly List<Mesh> bridgeStars=new List<Mesh>();
        private GalacticDiskObject first,second;
        private VolumetricDiskRenderer source1,source2;
        private Material volumeMaterial,starMaterial;
        private Mesh cube;
        private MergerField field;
        private DistantGalaxy distant;
        private GalaxyConfig dotConfig;
        private bool noiseOwned;
        private Matrix4x4 toGroup1,toGroup2;
        private Vector4 warp1,warp2;
        private Quaternion frameRotation;
        private Bounds bounds;
        private float separation;
        private bool attached1,attached2,attachmentLayoutValid;
        private int fieldBuilds;
        private float nextAttachmentCheck;
        private Matrix4x4 bakedToGroup1,bakedToGroup2;
        private Vector4 bakedWarp1,bakedWarp2;
        private string armKey,bakedArmKey;
        internal MergerConfig Config {get;private set;}
        internal int TextureBuildCount {get{return fieldBuilds;}}
        internal int BridgeStarCount {get;private set;}
        internal Bounds DrawBounds {get{return bounds;}}
        internal bool Ready {get{return field!=null && field.emission!=null && volumeMaterial!=null && starMaterial!=null;}}

        internal void Initialize(MergerConfig config,GalacticDiskObject body1,GalacticDiskObject body2)
        {
            Config=config;
            foreach(var curve in config.curves){attached1|=curve.armBody==1;attached2|=curve.armBody==2;}
            if(!SystemInfo.supports3DTextures || !SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf))
                throw new NotSupportedException("Merger volumes require 3D RGBAHalf textures.");
            Shader volumeShader,starShader;GalaxyShaderAssets.LoadMerger(out volumeShader,out starShader);
            try
            {
                volumeMaterial=new Material(volumeShader){name="GalacticDisk combined merger volume"};
                starMaterial=new Material(starShader){name="GalacticDisk combined merger stars"};
                var primitive=GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube=Instantiate(primitive.GetComponent<MeshFilter>().sharedMesh);cube.name="GalacticDisk merger bounds";
                primitive.SetActive(false);GalacticDiskObject.Release(primitive);
                dotConfig=config.DotConfig();distant=new DistantGalaxy(dotConfig);
                BindSources(body1,body2);
                bool layout=UpdateLayout();
                RebuildField(layout?ResolveCurves():Config.curves);
                RememberAttachmentLayout(layout);
                foreach(var material in new[]{volumeMaterial,starMaterial})
                {
                    material.SetTexture("_BridgeEmission",field.emission);material.SetTexture("_BridgeExtinction",field.extinction);
                    material.SetVector("_BridgeMin",field.bounds.min);material.SetVector("_BridgeSize",field.bounds.size);
                    material.SetFloat("_BridgeExposure",config.volumeExposure);material.SetFloat("_DistortionStart",config.distortionStart);
                    material.SetInt("_DustSamples",config.starDustSamples);
                }
            }
            catch {DisposeResources();throw;}
        }
        internal void BindSources(GalacticDiskObject body1,GalacticDiskObject body2)
        {
            if(first==body1 && second==body2 && source1==body1.volume && source2==body2.volume)return;
            if(source1!=null && source1.merger==this)source1.SetMerger(null);
            if(source2!=null && source2.merger==this)source2.SetMerger(null);
            first=body1;second=body2;source1=body1.volume;source2=body2.volume;
            if(source1==null || source2==null)throw new ArgumentException("Both merger bodies require V2 volumetric disks.");
            var noise=GalaxyDetailNoise.Acquire();
            if(noiseOwned)GalaxyDetailNoise.Release();noiseOwned=true;
            foreach(var material in new[]{volumeMaterial,starMaterial})
            {
                material.SetVectorArray("_Source1",PackSource(source1));material.SetVectorArray("_Source2",PackSource(source2));
                material.SetTexture("_DetailNoise",noise);
                material.SetTexture("_Profiles1",source1.MergerProfiles);material.SetTexture("_Profiles2",source2.MergerProfiles);
            }
            source1.SetMerger(this);source2.SetMerger(this);
            armKey=(attached1?ArmKey(source1.MergerSettings):"")+";"+(attached2?ArmKey(source2.MergerSettings):"");
            UpdateDotLight();
        }
        private static string ArmKey(GalaxySettings settings)
        {
            var key=new System.Text.StringBuilder();
            foreach(string name in new[]{"galaxyRadius","armCount","armTightness","logarithmicArms","armPitchAngle","armStartRadius","enableBar","barAngle","armIrregularity","armVariation","seed"})
                key.Append(VolumeConfig.Format(typeof(GalaxySettings).GetField(name).GetValue(settings))).Append('|');
            return key.ToString();
        }
        private IList<MergerCurve> ResolveCurves()
        {
            var result=new List<MergerCurve>();
            for(int i=0;i<Config.curves.Count;i++)
            {
                var curve=Config.curves[i];bool secondBody=curve.armBody==2;
                result.Add(curve.Resolve(curve.armBody==0?null:secondBody?source2.MergerSettings:source1.MergerSettings,
                    secondBody?toGroup2:toGroup1,secondBody?warp2:warp1,Config,i));
            }
            return result;
        }
        private void RememberAttachmentLayout(bool valid)
        {
            attachmentLayoutValid=valid;bakedArmKey=armKey;bakedToGroup1=toGroup1;bakedToGroup2=toGroup2;
            bakedWarp1=warp1;bakedWarp2=warp2;nextAttachmentCheck=Time.realtimeSinceStartup+0.5f;
        }
        private static bool MatrixChanged(Matrix4x4 previous,Matrix4x4 current)
        {
            float scale=Mathf.Max(1e-8f,((Vector3)previous.GetColumn(0)).magnitude,((Vector3)current.GetColumn(0)).magnitude);
            for(int row=0;row<3;row++)for(int column=0;column<3;column++)if(Mathf.Abs(previous[row,column]-current[row,column])>scale*0.005f)return true;
            return Mathf.Abs(previous.m03-current.m03)>0.002f || Mathf.Abs(previous.m13-current.m13)>0.002f || Mathf.Abs(previous.m23-current.m23)>0.002f;
        }
        private void RefreshAttachments()
        {
            if((!attached1&&!attached2) || Time.realtimeSinceStartup<nextAttachmentCheck)return;
            nextAttachmentCheck=Time.realtimeSinceStartup+0.5f;
            bool changed=!attachmentLayoutValid || bakedArmKey!=armKey ||
                (attached1&&(MatrixChanged(bakedToGroup1,toGroup1)||(bakedWarp1-warp1).sqrMagnitude>1e-8f)) ||
                (attached2&&(MatrixChanged(bakedToGroup2,toGroup2)||(bakedWarp2-warp2).sqrMagnitude>1e-8f));
            if(!changed)return;
            try {RebuildField(ResolveCurves());RememberAttachmentLayout(true);UpdateLayout();}
            catch(Exception error){nextAttachmentCheck=Time.realtimeSinceStartup+5;Debug.LogError("[GalacticDisk] Could not refresh arm-attached tidal material; keeping the previous field: "+error.Message);}
        }
        private void RebuildField(IList<MergerCurve> curves)
        {
            MergerField staged=null;var stagedMeshes=new List<Mesh>();GalaxyStar[] stars;
            try {staged=new MergerField(Config,curves);stars=staged.Stars();BuildStars(stars,stagedMeshes);}
            catch {staged?.Dispose();foreach(var mesh in stagedMeshes)GalacticDiskObject.Release(mesh);throw;}
            var previous=field;field=staged;
            foreach(var mesh in bridgeStars)GalacticDiskObject.Release(mesh);
            bridgeStars.Clear();bridgeStars.AddRange(stagedMeshes);BridgeStarCount=stars.Length;fieldBuilds++;
            foreach(var material in new[]{volumeMaterial,starMaterial})
            {
                material.SetTexture("_BridgeEmission",field.emission);material.SetTexture("_BridgeExtinction",field.extinction);
                material.SetVector("_BridgeMin",field.bounds.min);material.SetVector("_BridgeSize",field.bounds.size);
            }
            previous?.Dispose();
        }
        private void UpdateDotLight(float opacity1=1,float opacity2=1,float bridgeOpacity=1)
        {
            double r1=(double)first.config.galaxyRadius*first.config.objectScale,r2=(double)second.config.galaxyRadius*second.config.objectScale;
            double max=Math.Max(r1,r2);double w1=r1/max*r1/max,w2=r2/max*r2/max;
            Color light=source1.MergerLight*(float)(w1/(w1+w2))*opacity1+source2.MergerLight*(float)(w2/(w1+w2))*opacity2;
            foreach(var curve in Config.curves)
            {
                Color bridge=curve.color*(curve.color.a*Config.volumeIntensity*0.12f);
                bridge+=Config.starFormingRegionColor*(Config.starFormingRegionColor.a*Config.starFormationStrength*0.2f);
                bridge+=Config.youngStarColor*(Config.youngStarColor.a*Config.starFormationStrength*0.1f);
                bridge+=Config.dustColor*(Config.dustColor.a*Config.dustScattering*0.05f);
                light+=bridge*(curve.density*curve.width*bridgeOpacity);
            }
            light.a=1;dotConfig.colorBulge=dotConfig.colorArms=dotConfig.colorInterarm=light;
            dotConfig.volume.enableDustClouds=false;dotConfig.volume.enableStarFormation=false;dotConfig.volume.volumeIntensity=50;
        }
        internal bool IsManaging(VolumetricDiskRenderer source)
        { return Ready && isActiveAndEnabled && (source==source1 || source==source2) && UpdateLayout(); }
        private bool UpdateLayout()
        {
            if(first==null || second==null || source1==null || source2==null || first.volume!=source1 || second.volume!=source2 ||
                !first.gameObject.activeInHierarchy || !second.gameObject.activeInHierarchy || !source1.IsReady || !source2.IsReady)return false;
            if(!DiskSceneCache.SyncAnchor(first.transform) || !DiskSceneCache.SyncAnchor(second.transform))return false;
            Vector3 a=first.transform.position,b=second.transform.position;
            double dx=(double)b.x-a.x,dy=(double)b.y-a.y,dz=(double)b.z-a.z;
            double distance=Math.Sqrt(dx*dx+dy*dy+dz*dz);
            if(double.IsNaN(distance) || double.IsInfinity(distance) || distance<1e-20 || distance>float.MaxValue)return false;
            separation=(float)distance;
            Vector3 right=new Vector3((float)(dx/distance),(float)(dy/distance),(float)(dz/distance));
            Vector3 up=first.transform.up-right*Vector3.Dot(first.transform.up,right);
            Quaternion reference=DiskReferenceFrame.Rotation;
            Vector3 referenceUp=reference*Vector3.up,referenceForward=reference*Vector3.forward;
            if(up.sqrMagnitude<0.0001f)up=referenceUp-right*Vector3.Dot(referenceUp,right);
            if(up.sqrMagnitude<0.0001f)up=referenceForward-right*Vector3.Dot(referenceForward,right);
            up.Normalize();frameRotation=Quaternion.LookRotation(Vector3.Cross(right,up),up);
            Transform root=transform.parent;
            root.position=new Vector3((float)((double)a.x+dx*0.5),(float)((double)a.y+dy*0.5),(float)((double)a.z+dz*0.5));
            root.rotation=frameRotation;
            float scale1=first.config.objectScale/separation,scale2=second.config.objectScale/separation;
            if(scale1<=0 || scale2<=0 || float.IsInfinity(scale1) || float.IsInfinity(scale2))return false;
            toGroup1=Matrix4x4.TRS(Vector3.left*0.5f,Quaternion.Inverse(frameRotation)*first.transform.rotation,Vector3.one*scale1);
            toGroup2=Matrix4x4.TRS(Vector3.right*0.5f,Quaternion.Inverse(frameRotation)*second.transform.rotation,Vector3.one*scale2);
            warp1=WarpVector(first,right,Config.distortion1,Config.warp1);
            warp2=WarpVector(second,-right,Config.distortion2,Config.warp2);
            bounds=MergerGeometry.WarpedBounds(source1.MergerDrawExtents,warp1,first.config.galaxyRadius,Config.distortionStart,toGroup1);
            bounds.Encapsulate(MergerGeometry.WarpedBounds(source2.MergerDrawExtents,warp2,second.config.galaxyRadius,Config.distortionStart,toGroup2));
            if(Config.curves.Count>0 && field!=null)bounds.Encapsulate(field.bounds);
            bounds.Expand(Config.maxStarSize*2);
            return true;
        }
        private static Vector4 WarpVector(GalacticDiskObject owner,Vector3 direction,float distortion,float warp)
        {
            Vector3 local=Quaternion.Inverse(owner.transform.rotation)*direction;
            Vector2 d=new Vector2(local.x,local.z);if(d.sqrMagnitude<0.00001f)d=Vector2.right;d.Normalize();
            return new Vector4(d.x,d.y,distortion,warp);
        }
        private Vector4[] PackSource(VolumetricDiskRenderer source)
        {
            var s=source.MergerSettings;Vector3 extents=source.MergerExtents;
            float support=0;
            if(attached1||attached2)
            {
                support=Mathf.Max(s.diskThickness*0.22f,s.galaxyRadius*0.00015f)*4.5f;
                if(s.enableDustClouds&&s.dustCloudCount>0)support=Mathf.Max(support,s.maxDustCloudSize*s.dustCloudThickness*1.6f+s.diskThickness*0.4f);
                if(s.enableStarFormation&&s.starFormingRegionCount>0)support=Mathf.Max(support,s.maxStarFormingRegionSize*2.2f+s.diskThickness*0.4f,extents.y/32f*4.5f);
                support=Mathf.Min(support,extents.y);
            }
            return new[]{new Vector4(s.galaxyRadius,s.diskThickness,s.bulgeFraction,s.diskScaleLengthFraction),
                new Vector4(s.armCount,s.interarmFraction,s.enableBar?s.barFraction:0,s.armHighlightChance),
                new Vector4(s.bulgeScaleX,s.bulgeScaleY,s.bulgeScaleZ,s.volumeIntensity),
                new Vector4(s.barLength*0.25f,s.barHeight*0.35f,s.barWidth*0.35f,s.enableBar?s.barAngle*Mathf.Deg2Rad:0),
                (Vector4)s.colorBulge,(Vector4)s.colorArms,(Vector4)s.colorInterarm,(Vector4)s.armHighlightColor,
                (Vector4)s.dustColor,(Vector4)s.starFormingRegionColor,(Vector4)s.youngStarColor,
                new Vector4(s.enableDustClouds?s.dustOpacity:0,s.dustScattering,s.starFormingRegionIntensity,s.youngStarGlowIntensity),
                new Vector4(s.diffuseDiskIntensity,s.bulgeIntensity,s.armIntensity,GalaxyCloudCache.IsAnalyticBulge(s)?1:0),
                new Vector4(s.seed%997,s.enableDustClouds?s.dustFilamentStrength:0,s.dustDetailFrequency,support),
                new Vector4(extents.x,extents.y,extents.z,0),new Vector4(s.stellarGrainStrength,s.stellarGrainFrequency,s.volumeExposure,s.starBrightness)};
        }
        private void OnEnable(){Camera.onPreCull-=PrepareCamera;Camera.onPreCull+=PrepareCamera;}
        private void OnDisable(){Camera.onPreCull-=PrepareCamera;ClearCameras();}
        private void PrepareCamera(Camera camera)
        {
            if(camera==null || !isActiveAndEnabled)return;
            PruneCameras();CameraDraws draw;
            bool drawable=Ready && UpdateLayout() && DiskCamera.RendersDisk(camera,first.transform);
            if(drawable)RefreshAttachments();
            Vector3 extents=bounds.extents+Abs(bounds.center);
            if(!drawable || !DiskVisibility.IsVisible(camera,transform.parent,extents,separation))
            {if(cameras.TryGetValue(camera,out draw)){draw.commands.Clear();DiskRenderOrder.Hide(camera,draw.commands);}return;}
            if(!cameras.TryGetValue(camera,out draw)){draw=new CameraDraws();cameras.Add(camera,draw);}
            dotConfig.objectScale=separation;dotConfig.galaxyRadius=extents.magnitude;
            distant.Evaluate(camera,transform.parent,extents,draw.distant);
            var p=draw.properties;draw.commands.Clear();p.Clear();
            // A camera keeps its own field snapshot during nested/reflection renders.
            p.SetTexture("_BridgeEmission",field.emission);p.SetTexture("_BridgeExtinction",field.extinction);
            p.SetVector("_BridgeMin",field.bounds.min);p.SetVector("_BridgeSize",field.bounds.size);
            Vector3 sourceOffset=DistantGalaxy.CameraOffset(camera,first.transform,separation);
            // Use the first anchor plus the normalized half-separation, avoiding
            // the loss of another low bit from storing an astronomical midpoint.
            Vector3 offset=sourceOffset+frameRotation*Vector3.right*0.5f;
            Vector3 cameraLocal=Quaternion.Inverse(frameRotation)*-offset;
            float bridgeOpacity=DiskOpacity.Evaluate(dotConfig,camera,cameraLocal)*(Config.insideOpacityMultiplier==1?1:Mathf.Lerp(1,Config.insideOpacityMultiplier,field.InsideWeight(cameraLocal)));
            Vector3 eye1=MergerGeometry.Warp(toGroup1.inverse.MultiplyPoint3x4(cameraLocal),warp1,first.config.galaxyRadius,Config.distortionStart,true);
            Vector3 eye2=MergerGeometry.Warp(toGroup2.inverse.MultiplyPoint3x4(cameraLocal),warp2,second.config.galaxyRadius,Config.distortionStart,true);
            float opacity1=DiskOpacity.Evaluate(first.config,camera,eye1),opacity2=DiskOpacity.Evaluate(second.config,camera,eye2);
            float dotOpacity=Mathf.Max(Config.curves.Count>0?bridgeOpacity:0,Mathf.Max(opacity1,opacity2));
            if(dotOpacity<=0){DiskRenderOrder.Hide(camera,draw.commands);return;}
            if(draw.distant.detail<1)UpdateDotLight(opacity1,opacity2,bridgeOpacity);
            if(draw.distant.detail<=0)
            {
                DistantGalaxy.DrawData data;
                if(distant.TryGetDraw(camera,draw.distant,1,out data))DiskRenderOrder.SubmitDot(camera,this,draw.commands,data);
                else DiskRenderOrder.Hide(camera,draw.commands);return;
            }
            if(!source1.WarmCloudField() || !source2.WarmCloudField()) {DiskRenderOrder.Hide(camera,draw.commands);return;}
            bool hadDepth=(camera.depthTextureMode&DepthTextureMode.Depth)!=0;camera.depthTextureMode|=DepthTextureMode.Depth;
            p.SetMatrix("_GalaxyToView",DiskCamera.Rotation(camera)*Matrix4x4.TRS(offset,frameRotation,Vector3.one));
            p.SetVector("_GalaxyCameraPosition",cameraLocal);p.SetVector("_GalaxyViewDirection",Quaternion.Inverse(frameRotation)*DiskCamera.Forward(camera));
            p.SetFloat("_GalaxyWorldScale",separation);p.SetFloat("_OpacityMultiplier",draw.distant.detail);p.SetFloat("_UseSceneDepth",hadDepth?1:0);
            p.SetVector("_Extents",bounds.extents);p.SetVector("_BoundsCenter",bounds.center);
            p.SetMatrix("_SourceToGroup1",toGroup1);p.SetMatrix("_SourceToGroup2",toGroup2);
            p.SetMatrix("_GroupToSource1",toGroup1.inverse);p.SetMatrix("_GroupToSource2",toGroup2.inverse);
            p.SetVector("_Warp1",warp1);p.SetVector("_Warp2",warp2);
            p.SetVector("_DensityScale",new Vector4(separation/first.config.objectScale/first.config.galaxyRadius,separation/second.config.objectScale/second.config.galaxyRadius,0,0));
            p.SetVector("_SourceOpacity",new Vector4(opacity1,opacity2,bridgeOpacity,0));
            p.SetTexture("_Cloud1",source1.MergerCloud);p.SetTexture("_Cloud2",source2.MergerCloud);
            float coverage=camera.orthographic ? extents.magnitude*separation*Mathf.Abs(camera.projectionMatrix.m11)*0.5f :
                extents.magnitude*Mathf.Abs(camera.projectionMatrix.m11)*0.5f/Mathf.Max(0.00001f,cameraLocal.magnitude);
            p.SetInt("_Steps",Mathf.RoundToInt(Mathf.Lerp(Config.volumeSteps,Mathf.Min(96,Config.volumeSteps),GalaxyStructureV2.Smooth(0.1f,0.65f,coverage))));
            draw.commands.DrawMesh(cube,Matrix4x4.identity,volumeMaterial,0,0,p);int count=1;
            p.SetInt("_StarSource",1);p.SetVector("_StarSettings",new Vector4(first.config.objectScale/separation,source1.MergerSettings.starBrightness,source1.MergerSettings.volumeExposure,opacity1));
            count+=source1.AppendMergerStars(draw.commands,starMaterial,p);
            p.SetInt("_StarSource",2);p.SetVector("_StarSettings",new Vector4(second.config.objectScale/separation,source2.MergerSettings.starBrightness,source2.MergerSettings.volumeExposure,opacity2));
            count+=source2.AppendMergerStars(draw.commands,starMaterial,p);
            p.SetInt("_StarSource",0);p.SetVector("_StarSettings",new Vector4(1,Config.starBrightness,Config.volumeExposure,bridgeOpacity));
            foreach(var mesh in bridgeStars){draw.commands.DrawMesh(mesh,Matrix4x4.identity,starMaterial,0,0,p);count++;}
            DiskRenderOrder.Submit(camera,this,draw.commands,count);
            distant.Draw(draw.commands,p,camera,draw.distant,1);
        }
        private void BuildStars(GalaxyStar[] stars,List<Mesh> destination)
        {
            for(int first=0;first<stars.Length;first+=16000)
            {
                int count=Mathf.Min(16000,stars.Length-first);var vertices=new Vector3[count*4];var colors=new Color32[count*4];
                var uv=new Vector2[count*4];var sizes=new Vector2[count*4];var indices=new int[count*6];
                for(int i=0;i<count;i++)
                {
                    var star=stars[first+i];int v=i*4,t=i*6;
                    for(int j=0;j<4;j++){vertices[v+j]=star.position;colors[v+j]=star.color;sizes[v+j]=new Vector2(star.size,0);}
                    uv[v]=Vector2.zero;uv[v+1]=Vector2.right;uv[v+2]=Vector2.one;uv[v+3]=Vector2.up;
                    indices[t]=v;indices[t+1]=v+1;indices[t+2]=v+2;indices[t+3]=v;indices[t+4]=v+2;indices[t+5]=v+3;
                }
                var mesh=new Mesh{name="GalacticDisk merger stars",vertices=vertices,colors32=colors,uv=uv,uv2=sizes,triangles=indices};
                mesh.UploadMeshData(true);destination.Add(mesh);
            }
        }
        private static Vector3 Abs(Vector3 value){return new Vector3(Mathf.Abs(value.x),Mathf.Abs(value.y),Mathf.Abs(value.z));}
        private void PruneCameras(){stale.Clear();foreach(var e in cameras)if(e.Key==null)stale.Add(e.Key);foreach(var c in stale)RemoveCamera(c);}
        private void RemoveCamera(Camera camera){var draw=cameras[camera];DiskRenderOrder.Remove(camera,draw.commands);draw.commands.Release();cameras.Remove(camera);}
        private void ClearCameras(){foreach(var camera in new List<Camera>(cameras.Keys))RemoveCamera(camera);}
        internal void DisposeResources()
        {
            Camera.onPreCull-=PrepareCamera;
            ClearCameras();
            if(source1!=null && source1.merger==this)source1.SetMerger(null);
            if(source2!=null && source2.merger==this)source2.SetMerger(null);
            source1=null;source2=null;first=null;second=null;
            foreach(var mesh in bridgeStars)GalacticDiskObject.Release(mesh);bridgeStars.Clear();
            GalacticDiskObject.Release(cube);cube=null;
            GalacticDiskObject.Release(volumeMaterial);GalacticDiskObject.Release(starMaterial);volumeMaterial=null;starMaterial=null;
            field?.Dispose();field=null;distant?.Dispose();distant=null;
            if(noiseOwned){GalaxyDetailNoise.Release();noiseOwned=false;}
        }
        private void OnDestroy(){DisposeResources();}
    }
}
