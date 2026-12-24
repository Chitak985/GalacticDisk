Shader "GalacticDisk/MergerVolume"
{
    Properties { _OpacityMultiplier ("Opacity multiplier",Float)=1 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Blend One OneMinusSrcAlpha
        Cull Front ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "GalaxyMergerDensity.cginc"
            #include "GalaxyMergerSampling.cginc"
            float4x4 _GalaxyToView;
            float3 _GalaxyCameraPosition,_GalaxyViewDirection,_Extents,_BoundsCenter;
            float _GalaxyWorldScale,_OpacityMultiplier,_UseSceneDepth;
            int _Steps;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            struct v2f {float4 vertex:SV_POSITION;float3 position:TEXCOORD0;float4 screen:TEXCOORD1;};
            v2f vert(float4 vertex:POSITION)
            {
                v2f o;float3 position=vertex.xyz*2.0*_Extents+_BoundsCenter;
                float3 view=mul(_GalaxyToView,float4(position,1)).xyz;
                o.vertex=mul(UNITY_MATRIX_P,float4(view,1));
                if(unity_OrthoParams.w>0.5)o.vertex.xy*=_GalaxyWorldScale;
                #if defined(UNITY_REVERSED_Z)
                    o.vertex.z=o.vertex.w*0.000001;
                #else
                    o.vertex.z=o.vertex.w*0.999999;
                #endif
                o.position=position;o.screen=ComputeScreenPos(o.vertex);return o;
            }
            float4 frag(v2f i):SV_Target
            {
                float3 direction=normalize(i.position-_GalaxyCameraPosition),origin=_GalaxyCameraPosition;
                float footprint=max(length(ddx(direction)),length(ddy(direction)));
                if(unity_OrthoParams.w>0.5)
                {
                    direction=normalize(_GalaxyViewDirection);
                    origin=i.position-direction*dot(i.position-_GalaxyCameraPosition,direction);
                    footprint=max(length(ddx(i.position)),length(ddy(i.position)));
                }
                float3 safe=lerp(-1.0,1.0,step(0.0,direction))*max(abs(direction),0.000001);
                float3 t0=(_BoundsCenter-_Extents-origin)/safe,t1=(_BoundsCenter+_Extents-origin)/safe;
                float3 lo=min(t0,t1),hi=max(t0,t1);
                float nearT=max(0.0,max(lo.x,max(lo.y,lo.z))),farT=min(hi.x,min(hi.y,hi.z));
                float raw=SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture,UNITY_PROJ_COORD(i.screen));float eye=LinearEyeDepth(raw);
                if(_UseSceneDepth>0.5 && eye>_ProjectionParams.y*1.001 && eye<_ProjectionParams.z*0.999 && unity_OrthoParams.w<0.5)
                {
                    float3 view=mul((float3x3)_GalaxyToView,direction);
                    farT=min(farT,eye/_GalaxyWorldScale/max(0.0001,-view.z));
                }
                if(farT<=nearT)return 0;
                float3 intervals[7];
                mergerIntervals(origin,direction,nearT,farT,float3(_SourceSteps,clamp(_Steps,32,192)),intervals);
                float2 grain;
                grain.x=sourceGrainFactor(mul(_GroupToSource1,float4(origin,1)).xyz,normalize(mul((float3x3)_GroupToSource1,direction)),_Source1);
                grain.y=sourceGrainFactor(mul(_GroupToSource2,float4(origin,1)).xyz,normalize(mul((float3x3)_GroupToSource2,direction)),_Source2);
                float3 light=0,transmission=1;float t=nearT;
                [loop]for(int part=0;part<15;part++)
                {
                    if(t>=farT || max(transmission.r,max(transmission.g,transmission.b))<0.008)break;
                    float end,spacing;bool occupied=mergerNext(t,farT,intervals,end,spacing);
                    if(occupied && end>t)
                    {
                        int count=clamp((int)ceil((end-t)/spacing),1,256);float ds=(end-t)/count;
                        [loop]for(int sampleIndex=0;sampleIndex<256;sampleIndex++)
                        {
                            if(sampleIndex>=count || max(transmission.r,max(transmission.g,transmission.b))<0.008)break;
                            float3 p=origin+direction*(t+(sampleIndex+0.5)*ds);float3 e,a;
                            float fp=unity_OrthoParams.w>0.5?footprint:footprint*length(p-_GalaxyCameraPosition);
                            combinedDensity(p,max(ds*0.5,fp),grain,e,a);
                            float3 segment=exp(-a*ds),integral=(1.0-segment)/max(a,0.00001);
                            integral=lerp(ds,integral,step(0.0001,a));
                            light+=transmission*e*integral;transmission*=segment;
                        }
                    }
                    t=end;
                }
                light=saturate((light*(2.51*light+0.03))/(light*(2.43*light+0.59)+0.14));
                return float4(light*_OpacityMultiplier,saturate((1.0-dot(transmission,float3(0.333333,0.333333,0.333333)))*_OpacityMultiplier));
            }
            ENDCG
        }
    }
    Fallback Off
}
