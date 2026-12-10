Shader "F1Brake/Livery"
{
    Properties
    {
        _BaseMap ("Detail (sRGB)", 2D) = "white" {}
        _PaintMask ("Paint Mask (R)", 2D) = "black" {}
        _DecalTex ("Decal Atlas", 2D) = "black" {}
        _Color1 ("Primary", Color) = (0.0, 0.42, 0.36, 1)
        _Color2 ("Secondary", Color) = (0.05, 0.06, 0.07, 1)
        _Color3 ("Accent", Color) = (0.85, 0.85, 0.2, 1)
        _Color4 ("Third", Color) = (0.02, 0.02, 0.03, 1)
        _SplitY ("Split Height", Float) = 0.40
        _SplitSlope ("Split Slope", Float) = -0.05
        _Detail ("Detail Strength", Range(0,1)) = 0.45
        _Smoothness ("Smoothness", Range(0,1)) = 0.78
        _Metallic ("Metallic", Range(0,1)) = 0.35
        _Accent ("Accent Strength", Range(0,1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma nofixedvariants
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
            TEXTURE2D(_PaintMask);  SAMPLER(sampler_PaintMask);
            TEXTURE2D(_DecalTex);   SAMPLER(sampler_DecalTex);

            // 颜色/参数放在 CBUFFER 外，MaterialPropertyBlock 才能逐车覆盖（SRP Batcher 会吃掉 MPB）
            float4 _BaseMap_ST;
            float4 _Color1;
            float4 _Color2;
            float4 _Color3;
            float4 _Color4;
            float _SplitArc;
            float _DecalOn;
            float4 _DecalRect;   // xy=uv起点 zw=uv尺寸
            float4 _DecalCell;   // xy=图集格起点 zw=尺寸
            float4 _DecalTint;
            float _SplitY;
            float _SplitSlope;
            float _Detail;
            float _Smoothness;
            float _Metallic;
            float _Accent;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float3 normalOS   : TEXCOORD6;
                float3 axisX      : TEXCOORD7;
                float3 positionWS : TEXCOORD3;
                float  fogCoord   : TEXCOORD4;
                float4 shadowCoord: TEXCOORD5;
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                VertexPositionInputs pos = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.positionOS = v.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.normalOS = v.normalOS;
                o.axisX = TransformObjectToWorldDir(float3(1, 0, 0));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogCoord = ComputeFogFactor(pos.positionCS.z);
                o.shadowCoord = GetShadowCoord(pos);
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                float  lum  = dot(base, float3(0.299, 0.587, 0.114));
                float  paint = SAMPLE_TEXTURE2D(_PaintMask, sampler_PaintMask, i.uv).r;

                float3 op = i.positionOS;

                // 1) 双色分割：沿车长下弧的曲线分界（鼻锥高、侧箱低、尾部再抬）
                float zn = saturate((op.z + 1.86) / 3.68);          // 0=尾 1=头
                float planeY = _SplitY + _SplitSlope * (op.z) + _SplitArc * ((zn - 0.62) * (zn - 0.62));
                float up = smoothstep(planeY - 0.016, planeY + 0.016, op.y);
                // 弧线下方再叠一层第三色细带，模拟参考图里的下滑色带
                float bandW = 0.115;
                float band = up * (1.0 - up) * 4.0;                // 无 | 用来做带
                float bandEdge = smoothstep(planeY - bandW - 0.012, planeY - bandW + 0.012, op.y)
                               * (1.0 - smoothstep(planeY - 0.01, planeY + 0.02, op.y));
                float3 tone = lerp(_Color2.rgb, _Color1.rgb, up);
                tone = lerp(tone, _Color4.rgb, bandEdge * step(0.001, _SplitArc));

                // 2) 鼻锥斜条纹（车头前段顶部细带）
                float noseBand = (1.0 - smoothstep(0.035, 0.055, abs(op.x))) * step(0.45, op.z);
                // 3) 引擎盖上纵贯细条
                float topBand = (1.0 - smoothstep(0.030, 0.050, abs(op.x))) * step(0.55, op.y) * step(-0.6, op.z);
                // 4) 尾翼端板点缀
                float endplate = smoothstep(0.42, 0.50, abs(op.x)) * (1.0 - step(-1.05, op.z));

                float accent = saturate(max(max(noseBand, topBand), endplate)) * _Accent;
                tone = lerp(tone, _Color3.rgb, accent);

                // 漆面：保留烘焙细节（面板缝、高光变化）
                float3 paintCol = tone * (1.0 - _Detail + _Detail * (0.86 + 0.55 * lum));
                float3 albedo = lerp(base, paintCol, paint);

                // 5) 车队字标贴花：只贴在侧箱外壁（对象空间法线 X 分量），无额外网格/材质
                float3 gn = normalize(cross(ddx(op), ddy(op)));   // 对象空间几何法线（可靠）
                float sideW = smoothstep(0.45, 0.85, abs(gn.x)) * (1.0 - smoothstep(0.55, 0.85, abs(gn.y)));
                float2 duv = float2((0.72 - op.z) / 0.95, (op.y - 0.085) / 0.27);
                float inRect = step(0.02, duv.x) * step(duv.x, 0.98) * step(0.02, duv.y) * step(duv.y, 0.98);
                float2 auv = _DecalCell.xy + float2(saturate(duv.x), 1.0 - saturate(duv.y)) * _DecalCell.zw;
                float4 dec = SAMPLE_TEXTURE2D(_DecalTex, sampler_DecalTex, auv);
                float decMask = dec.a * inRect * paint * _DecalOn * sideW;
                albedo = lerp(albedo, _DecalTint.rgb, saturate(decMask));

                float3 N = normalize(i.normalWS);
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);

                // ---- 漆面分层：主色亮漆 / 副色哑光 / 碳纤件，各走各的光滑度
                float smoothZ = lerp(0.24, 0.92, up);
                smoothZ = lerp(smoothZ, 0.88, accent);
                smoothZ = lerp(smoothZ, _Smoothness, 1.0 - paint);
                float metalZ = lerp(0.04, 0.30, up);
                metalZ = lerp(metalZ, _Metallic, 1.0 - paint);

                // ---- 金属漆颗粒：对象空间高频抖动法线，近看有闪烁
                float3 flake = float3(sin(op.x * 137.0 + op.z * 91.0),
                                      sin(op.y * 151.0 + op.x * 77.0),
                                      sin(op.z * 163.0 + op.y * 83.0));
                float3 Nb = normalize(N + flake * 0.045 * up * paint);

                Light mainLight = GetMainLight(i.shadowCoord);
                float NdotL = saturate(dot(Nb, mainLight.direction));
                float3 H = normalize(mainLight.direction + V);
                float specPow = lerp(24.0, 220.0, smoothZ);
                float spec = pow(saturate(dot(Nb, H)), specPow) * lerp(0.15, 1.30, smoothZ);
                // 清漆高光：很窄的一层，像车身外面罩了透明漆
                float cc = pow(saturate(dot(N, H)), 420.0) * 2.2 * paint * lerp(0.35, 1.0, up);
                float fres = pow(1.0 - saturate(dot(N, V)), 5.0);

                float3 ambient = SampleSH(N) * 0.85;
                float3 lit = ambient + mainLight.color * (NdotL * mainLight.shadowAttenuation);
                float3 col = albedo * lit;
                col += mainLight.color * (spec * (0.20 + 0.80 * metalZ) + cc) * mainLight.shadowAttenuation;
                col += albedo * fres * 0.10;

                col = MixFog(col, i.fogCoord);
                return float4(col, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct SAttributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct SVaryings { float4 positionCS : SV_POSITION; };

            SVaryings ShadowVert(SAttributes v)
            {
                SVaryings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = positionCS;
                return o;
            }

            half4 ShadowFrag(SVaryings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct DAttributes { float4 positionOS : POSITION; };
            struct DVaryings { float4 positionCS : SV_POSITION; };

            DVaryings DepthVert(DAttributes v)
            {
                DVaryings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half4 DepthFrag(DVaryings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
