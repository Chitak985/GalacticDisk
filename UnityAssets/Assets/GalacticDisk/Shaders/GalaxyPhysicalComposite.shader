Shader "GalacticDisk/PhysicalComposite"
{
    Properties { _MainTex ("Camera background",2D)="black"{} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always Blend Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex,_GDPhysicalRadiance,_GDPhysicalTransmission,_GDPhysicalStars;
            UNITY_DECLARE_DEPTH_TEXTURE(_GDPhysicalSceneDepth);
            float _GDPhysicalSeparateStars,_GDPhysicalMaskForeground,_GDPhysicalLowResolution;
            float4 _GDPhysicalVolumeSize;
            float4 _GDPhysicalDepthParams; // near, far, orthographic, reversed Z; captured from this camera
            float _GDPhysicalExposure,_GDPhysicalVisibility,_GDPhysicalToneMapping,_GDPhysicalRadianceToSI;
            float _GDPhysicalExactColorConversion;
            float3 _GDPhysicalDisplayR,_GDPhysicalDisplayG,_GDPhysicalDisplayB;
            float3 decodeSrgb(float3 value)
            {
                value=max(0,value);
                return lerp(pow((value+0.055)/1.055,2.4),value/12.92,step(value,0.04045));
            }
            float3 encodeSrgb(float3 value)
            {
                value=max(0,value);
                return lerp(1.055*pow(value,1.0/2.4)-0.055,12.92*value,step(value,0.0031308));
            }
            float cameraDepth(float raw)
            {
                if(_GDPhysicalDepthParams.x<=0)return LinearEyeDepth(raw);
                float n=_GDPhysicalDepthParams.x,f=_GDPhysicalDepthParams.y,t=_GDPhysicalDepthParams.w>0.5?1-raw:raw;
                return _GDPhysicalDepthParams.z>0.5?lerp(n,f,t):n/max(1e-30,1-t+t*(n/f));
            }
            float depthMatch(float a,float b)
            {
                // A raw clear endpoint must never match opaque depth, even when
                // huge tracking-camera clip ranges lose reconstructed precision.
                bool clearA=a<=0||a>=1,clearB=b<=0||b>=1;
                if(clearA||clearB)return clearA&&clearB?1:0;
                float z=cameraDepth(b);return step(abs(cameraDepth(a)-z),max(_GDPhysicalDepthParams.x*2,abs(z)*0.02));
            }
            float4 frag(v2f_img i):SV_Target
            {
                float4 background=tex2D(_MainTex,i.uv),radiance=tex2D(_GDPhysicalRadiance,i.uv),attenuation=tex2D(_GDPhysicalTransmission,i.uv);
                float raw=SAMPLE_DEPTH_TEXTURE(_GDPhysicalSceneDepth,i.uv);
                [branch]if(_GDPhysicalLowResolution>0.5)
                {
                    // Reject low-resolution samples from the opposite side of an
                    // opaque depth edge, preserving silhouettes when upsampling.
                    float2 pixel=i.uv*_GDPhysicalVolumeSize.xy-0.5,f=frac(pixel),base=(floor(pixel)+0.5)*_GDPhysicalVolumeSize.zw;
                    float4 sumR=0,sumT=0;float total=0;
                    [unroll]for(int n=0;n<4;n++)
                    {
                        float2 side=float2(n%2,n/2),uv=base+side*_GDPhysicalVolumeSize.zw;
                        float4 r=tex2Dlod(_GDPhysicalRadiance,float4(uv,0,0)),t=tex2Dlod(_GDPhysicalTransmission,float4(uv,0,0));
                        float weight=lerp(1-f.x,f.x,side.x)*lerp(1-f.y,f.y,side.y);
                        weight*=depthMatch(r.a,raw);
                        sumR+=r*weight;sumT+=t*weight;total+=weight;
                    }
                    // At a thin silhouette all four central samples can belong
                    // to the planet. Search the surrounding ring rather than
                    // falling back to bilinear black/attenuated foreground.
                    [branch]if(total<=0.00001)
                    {
                        [unroll]for(int y=-1;y<=2;y++)[unroll]for(int x=-1;x<=2;x++)
                        {
                            if(x>=0&&x<=1&&y>=0&&y<=1)continue;
                            float2 side=float2(x,y),uv=base+side*_GDPhysicalVolumeSize.zw;
                            float4 r=tex2Dlod(_GDPhysicalRadiance,float4(uv,0,0)),t=tex2Dlod(_GDPhysicalTransmission,float4(uv,0,0));
                            float2 delta=side-f;float weight=depthMatch(r.a,raw)/(0.25+dot(delta,delta));sumR+=r*weight;sumT+=t*weight;total+=weight;
                        }
                    }
                    if(total>0.00001){radiance=sumR/total;attenuation=sumT/total;}
                    else{radiance=0;attenuation=1;}
                }
                float visible=_GDPhysicalVisibility;
                // Coverage only needs raw depth. A blit in KSP's stacked cameras
                // can see another camera's reconstruction/clip parameters and
                // otherwise mistake the cleared sky for opaque foreground.
                // Both conventional and reversed Z clear at an endpoint.
                [branch]if(_GDPhysicalMaskForeground>0.5&&raw>0.0&&raw<1.0)visible=0;
                // Opaque foreground pixels must remain byte-for-byte scenery,
                // including older palettes using Unity's approximate gamma pair.
                [branch]if(visible<=0)return background;
                float3 light=radiance.rgb;
                if(_GDPhysicalSeparateStars>0.5)light+=tex2D(_GDPhysicalStars,i.uv).rgb;
                float3 transmission=lerp(1.0,attenuation.rgb,visible);
                // L_sun / (kpc^2 sr) -> W / (m^2 sr), then independent display exposure.
                light*=_GDPhysicalRadianceToSI*_GDPhysicalExposure;
                light=float3(dot(light,_GDPhysicalDisplayR),dot(light,_GDPhysicalDisplayG),dot(light,_GDPhysicalDisplayB));
                // Colorimetric display matrices can produce out-of-gamut negative
                // channels. Clamp before the rational tone curve: squaring a
                // negative channel can otherwise turn it into spurious light.
                light=max(0,light);
                if(_GDPhysicalToneMapping>0.5)light=saturate((light*(2.51*light+0.03))/(light*(2.43*light+0.59)+0.14));
                light*=visible;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    if(_GDPhysicalExactColorConversion>0.5)background.rgb=decodeSrgb(background.rgb);
                    else background.rgb=GammaToLinearSpace(background.rgb);
                #endif
                float3 combined=background.rgb*transmission+light;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    if(_GDPhysicalExactColorConversion>0.5)combined=encodeSrgb(combined);
                    else combined=LinearToGammaSpace(combined);
                #endif
                // Transparent scene/cubemap captures retain absorption coverage;
                // emitting stars do not invent opaque geometry/depth.
                float alpha=1.0-(1.0-background.a)*dot(transmission,float3(0.2126,0.7152,0.0722));
                return float4(combined,alpha);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment copyDepth
            #include "UnityCG.cginc"
            UNITY_DECLARE_DEPTH_TEXTURE(_GDPhysicalRenderedDepth);
            float copyDepth(v2f_img i):SV_Target{return SAMPLE_DEPTH_TEXTURE(_GDPhysicalRenderedDepth,i.uv);}
            ENDCG
        }
    }
    Fallback Off
}
