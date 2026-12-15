#ifndef GALACTICDISK_PHYSICAL_LIGHTING
#define GALACTICDISK_PHYSICAL_LIGHTING
float4 physicalScatteringAt(float3 uv,PhysicalLocalPoint localData)
{
    float4 value=GD_PHYSICAL_SAMPLE3D(_PhysicalScattering,uv);
    [branch]if(localData.weight.x>0)value=lerp(value,GD_PHYSICAL_SAMPLE3D(_PhysicalLocalScatter0,localData.uv0),localData.weight.x);
    [branch]if(localData.weight.y>0)value=lerp(value,GD_PHYSICAL_SAMPLE3D(_PhysicalLocalScatter1,localData.uv1),localData.weight.y);
    return value;
}
float3 physicalIncoming(float3 uv,float3 ray,float4 scattering,PhysicalLocalPoint localData,float2 uniformG)
{
    float3 incoming=0;float normalization=0;
    float3 local=clamp(uv,0.5/_PhysicalIlluminationSize,1.0-0.5/_PhysicalIlluminationSize);
    float3 size0=max(1.0,_PhysicalLocalIllumSize[0].xyz),size1=max(1.0,_PhysicalLocalIllumSize[1].xyz);
    float3 uv0=clamp(localData.uv0,0.5/size0,1.0-0.5/size0);
    float3 uv1=clamp(localData.uv1,0.5/size1,1.0-0.5/size1);
    float g=uniformG.x>0.5?uniformG.y:clamp(scattering.a/max(0.0000001,scattering.r+scattering.g+scattering.b),-0.9,0.9);
    [loop]for(int d=0;d<32;d++)
    {
        if(d>=_PhysicalDirectionCount)break;
        float cosine=dot(_PhysicalDirections[d].xyz,ray);
        float weight=(1.0-g*g)/pow(max(0.001,1.0+g*g-2.0*g*cosine),1.5);
        float3 value=GD_PHYSICAL_SAMPLE3D(_PhysicalIllumination,float3((local.x+d)/_PhysicalDirectionCount,local.yz)).rgb;
        [branch]if(localData.weight.x>0&&_PhysicalLocalInfo[0].z>0.5)value=lerp(value,GD_PHYSICAL_SAMPLE3D(_PhysicalLocalIllum0,float3((uv0.x+d)/_PhysicalDirectionCount,uv0.yz)).rgb,localData.weight.x);
        [branch]if(localData.weight.y>0&&_PhysicalLocalInfo[1].z>0.5)value=lerp(value,GD_PHYSICAL_SAMPLE3D(_PhysicalLocalIllum1,float3((uv1.x+d)/_PhysicalDirectionCount,uv1.yz)).rgb,localData.weight.y);
        incoming+=weight*value;normalization+=weight;
    }
    return incoming/max(0.000001,normalization);
}
#endif
