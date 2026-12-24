Shader "GalacticDisk/MergerStars"
{
    Properties { _OpacityMultiplier ("Opacity multiplier",Float)=1 }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Blend One One Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #define GALACTIC_MERGER_STARS
            #include "GalaxyMergerDensity.cginc"
            #include "GalaxyMergerSampling.cginc"
            float4x4 _GalaxyToView;
            float3 _GalaxyCameraPosition,_Extents,_BoundsCenter;
            float4 _StarSettings;
            float _GalaxyWorldScale,_OpacityMultiplier;
            int _StarSource,_DustSamples;
            struct appdata {float4 vertex:POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;float2 size:TEXCOORD1;};
            struct v2f {float4 vertex:SV_POSITION;float4 color:COLOR;float2 uv:TEXCOORD0;};
            v2f vert(appdata v)
            {
                v2f o;float3 p=v.vertex.xyz;
                if(_StarSource==1)p=mul(_SourceToGroup1,float4(warpPosition(p,_Warp1,_Source1[0].x,false),1)).xyz;
                if(_StarSource==2)p=mul(_SourceToGroup2,float4(warpPosition(p,_Warp2,_Source2[0].x,false),1)).xyz;
                float3 view=mul(_GalaxyToView,float4(p,1)).xyz;
                view.xy+=(v.uv*2.0-1.0)*v.size.x*_StarSettings.x*0.5;
                o.vertex=mul(UNITY_MATRIX_P,float4(view,1));
                if(unity_OrthoParams.w>0.5)o.vertex.xy*=_GalaxyWorldScale;
                o.vertex.z=UNITY_MATRIX_P[2][2]*view.z+UNITY_MATRIX_P[2][3]/_GalaxyWorldScale;
                if(-view.z>=_ProjectionParams.z/_GalaxyWorldScale)
                {
                    #if defined(UNITY_REVERSED_Z)
                        o.vertex.z=o.vertex.w*0.000001;
                    #else
                        o.vertex.z=o.vertex.w*0.999999;
                    #endif
                }
                o.color=v.color;o.uv=v.uv;
                o.color.rgb*=_StarSettings.y*_StarSettings.z*_StarSettings.w;
                if(_DustSamples>0)
                {
                    float3 delta=_GalaxyCameraPosition-p;float distance=length(delta);
                    float3 ray=delta/max(distance,0.00001),safe=lerp(-1.0,1.0,step(0.0,ray))*max(abs(ray),0.000001);
                    float3 exits=max((_BoundsCenter-_Extents-p)/safe,(_BoundsCenter+_Extents-p)/safe);
                    distance=min(distance,max(0.0,min(exits.x,min(exits.y,exits.z))));
                    float3 intervals[7];mergerIntervals(p,ray,0,distance,float3(_DustSamples,_DustSamples,_DustSamples),intervals);
                    float t=0;float3 opticalDepth=0;
                    [loop]for(int part=0;part<15;part++)
                    {
                        if(t>=distance)break;
                        float end,spacing;bool occupied=mergerNext(t,distance,intervals,end,spacing);
                        if(occupied && end>t)
                        {
                            int count=clamp((int)ceil((end-t)/spacing),1,12);float ds=(end-t)/count;
                            [loop]for(int index=0;index<12;index++)
                            {
                                if(index>=count)break;
                                float3 e,a;combinedDensity(p+ray*(t+(index+0.5)*ds),ds*0.5,float2(1,1),e,a);opticalDepth+=a*ds;
                            }
                        }
                        t=end;
                    }
                    o.color.rgb*=exp(-opticalDepth);
                }
                return o;
            }
            float4 frag(v2f i):SV_Target
            {
                float r2=dot(i.uv*2.0-1.0,i.uv*2.0-1.0);
                float falloff=(exp(-r2*9.0)+0.12*exp(-r2*3.5))*(1.0-smoothstep(0.65,1.0,r2));
                return float4(i.color.rgb*i.color.a*falloff*_OpacityMultiplier,0);
            }
            ENDCG
        }
    }
    Fallback Off
}
