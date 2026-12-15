using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GalacticDisk
{
    internal sealed partial class PhysicalDiskRenderer:MonoBehaviour
    {
        private sealed partial class CameraState
        {
            internal readonly CommandBuffer commands=new CommandBuffer{name="GalacticDisk V3 shared physical HDR"};
            internal readonly MaterialPropertyBlock properties=new MaterialPropertyBlock();
            internal int radiance,transmission,background,stars,sceneDepth;
            internal RenderTexture cachedRadiance,cachedTransmission,cachedStars;
            internal Matrix4x4 view,projection;
            internal bool valid,pending,temporaryStars,forcedTarget;
            internal int width,height;
        }
        private readonly Dictionary<Camera,CameraState> cameras=new Dictionary<Camera,CameraState>();
        private readonly List<Camera> stale=new List<Camera>();
        private GalaxyConfig config;
        private PhysicalGalaxyConfig options;
        private PhysicalGalaxyCache.Entry entry;
        private PhysicalStellarCache.Entry stellarEntry;
        private Material stellarMaterial;
        private Material volume,composite;
        private Mesh cube;
        private bool independentSuppressed;
        internal bool IndependentSuppressed {get{return independentSuppressed;}}
        internal void SuppressIndependent(bool value)
        {
            independentSuppressed=value;
            if(value)foreach(var pair in cameras){CancelRecordedAcceleration(pair.Value);pair.Value.commands.Clear();DiskRenderOrder.Hide(pair.Key,pair.Value.commands);}
        }
        private float observationGeometryScale=1,observationRadianceScale=1;
        internal bool IsReady {get{return entry!=null&&entry.field.emission!=null&&volume!=null&&composite!=null;}}
        internal PhysicalGalaxyField Field {get{return entry==null?null:entry.field;}}
        internal PhysicalStellarField Stars {get{return stellarEntry==null?null:stellarEntry.field;}}
        internal void Initialize(GalaxyConfig config)
        {
            this.config=config;options=PhysicalObservation.Prepare(config.physical.Snapshot());
            if(PhysicalStartupLoading.Prepared(options.Key))options.cacheToDisk=true;
            observationGeometryScale=options.observation==null?1:(float)options.observation.GeometryScale;
            observationRadianceScale=options.observation==null?1:(float)options.observation.RadianceScale;
            if(!SystemInfo.supports3DTextures||!SystemInfo.SupportsTextureFormat(TextureFormat.RGBAFloat)||!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat)||SystemInfo.supportedRenderTargetCount<2)
                throw new NotSupportedException("V3 requires 3D float textures and two HDR render targets.");
            Shader a,b;GalaxyShaderAssets.LoadPhysical(out a,out b);
            try
            {
                entry=PhysicalGalaxyCache.Acquire(options);volume=new Material(a);composite=new Material(b);
                var primitive=GameObject.CreatePrimitive(PrimitiveType.Cube);cube=Instantiate(primitive.GetComponent<MeshFilter>().sharedMesh);primitive.SetActive(false);GalacticDiskObject.Release(primitive);
                var f=entry.field;var model=f.model;
                volume.SetTexture("_PhysicalEmission",f.emission);volume.SetTexture("_PhysicalExtinction",f.extinction);volume.SetTexture("_PhysicalScattering",f.scattering);volume.SetTexture("_PhysicalIllumination",f.illumination);
                volume.SetVector("_PhysicalMin",model.bounds.min);volume.SetVector("_PhysicalSize",model.bounds.size);volume.SetVector("_PhysicalCenter",model.bounds.center);volume.SetVector("_PhysicalExtents",model.bounds.extents);
                volume.SetVector("_PhysicalYMap",new Vector4(f.grid.yScale,f.grid.yLog,model.bounds.center.y,0));
                var minimum=new Vector4[40];var maximum=new Vector4[40];for(int i=0;i<model.fineBounds.Count;i++){minimum[i]=model.fineBounds[i].min;maximum[i]=model.fineBounds[i].max;}
                volume.SetVectorArray("_PhysicalFineMin",minimum);volume.SetVectorArray("_PhysicalFineMax",maximum);volume.SetInt("_PhysicalFineCount",model.fineBounds.Count);
                var directions=new Vector4[32];for(int i=0;i<f.directions.Length;i++)directions[i]=f.directions[i];volume.SetVectorArray("_PhysicalDirections",directions);volume.SetInt("_PhysicalDirectionCount",f.directions.Length);
                volume.SetVector("_PhysicalIlluminationSize",f.illuminationGrid==null?Vector3.one:new Vector3(f.illuminationGrid.nx,f.illuminationGrid.ny,f.illuminationGrid.nz));
                volume.SetFloat("_PhysicalFineStep",options.rayStepKpc);volume.SetFloat("_PhysicalHaloStep",options.haloStepKpc);volume.SetFloat("_PhysicalTauStep",options.maxOpticalDepthStep);volume.SetInt("_PhysicalMaxSteps",options.maxSteps);volume.SetFloat("_PhysicalTermination",options.terminationTransmission);
                f.BindLocalVolumes(volume);
                if(options.populations.Exists(p=>p.sampleCount>0&&p.sampledLightFraction>0&&p.luminositySolar>0))
                {
                    stellarMaterial=new Material(GalaxyShaderAssets.LoadPhysicalStars());stellarEntry=PhysicalStellarCache.Acquire(options,f);
                    stellarMaterial.SetTexture("_PhysicalExtinction",f.extinction);stellarMaterial.SetVector("_PhysicalMin",model.bounds.min);stellarMaterial.SetVector("_PhysicalSize",model.bounds.size);
                    stellarMaterial.SetVector("_PhysicalYMap",new Vector4(f.grid.yScale,f.grid.yLog,model.bounds.center.y,0));
                    stellarMaterial.SetFloat("_PhysicalFineStep",options.rayStepKpc);stellarMaterial.SetFloat("_PhysicalTauStep",options.maxOpticalDepthStep);stellarMaterial.SetFloat("_PhysicalTermination",options.terminationTransmission);
                    stellarMaterial.SetFloat("_PhysicalPointSpread",options.stellarPointSpreadPixels);stellarMaterial.SetInt("_PhysicalStellarSteps",options.stellarExtinctionSteps);
                    f.BindLocalVolumes(stellarMaterial);
                }
                volume.SetTexture("_PhysicalSampledEmission",stellarEntry==null?f.emission:stellarEntry.field.partition);
                foreach(var camera in Camera.allCameras)PrepareCamera(camera);
            }
            catch{DisposeResources();throw;}
        }
        internal float WorldScale
        {
            get
            {
                if(HighLogic.LoadedScene==GameScenes.MAINMENU)return config.objectScale*config.galaxyRadius/Mathf.Max(entry.field.model.bounds.extents.x,entry.field.model.bounds.extents.z);
                return (float)(PhysicalGalaxyModel.KpcMetres/6000.0)*observationGeometryScale;
            }
        }
        internal Quaternion ModelRotation()
        {
            Quaternion rotation=transform.parent.rotation;
            if(HighLogic.LoadedScene==GameScenes.MAINMENU||string.IsNullOrEmpty(options.frameReferenceBody))return rotation;
            var reference=FlightGlobals.GetBodyByName(options.frameReferenceBody);if(reference==null||reference.scaledBody==null)return rotation;
            Vector3 a=reference.scaledBody.transform.position,b=transform.parent.position;
            Vector3 delta=new Vector3((float)(((double)a.x-b.x)/WorldScale),(float)(((double)a.y-b.y)/WorldScale),(float)(((double)a.z-b.z)/WorldScale));
            Vector3 up=rotation*Vector3.up,right=delta-up*Vector3.Dot(delta,up);if(right.sqrMagnitude<1e-12f)return rotation;
            right.Normalize();Vector3 forward=Vector3.Cross(right,up).normalized;
            float current=Mathf.Atan2(Vector3.Dot(delta,up),Vector3.Dot(delta,right));
            float desired=Mathf.Asin(Mathf.Clamp(options.frameReferenceHeightKpc/Mathf.Max(1e-8f,delta.magnitude),-1,1));
            float beta=current-desired;
            Vector3 tiltedUp=-Mathf.Sin(beta)*right+Mathf.Cos(beta)*up;
            return Quaternion.LookRotation(forward,tiltedUp);
        }
        private void OnEnable(){Camera.onPreCull-=PrepareCamera;Camera.onPreCull+=PrepareCamera;Camera.onPostRender-=FinishCachedCamera;Camera.onPostRender+=FinishCachedCamera;if(IsReady)foreach(var camera in Camera.allCameras)PrepareCamera(camera);}
        private void OnDisable(){Camera.onPreCull-=PrepareCamera;Camera.onPostRender-=FinishCachedCamera;ClearCameras();}
        private void PrepareCamera(Camera camera)
        {
            if(camera==null||!isActiveAndEnabled||!IsReady||independentSuppressed)return;
            Prune();CameraState state;
            if(cameras.TryGetValue(camera,out state))CancelRecordedAcceleration(state);
            if(!DiskSceneCache.SyncAnchor(transform.parent)||!DiskCamera.RendersDisk(camera,transform.parent)||!DiskVisibility.IsVisible(camera,transform.parent,entry.field.model.bounds.extents+Abs(entry.field.model.bounds.center),WorldScale))
            {if(cameras.TryGetValue(camera,out state)){state.commands.Clear();DiskRenderOrder.Hide(camera,state.commands);}return;}
            if(!cameras.TryGetValue(camera,out state))
            {
                string suffix=GetInstanceID()+"_"+camera.GetInstanceID();state=new CameraState{radiance=Shader.PropertyToID("_GDV3R"+suffix),transmission=Shader.PropertyToID("_GDV3T"+suffix),background=Shader.PropertyToID("_GDV3B"+suffix),stars=Shader.PropertyToID("_GDV3S"+suffix),sceneDepth=Shader.PropertyToID("_GDV3D"+suffix)};cameras.Add(camera,state);
            }
            Quaternion rotation=ModelRotation();Vector3 offset=DistantGalaxy.CameraOffset(camera,transform.parent,WorldScale),local=Quaternion.Inverse(rotation)*-offset;
            var p=state.properties;p.Clear();p.SetMatrix("_PhysicalToView",DiskCamera.Rotation(camera)*Matrix4x4.TRS(offset,rotation,Vector3.one));
            p.SetVector("_PhysicalCamera",local);p.SetVector("_PhysicalForward",Quaternion.Inverse(rotation)*DiskCamera.Forward(camera));p.SetFloat("_PhysicalWorldScale",WorldScale);
            p.SetFloat("_PhysicalBoundedRays",options.observation!=null&&(options.observation.spectralRendering||options.observation.boundedRayCoordinates)?1:0);
            float detail=stellarEntry==null?0:StellarDetail(camera,local,rotation,offset);p.SetFloat("_PhysicalSampleMix",detail);
            p.SetVector("_PhysicalPixelSize",new Vector4(Mathf.Max(1,camera.pixelWidth),Mathf.Max(1,camera.pixelHeight),0,0));
            camera.depthTextureMode|=DepthTextureMode.Depth;p.SetFloat("_PhysicalUseDepth",1);
            // Legacy artist fades remain display effects, never physical dust coefficients.
            float visible=PresentationOpacity(camera,local);
            var commands=state.commands;commands.Clear();
            if(visible<=0){DiskRenderOrder.Hide(camera,commands);return;}
            int draws=PrepareRenderTargets(camera,state,p,detail,offset,rotation);
            commands.SetGlobalFloat("_GDPhysicalExposure",options.displayExposure*observationRadianceScale);commands.SetGlobalFloat("_GDPhysicalVisibility",visible);commands.SetGlobalFloat("_GDPhysicalToneMapping",options.toneMapping==PhysicalToneMap.Aces?1:0);
            commands.SetGlobalFloat("_GDPhysicalRadianceToSI",(float)PhysicalGalaxyModel.RadianceToSI);
            commands.SetGlobalFloat("_GDPhysicalExactColorConversion",options.observation!=null&&(options.observation.spectralRendering||options.observation.exactSrgbConversion)?1:0);
            commands.SetGlobalVector("_GDPhysicalDisplayR",options.displayRed);commands.SetGlobalVector("_GDPhysicalDisplayG",options.displayGreen);commands.SetGlobalVector("_GDPhysicalDisplayB",options.displayBlue);
            commands.Blit(state.background,BuiltinRenderTextureType.CameraTarget,composite,0);
            ReleaseTemporaryTargets(state,commands);
            DiskRenderOrder.Submit(camera,this,commands,draws);
        }
        internal float StellarDetail(Camera camera,Vector3 local,Quaternion rotation,Vector3 offset)
        {
            var bounds=entry.field.model.bounds;Vector3 extents=bounds.extents,delta=local-bounds.center;
            double radius=Math.Sqrt((double)extents.x*extents.x+(double)extents.y*extents.y+(double)extents.z*extents.z);
            var projection=camera.projectionMatrix;double factor=Math.Max(Math.Abs(projection.m00)*camera.pixelWidth,Math.Abs(projection.m11)*camera.pixelHeight),pixels;
            if(camera.orthographic)pixels=radius*factor*WorldScale;
            else
            {
                if((double)delta.x*delta.x+(double)delta.y*delta.y+(double)delta.z*delta.z<=radius*radius)return 1;
                Vector3 center=(DiskCamera.Rotation(camera)*Matrix4x4.TRS(offset,rotation,Vector3.one)).MultiplyPoint3x4(bounds.center);
                double z=-center.z;if(z<=radius)return 1;pixels=radius*factor/(z-radius);
            }
            return GalaxyStructureV2.Smooth(options.stellarDetailStartPixels,options.stellarDetailFullPixels,(float)Math.Min(1e10,pixels));
        }
        internal float PresentationOpacity(Camera camera,Vector3 local)
        {
            float inside=0;
            if(config.insideOpacityMultiplier!=1)
            {
                foreach(var shape in entry.field.model.stars)if(shape.bounds.Contains(local))inside=Mathf.Max(inside,Membership(shape,local));
                foreach(var shape in entry.field.model.dust)if(shape.bounds.Contains(local))inside=Mathf.Max(inside,DiskMembership(shape,shape.inverse.MultiplyPoint3x4(local),shape.geometry));
            }
            return Mathf.Lerp(1,config.insideOpacityMultiplier,inside)*DiskOpacity.EvaluateAtmosphere(config,camera);
        }
        private static float Membership(PhysicalShape shape,Vector3 point)
        {
            var pop=(PhysicalPopulation)shape.geometry;Vector3 q=shape.inverse.MultiplyPoint3x4(point);
            if(pop.profile==PhysicalProfile.Halo)return 0;
            if(pop.profile==PhysicalProfile.Bar)
            {
                float barM=Mathf.Pow(Mathf.Pow(Mathf.Abs(q.x)/pop.axesKpc.x,pop.boxiness)+Mathf.Pow(Mathf.Abs(q.z)/pop.axesKpc.z,pop.boxiness),1/pop.boxiness);
                float barR=new Vector2(q.x,q.z).magnitude,barY=Mathf.Abs(q.y-pop.Midplane(barR,Mathf.Atan2(q.z,q.x)))/pop.Height(barR);
                return (1-GalaxyStructureV2.Smooth(.6f,1,barM))*(1-GalaxyStructureV2.Smooth(2,4,barY));
            }
            if(pop.profile!=PhysicalProfile.Disk&&pop.profile!=PhysicalProfile.Ring)
            {
                float puff=1+pop.peanutStrength*Mathf.Exp(-0.5f*Mathf.Pow((Mathf.Abs(q.x)/pop.axesKpc.x-pop.peanutPeak)/pop.peanutWidth,2));
                q.y/=puff;q=Vector3.Scale(q,new Vector3(1/pop.axesKpc.x,1/pop.axesKpc.y,1/pop.axesKpc.z));
                float m=Mathf.Pow(Mathf.Pow(Mathf.Abs(q.x),pop.boxiness)+Mathf.Pow(Mathf.Abs(q.y),pop.boxiness)+Mathf.Pow(Mathf.Abs(q.z),pop.boxiness),1/pop.boxiness);
                float cutoff=pop.profile==PhysicalProfile.Ferrers?1:pop.ellipsoidCutoff;
                return 1-GalaxyStructureV2.Smooth(0.6f*cutoff,cutoff,m);
            }
            return DiskMembership(shape,q,pop);
        }
        private static float DiskMembership(PhysicalShape shape,Vector3 q,PhysicalGeometry geometry)
        {
            float r=new Vector2(q.x,q.z).magnitude,armOffset;shape.ArmFactor(q.x,q.z,out armOffset);
            float y=Mathf.Abs(q.y-geometry.Midplane(r,Mathf.Atan2(q.z,q.x))-armOffset)/geometry.Height(r);
            float radial=1-GalaxyStructureV2.Smooth(geometry.outerRadiusKpc-geometry.edgeWidthKpc,geometry.outerRadiusKpc,r);
            if(geometry.innerHoleKpc>0)radial*=GalaxyStructureV2.Smooth(.8f*geometry.innerHoleKpc,1.2f*geometry.innerHoleKpc,r);
            var population=geometry as PhysicalPopulation;
            if(population!=null&&population.profile==PhysicalProfile.Ring)radial*=1-GalaxyStructureV2.Smooth(2,4,Mathf.Abs(r-population.ringRadiusKpc)/population.ringSigmaKpc);
            return radial*(1-GalaxyStructureV2.Smooth(2,4,y));
        }
        private static Vector3 Abs(Vector3 p){return new Vector3(Mathf.Abs(p.x),Mathf.Abs(p.y),Mathf.Abs(p.z));}
        private void Prune(){stale.Clear();foreach(var c in cameras)if(c.Key==null)stale.Add(c.Key);foreach(var c in stale)Remove(c);}
        private void Remove(Camera camera){var state=cameras[camera];DiskRenderOrder.Remove(camera,state.commands);state.commands.Release();ReleaseCachedTargets(state);ReleaseAcceleration(state);if(state.forcedTarget&&camera!=null)camera.forceIntoRenderTexture=false;cameras.Remove(camera);}
        private void ClearCameras(){foreach(var c in new List<Camera>(cameras.Keys))Remove(c);}
        internal void DisposeResources(){Camera.onPreCull-=PrepareCamera;Camera.onPostRender-=FinishCachedCamera;ClearCameras();PhysicalStellarCache.Release(stellarEntry);stellarEntry=null;PhysicalGalaxyCache.Release(entry);entry=null;GalacticDiskObject.Release(volume);GalacticDiskObject.Release(composite);GalacticDiskObject.Release(stellarMaterial);GalacticDiskObject.Release(cube);volume=composite=stellarMaterial=null;cube=null;}
        private void OnDestroy(){DisposeResources();}
    }
}
