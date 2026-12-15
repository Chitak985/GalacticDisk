using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace GalacticDisk
{
    // View-independent V2 light profiles. Bake arm/branch math once, not once per ray sample.
    internal static class GalaxyStructureField
    {
        internal sealed class Entry { internal string key; internal Texture2D texture; internal int users; }
        private static readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>();
        private static readonly string[] fields={"galaxyRadius","bulgeFraction","armCount","armTightness","armWidth",
            "armConcentration","armStartRadius","logarithmicArms","armPitchAngle","armIrregularity","enableBar",
            "barAngle","armVariation","armBranchStrength","secondaryArmStrength","interarmFraction","seed","cloudResolution","diskScaleLengthFraction"};
        internal static int ActiveCount { get { return entries.Count; } }
        internal static int BuildCount { get; private set; }
        internal static string Key(GalaxySettings s,Vector3 extents)
        {
            var key=new StringBuilder(); key.Append(VolumeConfig.Format(extents.x)).Append('|').Append(VolumeConfig.Format(extents.z));
            foreach(string name in fields) key.Append('|').Append(VolumeConfig.Format(typeof(GalaxySettings).GetField(name).GetValue(s)));
            return key.ToString();
        }
        internal static Entry Acquire(GalaxySettings s,Vector3 extents)
        {
            DeferredGpuUploads.EnsureExternalReady();
            string text=Key(s,extents); Entry found;
            if(entries.TryGetValue(text,out found) && found.texture!=null) { found.users++; return found; }
            int size=Mathf.Clamp(s.cloudResolution*2,256,512);
            var pixels=s.cacheToDisk?LegacyBakeCache.Structure(text,size*size):null;
            if(pixels==null)
            {
                pixels=GeneratePixels(s,extents,size);
                if(s.cacheToDisk)LegacyBakeCache.SaveStructure(text,pixels);
            }
            var texture=new Texture2D(size,size,TextureFormat.RGBAHalf,false,true)
                {name="GalacticDisk cached V2 light structure",hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            try { var upload=pixels;DeferredGpuUploads.Stages(texture,()=>texture.SetPixels(upload),()=>texture.Apply(false,true)); }
            catch { GalacticDiskObject.Release(texture); throw; }
            var result=new Entry {key=text,texture=texture,users=1}; entries[text]=result; BuildCount++; return result;
        }
        internal static Color[] GeneratePixels(GalaxySettings s,Vector3 extents,int size,Action check=null)
        {
            var pixels=new Color[size*size];
            float width=Mathf.Max(0.003f,s.armWidth*Mathf.Lerp(0.6f,0.05f,s.armConcentration));
            // A small 2D grid is cheaper to cache than another full 3D density volume.
            for(int z=0;z<size;z++)
            for(int x=0;x<size;x++)
            {
                if(x==0)check?.Invoke();float px=((x+0.5f)/size*2f-1f)*extents.x, pz=((z+0.5f)/size*2f-1f)*extents.z;
                float r=Mathf.Sqrt(px*px+pz*pz)/s.galaxyRadius;
                float rim=1f-GalaxyStructureV2.Smooth(0.65f,1f,r);
                if(rim==0) continue;
                float angle=Mathf.Atan2(pz,px), armDensity=0;
                for(int arm=0;arm<s.armCount;arm++)
                {
                    float center=GalaxyStructureV2.Angle(s,r*s.galaxyRadius,arm);
                    float d=Mathf.DeltaAngle(center*Mathf.Rad2Deg,angle*Mathf.Rad2Deg)*Mathf.Deg2Rad;
                    float amplitude=(arm%2==0?1f:s.secondaryArmStrength)*(1f+s.armVariation*0.6f*Mathf.Sin(r*11f+GalaxyStructureV2.Phase(s,arm)));
                    armDensity+=Mathf.Exp(-0.5f*d*d/(width*width))*amplitude;
                    float weight=GalaxyStructureV2.BranchWeight(s,r,arm);
                    if(weight>0)
                    {
                        center=GalaxyStructureV2.Angle(s,r*s.galaxyRadius,arm,true);
                        d=Mathf.DeltaAngle(center*Mathf.Rad2Deg,angle*Mathf.Rad2Deg)*Mathf.Deg2Rad;
                        armDensity+=weight*amplitude*Mathf.Exp(-0.5f*d*d/(width*width*0.6f));
                    }
                }
                if(s.logarithmicArms) armDensity*=GalaxyStructureV2.Smooth(s.armStartRadius*0.65f,s.armStartRadius*1.1f,r);
                float weightArms=s.armCount>0?1f-s.interarmFraction:0;
                float disk=Mathf.Exp(-r/s.diskScaleLengthFraction)*rim*(1f-s.bulgeFraction);
                pixels[x+size*z]=new Color(disk*armDensity*weightArms*3.2f,
                    disk*(0.75f+(1f-weightArms)*0.65f)*1.4f,rim,1);
            }
            return pixels;
        }
        internal static void Release(Entry entry)
        {
            if(entry==null || --entry.users>0) return;
            Entry current;
            if(entries.TryGetValue(entry.key,out current) && ReferenceEquals(current,entry)) entries.Remove(entry.key);
            GalacticDiskObject.Release(entry.texture); entry.texture=null;
        }
    }
}
