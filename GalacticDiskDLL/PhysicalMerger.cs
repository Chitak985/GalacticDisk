using System;
using UnityEngine;

namespace GalacticDisk
{
    internal static class PhysicalMergerModel
    {
        // Extra structures use a midpoint frame: X towards mergerBody2,
        // Y close to the first disk's up axis. Components keep physical kpc units.
        internal static GalaxyConfig Build(MergerConfig merger,GalaxyConfig a,GalaxyConfig b,Vector3 separation,Quaternion rotationA,Quaternion rotationB)
        {
            if(a.physical==null||b.physical==null)throw new ArgumentException("V3 merger sources need PhysicalGalaxy models.");
            if(a.rotationPeriod!=0||b.rotationPeriod!=0||a.inheritBodyRotation||b.inheritBodyRotation)throw new ArgumentException("V3 mergers require static disk rotations: rotationPeriod = 0 and inheritBodyRotation = false.");
            if(!PhysicalBakeStore.Finite(separation.magnitude)||separation.magnitude<.0001f||separation.magnitude>2000)throw new ArgumentException("V3 merger separation must be 0.0001..2000 proper kpc.");
            var first=a.physical;var second=b.physical;
            if(first.bandWavelengthNm!=second.bandWavelengthNm||Observation(first)!=Observation(second))throw new ArgumentException("V3 merger sources must use identical observing bands/redshift/distance settings. Exposure/palette come from the shared model.");
            var shared=merger.physical==null?first.Snapshot():PhysicalGalaxyConfig.Read(merger.physical.ToNode(),true);
            if(merger.physical==null){shared.populations.Clear();shared.dust.Clear();shared.arms.Clear();shared.associations.Clear();shared.localVolumes.Clear();}
            if(shared.bandWavelengthNm!=first.bandWavelengthNm||Observation(shared)!=Observation(first))throw new ArgumentException("V3 merger PhysicalGalaxy must use the sources' observing bands/redshift/distance settings.");
            shared.frameReferenceBody="";shared.frameReferenceHeightKpc=0;
            var extra=PhysicalGalaxyConfig.Read(shared.ToNode(),true);shared.populations.Clear();shared.dust.Clear();shared.arms.Clear();shared.associations.Clear();shared.localVolumes.Clear();
            Add(shared,first,"a/",Vector3.zero,rotationA,false);Add(shared,second,"b/",separation,rotationB,false);
            Vector3 x=separation.normalized,up=rotationA*Vector3.up;Vector3 z=Vector3.Cross(x,up);if(z.sqrMagnitude<1e-8f)z=Vector3.Cross(x,Vector3.forward);if(z.sqrMagnitude<1e-8f)z=Vector3.Cross(x,Vector3.right);z.Normalize();up=Vector3.Cross(z,x).normalized;
            Add(shared,extra,"bridge/",separation*.5f,Quaternion.LookRotation(z,up),true);
            shared=shared.Snapshot(); // Canonical composition and all common field limits.
            var c=a.Copy();c.physical=shared;c.starCount=0;c.volume.rendererVersion=3;c.rotationX=c.rotationY=c.rotationZ=0;c.rotationPeriod=0;c.inheritBodyRotation=false;c.alignRotationToOrbit=false;c.randomMainMenuDisk=false;c.enableDistantDots=false;
            c.insideOpacityMultiplier=merger.insideOpacityMultiplier;c.atmosphereOpacityMultiplier=merger.atmosphereOpacityMultiplier;c.atmosphereNightOpacityMultiplier=merger.atmosphereNightOpacityMultiplier;return c;
        }
        private static string Observation(PhysicalGalaxyConfig c)
        {
            var node=PhysicalSchema.Node("Observation",c.observation??new PhysicalObservation());node.RemoveValue("provenance");node.RemoveValue("presentation");node.RemoveValue("exactSrgbConversion");node.RemoveValue("boundedRayCoordinates");return PhysicalSchema.Text(node,0);
        }
        private static string References(string names,string prefix){var values=PhysicalSchema.Names(names);for(int i=0;i<values.Length;i++)values[i]=prefix+values[i];return string.Join(",",values);}
        private static void Add(PhysicalGalaxyConfig target,PhysicalGalaxyConfig input,string prefix,Vector3 offset,Quaternion rotation,bool locals)
        {
            var copy=PhysicalGalaxyConfig.Read(input.ToNode(),true);
            foreach(var arm in copy.arms){arm.name=prefix+arm.name;target.arms.Add(arm);}
            foreach(var a in copy.associations){a.name=prefix+a.name;a.sourcePopulation=prefix+a.sourcePopulation;target.associations.Add(a);}
            foreach(var p in copy.populations){p.name=prefix+p.name;if(p.association.Length>0)p.association=prefix+p.association;Transform(p,prefix,offset,rotation);target.populations.Add(p);}
            foreach(var d in copy.dust){d.name=prefix+d.name;Transform(d,prefix,offset,rotation);target.dust.Add(d);}
            // Source-local quality boxes have independent axis-aligned frames. The
            // shared model explicitly defines its own (at most two) refinements.
            if(locals)foreach(var v in copy.localVolumes)
            {
                v.name=prefix+v.name;v.positionKpc=(v.association.Length>0?Vector3.zero:offset)+rotation*v.positionKpc;
                if(v.association.Length>0)v.association=prefix+v.association;
                Vector3 size=v.sizeKpc;var m=Matrix4x4.Rotate(rotation);v.sizeKpc=new Vector3(Mathf.Abs(m.m00)*size.x+Mathf.Abs(m.m01)*size.y+Mathf.Abs(m.m02)*size.z,Mathf.Abs(m.m10)*size.x+Mathf.Abs(m.m11)*size.y+Mathf.Abs(m.m12)*size.z,Mathf.Abs(m.m20)*size.x+Mathf.Abs(m.m21)*size.y+Mathf.Abs(m.m22)*size.z);target.localVolumes.Add(v);
            }
        }
        private static void Transform(PhysicalGeometry g,string prefix,Vector3 offset,Quaternion rotation){g.positionKpc=offset+rotation*g.positionKpc;g.rotationDegrees=(rotation*Quaternion.Euler(g.rotationDegrees)).eulerAngles;g.arms=References(g.arms,prefix);}
    }
    internal sealed class PhysicalMergerController:MonoBehaviour
    {
        private MergerConfig config;
        private GalacticDiskObject a,b,combined;
        private PhysicalDiskRenderer rendererA,rendererB;
        private PhysicalDiskRenderer attemptedA,attemptedB;
        private Vector3 separation;private Quaternion rotationA,rotationB;
        private bool warned;
        internal MergerConfig Config{get{return config;}}
        internal GalacticDiskObject Combined{get{return combined;}}
        internal void BindSources(GalacticDiskObject first,GalacticDiskObject second)
        {
            if(first==a&&second==b&&first.physical==rendererA&&second.physical==rendererB&&combined!=null)return;
            if(first.physical==attemptedA&&second.physical==attemptedB)return;
            attemptedA=first.physical;attemptedB=second.physical;DisposeResources();
            try{Initialize(config,first,second);}catch(Exception e){DisposeResources();Debug.LogWarning("[GalacticDisk] V3 merger rebuild failed: "+e.Message+" Original disks restored.");}
        }
        internal void Initialize(MergerConfig cfg,GalacticDiskObject first,GalacticDiskObject second)
        {
            config=cfg;
            a=first;b=second;rendererA=a.physical;rendererB=b.physical;a.SyncRotationForRendering();b.SyncRotationForRendering();Quaternion toInertial=Quaternion.Inverse(DiskReferenceFrame.Rotation);rotationA=toInertial*rendererA.ModelRotation();rotationB=toInertial*rendererB.ModelRotation();
            if(Math.Abs(rendererA.WorldScale/rendererB.WorldScale-1)>.000001)throw new ArgumentException("V3 merger sources need the same physical distance mapping.");
            // Bake in the inertial frame; the combined disk applies the current frame at draw time.
            separation=toInertial*Offset(a,b,rendererA.WorldScale);var merged=PhysicalMergerModel.Build(cfg,a.config,b.config,separation,rotationA,rotationB);
            transform.position=a.transform.position;GalacticDiskGenerator.RegenerateDisk(gameObject,merged);combined=GetComponent<GalacticDiskObject>();combined.orbitBody=a.orbitBody;combined.LateUpdate();
            Activate(true);Debug.Log("[GalacticDisk] V3 merger uses one shared physical medium; source local refinements and presentation fades are replaced by the merger settings. Visual stellar/association samples are regenerated on the common grid; celestial bodies are unchanged.");
        }
        private static Vector3 Offset(GalacticDiskObject a,GalacticDiskObject b,float scale){Vector3 x=a.transform.position,y=b.transform.position;return new Vector3((float)(((double)y.x-x.x)/scale),(float)(((double)y.y-x.y)/scale),(float)(((double)y.z-x.z)/scale));}
        private void OnEnable(){Camera.onPreCull+=BeforeCamera;}
        private void OnDisable(){Camera.onPreCull-=BeforeCamera;Activate(false);}
        private void BeforeCamera(Camera camera){LateUpdate();}
        private static bool RotationChanged(Quaternion a,Quaternion b){return !a.Equals(b)&&Quaternion.Angle(a,b)>.01f;}
        private void LateUpdate()
        {
            if(combined==null)return;
            if(!DiskSceneCache.SceneReady||a==null||b==null||rendererA==null||rendererB==null||a.physical!=rendererA||b.physical!=rendererB||!rendererA.IsReady||!rendererB.IsReady||a.SceneBindingMissing||b.SceneBindingMissing){Activate(false);return;}
            if(!a.SyncScenePosition()||!b.SyncScenePosition()){Activate(false);return;}
            a.SyncRotationForRendering();b.SyncRotationForRendering();Quaternion toInertial=Quaternion.Inverse(DiskReferenceFrame.Rotation);Vector3 current=toInertial*Offset(a,b,rendererA.WorldScale);
            if((current-separation).magnitude>Mathf.Max(.0001f,separation.magnitude*1e-6f)||RotationChanged(rotationA,toInertial*rendererA.ModelRotation())||RotationChanged(rotationB,toInertial*rendererB.ModelRotation()))
            {
                Activate(false);if(!warned){warned=true;Debug.LogWarning("[GalacticDisk] Static V3 merger geometry changed; original disks restored. Reload the definitions to rebuild the shared medium.");}return;
            }
            combined.orbitBody=a.orbitBody;transform.position=a.transform.position;Activate(true);
        }
        private void Activate(bool enabled)
        {
            if(rendererA!=null)rendererA.SuppressIndependent(enabled);if(rendererB!=null)rendererB.SuppressIndependent(enabled);
            if(combined!=null&&combined.physical!=null)combined.physical.enabled=enabled;
        }
        internal void DisposeResources(){Activate(false);if(combined!=null)combined.ReleaseRenderer();combined=null;}
        private void OnDestroy(){DisposeResources();}
    }
}
