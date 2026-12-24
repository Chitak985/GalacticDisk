// Seven independent supports: disk/bulge/bar for each source, plus bridge.
// Distances stay in normalized group coordinates; local directions are not normalized.
float4 _SupportMin1[3],_SupportMax1[3],_SupportMin2[3],_SupportMax2[3];
float2 _SourceSteps;
float _BridgeActive;

float3 mergerInterval(float3 origin,float3 direction,float3 minimum,float3 maximum,float active,float nearT,float farT,float budget)
{
    if(active<.5)return float3(1e20,-1e20,1e20);
    // Parallel rays outside a slab have no intersection. Do not invent a
    // nonzero slope, which could introduce support at astronomical distances.
    if(any((abs(direction)<1e-12)&&((origin<minimum)||(origin>maximum))))return float3(1e20,-1e20,1e20);
    float3 inverse=1.0/(lerp(-1.0,1.0,step(0,direction))*max(abs(direction),1e-12));
    float3 a=(minimum-origin)*inverse,b=(maximum-origin)*inverse;
    float3 lo=min(a,b),hi=max(a,b);
    float3 parallel=1.0-step(1e-12,abs(direction));
    lo=lerp(lo,-1e20,parallel);hi=lerp(hi,1e20,parallel);
    float first=max(nearT,max(lo.x,max(lo.y,lo.z))),last=min(farT,min(hi.x,min(hi.y,hi.z)));
    // Choose spacing from the WHOLE support, not the visible remainder when
    // entering a volume. Clipping against geometry/camera never reduces quality.
    float span=min(hi.x,min(hi.y,hi.z))-max(lo.x,max(lo.y,lo.z));
    return last>first?float3(first,last,max(1e-10,span/clamp(budget,1,256))):float3(1e20,-1e20,1e20);
}
void mergerIntervals(float3 origin,float3 direction,float nearT,float farT,float3 budgets,out float3 intervals[7])
{
    float3 o1=mul(_GroupToSource1,float4(origin,1)).xyz,d1=mul((float3x3)_GroupToSource1,direction);
    float3 o2=mul(_GroupToSource2,float4(origin,1)).xyz,d2=mul((float3x3)_GroupToSource2,direction);
    [unroll]for(int i=0;i<3;i++)
    {
        intervals[i]=mergerInterval(o1,d1,_SupportMin1[i].xyz,_SupportMax1[i].xyz,_SupportMin1[i].w*step(.00001,_SourceOpacity.x),nearT,farT,budgets.x);
        intervals[i+3]=mergerInterval(o2,d2,_SupportMin2[i].xyz,_SupportMax2[i].xyz,_SupportMin2[i].w*step(.00001,_SourceOpacity.y),nearT,farT,budgets.y);
    }
    intervals[6]=mergerInterval(origin,direction,_BridgeMin,_BridgeMin+_BridgeSize,_BridgeActive*step(.00001,_SourceOpacity.z),nearT,farT,budgets.z);
}
// Walk boundary events front-to-back. In overlaps the smallest spacing wins,
// and combinedDensity evaluates every medium once at the same position.
bool mergerNext(float t,float farT,float3 intervals[7],out float end,out float spacing)
{
    end=farT;spacing=1e20;float middle=t;
    [unroll]for(int i=0;i<7;i++)
    {
        if(intervals[i].x>middle)end=min(end,intervals[i].x);
        else if(intervals[i].y>middle){end=min(end,intervals[i].y);spacing=min(spacing,intervals[i].z);}
    }
    return spacing<1e19;
}
