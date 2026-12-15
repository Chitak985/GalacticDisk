using System;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticDisk
{
    internal sealed class PhysicalArmField
    {
        private readonly Vector2[] cells;
        private readonly int size;
        private readonly float radius;
        internal readonly float maxHeight;
        internal PhysicalArmField(List<PhysicalArm> arms,float radius,int size)
        {
            this.radius=radius;this.size=size;cells=new Vector2[size*size];
            float cell=2*radius/size;float height=0;
            foreach(var arm in arms)
            {
                var points=Centerline(arm,Mathf.Clamp(Mathf.CeilToInt(2*radius/Mathf.Max(cell,arm.widthKpc*0.4f)),128,2048));
                for(int i=1;i<points.Count;i++)
                {
                    Vector3 a=points[i-1],b=points[i],p=(a+b)*0.5f;Vector2 delta=new Vector2(b.x-a.x,b.z-a.z);
                    float distance=delta.magnitude;if(distance<1e-8f)continue;
                    Vector2 tangent=delta/distance,side=new Vector2(-tangent.y,tangent.x);
                    float longitudinal=Mathf.Max(arm.widthKpc*0.6f,distance),width=Mathf.Max(arm.widthKpc,cell*0.35f);
                    float reach=3*(longitudinal+width);float r=Mathf.Sqrt(p.x*p.x+p.z*p.z);
                    float taper=GalaxyStructureV2.Smooth(arm.startRadiusKpc,arm.startRadiusKpc+arm.taperKpc,r)*(1-GalaxyStructureV2.Smooth(arm.endRadiusKpc-arm.taperKpc,arm.endRadiusKpc,r));
                    if(arm.kind==PhysicalArmKind.Spline)taper=GalaxyStructureV2.Smooth(0,0.08f,i/(float)points.Count)*(1-GalaxyStructureV2.Smooth(0.92f,1,i/(float)points.Count));
                    if(arm.kind==PhysicalArmKind.Ring)
                    {float arc=Mathf.Abs(arm.endAngleDegrees-arm.startAngleDegrees)*Mathf.Deg2Rad*arm.referenceRadiusKpc,along=i/(float)points.Count*arc;taper=Mathf.Abs(arm.endAngleDegrees-arm.startAngleDegrees)>=359.999f?1:GalaxyStructureV2.Smooth(0,arm.taperKpc,along)*(1-GalaxyStructureV2.Smooth(arc-arm.taperKpc,arc,along));}
                    foreach(var gap in arm.gaps)taper*=1-gap.depth*GalaxyStructureV2.Smooth(gap.startKpc-gap.edgeKpc,gap.startKpc,r)*(1-GalaxyStructureV2.Smooth(gap.endKpc,gap.endKpc+gap.edgeKpc,r));
                    float amount=arm.strength*taper*distance/(2.5066283f*longitudinal);
                    int x0=Mathf.Max(0,Mathf.FloorToInt((p.x-reach+radius)/cell)),x1=Mathf.Min(size-1,Mathf.CeilToInt((p.x+reach+radius)/cell));
                    int z0=Mathf.Max(0,Mathf.FloorToInt((p.z-reach+radius)/cell)),z1=Mathf.Min(size-1,Mathf.CeilToInt((p.z+reach+radius)/cell));
                    for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
                    {
                        Vector2 d=new Vector2(-radius+(x+0.5f)*cell-p.x,-radius+(z+0.5f)*cell-p.z);
                        float u=Vector2.Dot(d,tangent)/longitudinal,v=Vector2.Dot(d,side)/width;float r2=u*u+v*v;if(r2>9)continue;
                        float density=amount*Mathf.Exp(-0.5f*r2);int index=x+size*z;
                        cells[index]+=new Vector2(density,density*p.y);
                    }
                    height=Mathf.Max(height,Mathf.Abs(p.y));
                }
            }
            maxHeight=height;
        }
        internal Vector2 Sample(float x,float z)
        {
            float fx=(x/radius*0.5f+0.5f)*size-0.5f,fz=(z/radius*0.5f+0.5f)*size-0.5f;
            if(fx<0||fz<0||fx>=size-1||fz>=size-1)return Vector2.zero;
            int ix=(int)fx,iz=(int)fz;float tx=fx-ix,tz=fz-iz;
            return Vector2.Lerp(Vector2.Lerp(cells[ix+size*iz],cells[ix+1+size*iz],tx),Vector2.Lerp(cells[ix+size*(iz+1)],cells[ix+1+size*(iz+1)],tx),tz);
        }
        private static List<Vector3> Centerline(PhysicalArm a,int count)
        {
            var result=new List<Vector3>();
            if(a.kind==PhysicalArmKind.Spline)
            {
                for(int segment=0;segment<a.knots.Count-1;segment++)for(int j=0;j<count/(a.knots.Count-1);j++)
                {
                    float t=j/(float)Mathf.Max(1,count/(a.knots.Count-1));
                    Vector3 p0=a.knots[Mathf.Max(0,segment-1)],p1=a.knots[segment],p2=a.knots[segment+1],p3=a.knots[Mathf.Min(a.knots.Count-1,segment+2)];
                    result.Add(0.5f*((2*p1)+(-p0+p2)*t+(2*p0-5*p1+4*p2-p3)*t*t+(-p0+3*p1-3*p2+p3)*t*t*t));
                }
                result.Add(a.knots[a.knots.Count-1]);return result;
            }
            float theta=a.phaseDegrees*Mathf.Deg2Rad;
            float previous=a.startRadiusKpc;
            // Integrate variable pitch from the declared reference radius.
            if(a.kind!=PhysicalArmKind.Ring)
                for(int j=0;j<128;j++){float r=Mathf.Lerp(a.referenceRadiusKpc,a.startRadiusKpc,(j+0.5f)/128);theta+=(a.startRadiusKpc-a.referenceRadiusKpc)/128/Mathf.Max(0.01f,r)/Mathf.Tan(Pitch(a,r));}
            for(int i=0;i<=count;i++)
            {
                float r=Mathf.Lerp(a.startRadiusKpc,a.endRadiusKpc,i/(float)count);
                if(a.kind==PhysicalArmKind.Ring){r=a.referenceRadiusKpc;theta=(a.phaseDegrees+Mathf.Lerp(a.startAngleDegrees,a.endAngleDegrees,i/(float)count))*Mathf.Deg2Rad;}
                else if(i>0){float mid=(r+previous)*0.5f;theta+=(r-previous)/mid/Mathf.Tan(Pitch(a,mid));}
                result.Add(new Vector3(Mathf.Cos(theta)*r,0,Mathf.Sin(theta)*r));previous=r;
            }
            return result;
        }
        private static float Pitch(PhysicalArm a,float r){return Mathf.Sign(a.pitchDegrees)*Mathf.Clamp(Mathf.Abs(a.pitchDegrees)+a.pitchGradientDegreesPerKpc*(r-a.referenceRadiusKpc),3,75)*Mathf.Deg2Rad;}
    }
    internal sealed class PhysicalShape
    {
        internal readonly PhysicalGeometry geometry;
        internal readonly Matrix4x4 inverse;
        internal readonly PhysicalArmField arms;
        internal readonly Bounds bounds;
        private readonly float referenceArm,referenceHole;
        private readonly float[] noiseScales;
        private readonly Matrix4x4[] cavityInverse;
        internal double normalization;
        internal double baseNormalization,associationNormalization;
        internal PhysicalAssociationSet associationSet;
        internal readonly PhysicalDensityInput importedDensity;
        internal PhysicalShape(PhysicalGeometry geometry,PhysicalArmField arms,Func<PhysicalDust,PhysicalDensityInput> imports=null)
        {
            this.geometry=geometry;this.arms=arms;inverse=Matrix4x4.TRS(geometry.positionKpc,geometry.Rotation,Vector3.one).inverse;
            Vector3 extents;
            var pop=geometry as PhysicalPopulation;
            if(pop==null||pop.profile==PhysicalProfile.Disk||pop.profile==PhysicalProfile.Ring||pop.profile==PhysicalProfile.Bar)
            {
                // A boxy bar can reach beyond either semiaxis in cylindrical R.
                float r=pop!=null&&pop.profile==PhysicalProfile.Bar?new Vector2(pop.axesKpc.x,pop.axesKpc.z).magnitude:geometry.outerRadiusKpc;
                float warp=Mathf.Abs(geometry.warpAmplitudeKpc)*Mathf.Pow(Mathf.Max(0,(r-geometry.warpOnsetKpc)/(geometry.warpReferenceRadiusKpc-geometry.warpOnsetKpc)),geometry.warpPower)*(1+Mathf.Abs(geometry.warpAsymmetry));
                extents=new Vector3(r,8*geometry.Height(r)+warp+(arms==null?0:arms.maxHeight),r);
                if(pop!=null&&pop.profile==PhysicalProfile.Bar){extents.x=pop.axesKpc.x;extents.z=pop.axesKpc.z;}
            }
            else
            {
                float cutoff=pop.profile==PhysicalProfile.Ferrers||pop.profile==PhysicalProfile.Halo?1:pop.ellipsoidCutoff;
                extents=pop.axesKpc*cutoff;extents.y*=1+pop.peanutStrength;
            }
            var matrix=Matrix4x4.TRS(geometry.positionKpc,geometry.Rotation,Vector3.one);
            bounds=new Bounds(geometry.positionKpc,Vector3.zero);
            for(int i=0;i<8;i++)bounds.Encapsulate(matrix.MultiplyPoint3x4(new Vector3((i&1)==0?-extents.x:extents.x,(i&2)==0?-extents.y:extents.y,(i&4)==0?-extents.z:extents.z)));
            var dust=geometry as PhysicalDust;
            referenceArm=1;referenceHole=1;
            if(dust!=null)
            {
                if(dust.densityField!=null)
                {
                    importedDensity=imports==null?new PhysicalDensityInput(dust.densityField):imports(dust);var input=dust.densityField;
                    var importedMatrix=matrix*Matrix4x4.TRS(input.positionKpc,Quaternion.Euler(input.rotationDegrees),Vector3.one);
                    for(int i=0;i<8;i++)bounds.Encapsulate(importedMatrix.MultiplyPoint3x4(Vector3.Scale(input.sizeKpc*0.5f,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
                }
                noiseScales=new[]{dust.cloudScaleKpc,dust.filamentScaleKpc,dust.smallScaleKpc};cavityInverse=new Matrix4x4[dust.cavities.Count];
                for(int i=0;i<cavityInverse.Length;i++){var c=dust.cavities[i];cavityInverse[i]=Matrix4x4.TRS(c.positionKpc,Quaternion.Euler(c.rotationDegrees),c.axesKpc).inverse;}
                float sum=0;for(int i=0;i<256;i++){float a=i*Mathf.PI*2/256;float height;sum+=ArmFactor(Mathf.Cos(a)*dust.referenceRadiusKpc,Mathf.Sin(a)*dust.referenceRadiusKpc,out height);}
                referenceArm=Mathf.Max(0.000001f,sum/256);
                referenceHole=Hole(dust.referenceRadiusKpc);
            }
        }
        private float Hole(float r){return geometry.innerHoleKpc<=0?1:1-Mathf.Exp(-r*r/(geometry.innerHoleKpc*geometry.innerHoleKpc));}
        internal float ArmFactor(float x,float z,out float offset)
        {
            offset=0;if(arms==null)return 1;
            Vector2 field=arms.Sample(x,z);float fraction=(1-geometry.interarmFraction)*field.x;
            float total=geometry.interarmFraction+fraction;
            if(field.x>1e-8f && total>1e-8f)offset=field.y/field.x*fraction/total;
            return total;
        }
        internal static float Vertical(float normalized,PhysicalVertical profile)
        {
            if(profile==PhysicalVertical.Exponential)return Mathf.Exp(-Mathf.Abs(normalized));
            if(profile==PhysicalVertical.Gaussian)return Mathf.Exp(-0.5f*normalized*normalized);
            float e=Mathf.Exp(-2*Mathf.Abs(normalized));return 4*e/((1+e)*(1+e));
        }
        internal float Stellar(Vector3 position)
        {
            var p=(PhysicalPopulation)geometry;
            if(associationSet==null||p.associationFraction<=0||baseNormalization<=0)return BaseStellar(position);
            return (float)((1-p.associationFraction)*BaseStellar(position)/baseNormalization+p.associationFraction*associationSet.Density(position)/associationNormalization);
        }
        internal float BaseStellar(Vector3 position)
        {
            var p=(PhysicalPopulation)geometry;Vector3 q=inverse.MultiplyPoint3x4(position);
            float r=Mathf.Sqrt(q.x*q.x+q.z*q.z);
            if(p.profile==PhysicalProfile.Bar)
            {
                // Ferrers in the bar plane; the vertical exponential/sech2/sigma
                // convention is independent of its horizontal semiaxes.
                float barM=Mathf.Pow(Mathf.Pow(Mathf.Abs(q.x)/p.axesKpc.x,p.boxiness)+Mathf.Pow(Mathf.Abs(q.z)/p.axesKpc.z,p.boxiness),1/p.boxiness);
                if(barM>=1)return 0;float h=p.Height(r),y=(q.y-p.Midplane(r,Mathf.Atan2(q.z,q.x)))/h;if(Mathf.Abs(y)>8)return 0;
                return Mathf.Pow(1-barM*barM,p.shapeIndex)*Vertical(y,p.verticalProfile)/(h*(p.verticalProfile==PhysicalVertical.Gaussian?2.5066283f:2))*Hole(r);
            }
            if(p.profile==PhysicalProfile.Disk||p.profile==PhysicalProfile.Ring)
            {
                if(r>=p.outerRadiusKpc)return 0;
                float offset,factor=ArmFactor(q.x,q.z,out offset),height=p.Height(r);
                float y=(q.y-p.Midplane(r,Mathf.Atan2(q.z,q.x))-offset)/height;if(Mathf.Abs(y)>8)return 0;
                float radial=p.profile==PhysicalProfile.Ring?Mathf.Exp(-0.5f*(r-p.ringRadiusKpc)*(r-p.ringRadiusKpc)/(p.ringSigmaKpc*p.ringSigmaKpc)):Mathf.Exp(-r/p.radialScaleKpc);
                float vertical=Vertical(y,p.verticalProfile)/(height*(p.verticalProfile==PhysicalVertical.Gaussian?2.5066283f:2));
                return radial*vertical*factor*Hole(r)*(1-GalaxyStructureV2.Smooth(p.outerRadiusKpc-p.edgeWidthKpc,p.outerRadiusKpc,r));
            }
            float puff=1+p.peanutStrength*Mathf.Exp(-0.5f*Mathf.Pow((Mathf.Abs(q.x)/p.axesKpc.x-p.peanutPeak)/p.peanutWidth,2));
            q.y/=puff;q=Vector3.Scale(q,new Vector3(1/p.axesKpc.x,1/p.axesKpc.y,1/p.axesKpc.z));
            float m=Mathf.Pow(Mathf.Pow(Mathf.Abs(q.x),p.boxiness)+Mathf.Pow(Mathf.Abs(q.y),p.boxiness)+Mathf.Pow(Mathf.Abs(q.z),p.boxiness),1/p.boxiness);
            float cutoff=p.profile==PhysicalProfile.Ferrers||p.profile==PhysicalProfile.Halo?1:p.ellipsoidCutoff;if(m>=cutoff)return 0;
            float density=p.profile==PhysicalProfile.Gaussian?Mathf.Exp(-0.5f*m*m):p.profile==PhysicalProfile.SersicLike?Mathf.Exp(-Mathf.Pow(m,1/p.shapeIndex)):
                p.profile==PhysicalProfile.Ferrers?Mathf.Pow(1-m*m,p.shapeIndex):Mathf.Pow(1+Mathf.Pow(m*p.axesKpc.x/p.radialScaleKpc,2),-0.5f*p.shapeIndex);
            return density*Hole(r)/puff;
        }
        internal float Dust(Vector3 position,float footprintKpc)
        {
            Vector3 q=inverse.MultiplyPoint3x4(position);float density=ProceduralDust(q,footprintKpc);
            return importedDensity==null?density:importedDensity.Blend(q,density);
        }
        private float ProceduralDust(Vector3 q,float footprintKpc)
        {
            var d=(PhysicalDust)geometry;float r=Mathf.Sqrt(q.x*q.x+q.z*q.z);
            if(r>=d.outerRadiusKpc)return 0;
            float offset,arm=ArmFactor(q.x,q.z,out offset),height=d.Height(r);
            float y=(q.y-d.Midplane(r,Mathf.Atan2(q.z,q.x))-offset)/height;if(Mathf.Abs(y)>8)return 0;
            float density=Mathf.Exp(-(r-d.referenceRadiusKpc)/d.radialScaleKpc)*Vertical(y,d.verticalProfile)*Hole(r)/Mathf.Max(0.000001f,referenceHole)*arm/referenceArm;
            density*=1-GalaxyStructureV2.Smooth(d.outerRadiusKpc-d.edgeWidthKpc,d.outerRadiusKpc,r);
            float weight=0,noise=0;
            foreach(float scale in noiseScales)
            {
                float w=GalaxyStructureV2.Smooth(1,3,scale/Mathf.Max(0.00001f,footprintKpc));if(w<=0)continue;
                Vector3 point=q/scale;
                if(scale==d.filamentScaleKpc)point=Vector3.Scale(point,new Vector3(0.3f,1,1));
                noise+=w*MergerGeometry.Noise(point,d.seed);weight+=w;
            }
            if(weight>0)density*=Mathf.Max(0.02f,1+d.structureStrength*(noise/weight-0.5f)*2);
            for(int i=0;i<d.cavities.Count;i++)
            {
                var cavity=d.cavities[i];Vector3 c=cavityInverse[i].MultiplyPoint3x4(q);
                density*=Mathf.Lerp(cavity.remainingFraction,1,GalaxyStructureV2.Smooth(1-cavity.edgeFraction,1+cavity.edgeFraction,c.magnitude));
            }
            return density;
        }
    }
    internal sealed class PhysicalGalaxyModel
    {
        internal const double KpcMetres=3.0856775814913673e19,SolarWatts=3.828e26;
        internal const double RadianceToSI=SolarWatts/(KpcMetres*KpcMetres);
        internal readonly PhysicalGalaxyConfig config;
        internal readonly List<PhysicalShape> stars=new List<PhysicalShape>(),dust=new List<PhysicalShape>();
        internal readonly List<Bounds> fineBounds=new List<Bounds>();
        internal readonly Dictionary<string,PhysicalAssociationSet> associations=new Dictionary<string,PhysicalAssociationSet>(StringComparer.Ordinal);
        internal readonly Bounds bounds;
        internal double TotalLuminosity {get;private set;}
        internal PhysicalGalaxyModel(PhysicalGalaxyConfig config,bool snapshot=true,Func<PhysicalDust,PhysicalDensityInput> imports=null,Action check=null)
        {
            this.config=snapshot?config.Snapshot():config;var fields=new Dictionary<string,PhysicalArmField>(StringComparer.Ordinal);
            var armByName=new Dictionary<string,PhysicalArm>(StringComparer.Ordinal);foreach(var arm in this.config.arms)armByName.Add(arm.name,arm);
            float radius=1;foreach(var p in this.config.populations)radius=Mathf.Max(radius,p.outerRadiusKpc);foreach(var d in this.config.dust)radius=Mathf.Max(radius,d.outerRadiusKpc);
            Func<PhysicalGeometry,PhysicalArmField> get=g=>
            {
                var names=PhysicalSchema.Names(g.arms);if(names.Length==0)return null;Array.Sort(names,StringComparer.Ordinal);string key=string.Join(",",names);
                PhysicalArmField field;if(!fields.TryGetValue(key,out field))
                {var selected=new List<PhysicalArm>();foreach(string name in names)selected.Add(armByName[name]);field=new PhysicalArmField(selected,radius,Mathf.Clamp((int)Mathf.Max(config.resolution.x,config.resolution.z)*2,128,768));fields.Add(key,field);}return field;
            };
            bool any=false;Bounds all=new Bounds();
            foreach(var p in this.config.populations){check?.Invoke();var s=new PhysicalShape(p,get(p));stars.Add(s);TotalLuminosity+=p.luminositySolar;if(!any){all=s.bounds;any=true;}else all.Encapsulate(s.bounds);if(p.fineIntegration)fineBounds.Add(s.bounds);}
            foreach(var d in this.config.dust){check?.Invoke();var s=new PhysicalShape(d,get(d),imports);dust.Add(s);all.Encapsulate(s.bounds);fineBounds.Add(s.bounds);}
            long importedCells=0;foreach(var s in dust)if(s.importedDensity!=null)importedCells+=s.importedDensity.Count;
            if(importedCells>16777216)throw new ArgumentException("DensityField imports exceed 16,777,216 total cells in this definition.");
            foreach(var a in this.config.associations)
            {
                check?.Invoke();var source=stars.Find(s=>s.geometry.name==a.sourcePopulation);PhysicalArmField placementArms=null;
                if(source.arms!=null){var selected=new List<PhysicalArm>();foreach(string name in PhysicalSchema.Names(source.geometry.arms))selected.Add(armByName[name]);selected.Sort((x,y)=>StringComparer.Ordinal.Compare(x.name,y.name));placementArms=new PhysicalArmField(selected,radius,Mathf.Clamp((int)Mathf.Max(a.placementResolution.x,a.placementResolution.z)*2,128,768));}
                associations.Add(a.name,new PhysicalAssociationSet(a,new PhysicalShape(source.geometry,placementArms),check));
            }
            bool anyAssociation=false;Bounds associationBounds=new Bounds();
            foreach(var shape in stars)
            {
                var p=(PhysicalPopulation)shape.geometry;
                if(p.associationFraction>0)
                {
                    shape.associationSet=associations[p.association];all.Encapsulate(shape.associationSet.bounds);
                    if(p.fineIntegration){if(!anyAssociation){associationBounds=shape.associationSet.bounds;anyAssociation=true;}else associationBounds.Encapsulate(shape.associationSet.bounds);}
                }
            }
            if(anyAssociation)fineBounds.Add(associationBounds);
            bounds=all;if(fineBounds.Count>40)throw new ArgumentException("At most 40 fine-integration bounds are supported.");
        }
        internal Vector3 Emission(Vector3 point)
        {
            Vector3 value=Vector3.zero;
            foreach(var shape in stars){var p=(PhysicalPopulation)shape.geometry;if(shape.normalization<=0)continue;Vector3 bands=PhysicalSchema.Fractions(p.bandFractions);value+=bands*(float)(p.luminositySolar*shape.Stellar(point)/(4*Math.PI*shape.normalization));}
            return value;
        }
        internal void Extinction(Vector3 point,float footprint,out Vector3 total,out Vector3 scattered,out float g)
        {
            total=scattered=Vector3.zero;double weight=0,moment=0;
            foreach(var shape in dust)
            {
                var d=(PhysicalDust)shape.geometry;float density=shape.Dust(point,footprint);Vector3 extinction=d.extinctionPerKpc*density;
                Vector3 scatter=Vector3.Scale(extinction,d.albedo);total+=extinction;scattered+=scatter;
                float w=scatter.x+scatter.y+scatter.z;weight+=w;moment+=w*d.asymmetry;
            }
            g=weight>0?(float)(moment/weight):0;
        }
    }
    internal static class PhysicalTransfer
    {
        internal static double Integral(double opacity,double length)
        {double tau=opacity*length;return tau<0.001?length*(1-tau/2+tau*tau/6-tau*tau*tau/24): (1-Math.Exp(-tau))/opacity;}
        internal static void Segment(ref Vector3 light,ref Vector3 transmission,Vector3 emission,Vector3 opacity,float distance)
        {
            for(int c=0;c<3;c++){light[c]+=transmission[c]*emission[c]*(float)Integral(opacity[c],distance);transmission[c]*=Mathf.Exp(-opacity[c]*distance);}
        }
        internal static double Phase(double g,double cosine){return (1-g*g)/(4*Math.PI*Math.Pow(1+g*g-2*g*cosine,1.5));}
    }
}
