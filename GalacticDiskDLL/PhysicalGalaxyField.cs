using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace GalacticDisk
{
    // Uniform X/Z, exponentially concentrated Y: the thin ISM and extended halo
    // share physical coordinates without allocating a uniform sub-parsec halo grid.
    internal sealed class PhysicalGrid
    {
        internal readonly int nx,ny,nz;
        internal readonly Bounds bounds;
        internal readonly float yScale,yLog;
        internal readonly float[] xs,ys,zs,dy;
        internal readonly float dx,dz;
        internal int Count {get{return nx*ny*nz;}}
        internal PhysicalGrid(Bounds bounds,Vector3 resolution,float yScale)
        {
            this.bounds=bounds;nx=(int)resolution.x;ny=(int)resolution.y;nz=(int)resolution.z;this.yScale=yScale;
            dx=bounds.size.x/nx;dz=bounds.size.z/nz;yLog=Mathf.Log(1+bounds.extents.y/yScale);
            xs=new float[nx];ys=new float[ny];zs=new float[nz];dy=new float[ny];
            for(int x=0;x<nx;x++)xs[x]=bounds.min.x+(x+0.5f)*dx;
            for(int z=0;z<nz;z++)zs[z]=bounds.min.z+(z+0.5f)*dz;
            for(int y=0;y<ny;y++){ys[y]=Y((y+0.5f)/ny);dy[y]=Y((y+1f)/ny)-Y(y/(float)ny);}
        }
        internal float Y(float u){float s=u*2-1;return bounds.center.y+Mathf.Sign(s)*yScale*(Mathf.Exp(Mathf.Abs(s)*yLog)-1);}
        internal float U(float y){float delta=y-bounds.center.y;return 0.5f+0.5f*Mathf.Sign(delta)*Mathf.Log(1+Mathf.Abs(delta)/yScale)/yLog;}
        internal Vector3 Point(int x,int y,int z){return new Vector3(xs[x],ys[y],zs[z]);}
        internal Color Sample(Color[] values,Vector3 point)
        {
            if(!bounds.Contains(point))return Color.clear;
            float x=(point.x-bounds.min.x)/bounds.size.x*nx-0.5f,y=U(point.y)*ny-0.5f,z=(point.z-bounds.min.z)/bounds.size.z*nz-0.5f;
            int ix=Mathf.Clamp(Mathf.FloorToInt(x),0,nx-1),iy=Mathf.Clamp(Mathf.FloorToInt(y),0,ny-1),iz=Mathf.Clamp(Mathf.FloorToInt(z),0,nz-1);
            int bx=Mathf.Min(nx-1,ix+1),by=Mathf.Min(ny-1,iy+1),bz=Mathf.Min(nz-1,iz+1);
            float tx=Mathf.Clamp01(x-ix),ty=Mathf.Clamp01(y-iy),tz=Mathf.Clamp01(z-iz);
            return Color.Lerp(Color.Lerp(Color.Lerp(values[ix+nx*(iy+ny*iz)],values[bx+nx*(iy+ny*iz)],tx),Color.Lerp(values[ix+nx*(by+ny*iz)],values[bx+nx*(by+ny*iz)],tx),ty),
                Color.Lerp(Color.Lerp(values[ix+nx*(iy+ny*bz)],values[bx+nx*(iy+ny*bz)],tx),Color.Lerp(values[ix+nx*(by+ny*bz)],values[bx+nx*(by+ny*bz)],tx),ty),tz);
        }
    }
    internal sealed partial class PhysicalGalaxyField:IDisposable
    {
        internal readonly PhysicalGalaxyModel model;
        internal readonly PhysicalGrid grid;
        internal readonly PhysicalGrid emissionGrid;
        internal Texture3D emission,extinction,scattering,illumination;
        internal Color[] emissionData,extinctionData,scatteringData;
        internal Color[] illuminationData;
        internal bool loadedFromDisk;
        internal Vector3[] directions;
        internal PhysicalGrid illuminationGrid;
        internal double buildSeconds;
        internal long TextureBytes {get;private set;}
        internal readonly List<double> populationLuminosities=new List<double>();
        internal readonly List<PhysicalLocalVolume> localVolumes=new List<PhysicalLocalVolume>();
        private readonly bool numericOnly;
        private readonly Action checkBake;
        internal PhysicalGalaxyField(PhysicalGalaxyConfig config,bool keepCpu=false):this(config,keepCpu,false,null) { }
        private PhysicalGalaxyField(PhysicalGalaxyConfig config,bool keepCpu,bool numericOnly,Action checkBake,PhysicalDensityInput.Sources inputs=null)
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();this.numericOnly=numericOnly;this.checkBake=checkBake;checkBake?.Invoke();string persistentKey=!numericOnly&&config.cacheToDisk?config.Key:null;
            var imports=inputs==null?(persistentKey==null?null:PreparedImports(persistentKey)):(Func<PhysicalDust,PhysicalDensityInput>)(d=>inputs.Load(d.densityField,checkBake));
            model=(!numericOnly&&persistentKey!=null?PreparedModel(persistentKey):null)??new PhysicalGalaxyModel(config,!numericOnly,imports,checkBake);checkBake?.Invoke();
            grid=new PhysicalGrid(model.bounds,config.resolution,config.midplaneGridScaleKpc);
            emissionGrid=config.EmissionResolution==config.resolution?grid:new PhysicalGrid(model.bounds,config.EmissionResolution,config.midplaneGridScaleKpc);
            try
            {
                loadedFromDisk=!numericOnly&&config.cacheToDisk&&RestoreBake(config,persistentKey);
                if(!loadedFromDisk)
                {
                emissionData=new Color[emissionGrid.Count];extinctionData=new Color[grid.Count];scatteringData=new Color[grid.Count];
                var density=new float[emissionGrid.Count];var associationPixels=new Dictionary<PhysicalAssociationSet,float[]>();
                foreach(var shape in model.stars)
                {
                    BakeFill(emissionGrid.nz,z=>{for(int y=0;y<emissionGrid.ny;y++)for(int x=0;x<emissionGrid.nx;x++)density[x+emissionGrid.nx*(y+emissionGrid.ny*z)]=shape.BaseStellar(emissionGrid.Point(x,y,z));});
                    double norm=0;
                    for(int z=0;z<emissionGrid.nz;z++)for(int y=0;y<emissionGrid.ny;y++)for(int x=0;x<emissionGrid.nx;x++)norm+=density[x+emissionGrid.nx*(y+emissionGrid.ny*z)]*(double)emissionGrid.dx*emissionGrid.dz*emissionGrid.dy[y];
                    if(norm<=1e-30)throw new ArgumentException("Population '"+shape.geometry.name+"' is unresolved by the emission grid; refine emissionResolution or use a smaller model extent.");
                    shape.baseNormalization=norm;var p=(PhysicalPopulation)shape.geometry;
                    if(shape.associationSet!=null)
                    {
                        float[] pixels;if(!associationPixels.TryGetValue(shape.associationSet,out pixels)){pixels=shape.associationSet.Rasterize(emissionGrid,checkBake);associationPixels.Add(shape.associationSet,pixels);}
                        shape.associationNormalization=Integral(emissionGrid,pixels);
                        double baseNorm=norm;BakeFill(emissionGrid.Count,i=>density[i]=(float)((1-p.associationFraction)*density[i]/baseNorm+p.associationFraction*pixels[i]/shape.associationNormalization));
                        norm=Integral(emissionGrid,density);
                    }
                    shape.normalization=norm;
                    Vector3 fractions=PhysicalSchema.Fractions(p.bandFractions);
                    Color coefficient=new Color(fractions.x,fractions.y,fractions.z,0)*(float)(p.luminositySolar/(4*Math.PI*norm));
                    BakeFill(emissionGrid.nz,z=>{for(int y=0;y<emissionGrid.ny;y++)for(int x=0;x<emissionGrid.nx;x++)
                    {
                        int i=x+emissionGrid.nx*(y+emissionGrid.ny*z);Color value=emissionData[i]+coefficient*density[i];
                        if(!PositiveFinite(value.r)||!PositiveFinite(value.g)||!PositiveFinite(value.b))throw new ArgumentException("Population '"+p.name+"' exceeds the emissivity numeric range; reduce contrast/luminosity or refine emissionResolution.");
                        emissionData[i]=value;
                    }});
                    populationLuminosities.Add(p.luminositySolar);
                }
                BakeFill(grid.nz,z=>
                {
                    for(int y=0;y<grid.ny;y++)for(int x=0;x<grid.nx;x++)
                    {
                        int i=x+grid.nx*(y+grid.ny*z);Vector3 total,scattered;float g;
                        model.Extinction(grid.Point(x,y,z),Mathf.Max(grid.dx,grid.dz,grid.dy[y]),out total,out scattered,out g);
                        if(!PositiveFinite(total.x)||!PositiveFinite(total.y)||!PositiveFinite(total.z)||!PositiveFinite(scattered.x+scattered.y+scattered.z)||float.IsNaN(g)||float.IsInfinity(g))
                            throw new ArgumentException("Dust density exceeds the numeric range; reduce extinction/arm contrast or adjust its reference radius.");
                        extinctionData[i]=new Color(total.x,total.y,total.z,0);scatteringData[i]=new Color(scattered.x,scattered.y,scattered.z,g*(scattered.x+scattered.y+scattered.z));
                    }
                });
                foreach(var v in model.config.localVolumes)localVolumes.Add(new PhysicalLocalVolume(v,model,true,checkBake));
                localVolumes.Sort((a,b)=>{int resolution=b.footprint.CompareTo(a.footprint);return resolution!=0?resolution:StringComparer.Ordinal.Compare(a.config.name,b.config.name);});
                if(config.singleScattering && model.dust.Count>0)BakeIllumination();
                else {directions=new Vector3[0];illuminationData=new[]{Color.clear};if(!numericOnly)illumination=Texture(1,1,1,"GalacticDisk V3 empty illumination",illuminationData);}
                foreach(var local in localVolumes)
                {
                    if(directions.Length>0&&local.config.illuminationResolution!=Vector3.zero)BakeLocalIllumination(local);
                }
                if(directions.Length>0&&config.scatteringOrders>1)BakeScatteredIllumination();
                if(!numericOnly&&config.cacheToDisk&&config.Key==persistentKey)SaveBake(persistentKey);
                }
                if(numericOnly){checkBake?.Invoke();buildSeconds=timer.Elapsed.TotalSeconds;return;}
                foreach(var local in localVolumes){local.Upload(keepCpu);TextureBytes+=local.TextureBytes;}
                emission=Texture(emissionGrid.nx,emissionGrid.ny,emissionGrid.nz,"GalacticDisk V3 physical emissivity",emissionData);
                extinction=Texture(grid.nx,grid.ny,grid.nz,"GalacticDisk V3 extinction per kpc",extinctionData);
                scattering=Texture(grid.nx,grid.ny,grid.nz,"GalacticDisk V3 scattering per kpc and phase moment",scatteringData);
                TextureBytes+=((long)grid.Count*2+emissionGrid.Count)*16;
                if(!keepCpu){emissionData=null;extinctionData=null;scatteringData=null;illuminationData=null;}
                buildSeconds=timer.Elapsed.TotalSeconds;
            }
            catch {if(!numericOnly)Dispose();throw;}
        }
        internal Vector3 Integrate(Vector3 origin,Vector3 direction,float maxStep,out Vector3 transmission)
        {
            float first,last;if(!Intersect(model.bounds,origin,direction,out first,out last)){transmission=Vector3.one;return Vector3.zero;}
            first=Mathf.Max(0,first);Vector3 light=Vector3.zero;transmission=Vector3.one;
            int steps=Mathf.Max(1,Mathf.CeilToInt((last-first)/maxStep));float ds=(last-first)/steps;
            for(int i=0;i<steps;i++)
            {
                Vector3 p=origin+direction*(first+(i+0.5f)*ds);Color e=emissionGrid.Sample(emissionData,p),a=SampleExtinction(p);
                PhysicalTransfer.Segment(ref light,ref transmission,new Vector3(e.r,e.g,e.b),new Vector3(a.r,a.g,a.b),ds);
            }
            return light;
        }
        private void BakeIllumination()
        {
            bakedScatteringOrders=1;
            var c=model.config;illuminationGrid=new PhysicalGrid(model.bounds,c.illuminationResolution,c.midplaneGridScaleKpc);
            directions=new Vector3[c.illuminationDirections];
            for(int i=0;i<directions.Length;i++){float y=1-2*(i+0.5f)/directions.Length,r=Mathf.Sqrt(1-y*y),angle=i*2.39996323f;directions[i]=new Vector3(r*Mathf.Cos(angle),y,r*Mathf.Sin(angle));}
            int width=illuminationGrid.nx*directions.Length;var data=new Color[width*illuminationGrid.ny*illuminationGrid.nz];
            BakeFill(illuminationGrid.nz,z=>
            {
                for(int y=0;y<illuminationGrid.ny;y++)for(int x=0;x<illuminationGrid.nx;x++)
                {
                    Vector3 point=illuminationGrid.Point(x,y,z);
                    for(int d=0;d<directions.Length;d++)
                    {
                        Vector3 light=TraceIllumination(point,directions[d],c.illuminationSteps);
                        int index=x+d*illuminationGrid.nx+width*(y+illuminationGrid.ny*z);data[index]=new Color(light.x,light.y,light.z,0);
                    }
                }
            });
            illuminationData=data;if(!numericOnly&&c.scatteringOrders==1)illumination=Texture(width,illuminationGrid.ny,illuminationGrid.nz,"GalacticDisk V3 direct-radiation angular atlas",data);
            TextureBytes+=(long)data.Length*16;
        }
        internal Color SampleExtinction(Vector3 point)
        {
            Color value=grid.Sample(extinctionData,point);foreach(var local in localVolumes){float w=local.Weight(point);if(w>0)value=Color.Lerp(value,local.grid.Sample(local.extinctionData,point),w);}return value;
        }
        internal Color SampleScattering(Vector3 point)
        {
            Color value=grid.Sample(scatteringData,point);foreach(var local in localVolumes){float w=local.Weight(point);if(w>0)value=Color.Lerp(value,local.grid.Sample(local.scatteringData,point),w);}return value;
        }
        private Vector3 TraceIllumination(Vector3 origin,Vector3 direction,int budget)
        {
            float first,last;if(!Intersect(model.bounds,origin,direction,out first,out last))return Vector3.zero;
            Vector3 light=Vector3.zero,transmission=Vector3.one;float ds=Mathf.Max(0,last)/budget;
            if(localVolumes.Count==0)
            {
                for(int step=0;step<budget;step++)
                {
                    Vector3 p=origin+direction*((step+0.5f)*ds);Color e=emissionGrid.Sample(emissionData,p),a=grid.Sample(extinctionData,p);
                    PhysicalTransfer.Segment(ref light,ref transmission,new Vector3(e.r,e.g,e.b),new Vector3(a.r,a.g,a.b),ds);
                    if(Mathf.Max(transmission.x,transmission.y,transmission.z)<model.config.illuminationTerminationTransmission)break;
                }
                return light;
            }
            float t=Mathf.Max(0,first),baseStep=Mathf.Max(0.00001f,ds);
            for(int step=0;step<budget&&t<last;step++)
            {
                float length=RefinedStep(origin,direction,t,last,baseStep,budget-step);
                Vector3 p=origin+direction*(t+length*0.5f);Color e=RefinedIlluminationEmission(p),a=SampleExtinction(p);
                PhysicalTransfer.Segment(ref light,ref transmission,new Vector3(e.r,e.g,e.b),new Vector3(a.r,a.g,a.b),length);t+=length;
                if(Mathf.Max(transmission.x,transmission.y,transmission.z)<model.config.illuminationTerminationTransmission)break;
            }
            return light;
        }
        internal float RefinedStep(Vector3 origin,Vector3 direction,float t,float last,float baseStep,int remaining)
        {
            if(remaining<=1)return last-t;
            double cost=(last-t)/baseStep;float desired=baseStep,boundary=last-t;bool hit=false;
            foreach(var local in localVolumes)
            {
                float a,b;if(!Intersect(local.grid.bounds,origin,direction,out a,out b))continue;a=Mathf.Max(a,t);b=Mathf.Min(b,last);if(b<=a)continue;hit=true;
                float fine=Mathf.Min(baseStep,local.config.rayStepKpc);cost+=(b-a)*(1.0/fine-1.0/baseStep);
                if(a<=t+0.000001f){desired=Mathf.Min(desired,fine);boundary=Mathf.Min(boundary,b-t);}else boundary=Mathf.Min(boundary,a-t);
            }
            if(!hit)return Mathf.Min(last-t,Mathf.Max(baseStep,(last-t)/remaining));
            float scale=(float)Math.Max(1,cost/Math.Max(1,remaining-2*localVolumes.Count));
            return Mathf.Min(last-t,Mathf.Max(0.0000001f,Mathf.Min(boundary,desired*scale)));
        }
        private void BakeLocalIllumination(PhysicalLocalVolume local)
        {
            var g=new PhysicalGrid(local.grid.bounds,local.config.illuminationResolution,local.config.midplaneGridScaleKpc);local.illuminationGrid=g;
            int width=g.nx*directions.Length;var data=new Color[width*g.ny*g.nz];
            BakeFill(g.nz,z=>{for(int y=0;y<g.ny;y++)for(int x=0;x<g.nx;x++)for(int d=0;d<directions.Length;d++)
            {Vector3 light=TraceIllumination(g.Point(x,y,z),directions[d],local.config.illuminationSteps);data[x+d*g.nx+width*(y+g.ny*z)]=new Color(light.x,light.y,light.z,0);}});
            local.illuminationData=data;if(!numericOnly&&model.config.scatteringOrders==1)local.illumination=Texture(width,g.ny,g.nz,"GalacticDisk local direct radiation: "+local.config.name,data);local.TextureBytes+=(long)data.Length*16;
        }
        internal void BindLocalVolumes(Material material)
        {
            var minimum=new Vector4[2];var size=new Vector4[2];var mapping=new Vector4[2];var info=new Vector4[2];var illuminationSize=new Vector4[2];
            for(int i=0;i<localVolumes.Count;i++)
            {
                var v=localVolumes[i];v.Bind(material,i);minimum[i]=v.grid.bounds.min;size[i]=v.grid.bounds.size;mapping[i]=new Vector4(v.grid.yScale,v.grid.yLog,v.grid.bounds.center.y,0);
                info[i]=new Vector4(v.config.featherKpc,v.config.rayStepKpc,v.illumination==null?0:1,0);illuminationSize[i]=v.illuminationGrid==null?Vector3.one:new Vector3(v.illuminationGrid.nx,v.illuminationGrid.ny,v.illuminationGrid.nz);
            }
            material.SetInt("_PhysicalLocalCount",localVolumes.Count);material.SetVectorArray("_PhysicalLocalMin",minimum);material.SetVectorArray("_PhysicalLocalSize",size);material.SetVectorArray("_PhysicalLocalYMap",mapping);material.SetVectorArray("_PhysicalLocalInfo",info);material.SetVectorArray("_PhysicalLocalIllumSize",illuminationSize);
        }
        internal static bool Intersect(Bounds bounds,Vector3 origin,Vector3 direction,out float near,out float far)
        {
            near=float.NegativeInfinity;far=float.PositiveInfinity;
            for(int axis=0;axis<3;axis++)
            {
                if(Mathf.Abs(direction[axis])<1e-10f){if(origin[axis]<bounds.min[axis]||origin[axis]>bounds.max[axis])return false;continue;}
                float a=(bounds.min[axis]-origin[axis])/direction[axis],b=(bounds.max[axis]-origin[axis])/direction[axis];
                near=Mathf.Max(near,Mathf.Min(a,b));far=Mathf.Min(far,Mathf.Max(a,b));
            }
            return far>Mathf.Max(0,near);
        }
        internal static double Integral(PhysicalGrid grid,float[] values)
        {double sum=0;for(int z=0;z<grid.nz;z++)for(int y=0;y<grid.ny;y++)for(int x=0;x<grid.nx;x++)sum+=values[x+grid.nx*(y+grid.ny*z)]*(double)grid.dx*grid.dz*grid.dy[y];return sum;}
        private void BakeFill(int count,Action<int> action)
        {
            if(checkBake==null){Fill(count,action);return;}
            Fill(count,i=>{if(count<4096||(i&1023)==0)checkBake();action(i);});checkBake();
        }
        internal static void Fill(int count,Action<int> action)
        {
            int workers=StartupBakePolicy.WorkerLimit>0?StartupBakePolicy.WorkerLimit:Math.Min(8,Environment.ProcessorCount-1);
            try{if(workers>1)Parallel.For(0,count,new ParallelOptions{MaxDegreeOfParallelism=workers},action);else for(int i=0;i<count;i++)action(i);}
            catch(AggregateException error){var first=error.Flatten().InnerExceptions[0];if(first is OperationCanceledException)throw first;throw new ArgumentException(first.Message,error);}
        }
        private static bool PositiveFinite(float value){return value>=0&&value<=float.MaxValue;}
        internal static Texture3D Texture(int w,int h,int d,string name,Color[] pixels)
        {
            var texture=new Texture3D(w,h,d,TextureFormat.RGBAFloat,false){name=name,hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            try
            {
                DeferredGpuUploads.Stages(texture,()=>texture.SetPixels(pixels),()=>{texture.Apply(false,true);if(texture.GetNativeTexturePtr()==IntPtr.Zero)throw new NotSupportedException(name+" could not be allocated. Reduce field/illumination resolution or direction count.");});
                return texture;
            }
            catch{GalacticDiskObject.Release(texture);throw;}
        }
        public void Dispose(){foreach(var v in localVolumes)v.Dispose();localVolumes.Clear();GalacticDiskObject.Release(emission);GalacticDiskObject.Release(extinction);GalacticDiskObject.Release(scattering);GalacticDiskObject.Release(illumination);emission=extinction=scattering=illumination=null;emissionData=extinctionData=scatteringData=illuminationData=null;}
    }
    internal static class PhysicalGalaxyCache
    {
        internal sealed class Entry{internal PhysicalGalaxyField field;internal int users;internal string key;}
        private static readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>(StringComparer.Ordinal);
        internal static int Count {get{return entries.Count;}}
        internal static int Builds {get;private set;}
        internal static Entry PeekEntry(string key){Entry entry;return entries.TryGetValue(key,out entry)?entry:null;}
        internal static Entry Acquire(PhysicalGalaxyConfig config)
        {
            DeferredGpuUploads.EnsureExternalReady();
            string key=config.Key;Entry entry;if(entries.TryGetValue(key,out entry)){entry.users++;return entry;}
            var field=new PhysicalGalaxyField(config);
            try{if(config.Key!=key)throw new InvalidOperationException("A DensityField changed during baking; retry after the source file is stable.");}
            catch{field.Dispose();throw;}
            entry=new Entry{field=field,key=key,users=1};entries.Add(key,entry);Builds++;
            Debug.Log("[GalacticDisk] "+(field.loadedFromDisk?"Loaded cached":"Built")+" V3 physical model in "+field.buildSeconds.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" s; "+(field.TextureBytes/1048576.0).ToString("F1",System.Globalization.CultureInfo.InvariantCulture)+" MiB textures.");return entry;
        }
        internal static void Release(Entry entry){if(entry==null||--entry.users>0)return;entries.Remove(entry.key);entry.field.Dispose();}
    }
}
