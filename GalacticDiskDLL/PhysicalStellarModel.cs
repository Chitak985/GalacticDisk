using System;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticDisk
{
    // Counter-addressed seeds keep existing sample positions when sampleCount changes.
    internal struct PhysicalRandom
    {
        private uint state;
        internal PhysicalRandom(int seed,string name,int index=0)
        {
            uint h=2166136261;foreach(char c in name){h^=c;h*=16777619;}
            state=Mix(h^(uint)seed^Mix((uint)index+0x9e3779b9));
        }
        private static uint Mix(uint x){x^=x>>16;x*=0x7feb352d;x^=x>>15;x*=0x846ca68b;x^=x>>16;return x;}
        internal double Unit(){state+=0x9e3779b9;return (Mix(state)+0.5)/4294967296.0;}
        internal float Normal(){return (float)(Math.Sqrt(-2*Math.Log(Unit()))*Math.Cos(2*Math.PI*Unit()));}
        internal float TruncatedNormal(){float n;do{n=Normal();}while(Mathf.Abs(n)>4);return n;}
    }

    internal sealed class PhysicalPositionSampler
    {
        private readonly PhysicalGrid grid;
        private readonly double[] cumulative;
        private readonly PhysicalPlanarSampler planar;
        internal readonly double mass;
        internal PhysicalPositionSampler(PhysicalShape shape,PhysicalGrid grid,Action check=null,bool continuous=false)
        {
            var population=(PhysicalPopulation)shape.geometry;
            if(continuous&&(population.profile==PhysicalProfile.Disk||population.profile==PhysicalProfile.Ring||population.profile==PhysicalProfile.Bar))
            {planar=new PhysicalPlanarSampler(shape,grid.nx,grid.nz,check);mass=planar.mass;return;}
            if(continuous)grid=new PhysicalGrid(shape.bounds,new Vector3(Math.Min(96,grid.nx),Math.Min(80,grid.ny),Math.Min(96,grid.nz)),grid.yScale);
            this.grid=grid;var density=new float[grid.Count];
            PhysicalGalaxyField.Fill(grid.nz,z=>{check?.Invoke();for(int y=0;y<grid.ny;y++)for(int x=0;x<grid.nx;x++)density[x+grid.nx*(y+grid.ny*z)]=shape.BaseStellar(grid.Point(x,y,z));});
            cumulative=new double[grid.Count];double total=0;
            for(int z=0;z<grid.nz;z++)for(int y=0;y<grid.ny;y++)for(int x=0;x<grid.nx;x++)
            {if(x==0&&y==0)check?.Invoke();int i=x+grid.nx*(y+grid.ny*z);total+=density[i]*(double)grid.dx*grid.dz*grid.dy[y];cumulative[i]=total;}
            if(total<=1e-30||double.IsNaN(total)||double.IsInfinity(total))throw new ArgumentException("Population '"+shape.geometry.name+"' is unresolved by its placement grid.");
            mass=total;
        }
        internal Vector3 Sample(PhysicalShape shape,ref PhysicalRandom random)
        {
            if(planar!=null)return planar.Sample(ref random);
            double target=random.Unit()*mass;int lo=0,hi=cumulative.Length-1;
            while(lo<hi){int mid=lo+(hi-lo)/2;if(cumulative[mid]>target)hi=mid;else lo=mid+1;}
            int x=lo%grid.nx,y=(lo/grid.nx)%grid.ny,z=lo/(grid.nx*grid.ny);
            float bottom=grid.Y(y/(float)grid.ny);
            for(int attempt=0;attempt<16;attempt++)
            {
                var p=new Vector3(grid.xs[x]+((float)random.Unit()-0.5f)*grid.dx,bottom+(float)random.Unit()*grid.dy[y],grid.zs[z]+((float)random.Unit()-0.5f)*grid.dz);
                if(shape.BaseStellar(p)>0)return p;
            }
            Vector3 center=grid.Point(x,y,z);float shrink=0.5f;
            for(int attempt=0;attempt<32;attempt++,shrink*=0.5f)
            {
                Vector3 p=center+new Vector3(((float)random.Unit()-0.5f)*grid.dx,((float)random.Unit()-0.5f)*grid.dy[y],((float)random.Unit()-0.5f)*grid.dz)*shrink;
                if(shape.BaseStellar(p)>0)return p;
            }
            throw new ArgumentException("Population '"+shape.geometry.name+"' cannot be sampled at this coordinate precision; refine its placement grid or extent.");
        }
    }

    internal sealed class PhysicalAssociationSet
    {
        private readonly float densityCellSize;
        private readonly Dictionary<DensityCell,List<int>> densityCells;
        private struct DensityCell:IEquatable<DensityCell>
        {
            internal int x,y,z;
            public bool Equals(DensityCell other){return x==other.x&&y==other.y&&z==other.z;}
            public override bool Equals(object other){return other is DensityCell&&Equals((DensityCell)other);}
            public override int GetHashCode(){unchecked{return ((x*397)^y)*397^z;}}
        }
        internal struct Region{internal Vector3 position;internal float sigma,weight;}
        internal readonly Region[] regions;
        internal readonly Bounds bounds;
        private readonly double[] cumulative;
        internal PhysicalAssociationSet(PhysicalAssociationConfig config,PhysicalShape source,Action check=null)
        {
            var grid=new PhysicalGrid(source.bounds,config.placementResolution,Mathf.Max(0.01f,source.geometry.scaleHeightKpc*0.5f));
            var placement=new PhysicalPositionSampler(source,grid,check,config.continuousPlacement);regions=new Region[config.count];cumulative=new double[config.count];double total=0;
            var all=new Bounds();bool first=true;
            for(int i=0;i<regions.Length;i++)
            {
                check?.Invoke();var random=new PhysicalRandom(config.seed,config.name,i);Vector3 position=placement.Sample(source,ref random);
                float sigma=Mathf.Exp(Mathf.Lerp(Mathf.Log(config.minSigmaKpc),Mathf.Log(config.maxSigmaKpc),(float)random.Unit()));
                float weight=Mathf.Exp(config.luminosityLogSigma*random.Normal());total+=weight;
                regions[i]=new Region{position=position,sigma=sigma,weight=weight};
                var b=new Bounds(position,Vector3.one*(8*sigma));if(first){all=b;first=false;}else all.Encapsulate(b);
            }
            double sum=0;for(int i=0;i<regions.Length;i++){var r=regions[i];r.weight=(float)(r.weight/total);regions[i]=r;sum+=r.weight;cumulative[i]=sum;}
            bounds=all;densityCellSize=Mathf.Max(.000001f,config.maxSigmaKpc*8);densityCells=BuildDensityIndex();
        }
        internal Vector3 Sample(ref PhysicalRandom random)
        {
            double target=random.Unit()*cumulative[cumulative.Length-1];int lo=0,hi=regions.Length-1;
            while(lo<hi){int mid=(lo+hi)/2;if(cumulative[mid]>target)hi=mid;else lo=mid+1;}
            var r=regions[lo];return r.position+r.sigma*new Vector3(random.TruncatedNormal(),random.TruncatedNormal(),random.TruncatedNormal());
        }
        internal float Density(Vector3 point)
        {
            DensityCell cell;List<int> candidates;
            if(densityCells==null||!TryDensityCell(point,out cell))return BruteDensity(point);
            if(!densityCells.TryGetValue(cell,out candidates))return 0;
            double total=0;foreach(int index in candidates)
            {
                var r=regions[index];
                Vector3 q=(point-r.position)/r.sigma;if(Mathf.Abs(q.x)>4||Mathf.Abs(q.y)>4||Mathf.Abs(q.z)>4)continue;
                total+=r.weight*Math.Exp(-0.5*q.sqrMagnitude)/(15.7496099457*r.sigma*r.sigma*r.sigma);
            }
            return (float)total;
        }
        private float BruteDensity(Vector3 point)
        {
            double total=0;foreach(var r in regions){Vector3 q=(point-r.position)/r.sigma;if(Mathf.Abs(q.x)>4||Mathf.Abs(q.y)>4||Mathf.Abs(q.z)>4)continue;total+=r.weight*Math.Exp(-0.5*q.sqrMagnitude)/(15.7496099457*r.sigma*r.sigma*r.sigma);}return (float)total;
        }
        private bool TryDensityCell(Vector3 p,out DensityCell cell)
        {
            cell=new DensityCell();double x=Math.Floor((double)p.x/densityCellSize),y=Math.Floor((double)p.y/densityCellSize),z=Math.Floor((double)p.z/densityCellSize);
            if(double.IsNaN(x+y+z)||x<int.MinValue+4||x>int.MaxValue-4||y<int.MinValue+4||y>int.MaxValue-4||z<int.MinValue+4||z>int.MaxValue-4)return false;
            cell=new DensityCell{x=(int)x,y=(int)y,z=(int)z};return true;
        }
        private Dictionary<DensityCell,List<int>> BuildDensityIndex()
        {
            var bins=new Dictionary<DensityCell,List<int>>();
            // Ascending source indices preserve the exact previous summation order.
            // One extra cell on each face conservatively includes floating edges.
            for(int i=0;i<regions.Length;i++)
            {
                var r=regions[i];DensityCell a,b;
                if(!TryDensityCell(r.position-Vector3.one*(4*r.sigma),out a)||!TryDensityCell(r.position+Vector3.one*(4*r.sigma),out b))return null;
                for(int z=a.z-1;z<=b.z+1;z++)for(int y=a.y-1;y<=b.y+1;y++)for(int x=a.x-1;x<=b.x+1;x++)
                {var key=new DensityCell{x=x,y=y,z=z};List<int> list;if(!bins.TryGetValue(key,out list)){list=new List<int>();bins.Add(key,list);}list.Add(i);}
            }
            return bins;
        }
        internal float[] Rasterize(PhysicalGrid grid,Action check=null)
        {
            var data=new float[grid.Count];
            // Integrate each Gaussian over actual cell faces, including nonuniform Y.
            // Small complexes retain their luminosity instead of snapping to voxel centers.
            foreach(var r in regions)
            {
                check?.Invoke();Vector3 minimum=r.position-Vector3.one*(4*r.sigma),maximum=r.position+Vector3.one*(4*r.sigma);
                int x0=Mathf.Clamp(Mathf.FloorToInt((minimum.x-grid.bounds.min.x)/grid.dx),0,grid.nx-1),x1=Mathf.Clamp(Mathf.FloorToInt((maximum.x-grid.bounds.min.x)/grid.dx),0,grid.nx-1);
                int z0=Mathf.Clamp(Mathf.FloorToInt((minimum.z-grid.bounds.min.z)/grid.dz),0,grid.nz-1),z1=Mathf.Clamp(Mathf.FloorToInt((maximum.z-grid.bounds.min.z)/grid.dz),0,grid.nz-1);
                int y0=Mathf.Clamp(Mathf.FloorToInt(grid.U(minimum.y)*grid.ny),0,grid.ny-1),y1=Mathf.Clamp(Mathf.FloorToInt(grid.U(maximum.y)*grid.ny),0,grid.ny-1);
                var px=new double[x1-x0+1];for(int x=x0;x<=x1;x++)px[x-x0]=Mass(grid.xs[x]-grid.dx*0.5f,grid.xs[x]+grid.dx*0.5f,r.position.x,r.sigma);
                for(int z=z0;z<=z1;z++)
                {
                    double pz=Mass(grid.zs[z]-grid.dz*0.5f,grid.zs[z]+grid.dz*0.5f,r.position.z,r.sigma);
                    for(int y=y0;y<=y1;y++)
                    {
                        double py=Mass(grid.Y(y/(float)grid.ny),grid.Y((y+1f)/grid.ny),r.position.y,r.sigma);
                        double coefficient=r.weight*py*pz/((double)grid.dx*grid.dz*grid.dy[y]);
                        for(int x=x0;x<=x1;x++)data[x+grid.nx*(y+grid.ny*z)]+=(float)(coefficient*px[x-x0]);
                    }
                }
            }
            return data;
        }
        private static double Mass(float lo,float hi,float center,float sigma)
        {double a=Math.Max(-4,(lo-center)/sigma),b=Math.Min(4,(hi-center)/sigma);return b<=a?0:0.5*(PhysicalStellarMath.Erf(b/Math.Sqrt(2))-PhysicalStellarMath.Erf(a/Math.Sqrt(2)));}
    }

    internal static class PhysicalStellarMath
    {
        internal const double SolarRadiusKpc=695700000.0/PhysicalGalaxyModel.KpcMetres;
        internal static double Erf(double value)
        {
            double x=Math.Abs(value),t=1/(1+0.3275911*x);
            double y=1-(((((1.061405429*t-1.453152027)*t)+1.421413741)*t-0.284496736)*t+0.254829592)*t*Math.Exp(-x*x);
            return value<0?-y:y;
        }
        internal static Vector3 Bands(PhysicalStellarType type,PhysicalPopulation population,Vector3 wavelengths)
        {
            if(type.temperatureKelvin<=0)return PhysicalSchema.Fractions(type.bandFractions==Vector3.zero?population.bandFractions:type.bandFractions);
            double[] band=new double[3];double maximum=0;
            for(int i=0;i<3;i++)
            {
                double lambda=wavelengths[i]*1e-9,x=0.014387768775039337/(lambda*type.temperatureKelvin);
                double denominator=x<0.0001?x*(1+x/2+x*x/6):Math.Exp(Math.Min(x,700))-1;
                band[i]=x>700?0:1/(Math.Pow(lambda,5)*denominator);maximum=Math.Max(maximum,band[i]);
            }
            if(maximum<=0)throw new ArgumentException("StellarType temperature/bands have no representable emission.");
            return PhysicalSchema.Fractions(new Vector3((float)(band[0]/maximum),(float)(band[1]/maximum),(float)(band[2]/maximum)));
        }
    }
}
