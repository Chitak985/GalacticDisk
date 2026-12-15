#ifndef GALACTICDISK_PHYSICAL_STAR_PROJECTION
#define GALACTICDISK_PHYSICAL_STAR_PROJECTION
#if defined(GD_PHYSICAL_COMPUTE)
#define GD_PHYSICAL_PROJECTION _PhysicalProjection
#define GD_PHYSICAL_ORTHOGRAPHIC _PhysicalOrthographic
#else
#define GD_PHYSICAL_PROJECTION UNITY_MATRIX_P
#define GD_PHYSICAL_ORTHOGRAPHIC unity_OrthoParams.w
#endif
bool physicalProjectStar(float3 position,float radius,out float4 clip,out float sigma,out float z,out float area)
{
    clip=0;sigma=z=area=0;float3 view=mul(_PhysicalToView,float4(position,1)).xyz;z=-view.z;
    if(z<=0.00000001)return false;
    clip=mul(GD_PHYSICAL_PROJECTION,float4(view,1));if(GD_PHYSICAL_ORTHOGRAPHIC>0.5)clip.xy*=_PhysicalWorldScale;
    float physicalRadiusPixels=radius*abs(GD_PHYSICAL_PROJECTION[1][1])/z*_PhysicalPixelSize.y*0.25;
    if(GD_PHYSICAL_ORTHOGRAPHIC>0.5)
    {
        physicalRadiusPixels=radius*abs(GD_PHYSICAL_PROJECTION[1][1])*_PhysicalWorldScale*_PhysicalPixelSize.y*0.25;
        area=4.0/((abs(GD_PHYSICAL_PROJECTION[0][0])*_PhysicalWorldScale)*(abs(GD_PHYSICAL_PROJECTION[1][1])*_PhysicalWorldScale)*_PhysicalPixelSize.x*_PhysicalPixelSize.y);
    }
    else
    {
        float maximum=max(abs(view.x),max(abs(view.y),abs(view.z))),cosine=z/maximum/length(view/maximum);
        float dx=2.0*z/(abs(GD_PHYSICAL_PROJECTION[0][0])*_PhysicalPixelSize.x),dy=2.0*z/(abs(GD_PHYSICAL_PROJECTION[1][1])*_PhysicalPixelSize.y);
        area=dx*dy*cosine;
    }
    sigma=min(sqrt(_PhysicalPointSpread*_PhysicalPointSpread+physicalRadiusPixels*physicalRadiusPixels),2*max(_PhysicalPixelSize.x,_PhysicalPixelSize.y));
    float2 margin=(4.0*sigma+1.0)*2.0/_PhysicalPixelSize.xy;
    return !any(abs(clip.xy/clip.w)>1.0+margin);
}
void physicalStarRay(float3 position,out float3 direction,out float distance)
{
    if(GD_PHYSICAL_ORTHOGRAPHIC>0.5){direction=-normalize(_PhysicalForward);distance=dot(position-_PhysicalCamera,-direction);}
    else{float3 delta=_PhysicalCamera-position;float m=max(abs(delta.x),max(abs(delta.y),abs(delta.z)));distance=m*length(delta/max(m,0.00000001));direction=delta/max(distance,0.00000001);}
}
#endif
