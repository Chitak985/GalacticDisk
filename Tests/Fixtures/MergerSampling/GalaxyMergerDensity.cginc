// Packed V2 profiles are supplied by MergerDiskRenderer.PackSource.
// The source equations match GalaxyVolumeV2.shader; only sampling coordinates differ.
sampler3D _DetailNoise, _Cloud1, _Cloud2, _BridgeEmission, _BridgeExtinction;
sampler2D _Profiles1, _Profiles2;
float4 _Source1[16], _Source2[16];
float4x4 _GroupToSource1, _GroupToSource2, _SourceToGroup1, _SourceToGroup2;
float4 _Warp1, _Warp2;
float _DistortionStart;
float3 _BridgeMin, _BridgeSize;
float3 _SourceOpacity;
float2 _DensityScale;
float _BridgeExposure;

float3 warpPosition(float3 p, float4 warp, float radius, bool inverse)
{
    float x=dot(p.xz,warp.xy), t=max(0.0,x-radius*_DistortionStart);
    if(inverse) t=2.0*t/(1.0+sqrt(1.0+4.0*warp.z*t/radius));
    float delta=warp.z*t*t/radius;
    p.xz+=warp.xy*delta*(inverse?-1.0:1.0);
    p.y+=warp.w*t*t/radius*(inverse?-1.0:1.0);
    return p;
}

float sourceFilament(float3 p, float footprint, float4 c[16])
{
    float lod=log2(max(1.0,footprint*c[13].z));
    float3 q=p/c[0].x*(c[13].z/64.0)+c[13].x*float3(0.017,0.031,0.043);
    float4 coarse=tex3Dlod(_DetailNoise,float4(q*0.27, max(0.0,lod-1.8)));
    float4 medium=tex3Dlod(_DetailNoise,float4(q+(coarse.gbr-0.5)*0.045,lod));
    float fine=tex3Dlod(_DetailNoise,float4(q*2.17+0.137,lod+1.1)).b;
    float ridge=pow(saturate(1.0-abs(medium.r*2.0-1.0)),5.0);
    float threads=0.12+ridge*(0.35+fine*1.3+coarse.a*0.6);
    return lerp(1.0,threads,c[13].y*(1.0-smoothstep(0.5,3.0,lod)));
}
void sourceDensity(float3 p, float footprint, float4 c[16], sampler3D sourceCloud, sampler2D sourceProfiles, out float3 emission, out float3 extinction)
{
    // Pure bulge/bar galaxies use no cloud channels. Keep their
    // original Gaussian emission/extinction without a 3D lookup.
    [branch] if (c[12].w > 0.5)
    {
        float3 scaled = p / max(c[2].xyz, float3(0.001, 0.001, 0.001));
        float bulge = exp(-0.5 * dot(scaled, scaled)) * c[0].z * (1.0 - c[1].z) * 2.0;
        float sn = sin(c[3].w), cs = cos(c[3].w);
        float3 barPosition = float3(cs * p.x + sn * p.z, p.y, -sn * p.x + cs * p.z) / max(c[3].xyz, 0.001);
        float bar = exp(-0.5 * dot(barPosition, barPosition)) * c[0].z * c[1].z * 2.2;
        emission = c[4].rgb * c[4].a * (bulge + bar) * c[2].w * c[12].y;
        extinction = bulge * c[4].a * 0.15;
        return;
    }
    float r = length(p.xz) / c[0].x;
    float rim = 1.0 - smoothstep(0.65, 1.0, r);
    float height = max(c[0].y * 0.22, c[0].x * 0.00015);
    float vertical = exp(-0.5 * p.y * p.y / (height * height));
    float4 profiles=tex2Dlod(sourceProfiles,float4(p.xz/(2.0*c[14].xyz.xz)+0.5,0,0));
    float armWeight = c[1].x > 0.5 ? 1.0 - c[1].y : 0.0;
    float4 cloud = tex3Dlod(sourceCloud, float4(p / (2.0 * c[14].xyz) + 0.5, 0));
    float n = cloud.a;
    float structure = 0.65 + n * 0.6;
    float arms = profiles.r * vertical * structure;
    float between = profiles.g * vertical * lerp(0.92, 1.08, n);
    float3 scaled = p / max(c[2].xyz, float3(0.001, 0.001, 0.001));
    float bulge = exp(-0.5 * dot(scaled, scaled)) * c[0].z * (1.0 - c[1].z) * 2.0;
    float sn = sin(c[3].w), cs = cos(c[3].w);
    float3 barPosition = float3(cs * p.x + sn * p.z, p.y, -sn * p.x + cs * p.z) / max(c[3].xyz, 0.001);
    float bar = exp(-0.5 * dot(barPosition, barPosition)) * c[0].z * c[1].z * 2.2;
    float highlight = c[1].w > 0.0 ? smoothstep(1.0 - sqrt(c[1].w) * 0.6, 1.0, n) * armWeight : 0.0;
    float4 armColor = lerp(c[5], c[7], highlight);
    emission = (c[4].rgb * c[4].a * (bulge + bar) * c[12].y +
        armColor.rgb * armColor.a * arms * c[12].z +
        c[6].rgb * c[6].a * between * c[12].x) * c[2].w;
    emission += cloud.g * c[9].rgb * c[9].a * c[11].z * 12.0;
    emission += cloud.b * c[10].rgb * c[10].a * c[11].w * 6.0;
    float dust = cloud.r * rim;
    if (c[13].y > 0 && dust > 0.001) dust *= sourceFilament(p,footprint,c);
    emission += dust * c[8].rgb * c[8].a * c[11].y * 2.0;
    float3 dustTint = c[8].rgb / max(0.001, max(c[8].r, max(c[8].g, c[8].b)));
    extinction = dust * c[11].x * c[8].a * (1.0 - dustTint * 0.55);
    extinction += (bulge * c[4].a + arms * armColor.a + between * c[6].a) * 0.15;
}

bool sourceSupport(float3 p,float4 c[16])
{
    // Zero retains the exact original merger path. Attached-arm groups use the
    // same conservative disk/bulge/bar support as the optimized standalone V2.
    if(c[13].w<=0)return true;
    if(c[12].w<0.5 && abs(p.y)<=c[13].w)return true;
    if(c[0].z*(1.0-c[1].z)>0.000001 && all(abs(p)<=max(c[2].xyz*4.0,0.001)))return true;
    if(c[0].z*c[1].z>0.000001)
    {
        float sn=sin(c[3].w),cs=cos(c[3].w);
        float3 q=float3(cs*p.x+sn*p.z,p.y,-sn*p.x+cs*p.z);
        if(all(abs(q)<=max(c[3].xyz*4.0,0.001)))return true;
    }
    return false;
}

void combinedDensity(float3 p, float footprint, float2 grain, out float3 emission, out float3 extinction)
{
    emission=0; extinction=0; float3 e,a;
    float3 q=warpPosition(mul(_GroupToSource1,float4(p,1)).xyz,_Warp1,_Source1[0].x,true);
    [branch] if(_SourceOpacity.x>0.00001 && all(abs(q)<=_Source1[14].xyz) && sourceSupport(q,_Source1))
    {
        sourceDensity(q,footprint*_DensityScale.x,_Source1,_Cloud1,_Profiles1,e,a);
        float jacobian=1.0+2.0*_Warp1.z*max(0.0,dot(q.xz,_Warp1.xy)/_Source1[0].x-_DistortionStart);
        e/=jacobian;a/=jacobian;
        emission+=e*_Source1[15].z*grain.x*_DensityScale.x*_SourceOpacity.x;
        extinction+=a*_DensityScale.x*_SourceOpacity.x;
    }
    q=warpPosition(mul(_GroupToSource2,float4(p,1)).xyz,_Warp2,_Source2[0].x,true);
    [branch] if(_SourceOpacity.y>0.00001 && all(abs(q)<=_Source2[14].xyz) && sourceSupport(q,_Source2))
    {
        sourceDensity(q,footprint*_DensityScale.y,_Source2,_Cloud2,_Profiles2,e,a);
        float jacobian=1.0+2.0*_Warp2.z*max(0.0,dot(q.xz,_Warp2.xy)/_Source2[0].x-_DistortionStart);
        e/=jacobian;a/=jacobian;
        emission+=e*_Source2[15].z*grain.y*_DensityScale.y*_SourceOpacity.y;
        extinction+=a*_DensityScale.y*_SourceOpacity.y;
    }
    float3 uv=(p-_BridgeMin)/_BridgeSize;
    [branch] if(_SourceOpacity.z>0.00001 && all(uv>=0.0) && all(uv<=1.0))
    {
        emission+=tex3Dlod(_BridgeEmission,float4(uv,0)).rgb*_BridgeExposure*_SourceOpacity.z;
        extinction+=tex3Dlod(_BridgeExtinction,float4(uv,0)).rgb*_SourceOpacity.z;
    }
}

#ifndef GALACTIC_MERGER_STARS
float2 sourceGrainHash(float2 p,float4 c[16])
{
    float3 h=frac(float3(p.xyx)*float3(0.1031,0.1030,0.0973)+c[13].x*0.01337);
    h+=dot(h,h.yzx+33.33);
    return frac((h.xx+h.yz)*h.zy);
}
float sourceStarGrain(float2 q,float2 dx,float2 dy,float4 c[16])
{
    float2 baseCell=floor(q-0.5); float sum=0;
    // Convolve with the pixel footprint in both directions so
    // inclined disks do not turn star glints into stretched stripes.
    float a=0.012+0.35*(dx.x*dx.x+dy.x*dy.x);
    float b=0.35*(dx.x*dx.y+dy.x*dy.y);
    float covarianceC=0.012+0.35*(dx.y*dx.y+dy.y*dy.y);
    float determinant=max(0.000001,a*covarianceC-b*b);
    [unroll] for(int x=0;x<2;x++)
    [unroll] for(int z=0;z<2;z++)
    {
        float2 cell=baseCell+float2(x,z), random=sourceGrainHash(cell,c);
        float2 offset=q-(cell+random);
        // Luminosity must not select the same position within every cell.
        float brightness=sourceGrainHash(cell+float2(71.63,19.17),c).x;
        float distance=max(0.0,(covarianceC*offset.x*offset.x-2.0*b*offset.x*offset.y+a*offset.y*offset.y)/determinant);
        sum+=exp(-distance)*min(1.0,0.012/sqrt(determinant))*pow(brightness,6.0);
    }
    return sum;
}

float sourceGrainFactor(float3 origin,float3 direction,float4 c[16])
{
    float safe=(direction.y<0?-1.0:1.0)*max(0.03,abs(direction.y));
    float t=-origin.y/safe;
    float2 q=(origin+direction*t).xz/c[0].x*c[15].y;
    float2 dx=ddx(q),dy=ddy(q);float pixel=max(length(dx),length(dy));
    float visible=smoothstep(0.03,0.2,abs(direction.y))*(1.0-smoothstep(0.8,2.5,pixel))*smoothstep(0.35,0.85,pixel);
    visible*=smoothstep(1.0,2.0,abs(origin.y)/max(0.001,c[0].y*0.22))*step(0.0,t);
    if(c[15].x<=0 || visible<0.0001)return 1;
    float g=sourceStarGrain(q,dx,dy,c)+0.5*sourceStarGrain(q*1.73+19.17,dx*1.73,dy*1.73,c);
    return max(0.0,1.0+c[15].x*visible*(g-0.008)*32.0);
}

#endif
