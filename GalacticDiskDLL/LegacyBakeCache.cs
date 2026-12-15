using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticDisk
{
    internal static class LegacyBakeCache
    {
        internal static int CloudHits,StarHits,StructureHits;
        private sealed class CloudData{internal GalaxyCloudField field;internal Color[] pixels;}
        private static readonly Dictionary<string,WeakReference> stars=new Dictionary<string,WeakReference>(StringComparer.Ordinal);
        // Keep in step with GalaxyStarGenerator and GalaxyStructureV2's stellar paths.
        private static readonly string[] starFields={"rendererVersion","isRing","innerRingRadius","starCount","particleDistributionFix","galaxyRadius","diskThickness","minStarSize","maxStarSize","armCount","armTightness","armWidth","interarmFraction","armConcentration","logarithmicArms","armPitchAngle","armStartRadius","secondaryArmStrength","armIrregularity","armVariation","armBranchStrength","bulgeFraction","bulgeScaleX","bulgeScaleY","bulgeScaleZ","enableBar","barFraction","barLength","barWidth","barHeight","barAngle","colorBulge","colorArms","colorInterarm","armHighlightColor","armHighlightChance","youngStarColor","youngStarFraction","seed","diskScaleLengthFraction"};
        internal static bool RestoreCloud(GalaxySettings s,Vector3 extents,int height,out GalaxyCloudField field,out Color[] pixels)
        {
            var data=PhysicalBakeStore.Read(3,GalaxyCloudCache.Key(s,extents),r=>ReadCloud(r,s,height));
            field=data==null?null:data.field;pixels=data==null?null:data.pixels;if(data==null)return false;field.loadedFromDisk=true;CloudHits++;return true;
        }
        internal static BackgroundBakeReader.Parser CloudReader(GalaxySettings settings,int height,Vector3 extents=default(Vector3),bool cold=false)
        {
            var s=settings.Snapshot();long bytes=(long)s.cloudResolution*height*s.cloudResolution*16+32L*(s.enableStarFormation?s.starFormingRegionCount:0)+1024;
            return new BackgroundBakeReader.Parser(typeof(CloudData),bytes,r=>ReadCloud(r,s,height),cold?(Func<Action,object>)(check=>{
                var field=new GalaxyCloudField();var pixels=GalaxyCloudField.GeneratePixels(s,extents,field,false,null,check);return new CloudData{field=field,pixels=pixels};
            }):null,(w,value)=>{var data=(CloudData)value;WriteCloud(w,s,height,data.field,data.pixels);});
        }
        private static CloudData ReadCloud(BinaryReader r,GalaxySettings s,int height)
            {
                PhysicalBakeStore.Count(r,s.cloudResolution);PhysicalBakeStore.Count(r,height);PhysicalBakeStore.Count(r,s.cloudResolution);
                var f=new GalaxyCloudField();int count=s.enableStarFormation?s.starFormingRegionCount:0;PhysicalBakeStore.Count(r,count);f.regions=new Vector4[count];
                for(int i=0;i<count;i++){Vector3 p=PhysicalBakeStore.Vector(r);float size=Positive(r);if(size<=0)throw new InvalidDataException("Invalid cached region size.");f.regions[i]=new Vector4(p.x,p.y,p.z,size);}
                f.dustCloudCount=r.ReadInt32();if(f.dustCloudCount!=(s.enableDustClouds?s.dustCloudCount:0))throw new InvalidDataException("Cached cloud count does not match.");
                f.dustMass=Positive(r);f.nebulaMass=Positive(r);f.youngGlowMass=Positive(r);return new CloudData{field=f,pixels=PhysicalBakeStore.Colors(r,s.cloudResolution*height*s.cloudResolution)};
        }
        internal static void SaveCloud(GalaxySettings s,Vector3 extents,int height,GalaxyCloudField f,Color[] pixels)
        {
            PhysicalBakeStore.Write(3,GalaxyCloudCache.Key(s,extents),w=>WriteCloud(w,s,height,f,pixels));
        }
        private static void WriteCloud(BinaryWriter w,GalaxySettings s,int height,GalaxyCloudField f,Color[] pixels)
        {
            w.Write(s.cloudResolution);w.Write(height);w.Write(s.cloudResolution);w.Write(f.regions.Length);foreach(var region in f.regions){PhysicalBakeStore.Vector(w,new Vector3(region.x,region.y,region.z));w.Write(region.w);}
            w.Write(f.dustCloudCount);w.Write(f.dustMass);w.Write(f.nebulaMass);w.Write(f.youngGlowMass);PhysicalBakeStore.Colors(w,pixels);
        }
        internal static string StarKey(GalaxySettings s,GalaxyCloudField cloud)
        {
            var b=new StringBuilder("Legacy seeded stars|");foreach(string name in starFields)b.Append(name).Append('=').Append(VolumeConfig.Format(typeof(GalaxySettings).GetField(name).GetValue(s))).Append('|');
            if(cloud==null)b.Append("no-regions");else{b.Append(cloud.regions.Length);foreach(var r in cloud.regions)b.Append('|').Append(VolumeConfig.Format(new Vector3(r.x,r.y,r.z))).Append(',').Append(VolumeConfig.Format(r.w));}return b.ToString();
        }
        internal static GalaxyStar[] Stars(GalaxySettings s,GalaxyCloudField cloud)
        {
            if(!s.cacheToDisk)return GalaxyStarGenerator.Generate(s,cloud);string key=StarKey(s,cloud);WeakReference reference;GalaxyStar[] found;
            if(stars.TryGetValue(key,out reference)&&(found=reference.Target as GalaxyStar[])!=null)return found;
            var cached=PhysicalBakeStore.Read(4,key,r=>ReadStars(r,s.starCount));
            if(cached!=null){StarHits++;stars[key]=new WeakReference(cached);return cached;}
            var result=GalaxyStarGenerator.Generate(s,cloud);PhysicalBakeStore.Write(4,key,w=>WriteStars(w,result));stars[key]=new WeakReference(result);return result;
        }
        internal static BackgroundBakeReader.Parser StarReader(int count,GalaxySettings settings=null,GalaxyCloudField cloud=null)
        {
            var s=settings?.Snapshot();var metadata=cloud==null?null:new GalaxyCloudField{regions=(Vector4[])cloud.regions.Clone()};
            return new BackgroundBakeReader.Parser(typeof(GalaxyStar[]),(long)count*20+128,r=>ReadStars(r,count),s==null?null:(Func<Action,object>)(check=>GalaxyStarGenerator.Generate(s,metadata,check)),(w,value)=>WriteStars(w,(GalaxyStar[])value));
        }
        private static void WriteStars(BinaryWriter w,GalaxyStar[] stars){w.Write(stars.Length);foreach(var star in stars){PhysicalBakeStore.Vector(w,star.position);w.Write(star.size);w.Write(star.color.r);w.Write(star.color.g);w.Write(star.color.b);w.Write(star.color.a);}}
        internal static BackgroundBakeReader.Parser StructureReader(int count,GalaxySettings settings=null,Vector3 extents=default(Vector3))
        {
            var s=settings?.Snapshot();int size=(int)Math.Sqrt(count);
            return new BackgroundBakeReader.Parser(typeof(Color[]),(long)count*16+128,r=>PhysicalBakeStore.Colors(r,count),s==null?null:(Func<Action,object>)(check=>GalaxyStructureField.GeneratePixels(s,extents,size,check)),(w,value)=>PhysicalBakeStore.Colors(w,(Color[])value));
        }
        private static GalaxyStar[] ReadStars(BinaryReader r,int count)
            {
                PhysicalBakeStore.Count(r,count);var data=new GalaxyStar[count];for(int i=0;i<data.Length;i++){Vector3 p=PhysicalBakeStore.Vector(r);float size=Positive(r);if(size<=0)throw new InvalidDataException("Invalid cached star size.");var color=new Color32(r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte());data[i]=new GalaxyStar{position=p,size=size,color=color};}return data;
        }
        internal static Color[] Structure(string key,int count){var p=PhysicalBakeStore.Read(5,key,r=>PhysicalBakeStore.Colors(r,count));if(p!=null)StructureHits++;return p;}
        internal static void SaveStructure(string key,Color[] pixels){PhysicalBakeStore.Write(5,key,w=>PhysicalBakeStore.Colors(w,pixels));}
        internal static void ClearWeakStars(){stars.Clear();}
        private static float Positive(BinaryReader r){float value=r.ReadSingle();if(!PhysicalBakeStore.Finite(value)||value<0)throw new InvalidDataException("Invalid cached legacy coefficient.");return value;}
    }
}
