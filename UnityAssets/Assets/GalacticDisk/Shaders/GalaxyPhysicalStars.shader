Shader "GalacticDisk/PhysicalStars"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always Blend One One
        Pass
        {
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert
            #pragma geometry geom
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler3D _PhysicalExtinction;
            float3 _PhysicalMin,_PhysicalSize,_PhysicalCamera,_PhysicalForward;
            float4 _PhysicalYMap,_PhysicalPixelSize;
            float4x4 _PhysicalToView;
            float _PhysicalWorldScale,_PhysicalUseDepth,_PhysicalFineStep,_PhysicalTauStep,_PhysicalTermination;
            float _PhysicalSampleMix,_PhysicalPointSpread;
            int _PhysicalStellarSteps;
            sampler2D _PhysicalStarTransmissionCache;
            float4 _PhysicalStarCacheSize;
            float _PhysicalUseStarCache,_PhysicalStarCacheGeneration,_PhysicalStarOffset;
            UNITY_DECLARE_DEPTH_TEXTURE(_GDPhysicalSceneDepth);
            #include "GalaxyPhysicalExtinction.cginc"
            #include "GalaxyPhysicalStarProjection.cginc"
            struct appdata {float4 vertex:POSITION;float4 luminosity:COLOR;float2 radius:TEXCOORD0;};
            struct vertexData {float4 clip:SV_POSITION;float3 light:TEXCOORD0;float2 sigmaDepth:TEXCOORD1;float4 screen:TEXCOORD2;};
            struct fragmentData {float4 vertex:SV_POSITION;float3 light:TEXCOORD0;float3 offsetSigma:TEXCOORD1;float4 screen:TEXCOORD2;float depth:TEXCOORD3;};
            vertexData vert(appdata v,uint vertexID:SV_VertexID)
            {
                vertexData o;o.clip=0;o.light=0;o.sigmaDepth=0;o.screen=0;
                float sigma,z,area;if(!physicalProjectStar(v.vertex.xyz,v.radius.x,o.clip,sigma,z,area))return o;
                o.screen=ComputeScreenPos(o.clip);
                if(_PhysicalUseDepth>0.5){float depth=physicalEyeDepth(tex2Dlod(_GDPhysicalSceneDepth,float4(o.screen.xy/o.screen.w,0,0)).r);if(depth>_ProjectionParams.y*1.001&&depth<_ProjectionParams.z*0.999&&depth/_PhysicalWorldScale<z*0.9999)return o;}
                float3 direction;float distance;physicalStarRay(v.vertex.xyz,direction,distance);float3 transmission;
                float4 cached=0;
                [branch]if(_PhysicalUseStarCache>0.5){float index=vertexID+_PhysicalStarOffset;float2 uv=(float2(fmod(index,_PhysicalStarCacheSize.x),floor(index/_PhysicalStarCacheSize.x))+0.5)*_PhysicalStarCacheSize.zw;cached=tex2Dlod(_PhysicalStarTransmissionCache,float4(uv,0,0));}
                [branch]if(_PhysicalUseStarCache>0.5&&cached.a==_PhysicalStarCacheGeneration)transmission=cached.rgb;
                else transmission=physicalStarTransmission(v.vertex.xyz,direction,max(0,distance),_PhysicalStellarSteps);
                o.light=v.luminosity.rgb*_PhysicalSampleMix*transmission/(12.5663706144*max(0.00000000000000000001,area));
                o.sigmaDepth=float2(sigma,z);
                #if defined(UNITY_REVERSED_Z)
                    o.clip.z=o.clip.w*0.000001;
                #else
                    o.clip.z=o.clip.w*0.999999;
                #endif
                o.screen=ComputeScreenPos(o.clip);return o;
            }
            [maxvertexcount(4)]
            void geom(point vertexData input[1],inout TriangleStream<fragmentData> stream)
            {
                vertexData s=input[0];if(s.sigmaDepth.x<=0||max(s.light.r,max(s.light.g,s.light.b))<=0)return;
                float extent=ceil(4.0*s.sigmaDepth.x+1.0);
                float2 corners[4]={float2(-1,-1),float2(1,-1),float2(-1,1),float2(1,1)};
                [unroll]for(int i=0;i<4;i++)
                {
                    fragmentData o;o.vertex=s.clip;o.vertex.xy+=corners[i]*extent*2.0/_PhysicalPixelSize.xy*s.clip.w;
                    o.light=s.light;o.offsetSigma=float3(corners[i]*extent,s.sigmaDepth.x);o.screen=s.screen;o.depth=s.sigmaDepth.y;stream.Append(o);
                }
                stream.RestartStrip();
            }
            float2 erfApprox(float2 value)
            {
                float2 x=abs(value),t=1.0/(1.0+0.3275911*x);
                float2 y=1.0-(((((1.061405429*t-1.453152027)*t)+1.421413741)*t-0.284496736)*t+0.254829592)*t*exp(-x*x);
                return sign(value)*y;
            }
            float4 frag(fragmentData i):SV_Target
            {
                if(_PhysicalUseDepth>0.5)
                {
                    float depth=physicalEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_GDPhysicalSceneDepth,UNITY_PROJ_COORD(i.screen)));
                    if(depth>_ProjectionParams.y*1.001&&depth<_ProjectionParams.z*0.999&&depth/_PhysicalWorldScale<i.depth*0.9999)discard;
                }
                float2 mass=0.5*(erfApprox((i.offsetSigma.xy+0.5)/(1.41421356237*i.offsetSigma.z))-erfApprox((i.offsetSigma.xy-0.5)/(1.41421356237*i.offsetSigma.z)));
                return float4(i.light*max(0,mass.x*mass.y),0);
            }
            ENDCG
        }
    }
    Fallback Off
}
