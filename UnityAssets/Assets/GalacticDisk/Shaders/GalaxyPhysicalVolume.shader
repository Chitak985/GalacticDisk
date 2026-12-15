Shader "GalacticDisk/PhysicalVolume"
{
    Properties { _PhysicalEmission ("Physical emissivity",3D)=""{} _PhysicalExtinction ("Extinction per kpc",3D)=""{} }
    SubShader
    {
        Tags { "RenderType"="Transparent" "DisableBatching"="True" }
        Cull Front ZWrite Off ZTest Always Blend Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler3D _PhysicalEmission,_PhysicalExtinction,_PhysicalScattering,_PhysicalIllumination;
            sampler3D _PhysicalSampledEmission;
            sampler3D _PhysicalLocalScatter0,_PhysicalLocalScatter1,_PhysicalLocalIllum0,_PhysicalLocalIllum1;
            float _PhysicalSampleMix,_PhysicalBoundedRays;
            sampler3D _PhysicalIncomingCache;
            float _PhysicalUseIncomingCache;
            float4 _PhysicalIncomingDepth;
            float3 _PhysicalMin,_PhysicalSize,_PhysicalCenter,_PhysicalExtents,_PhysicalCamera,_PhysicalForward;
            float4 _PhysicalYMap; // scale, log(1+halfHeight/scale), centerY, unused
            float4x4 _PhysicalToView;
            float _PhysicalWorldScale,_PhysicalUseDepth,_PhysicalFineStep,_PhysicalHaloStep,_PhysicalTauStep,_PhysicalTermination;
            int _PhysicalMaxSteps,_PhysicalFineCount,_PhysicalDirectionCount;
            float4 _PhysicalFineMin[40],_PhysicalFineMax[40],_PhysicalDirections[32];
            float3 _PhysicalIlluminationSize;
            UNITY_DECLARE_DEPTH_TEXTURE(_GDPhysicalSceneDepth);
            struct v2f {float4 vertex:SV_POSITION;float3 p:TEXCOORD0;float4 screen:TEXCOORD1;};
            struct outputData {float4 radiance:SV_Target0;float4 transmission:SV_Target1;};
            v2f vert(float4 vertex:POSITION)
            {
                v2f o;o.p=vertex.xyz*2.0*_PhysicalExtents+_PhysicalCenter;
                float3 view=mul(_PhysicalToView,float4(o.p,1)).xyz;o.vertex=mul(UNITY_MATRIX_P,float4(view,1));
                if(unity_OrthoParams.w>0.5)o.vertex.xy*=_PhysicalWorldScale;
                #if defined(UNITY_REVERSED_Z)
                    o.vertex.z=o.vertex.w*0.000001;
                #else
                    o.vertex.z=o.vertex.w*0.999999;
                #endif
                o.screen=ComputeScreenPos(o.vertex);return o;
            }
            #include "GalaxyPhysicalExtinction.cginc"
            #include "GalaxyPhysicalLighting.cginc"
            void medium(float3 p,float3 ray,float2 screenUV,float3 uv,PhysicalLocalPoint localData,float3 k,out float3 e)
            {
                e=tex3Dlod(_PhysicalEmission,float4(uv,0)).rgb;
                [branch]if(_PhysicalSampleMix>0)e=max(0,e-_PhysicalSampleMix*tex3Dlod(_PhysicalSampledEmission,float4(uv,0)).rgb);
                [branch] if(_PhysicalDirectionCount>0 && max(k.x,max(k.y,k.z))>0.0000001)
                {
                    float4 s=physicalScatteringAt(uv,localData);
                    [branch] if(max(s.r,max(s.g,s.b))>0.0000001)
                    {
                        // Discrete HG weights sum to one: an isotropic radiation bath
                        // remains isotropic at finite quadrature resolution.
                        float distance=unity_OrthoParams.w>0.5?dot(p-_PhysicalCamera,_PhysicalForward):length(p-_PhysicalCamera);
                        [branch]if(_PhysicalUseIncomingCache>0.5&&distance>=_PhysicalIncomingDepth.x&&distance<=_PhysicalIncomingDepth.z)
                            e+=s.rgb*tex3Dlod(_PhysicalIncomingCache,float4(screenUV,log(distance/_PhysicalIncomingDepth.x)*_PhysicalIncomingDepth.y,0)).rgb;
                        else e+=s.rgb*physicalIncoming(uv,ray,s,localData,float2(0,0));
                    }
                }
            }
            float3 integral(float3 k,float ds)
            {
                float3 tau=k*ds;
                return lerp((1.0-exp(-tau))/max(k,0.0000000001),ds*(1.0-tau*0.5+tau*tau/6.0-tau*tau*tau/24.0),step(tau,0.001));
            }
            outputData frag(v2f i)
            {
                outputData o;o.radiance=0;o.transmission=1;
                float3 direction=normalize(i.p-_PhysicalCamera),origin=_PhysicalCamera;
                if(unity_OrthoParams.w>0.5){direction=normalize(_PhysicalForward);origin=i.p-direction*dot(i.p-_PhysicalCamera,direction);}
                float rayShift=0;
                if(_PhysicalBoundedRays>0.5)
                {
                    // Trace through the interpolated bounded proxy surface. Adding a
                    // tiny galaxy-sized segment to an astronomical camera distance
                    // can erase the entire volume in float precision.
                    float span=2*length(_PhysicalSize);
                    float3 delta=origin-_PhysicalCenter;
                    if(max(abs(delta.x),max(abs(delta.y),abs(delta.z)))>4*span)
                    {
                        origin=i.p-direction*span;
                        rayShift=dot(origin-_PhysicalCamera,direction);
                    }
                }
                float first,last;if(!interval(origin,direction,_PhysicalMin,_PhysicalMin+_PhysicalSize,first,last))return o;
                first=max(0.0,first);
                float rawDepth=SAMPLE_DEPTH_TEXTURE_PROJ(_GDPhysicalSceneDepth,UNITY_PROJ_COORD(i.screen));
                o.radiance.a=rawDepth;
                float depth=physicalEyeDepth(rawDepth);
                if(_PhysicalUseDepth>0.5 && depth>_ProjectionParams.y*1.001 && depth<_ProjectionParams.z*0.999)
                {
                    float3 viewDirection=mul((float3x3)_PhysicalToView,direction);
                    last=min(last,depth/_PhysicalWorldScale/max(0.0001,-viewDirection.z)-rayShift);
                }
                if(last<=first)return o;
                float fineFirst=last,fineLast=first;
                [loop]for(int box=0;box<40;box++)
                {
                    if(box>=_PhysicalFineCount)break;float a,b;
                    if(interval(origin,direction,_PhysicalFineMin[box].xyz,_PhysicalFineMax[box].xyz,a,b)){fineFirst=min(fineFirst,max(first,a));fineLast=max(fineLast,min(last,b));}
                }
                float3 light=0,transmission=1;float t=first;float4 spans=physicalRefinementIntervals(origin,direction,last);
                [loop]for(int stepIndex=0;stepIndex<4096;stepIndex++)
                {
                    if(stepIndex>=_PhysicalMaxSteps || t>=last || max(transmission.r,max(transmission.g,transmission.b))<_PhysicalTermination)break;
                    float stepSize=(t>=fineFirst && t<fineLast)?_PhysicalFineStep:_PhysicalHaloStep;
                    if(t<fineFirst)stepSize=min(stepSize,max(0.000001,fineFirst-t));
                    float3 k0=optical(origin+direction*t);
                    stepSize=min(stepSize,_PhysicalTauStep/max(0.0000001,max(k0.x,max(k0.y,k0.z))));
                    // A quality ceiling never silently discards the rest of the ray.
                    if(_PhysicalLocalCount>0)stepSize=physicalRefinedStepPrepared(spans,t,last,stepSize,_PhysicalFineStep,_PhysicalMaxSteps-stepIndex);
                    else stepSize=min(last-t,max(stepSize,(last-t)/(_PhysicalMaxSteps-stepIndex)));
                    float3 p=origin+direction*(t+stepSize*0.5),uv=coordinates(p),e;PhysicalLocalPoint localData=physicalLocalPoint(p);float3 k=physicalOpticalAt(uv,localData);
                    float limited=_PhysicalTauStep/max(0.0000001,max(k.x,max(k.y,k.z)));
                    if(limited<stepSize && limited>0)
                    {
                        if(_PhysicalLocalCount>0){if(_PhysicalMaxSteps-stepIndex>1)stepSize=max(0.0000001,limited);}
                        else stepSize=min(last-t,max(limited,(last-t)/(_PhysicalMaxSteps-stepIndex)));
                        p=origin+direction*(t+stepSize*0.5);uv=coordinates(p);localData=physicalLocalPoint(p);k=physicalOpticalAt(uv,localData);
                    }
                    medium(p,direction,i.screen.xy/i.screen.w,uv,localData,k,e);
                    light+=transmission*e*integral(k,stepSize);transmission*=exp(-k*stepSize);t+=stepSize;
                }
                o.radiance=float4(light,rawDepth);o.transmission=float4(transmission,1);return o;
            }
            ENDCG
        }
    }
    Fallback Off
}
