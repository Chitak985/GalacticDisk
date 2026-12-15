using System;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticDisk
{
    internal struct PhysicalStarSample
    {
        internal Vector3 position,bandLuminosity;
        internal float radiusKpc;
        internal int population,type;
    }

    // The mean emissivity moved into these tracers is subtracted from the volume.
    // Catalog caps leave excess luminosity in the continuous population.
    internal sealed partial class PhysicalStellarField:IDisposable
    {
        internal PhysicalStarSample[] samples;
        internal bool loadedFromDisk;
        internal readonly List<Mesh> meshes=new List<Mesh>();
        internal readonly Dictionary<string,Vector3> luminosities=new Dictionary<string,Vector3>(StringComparer.Ordinal);
        internal Texture3D partition;
        internal Color[] partitionData;
        internal double buildSeconds;
        internal long TextureBytes,MeshBytes;
        private ComputeBuffer gpuPositions;
        internal long GpuPositionBytes{get{return gpuPositions==null?0:(long)gpuPositions.count*16;}}
        internal ComputeBuffer GpuPositions()
        {
            if(gpuPositions!=null)return gpuPositions;var data=new Vector4[samples.Length];for(int i=0;i<data.Length;i++){var s=samples[i];data[i]=new Vector4(s.position.x,s.position.y,s.position.z,s.radiusKpc);}
            var buffer=new ComputeBuffer(data.Length,16);try{buffer.SetData(data);gpuPositions=buffer;return buffer;}catch{buffer.Release();throw;}
        }
        internal PhysicalStellarField(PhysicalGalaxyConfig options,PhysicalGalaxyField field,bool keepCpu=false):this(options,field.model,field.emissionGrid,keepCpu,false,null) { }
        private PhysicalStellarField(PhysicalGalaxyConfig options,PhysicalGalaxyModel model,PhysicalGrid grid,bool keepCpu,bool numericOnly,Action check)
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();var all=new List<PhysicalStarSample>();check?.Invoke();
            var regionPixels=new Dictionary<PhysicalAssociationSet,float[]>();
            try
            {
                string persistentKey=!numericOnly&&options.cacheToDisk?options.StellarKey:null;
                loadedFromDisk=!numericOnly&&options.cacheToDisk&&RestoreCatalog(options,grid,persistentKey);
                if(!loadedFromDisk)
                {
                partitionData=new Color[grid.Count];
                for(int population=0;population<options.populations.Count;population++)
                {
                    check?.Invoke();var p=options.populations[population];if(p.sampleCount==0||p.sampledLightFraction==0||p.luminositySolar==0)continue;
                    var shape=model.stars.Find(s=>s.geometry.name==p.name);
                    var positions=new PhysicalPositionSampler(shape,grid,check,options.continuousStellarSampling);
                    var types=p.stellarTypes.Count==0?new List<PhysicalStellarType>{new PhysicalStellarType{name="population"}}:p.stellarTypes;
                    var cumulative=new double[types.Count];var spectra=new Vector3[types.Count];double totalProbability=0;
                    for(int t=0;t<types.Count;t++){totalProbability+=types[t].numberWeight*Math.Pow(types[t].luminositySolar,p.stellarImportanceExponent);cumulative[t]=totalProbability;spectra[t]=PhysicalObservation.StellarBands(types[t],p,options);}
                    var stars=new PhysicalStarSample[p.sampleCount];double[] sum=new double[3];
                    for(int i=0;i<stars.Length;i++)
                    {
                        if((i&255)==0)check?.Invoke();var random=new PhysicalRandom(options.stellarSeed,p.name,i);Vector3 point;
                        if(shape.associationSet!=null&&random.Unit()<p.associationFraction)point=shape.associationSet.Sample(ref random);else point=positions.Sample(shape,ref random);
                        var spectralRandom=new PhysicalRandom(options.stellarSeed^0x27d4eb2d,p.name,i);double draw=spectralRandom.Unit()*totalProbability;int type=0;while(type<cumulative.Length-1&&draw>=cumulative[type])type++;
                        double probability=(cumulative[type]-(type==0?0:cumulative[type-1]))/totalProbability;
                        float weight=(float)(types[type].numberWeight*types[type].luminositySolar/probability);
                        Vector3 bands=spectra[type]*weight;for(int channel=0;channel<3;channel++)sum[channel]+=bands[channel];
                        stars[i]=new PhysicalStarSample{position=point,bandLuminosity=bands,radiusKpc=(float)(types[type].radiusSolar*PhysicalStellarMath.SolarRadiusKpc),population=population,type=type};
                    }
                    Vector3 target=PhysicalSchema.Fractions(p.bandFractions)*(p.luminositySolar*p.sampledLightFraction);double[] assigned=new double[3];
                    for(int channel=0;channel<3;channel++)if(target[channel]>0&&sum[channel]<=0)throw new ArgumentException("StellarType spectra cannot represent band "+channel+" of '"+p.name+"'.");
                    for(int i=0;i<stars.Length;i++)
                    {
                        if((i&255)==0)check?.Invoke();var star=stars[i];for(int channel=0;channel<3;channel++)star.bandLuminosity[channel]=(float)(sum[channel]>0?star.bandLuminosity[channel]*target[channel]/sum[channel]:0);
                        double power=(double)star.bandLuminosity.x+star.bandLuminosity.y+star.bandLuminosity.z;
                        if(power>p.maxSampleLuminositySolar)star.bandLuminosity*=(float)(p.maxSampleLuminositySolar/power);
                        for(int channel=0;channel<3;channel++)assigned[channel]+=star.bandLuminosity[channel];all.Add(star);
                    }
                    var moved=new Vector3((float)assigned[0],(float)assigned[1],(float)assigned[2]);luminosities.Add(p.name,moved);
                    float[] regions=null;
                    if(shape.associationSet!=null&&!regionPixels.TryGetValue(shape.associationSet,out regions)){regions=shape.associationSet.Rasterize(grid,check);regionPixels.Add(shape.associationSet,regions);}
                    Color coefficient=new Color(moved.x,moved.y,moved.z,0)*(float)(1/(4*Math.PI*shape.normalization));
                    PhysicalGalaxyField.Fill(grid.nz,z=>
                    {
                        check?.Invoke();for(int y=0;y<grid.ny;y++)for(int x=0;x<grid.nx;x++)
                        {
                            int i=x+grid.nx*(y+grid.ny*z);float density=shape.BaseStellar(grid.Point(x,y,z));
                            if(regions!=null)density=(float)((1-p.associationFraction)*density/shape.baseNormalization+p.associationFraction*regions[i]/shape.associationNormalization);
                            partitionData[i]+=coefficient*density;
                        }
                    });
                }
                samples=all.ToArray();if(!numericOnly&&options.cacheToDisk&&options.StellarKey==persistentKey)SaveCatalog(options,persistentKey);
                }
                if(numericOnly){check?.Invoke();buildSeconds=timer.Elapsed.TotalSeconds;return;}
                BuildMeshes();partition=PhysicalGalaxyField.Texture(grid.nx,grid.ny,grid.nz,"GalacticDisk V3 light assigned to stellar tracers",partitionData);
                TextureBytes=(long)grid.Count*16;if(!keepCpu)partitionData=null;buildSeconds=timer.Elapsed.TotalSeconds;
            }
            catch{if(!numericOnly)Dispose();throw;}
        }
        private void BuildMeshes()
        {
            const int capacity=60000;
            for(int first=0;first<samples.Length;first+=capacity)
            {
                int count=Math.Min(capacity,samples.Length-first),offset=first;var source=samples;
                var mesh=new Mesh{name="GalacticDisk V3 physical stellar samples",hideFlags=HideFlags.HideAndDontSave};meshes.Add(mesh);
                Vector3[] vertices=null;Color[] colors=null;Vector2[] sizes=null;int[] indices=null;
                DeferredGpuUploads.Stages(mesh,()=>{vertices=new Vector3[count];colors=new Color[count];sizes=new Vector2[count];indices=new int[count];for(int i=0;i<count;i++){var star=source[offset+i];vertices[i]=star.position;colors[i]=new Color(star.bandLuminosity.x,star.bandLuminosity.y,star.bandLuminosity.z,0);sizes[i]=new Vector2(star.radiusKpc,0);indices[i]=i;}},()=>mesh.vertices=vertices,()=>mesh.colors=colors,()=>mesh.uv=sizes,()=>{mesh.SetIndices(indices,MeshTopology.Points,0);mesh.bounds=new Bounds(Vector3.zero,Vector3.one*1e25f);},()=>mesh.UploadMeshData(true));MeshBytes+=(long)count*38;
            }
        }
        public void Dispose(){gpuPositions?.Release();gpuPositions=null;foreach(var mesh in meshes)GalacticDiskObject.Release(mesh);meshes.Clear();GalacticDiskObject.Release(partition);partition=null;partitionData=null;}
    }

    internal static class PhysicalStellarCache
    {
        internal sealed class Entry{internal PhysicalStellarField field;internal int users;internal string key;}
        private static readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>(StringComparer.Ordinal);
        internal static int Count {get{return entries.Count;}}
        internal static int Builds {get;private set;}
        internal static Entry Acquire(PhysicalGalaxyConfig options,PhysicalGalaxyField field)
        {
            DeferredGpuUploads.EnsureExternalReady();
            if(!options.populations.Exists(p=>p.sampleCount>0&&p.sampledLightFraction>0&&p.luminositySolar>0))return null;
            string key=options.StellarKey;Entry entry;if(entries.TryGetValue(key,out entry)){entry.users++;return entry;}
            var stars=new PhysicalStellarField(options,field);entry=new Entry{field=stars,users=1,key=key};entries.Add(key,entry);Builds++;
            Debug.Log("[GalacticDisk] "+(stars.loadedFromDisk?"Loaded cached ":"Built ")+stars.samples.Length+" V3 stellar samples in "+stars.buildSeconds.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" s; "+((stars.TextureBytes+stars.MeshBytes)/1048576.0).ToString("F1",System.Globalization.CultureInfo.InvariantCulture)+" MiB additional textures/meshes.");return entry;
        }
        internal static void Release(Entry entry){if(entry==null||--entry.users>0)return;entries.Remove(entry.key);entry.field.Dispose();}
    }
}
