using System;
using UnityEngine;

namespace GalacticDisk
{
    internal sealed partial class PhysicalGalaxyField
    {
        internal int bakedScatteringOrders;
        internal Color RefinedIlluminationEmission(Vector3 point)
        {
            Color value=emissionGrid.Sample(emissionData,point);Vector3 fine=Vector3.zero;bool evaluated=false;
            foreach(var local in localVolumes)if(local.config.refineStellarIllumination)
            {
                float weight=local.Weight(point);if(weight<=0)continue;
                if(!evaluated){fine=model.Emission(point);if(!PositiveFinite(fine.x)||!PositiveFinite(fine.y)||!PositiveFinite(fine.z))throw new ArgumentException("Refined stellar illumination exceeds the numeric range; reduce source contrast/luminosity.");evaluated=true;}
                value=Color.Lerp(value,new Color(fine.x,fine.y,fine.z,0),weight);
            }
            return value;
        }

        // A single immutable scattering order, read by every ray in the next pass.
        // Keeping global and local snapshots together prevents definition-order bias.
        private sealed class RadiationOrder
        {
            internal Color[] global;
            internal Color[][] locals;
        }
        private RadiationOrder CurrentRadiation()
        {
            var order=new RadiationOrder{global=illuminationData,locals=new Color[localVolumes.Count][]};
            for(int i=0;i<localVolumes.Count;i++)order.locals[i]=localVolumes[i].illuminationData;
            return order;
        }
        private RadiationOrder BakeRadiationOrder(RadiationOrder previous)
        {
            // Cache each directional source on the radiation grid once. Integrating
            // it needs one angular lookup per step, rather than N incoming lookups.
            var source=new RadiationOrder{global=BakeScatteringSource(illuminationGrid,previous),locals=new Color[localVolumes.Count][]};
            for(int i=0;i<localVolumes.Count;i++)if(localVolumes[i].illuminationGrid!=null)source.locals[i]=BakeScatteringSource(localVolumes[i].illuminationGrid,previous);
            var order=new RadiationOrder{global=BakeRadiationAtlas(illuminationGrid,model.config.illuminationSteps,source),locals=new Color[localVolumes.Count][]};
            for(int i=0;i<localVolumes.Count;i++)if(localVolumes[i].illuminationGrid!=null)
                order.locals[i]=BakeRadiationAtlas(localVolumes[i].illuminationGrid,localVolumes[i].config.illuminationSteps,source);
            return order;
        }
        private Color[] BakeScatteringSource(PhysicalGrid target,RadiationOrder previous)
        {
            int width=target.nx*directions.Length;var data=new Color[width*target.ny*target.nz];
            BakeFill(target.nz,z=>{var incoming=new Vector3[directions.Length];for(int y=0;y<target.ny;y++)for(int x=0;x<target.nx;x++)
            {
                Vector3 p=target.Point(x,y,z);Color s=SampleScattering(p);if(s.r+s.g+s.b<=0)continue;
                float g=Mathf.Clamp(s.a/(s.r+s.g+s.b),-0.9f,0.9f);
                for(int d=0;d<incoming.Length;d++)incoming[d]=SampleRadiation(previous,p,d);
                for(int d=0;d<directions.Length;d++)
                {
                    Vector3 light=Vector3.zero;double normalization=0;
                    for(int j=0;j<directions.Length;j++){double weight=PhysicalTransfer.Phase(g,Vector3.Dot(directions[j],directions[d]));light+=incoming[j]*(float)weight;normalization+=weight;}
                    Vector3 e=Vector3.Scale(new Vector3(s.r,s.g,s.b),light)*(float)(1/normalization);
                    data[x+d*target.nx+width*(y+target.ny*z)]=new Color(e.x,e.y,e.z,0);
                }
            }});return data;
        }
        private Color[] BakeRadiationAtlas(PhysicalGrid target,int steps,RadiationOrder previous)
        {
            int width=target.nx*directions.Length;var data=new Color[width*target.ny*target.nz];
            BakeFill(target.nz,z=>{for(int y=0;y<target.ny;y++)for(int x=0;x<target.nx;x++)for(int d=0;d<directions.Length;d++)
            {
                checkBake?.Invoke();Vector3 light=TraceScatteredRadiation(target.Point(x,y,z),d,steps,previous);
                data[x+d*target.nx+width*(y+target.ny*z)]=new Color(light.x,light.y,light.z,0);
            }});
            return data;
        }
        private Vector3 TraceScatteredRadiation(Vector3 origin,int directionIndex,int budget,RadiationOrder source)
        {
            Vector3 direction=directions[directionIndex];
            float first,last;if(!Intersect(model.bounds,origin,direction,out first,out last))return Vector3.zero;
            float t=Mathf.Max(0,first),baseStep=Mathf.Max(0.00001f,(last-t)/budget);Vector3 light=Vector3.zero,transmission=Vector3.one;
            for(int i=0;i<budget&&t<last;i++)
            {
                if((i&15)==0)checkBake?.Invoke();float ds=RefinedStep(origin,direction,t,last,baseStep,budget-i);Vector3 p=origin+direction*(t+ds*0.5f);
                Color k=SampleExtinction(p);Vector3 e=SampleRadiation(source,p,directionIndex);
                PhysicalTransfer.Segment(ref light,ref transmission,e,new Vector3(k.r,k.g,k.b),ds);t+=ds;
                if(Mathf.Max(transmission.x,transmission.y,transmission.z)<model.config.illuminationTerminationTransmission)break;
            }
            return light;
        }
        private Vector3 SampleRadiation(RadiationOrder order,Vector3 point,int direction)
        {
            Color value=SampleAngularAtlas(illuminationGrid,order.global,point,direction,directions.Length);
            for(int i=0;i<localVolumes.Count;i++)if(order.locals[i]!=null)
            {
                float weight=localVolumes[i].Weight(point);if(weight>0)value=Color.Lerp(value,SampleAngularAtlas(localVolumes[i].illuminationGrid,order.locals[i],point,direction,directions.Length),weight);
            }
            return new Vector3(value.r,value.g,value.b);
        }
        internal static Color SampleAngularAtlas(PhysicalGrid g,Color[] data,Vector3 p,int direction,int count)
        {
            if(!g.bounds.Contains(p))return Color.clear;
            float x=Mathf.Clamp((p.x-g.bounds.min.x)/g.bounds.size.x*g.nx-0.5f,0,g.nx-1),y=Mathf.Clamp(g.U(p.y)*g.ny-0.5f,0,g.ny-1),z=Mathf.Clamp((p.z-g.bounds.min.z)/g.bounds.size.z*g.nz-0.5f,0,g.nz-1);
            int a=(int)x,b=(int)y,c=(int)z,ax=Math.Min(a+1,g.nx-1),by=Math.Min(b+1,g.ny-1),cz=Math.Min(c+1,g.nz-1),stride=g.nx*count,offset=direction*g.nx;
            return Color.Lerp(Color.Lerp(Color.Lerp(data[offset+a+stride*(b+g.ny*c)],data[offset+ax+stride*(b+g.ny*c)],x-a),Color.Lerp(data[offset+a+stride*(by+g.ny*c)],data[offset+ax+stride*(by+g.ny*c)],x-a),y-b),
                Color.Lerp(Color.Lerp(data[offset+a+stride*(b+g.ny*cz)],data[offset+ax+stride*(b+g.ny*cz)],x-a),Color.Lerp(data[offset+a+stride*(by+g.ny*cz)],data[offset+ax+stride*(by+g.ny*cz)],x-a),y-b),z-c);
        }
        private double AccumulateRadiation(Color[] sum,Color[] next)
        {
            double maximum=0;for(int i=0;i<sum.Length;i++)
            {
                if((i&4095)==0)checkBake?.Invoke();
                maximum=Math.Max(maximum,Math.Max(next[i].r,Math.Max(next[i].g,next[i].b)));sum[i]+=next[i];
                if(!PositiveFinite(sum[i].r)||!PositiveFinite(sum[i].g)||!PositiveFinite(sum[i].b))throw new ArgumentException("Scattered radiation exceeds the numeric range; reduce luminosity/contrast or refine the radiation grid.");
            }
            return maximum;
        }
        private static double MaximumRadiation(RadiationOrder order)
        {
            double result=0;foreach(var v in order.global)result=Math.Max(result,Math.Max(v.r,Math.Max(v.g,v.b)));
            foreach(var data in order.locals)if(data!=null)foreach(var v in data)result=Math.Max(result,Math.Max(v.r,Math.Max(v.g,v.b)));return result;
        }
        private void BakeScatteredIllumination()
        {
            var previous=CurrentRadiation();var sum=new RadiationOrder{global=(Color[])previous.global.Clone(),locals=new Color[previous.locals.Length][]};
            for(int i=0;i<sum.locals.Length;i++)if(previous.locals[i]!=null)sum.locals[i]=(Color[])previous.locals[i].Clone();bakedScatteringOrders=1;
            // The viewing shader performs the final scattering. Its incident atlas
            // contains I[0] .. I[N-1], so exactly N scattering events are represented.
            for(int order=1;order<model.config.scatteringOrders;order++)
            {
                var next=BakeRadiationOrder(previous);double delta=AccumulateRadiation(sum.global,next.global);
                for(int i=0;i<sum.locals.Length;i++)if(next.locals[i]!=null)delta=Math.Max(delta,AccumulateRadiation(sum.locals[i],next.locals[i]));
                bakedScatteringOrders++;previous=next;
                if(delta==0||(model.config.scatteringRelativeTolerance>0&&delta<=model.config.scatteringRelativeTolerance*MaximumRadiation(sum)))break;
            }
            illuminationData=sum.global;for(int i=0;i<localVolumes.Count;i++)localVolumes[i].illuminationData=sum.locals[i];
            if(!numericOnly)
            {
                illumination=Texture(illuminationGrid.nx*directions.Length,illuminationGrid.ny,illuminationGrid.nz,"GalacticDisk V3 multiple-scattering radiation",illuminationData);
                foreach(var local in localVolumes)if(local.illuminationGrid!=null){var g=local.illuminationGrid;local.illumination=Texture(g.nx*directions.Length,g.ny,g.nz,"GalacticDisk local multiple scattering: "+local.config.name,local.illuminationData);}
            }
        }
    }
}
