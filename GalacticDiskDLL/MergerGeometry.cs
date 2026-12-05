using System;
using UnityEngine;

namespace GalacticDisk
{
    internal static class MergerGeometry
    {
        internal static Vector3 Warp(Vector3 p, Vector4 w, float radius, float start, bool inverse = false)
        {
            Vector2 d = new Vector2(w.x,w.y);
            float x = p.x*d.x+p.z*d.y, edge = radius*start;
            float t = Mathf.Max(0,x-edge);
            if (inverse) t = 2*t/(1+Mathf.Sqrt(1+4*w.z*t/radius));
            float delta = w.z*t*t/radius;
            p.x += d.x*delta*(inverse?-1:1); p.z += d.y*delta*(inverse?-1:1);
            p.y += w.w*t*t/radius*(inverse?-1:1);
            return p;
        }
        internal static Bounds WarpedBounds(Vector3 extents, Vector4 warp, float radius, float start, Matrix4x4 toGroup)
        {
            float reach = Mathf.Sqrt(extents.x*extents.x+extents.z*extents.z);
            float t = Mathf.Max(0,reach-start*radius), shift = warp.z*t*t/radius;
            extents += new Vector3(shift,Mathf.Abs(warp.w)*t*t/radius,shift);
            var b = new Bounds(toGroup.MultiplyPoint3x4(Vector3.zero),Vector3.zero);
            for (int i=0;i<8;i++) b.Encapsulate(toGroup.MultiplyPoint3x4(new Vector3((i&1)==0?-extents.x:extents.x,(i&2)==0?-extents.y:extents.y,(i&4)==0?-extents.z:extents.z)));
            return b;
        }
        internal static void Frame(Vector3 tangent, out Vector3 side, out Vector3 normal)
        {
            tangent = tangent.sqrMagnitude < 1e-10f ? Vector3.right : tangent.normalized;
            side = Vector3.Cross(Vector3.up,tangent);
            if(side.sqrMagnitude<0.0001f) side = Vector3.Cross(Vector3.right,tangent);
            side.Normalize(); normal=Vector3.Cross(tangent,side).normalized;
        }
        internal static float Gaussian(System.Random random)
        { return Mathf.Sqrt(-2*Mathf.Log(Mathf.Max(1e-8f,(float)random.NextDouble())))*Mathf.Cos((float)random.NextDouble()*Mathf.PI*2); }
        internal static float Noise(Vector3 p,int seed)
        {
            int x=Mathf.FloorToInt(p.x),y=Mathf.FloorToInt(p.y),z=Mathf.FloorToInt(p.z);
            Vector3 t=p-new Vector3(x,y,z); t=new Vector3(t.x*t.x*(3-2*t.x),t.y*t.y*(3-2*t.y),t.z*t.z*(3-2*t.z));
            return Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(Hash(x,y,z,seed),Hash(x+1,y,z,seed),t.x),Mathf.Lerp(Hash(x,y+1,z,seed),Hash(x+1,y+1,z,seed),t.x),t.y),
                Mathf.Lerp(Mathf.Lerp(Hash(x,y,z+1,seed),Hash(x+1,y,z+1,seed),t.x),Mathf.Lerp(Hash(x,y+1,z+1,seed),Hash(x+1,y+1,z+1,seed),t.x),t.y),t.z);
        }
        private static float Hash(int x,int y,int z,int seed)
        {
            unchecked {uint h=(uint)(x*73856093^y*19349663^z*83492791^seed);h^=h>>16;h*=0x7feb352d;h^=h>>15;h*=0x846ca68b;h^=h>>16;return (h&0xffffff)/16777215f;}
        }
    }

    // Only the bridge/tails need a new texture. Reuse the original galaxies' cached
    // V2 cloud/profile textures instead of baking their detail into a giant pair volume.
    internal sealed class MergerField : IDisposable
    {
        internal Texture3D emission, extinction;
        internal Bounds bounds;
        internal int BuildCount { get; private set; }
        internal double DensityMass { get; private set; }
        internal double DustMass { get; private set; }
        internal double StarFormationMass { get; private set; }
        internal readonly MergerConfig config;
        internal readonly System.Collections.Generic.IList<MergerCurve> curves;
        private MembershipSample[] membership;
        private struct MembershipSample
        {
            internal Vector3 center,side,normal,tangent;
            internal float width,thickness,radiusSquared,envelopeWidth;
        }
        internal MergerField(MergerConfig config, System.Collections.Generic.IList<MergerCurve> curves = null)
        { this.config=config; this.curves=curves??config.curves; Build(); }
        private void Build()
        {
            bool any=false; bounds=new Bounds(Vector3.zero,Vector3.one*0.001f);
            foreach(var curve in curves)
            {
                float factor=curve.envelopeDensity>0?curve.envelopeWidth:1;
                float pad=Mathf.Max(curve.MaxWidth,curve.thickness*Mathf.Sqrt(curve.MaxWidth/curve.width))*factor*3.2f;
                if(curve.armBody!=0 || curve.irregularity>0 || curve.endWidth>0 || curve.envelopeDensity>0)
                {
                    for(int i=0;i<=320;i++)
                    {
                        float t=i/320f;Vector3 tangent=curve.Point(Mathf.Min(1,t+1f/160))-curve.Point(Mathf.Max(0,t-1f/160)),side,normal;
                        float step=tangent.magnitude;MergerGeometry.Frame(tangent,out side,out normal);tangent.Normalize();
                        float w=curve.MaxWidth*factor,h=curve.thickness*Mathf.Sqrt(curve.MaxWidth/curve.width)*factor;
                        Vector3 reach=(Abs(tangent)*Mathf.Max(w*0.55f,step)+Abs(side)*w+Abs(normal)*h)*3.2f;
                        var b=new Bounds(curve.Point(t),reach*2);
                        if(!any){bounds=b;any=true;}else bounds.Encapsulate(b);
                    }
                }
                else foreach(var raw in curve.points)
                {
                    var b=new Bounds(raw-Vector3.right*0.5f,Vector3.one*pad*2);
                    if(!any){bounds=b;any=true;}else bounds.Encapsulate(b);
                }
            }
            Vector3 size=bounds.size;
            float longest=Mathf.Max(size.x,size.y,size.z);
            int width=any?Mathf.Clamp(Mathf.CeilToInt(config.bridgeResolution*size.x/longest),16,192):1;
            int height=any?Mathf.Clamp(Mathf.CeilToInt(config.bridgeResolution*size.y/longest),24,96):1;
            int depth=any?Mathf.Clamp(Mathf.CeilToInt(config.bridgeResolution*size.z/longest),16,192):1;
            var light=new Color[width*height*depth]; var dust=new Color[light.Length];
            bool customGas=false,refined=false;
            foreach(var curve in curves)
            {
                if(curve.dustMultiplier!=1 || curve.starFormationMultiplier!=1 || curve.envelopeDensity>0)customGas=true;
                if(curve.armBody!=0 || curve.irregularity>0 || curve.endWidth>0 || curve.envelopeDensity>0)refined=true;
            }
            var gas=customGas?new Vector2[light.Length]:null;
            Vector3 voxel=new Vector3(size.x/width,size.y/height,size.z/depth);
            var grid=refined?new DepositGrid(light,gas,width,height,depth,bounds.min,voxel):null;
            foreach(var curve in curves)
            {
                Vector3 previous=curve.Point(0);
                for(int segment=1;segment<=160;segment++)
                {
                    float t=(segment-0.5f)/160; Vector3 end=curve.Point(segment/160f), center=curve.Point(t);
                    Vector3 tangent=(end-previous).normalized,side,normal; float step=(end-previous).magnitude; previous=end;
                    if(step<=0)continue;
                    MergerGeometry.Frame(tangent,out side,out normal);
                    for(int layer=0;layer<(curve.envelopeDensity>0?2:1);layer++)
                    {
                        float factor=layer==0?1:curve.envelopeWidth;
                        float longitudinal=Mathf.Max(curve.Width(t)*factor*0.55f,step,voxel.magnitude*0.5f);
                        float w=Mathf.Max(curve.Width(t)*factor,voxel.magnitude*0.35f),h=Mathf.Max(curve.Thickness(t)*factor,Mathf.Min(voxel.x,Mathf.Min(voxel.y,voxel.z))*0.6f);
                        Vector3 reach=(Abs(tangent)*longitudinal+Abs(side)*w+Abs(normal)*h)*3;
                        Vector3 lo=Vector3.Scale(center-reach-bounds.min,new Vector3(1/voxel.x,1/voxel.y,1/voxel.z));
                        Vector3 hi=Vector3.Scale(center+reach-bounds.min,new Vector3(1/voxel.x,1/voxel.y,1/voxel.z));
                        float amount=curve.density*curve.Taper(t)*step/(2.506628f*longitudinal);
                        if(layer!=0)amount*=curve.envelopeDensity/(factor*factor);
                        if(grid!=null)
                        {
                            DepositFast(grid,center,tangent,side,normal,longitudinal,w,h,lo,hi,amount,curve.color,
                                curve.dustMultiplier*(layer==0?1:0.15f),curve.starFormationMultiplier*(layer==0?1:0.05f));
                            continue;
                        }
                        for(int z=Mathf.Max(0,Mathf.FloorToInt(lo.z));z<=Mathf.Min(depth-1,Mathf.CeilToInt(hi.z));z++)
                        for(int y=Mathf.Max(0,Mathf.FloorToInt(lo.y));y<=Mathf.Min(height-1,Mathf.CeilToInt(hi.y));y++)
                        for(int x=Mathf.Max(0,Mathf.FloorToInt(lo.x));x<=Mathf.Min(width-1,Mathf.CeilToInt(hi.x));x++)
                        {
                            Vector3 p=bounds.min+Vector3.Scale(new Vector3(x+0.5f,y+0.5f,z+0.5f),voxel),d=p-center;
                            float a=Vector3.Dot(d,tangent)/longitudinal,b=Vector3.Dot(d,side)/w,c=Vector3.Dot(d,normal)/h;
                            float r2=a*a+b*b+c*c; if(r2>9)continue;
                            int index=x+width*(y+height*z);
                            float value=amount*Mathf.Exp(-0.5f*r2);
                            light[index].r+=curve.color.r*curve.color.a*value;
                            light[index].g+=curve.color.g*curve.color.a*value;
                            light[index].b+=curve.color.b*curve.color.a*value;
                            light[index].a+=value;
                            if(gas!=null)gas[index]+=new Vector2(value*curve.dustMultiplier*(layer==0?1:0.15f),value*curve.starFormationMultiplier*(layer==0?1:0.05f));
                        }
                    }
                }
            }
            Vector3 tint=new Vector3(config.dustColor.r,config.dustColor.g,config.dustColor.b)/Mathf.Max(0.001f,Mathf.Max(config.dustColor.r,Mathf.Max(config.dustColor.g,config.dustColor.b)));
            // Curve colors were accumulated with the density, so crossings blend smoothly.
            for(int z=0;z<depth;z++)for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {
                int i=x+width*(y+height*z); float density=light[i].a;if(density<=0)continue;
                Vector3 p=grid==null?bounds.min+Vector3.Scale(new Vector3(x+0.5f,y+0.5f,z+0.5f),voxel):new Vector3(grid.xs[x],grid.ys[y],grid.zs[z]);
                float n=MergerGeometry.Noise(p*42,config.seed), fine=MergerGeometry.Noise(p*117+Vector3.one*3.7f,config.seed+17);
                float knots=Mathf.Pow(Mathf.Clamp01((n-0.5f)*3),3)*config.starFormationStrength;
                Color baseColor=new Color(light[i].r/density,light[i].g/density,light[i].b/density,1);
                float structure=Mathf.Lerp(1,0.25f+n*n*2.3f,config.clumpiness);
                Color e=baseColor*(baseColor.a*density*structure*config.volumeIntensity);
                float forming=gas==null?density:gas[i].y,dustDensity=gas==null?density:gas[i].x;
                e+=config.starFormingRegionColor*(config.starFormingRegionColor.a*forming*knots*20);
                e+=config.youngStarColor*(config.youngStarColor.a*forming*knots*8);
                float column=dustDensity*Mathf.Lerp(0.4f,0.15f+fine*fine*2.5f,config.clumpiness)*config.dustOpacity*config.dustColor.a;
                double voxelVolume=(double)voxel.x*voxel.y*voxel.z;
                DensityMass+=density*voxelVolume;DustMass+=column*voxelVolume;StarFormationMass+=forming*knots*voxelVolume;
                e+=config.dustColor*(column*config.dustScattering*0.1f); e.a=density;
                light[i]=e;
                dust[i]=new Color(column*(1-tint.x*0.55f),column*(1-tint.y*0.55f),column*(1-tint.z*0.55f),density);
            }
            try
            {
                emission=Texture(width,height,depth,"GalacticDisk merger emission",light);
                extinction=Texture(width,height,depth,"GalacticDisk merger extinction",dust);BuildCount++;
                if(refined)BuildMembership();
            }
            catch {Dispose();throw;}
        }
        private sealed class DepositGrid
        {
            internal readonly Color[] light;internal readonly Vector2[] gas;
            internal readonly float[] xs,ys,zs;
            internal readonly int width,height,depth;
            internal DepositGrid(Color[] light,Vector2[] gas,int width,int height,int depth,Vector3 min,Vector3 voxel)
            {
                this.light=light;this.gas=gas;this.width=width;this.height=height;this.depth=depth;
                xs=new float[width];ys=new float[height];zs=new float[depth];
                for(int i=0;i<width;i++)xs[i]=min.x+(i+0.5f)*voxel.x;
                for(int i=0;i<height;i++)ys[i]=min.y+(i+0.5f)*voxel.y;
                for(int i=0;i<depth;i++)zs[i]=min.z+(i+0.5f)*voxel.z;
            }
        }
        private static void DepositFast(DepositGrid grid,Vector3 center,Vector3 tangent,Vector3 side,Vector3 normal,
            float length,float width,float height,Vector3 lo,Vector3 hi,float amount,Color color,float dust,float forming)
        {
            // Precompute the oriented Gaussian quadratic once per splat. The inner
            // voxel loop needs no Bounds/Vector3 operations or divisions.
            tangent/=length;side/=width;normal/=height;
            float xx=tangent.x*tangent.x+side.x*side.x+normal.x*normal.x;
            float yy=tangent.y*tangent.y+side.y*side.y+normal.y*normal.y;
            float zz=tangent.z*tangent.z+side.z*side.z+normal.z*normal.z;
            float xy=tangent.x*tangent.y+side.x*side.y+normal.x*normal.y;
            float xz=tangent.x*tangent.z+side.x*side.z+normal.x*normal.z;
            float yz=tangent.y*tangent.z+side.y*side.z+normal.y*normal.z;
            int x0=Mathf.Max(0,Mathf.FloorToInt(lo.x)),x1=Mathf.Min(grid.width-1,Mathf.CeilToInt(hi.x));
            int y0=Mathf.Max(0,Mathf.FloorToInt(lo.y)),y1=Mathf.Min(grid.height-1,Mathf.CeilToInt(hi.y));
            int z0=Mathf.Max(0,Mathf.FloorToInt(lo.z)),z1=Mathf.Min(grid.depth-1,Mathf.CeilToInt(hi.z));
            float red=color.r*color.a,green=color.g*color.a,blue=color.b*color.a;
            for(int z=z0;z<=z1;z++)for(int y=y0;y<=y1;y++)
            {
                float dy=grid.ys[y]-center.y,dz=grid.zs[z]-center.z;
                float linear=2*(xy*dy+xz*dz),constant=yy*dy*dy+zz*dz*dz+2*yz*dy*dz;
                int row=grid.width*(y+grid.height*z);
                for(int x=x0;x<=x1;x++)
                {
                    float dx=grid.xs[x]-center.x,r2=xx*dx*dx+linear*dx+constant;if(r2>9)continue;
                    int index=row+x;float value=amount*Mathf.Exp(-0.5f*Mathf.Max(0,r2));
                    grid.light[index].r+=red*value;grid.light[index].g+=green*value;grid.light[index].b+=blue*value;grid.light[index].a+=value;
                    if(grid.gas!=null){grid.gas[index].x+=value*dust;grid.gas[index].y+=value*forming;}
                }
            }
        }
        internal float InsideWeight(Vector3 p)
        {
            if(!bounds.Contains(p))return 0;
            if(membership!=null)
            {
                float weight=0;
                foreach(var sample in membership)
                {
                    Vector3 d=p-sample.center;if(d.sqrMagnitude>sample.radiusSquared)continue;
                    float r=Vector3.Dot(d,sample.side)/sample.width,v=Vector3.Dot(d,sample.normal)/sample.thickness,a=Vector3.Dot(d,sample.tangent)/sample.width;
                    float distance=Mathf.Sqrt(r*r+v*v+a*a);
                    weight=Mathf.Max(weight,1-GalaxyStructureV2.Smooth(1,2,distance));
                    if(sample.envelopeWidth>0)weight=Mathf.Max(weight,(1-GalaxyStructureV2.Smooth(1,2,distance/sample.envelopeWidth))*0.25f);
                }
                return weight;
            }
            float result=0;
            foreach(var curve in curves)for(int s=0;s<=80;s++)
            {
                float t=s/80f;if(curve.Taper(t)<0.02f)continue;
                Vector3 tangent=curve.Point(Mathf.Min(1,t+0.001f))-curve.Point(Mathf.Max(0,t-0.001f)),side,normal;
                MergerGeometry.Frame(tangent,out side,out normal);Vector3 d=p-curve.Point(t);
                float r=Vector3.Dot(d,side)/curve.Width(t),v=Vector3.Dot(d,normal)/curve.Thickness(t),a=Vector3.Dot(d,tangent.normalized)/curve.Width(t);
                float distance=Mathf.Sqrt(r*r+v*v+a*a);
                result=Mathf.Max(result,1-GalaxyStructureV2.Smooth(1,2,distance));
                if(curve.envelopeDensity>0)result=Mathf.Max(result,(1-GalaxyStructureV2.Smooth(1,2,distance/curve.envelopeWidth))*0.25f);
            }
            return result;
        }
        private void BuildMembership()
        {
            var samples=new System.Collections.Generic.List<MembershipSample>();
            foreach(var curve in curves)for(int s=0;s<=80;s++)
            {
                float t=s/80f;if(curve.Taper(t)<0.02f)continue;
                Vector3 tangent=curve.Point(Mathf.Min(1,t+0.001f))-curve.Point(Mathf.Max(0,t-0.001f)),side,normal;
                MergerGeometry.Frame(tangent,out side,out normal);
                float width=curve.Width(t),thickness=curve.Thickness(t),factor=curve.envelopeDensity>0?curve.envelopeWidth:1;
                float radius=2*Mathf.Max(width,thickness)*factor;
                samples.Add(new MembershipSample{center=curve.Point(t),side=side,normal=normal,tangent=tangent.normalized,
                    width=width,thickness=thickness,radiusSquared=radius*radius,envelopeWidth=curve.envelopeDensity>0?curve.envelopeWidth:0});
            }
            membership=samples.ToArray();
        }
        internal GalaxyStar[] Stars()
        {
            if(curves.Count==0)return new GalaxyStar[0];
            var random=new System.Random(config.seed);var stars=new GalaxyStar[config.starCount];
            var weights=new float[curves.Count];float total=0;
            for(int i=0;i<weights.Length;i++)
            {var c=curves[i];float length=0;for(int j=1;j<=32;j++)length+=Vector3.Distance(c.Point((j-1)/32f),c.Point(j/32f));total+=length*c.width*c.thickness*c.density*(1+c.envelopeDensity);weights[i]=total;}
            if(total<=0)return new GalaxyStar[0];
            for(int i=0;i<stars.Length;i++)
            {
                float target=(float)random.NextDouble()*total;int index=0;while(index<weights.Length-1&&target>weights[index])index++;
                var curve=curves[index];float t;do{t=(float)random.NextDouble();}while(random.NextDouble()>curve.Taper(t));
                bool envelope=curve.envelopeDensity>0 && random.NextDouble()<curve.envelopeDensity/(1+curve.envelopeDensity);
                float factor=envelope?curve.envelopeWidth:1;
                Vector3 center=curve.Point(t),side,normal;MergerGeometry.Frame(curve.Point(Mathf.Min(1,t+0.001f))-curve.Point(Mathf.Max(0,t-0.001f)),out side,out normal);
                Vector3 pos=center+side*(Mathf.Clamp(MergerGeometry.Gaussian(random),-2.5f,2.5f)*curve.Width(t)*factor*0.65f)+normal*(Mathf.Clamp(MergerGeometry.Gaussian(random),-2.5f,2.5f)*curve.Thickness(t)*factor*0.7f);
                Color color=curve.color;if(random.NextDouble()<config.starFormationStrength*0.15f*curve.starFormationMultiplier*(envelope?0.05f:1))color=config.youngStarColor;
                stars[i]=new GalaxyStar{position=pos,color=color,size=Mathf.Lerp(config.minStarSize,config.maxStarSize,(float)random.NextDouble())};
            }
            return stars;
        }
        private static Texture3D Texture(int w,int h,int d,string name,Color[] pixels)
        {
            var texture=new Texture3D(w,h,d,TextureFormat.RGBAHalf,false){name=name,hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            try{texture.SetPixels(pixels);texture.Apply(false,true);return texture;}catch{GalacticDiskObject.Release(texture);throw;}
        }
        private static Vector3 Abs(Vector3 p){return new Vector3(Mathf.Abs(p.x),Mathf.Abs(p.y),Mathf.Abs(p.z));}
        public void Dispose(){GalacticDiskObject.Release(emission);GalacticDiskObject.Release(extinction);emission=null;extinction=null;}
    }
}
