using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticDisk
{
    internal sealed partial class PhysicalStellarField
    {
        private sealed class CatalogData{internal PhysicalStarSample[] stars;internal Color[] partition;internal readonly Dictionary<string,Vector3> luminosities=new Dictionary<string,Vector3>(StringComparer.Ordinal);}
        private bool RestoreCatalog(PhysicalGalaxyConfig c,PhysicalGrid grid,string key)
        {
            var data=PhysicalBakeStore.Read(2,key,r=>ReadCatalog(r,c,grid.Count));
            if(data==null)return false;samples=data.stars;partitionData=data.partition;foreach(var pair in data.luminosities)luminosities.Add(pair.Key,pair.Value);return true;
        }
        internal static BackgroundBakeReader.Parser CatalogReader(PhysicalGalaxyConfig options,PhysicalGalaxyField.SamplingBasis basis=null)
        {
            var c=options.Snapshot();var size=c.EmissionResolution;int cells=checked((int)size.x*(int)size.y*(int)size.z);long count=0;foreach(var p in c.populations)if(p.sampleCount>0&&p.sampledLightFraction>0&&p.luminositySolar>0)count+=p.sampleCount;
            return new BackgroundBakeReader.Parser(typeof(CatalogData),cells*16L+count*36+c.populations.Count*256L+4096,r=>ReadCatalog(r,c,cells),basis==null?null:(Func<Action,object>)(check=>{
                var model=basis.Model(c,check);var grid=new PhysicalGrid(model.bounds,c.EmissionResolution,c.midplaneGridScaleKpc);
                return CaptureCatalog(new PhysicalStellarField(c,model,grid,true,true,check));
            }),(w,value)=>WriteCatalog(w,c,(CatalogData)value));
        }
        private static CatalogData ReadCatalog(BinaryReader r,PhysicalGalaxyConfig c,int cells)
        {
            var active=c.populations.FindAll(p=>p.sampleCount>0&&p.sampledLightFraction>0&&p.luminositySolar>0);int total=0;foreach(var p in active)total+=p.sampleCount;
            {
                var b=new CatalogData();b.partition=PhysicalBakeStore.Colors(r,cells);PhysicalBakeStore.Count(r,active.Count);foreach(var p in active){Vector3 power=PhysicalBakeStore.Vector(r);if(power.x<0||power.y<0||power.z<0)throw new InvalidDataException("Invalid cached sampled luminosity.");b.luminosities.Add(p.name,power);}
                PhysicalBakeStore.Count(r,total);b.stars=new PhysicalStarSample[total];var counts=new int[c.populations.Count];
                for(int i=0;i<total;i++)
                {
                    var s=new PhysicalStarSample{position=PhysicalBakeStore.Vector(r),bandLuminosity=PhysicalBakeStore.Vector(r),radiusKpc=r.ReadSingle(),population=r.ReadInt32(),type=r.ReadInt32()};
                    if(s.population<0||s.population>=c.populations.Count||s.type<0||s.type>=Math.Max(1,c.populations[s.population].stellarTypes.Count)||!PhysicalBakeStore.Finite(s.radiusKpc)||s.radiusKpc<0||s.bandLuminosity.x<0||s.bandLuminosity.y<0||s.bandLuminosity.z<0)throw new InvalidDataException("Invalid cached stellar sample.");
                    counts[s.population]++;b.stars[i]=s;
                }
                for(int i=0;i<counts.Length;i++){var p=c.populations[i];if(counts[i]!=(active.Contains(p)?p.sampleCount:0))throw new InvalidDataException("Cached population sample count does not match.");}return b;
            }
        }
        private void SaveCatalog(PhysicalGalaxyConfig c,string key)
        {
            PhysicalBakeStore.Write(2,key,w=>WriteCatalog(w,c,CaptureCatalog(this)));
        }
        private static CatalogData CaptureCatalog(PhysicalStellarField field)
        {
            var data=new CatalogData{stars=field.samples,partition=field.partitionData};foreach(var pair in field.luminosities)data.luminosities.Add(pair.Key,pair.Value);return data;
        }
        private static void WriteCatalog(BinaryWriter w,PhysicalGalaxyConfig c,CatalogData data)
        {
            PhysicalBakeStore.Colors(w,data.partition);w.Write(data.luminosities.Count);foreach(var p in c.populations){Vector3 value;if(data.luminosities.TryGetValue(p.name,out value))PhysicalBakeStore.Vector(w,value);}
            w.Write(data.stars.Length);foreach(var s in data.stars){PhysicalBakeStore.Vector(w,s.position);PhysicalBakeStore.Vector(w,s.bandLuminosity);w.Write(s.radiusKpc);w.Write(s.population);w.Write(s.type);}
        }
    }
}
