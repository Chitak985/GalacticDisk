#ifndef GALACTICDISK_PHYSICAL_EXTINCTION
#define GALACTICDISK_PHYSICAL_EXTINCTION
#if defined(GD_PHYSICAL_COMPUTE)
Texture3D<float4> _PhysicalLocalExt0,_PhysicalLocalExt1;
#else
sampler3D _PhysicalLocalExt0,_PhysicalLocalExt1;
#define GD_PHYSICAL_SAMPLE3D(T,U) tex3Dlod(T,float4(U,0))
#endif
int _PhysicalLocalCount;
float4 _PhysicalLocalMin[2],_PhysicalLocalSize[2],_PhysicalLocalYMap[2],_PhysicalLocalInfo[2],_PhysicalLocalIllumSize[2];
float3 physicalLocalCoordinates(float3 p,int index)
{
    float3 uv=(p-_PhysicalLocalMin[index].xyz)/_PhysicalLocalSize[index].xyz;
    float y=p.y-_PhysicalLocalYMap[index].z;
    uv.y=0.5+0.5*sign(y)*log(1.0+abs(y)/_PhysicalLocalYMap[index].x)/_PhysicalLocalYMap[index].y;return uv;
}
float physicalLocalWeight(float3 p,int index)
{
    float3 d=min(p-_PhysicalLocalMin[index].xyz,_PhysicalLocalMin[index].xyz+_PhysicalLocalSize[index].xyz-p);
    return smoothstep(0.0,_PhysicalLocalInfo[index].x,min(d.x,min(d.y,d.z)));
}
struct PhysicalLocalPoint {float2 weight;float3 uv0,uv1;};
PhysicalLocalPoint physicalLocalPoint(float3 p)
{
    PhysicalLocalPoint localData;localData.weight=0;localData.uv0=localData.uv1=0;
    [branch]if(_PhysicalLocalCount>0){localData.weight.x=physicalLocalWeight(p,0);[branch]if(localData.weight.x>0)localData.uv0=physicalLocalCoordinates(p,0);}
    [branch]if(_PhysicalLocalCount>1){localData.weight.y=physicalLocalWeight(p,1);[branch]if(localData.weight.y>0)localData.uv1=physicalLocalCoordinates(p,1);}
    return localData;
}
float3 coordinates(float3 p)
{
    float3 uv=(p-_PhysicalMin)/_PhysicalSize;float y=p.y-_PhysicalYMap.z;
    uv.y=0.5+0.5*sign(y)*log(1.0+abs(y)/_PhysicalYMap.x)/_PhysicalYMap.y;return uv;
}
bool interval(float3 origin,float3 direction,float3 minimum,float3 maximum,out float first,out float last)
{
    float3 safe=lerp(-1.0,1.0,step(0.0,direction))*max(abs(direction),0.0000001);
    float3 a=(minimum-origin)/safe,b=(maximum-origin)/safe;
    float3 lo=min(a,b),hi=max(a,b);first=max(lo.x,max(lo.y,lo.z));last=min(hi.x,min(hi.y,hi.z));return last>max(0.0,first);
}
float3 physicalOpticalAt(float3 uv,PhysicalLocalPoint localData)
{
    float3 value=GD_PHYSICAL_SAMPLE3D(_PhysicalExtinction,uv).rgb;
    [branch]if(localData.weight.x>0)value=lerp(value,GD_PHYSICAL_SAMPLE3D(_PhysicalLocalExt0,localData.uv0).rgb,localData.weight.x);
    [branch]if(localData.weight.y>0)value=lerp(value,GD_PHYSICAL_SAMPLE3D(_PhysicalLocalExt1,localData.uv1).rgb,localData.weight.y);
    return value;
}
float3 optical(float3 p){return physicalOpticalAt(coordinates(p),physicalLocalPoint(p));}
float4 physicalRefinementIntervals(float3 origin,float3 direction,float last)
{
    float4 spans=last;float a,b;
    if(_PhysicalLocalCount>0&&interval(origin,direction,_PhysicalLocalMin[0].xyz,_PhysicalLocalMin[0].xyz+_PhysicalLocalSize[0].xyz,a,b))spans.xy=float2(a,b);
    if(_PhysicalLocalCount>1&&interval(origin,direction,_PhysicalLocalMin[1].xyz,_PhysicalLocalMin[1].xyz+_PhysicalLocalSize[1].xyz,a,b))spans.zw=float2(a,b);
    return spans;
}
float physicalRefinedStepPrepared(float4 spans,float t,float last,float desired,float baseEstimate,int remaining)
{
    if(remaining<=1)return last-t;
    float cost=(last-t)/baseEstimate,boundary=last-t;bool hit=false;
    [unroll]for(int index=0;index<2;index++)
    {
        if(index>=_PhysicalLocalCount)break;float a=index==0?spans.x:spans.z,b=index==0?spans.y:spans.w;
        a=max(a,t);b=min(b,last);if(b<=a)continue;hit=true;
        float fine=min(baseEstimate,_PhysicalLocalInfo[index].y);cost+=(b-a)*(1.0/fine-1.0/baseEstimate);
        if(a<=t+0.000001){desired=min(desired,fine);boundary=min(boundary,b-t);}else boundary=min(boundary,a-t);
    }
    if(!hit)return min(last-t,max(desired,(last-t)/remaining));
    return min(last-t,max(0.0000001,min(boundary,desired*max(1.0,cost/max(1,remaining-2*_PhysicalLocalCount)))));
}
float physicalRefinedStep(float3 origin,float3 direction,float t,float last,float desired,float baseEstimate,int remaining)
{return physicalRefinedStepPrepared(physicalRefinementIntervals(origin,direction,last),t,last,desired,baseEstimate,remaining);}
float physicalEyeDepth(float rawDepth)
{
    if(unity_OrthoParams.w<0.5)return LinearEyeDepth(rawDepth);
    #if defined(UNITY_REVERSED_Z)
        return lerp(_ProjectionParams.z,_ProjectionParams.y,rawDepth);
    #else
        return lerp(_ProjectionParams.y,_ProjectionParams.z,rawDepth);
    #endif
}
// Integrate from the bounded source toward the observer. This avoids cancelling
// enormous camera offsets when a far-away observer uses extreme magnification.
float3 physicalStarTransmission(float3 source,float3 direction,float distance,int budget)
{
    float a,b;if(!interval(source,direction,_PhysicalMin,_PhysicalMin+_PhysicalSize,a,b))return 1;
    float t=max(0.0,a),last=min(distance,b);if(last<=t)return 1;
    float3 transmission=1;
    float4 spans=physicalRefinementIntervals(source,direction,last);
    [loop]for(int stepIndex=0;stepIndex<512;stepIndex++)
    {
        if(stepIndex>=budget||t>=last||max(transmission.x,max(transmission.y,transmission.z))<_PhysicalTermination)break;
        float3 k0=optical(source+direction*t);
        float ds=min(_PhysicalFineStep,_PhysicalTauStep/max(0.0000001,max(k0.r,max(k0.g,k0.b))));
        if(_PhysicalLocalCount>0)ds=physicalRefinedStepPrepared(spans,t,last,ds,_PhysicalFineStep,budget-stepIndex);
        else ds=min(last-t,max(ds,(last-t)/(budget-stepIndex)));
        float3 k=optical(source+direction*(t+ds*0.5));
        float limited=_PhysicalTauStep/max(0.0000001,max(k.x,max(k.y,k.z)));
        if(limited<ds)
        {
            if(_PhysicalLocalCount>0){if(budget-stepIndex>1)ds=max(0.0000001,limited);}
            else ds=min(last-t,max(limited,(last-t)/(budget-stepIndex)));
            k=optical(source+direction*(t+ds*0.5));
        }
        transmission*=exp(-k*ds);t+=ds;
    }
    return transmission;
}
#endif
