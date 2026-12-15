using System;
using UnityEngine;

namespace GalacticDisk
{
    // Integrate the normalized vertical law analytically, retaining only a 2D
    // placement CDF. Each draw has a continuous height, warp and arm displacement.
    internal sealed class PhysicalPlanarSampler
    {
        private readonly PhysicalShape shape;private readonly PhysicalPopulation p;
        private readonly Matrix4x4 forward;private readonly double[] cumulative;
        private readonly int nx,nz;private readonly float rx,rz,dx,dz;
        internal readonly double mass;
        internal PhysicalPlanarSampler(PhysicalShape shape,int nx,int nz,Action check)
        {
            this.shape=shape;p=(PhysicalPopulation)shape.geometry;this.nx=nx;this.nz=nz;
            forward=Matrix4x4.TRS(p.positionKpc,p.Rotation,Vector3.one);
            rx=p.profile==PhysicalProfile.Bar?p.axesKpc.x:p.outerRadiusKpc;rz=p.profile==PhysicalProfile.Bar?p.axesKpc.z:p.outerRadiusKpc;dx=2*rx/nx;dz=2*rz/nz;
            cumulative=new double[nx*nz];double sum=0;
            for(int z=0;z<nz;z++){check?.Invoke();for(int x=0;x<nx;x++)
            {
                float a=-rx+(x+.5f)*dx,b=-rz+(z+.5f)*dz,r=Mathf.Sqrt(a*a+b*b);
                var point=Point(a,b,0);sum+=shape.BaseStellar(point)*(double)p.Height(r)*dx*dz;cumulative[x+nx*z]=sum;
            }}
            if(sum<=1e-30||double.IsNaN(sum)||double.IsInfinity(sum))throw new ArgumentException("Population '"+p.name+"' is unresolved by its planar placement grid.");mass=sum;
        }
        private Vector3 Point(float x,float z,float vertical)
        {
            float r=Mathf.Sqrt(x*x+z*z),offset;shape.ArmFactor(x,z,out offset);
            return forward.MultiplyPoint3x4(new Vector3(x,p.Midplane(r,Mathf.Atan2(z,x))+offset+vertical*p.Height(r),z));
        }
        private float Vertical(ref PhysicalRandom random)
        {
            if(p.verticalProfile==PhysicalVertical.Gaussian){float n;do{n=random.Normal();}while(Mathf.Abs(n)>8);return n;}
            double u=2*random.Unit()-1;
            if(p.verticalProfile==PhysicalVertical.Exponential)return (float)(-Math.Sign(u)*Math.Log(1-Math.Abs(u)*(1-Math.Exp(-8))));
            double t=u*Math.Tanh(8);return (float)(.5*Math.Log((1+t)/(1-t)));
        }
        internal Vector3 Sample(ref PhysicalRandom random)
        {
            double target=random.Unit()*mass;int lo=0,hi=cumulative.Length-1;
            while(lo<hi){int mid=lo+(hi-lo)/2;if(cumulative[mid]>target)hi=mid;else lo=mid+1;}
            float x=-rx+(lo%nx+.5f)*dx,z=-rz+(lo/nx+.5f)*dz;
            for(int attempt=0;attempt<48;attempt++)
            {
                float shrink=attempt<16?1:Mathf.Pow(.5f,attempt-15);
                var point=Point(x+((float)random.Unit()-.5f)*dx*shrink,z+((float)random.Unit()-.5f)*dz*shrink,Vertical(ref random));
                if(shape.BaseStellar(point)>0)return point;
            }
            throw new ArgumentException("Population '"+p.name+"' cannot be sampled at this coordinate precision.");
        }
    }
}
