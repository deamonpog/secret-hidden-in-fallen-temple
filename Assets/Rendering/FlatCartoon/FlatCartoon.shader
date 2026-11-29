
Shader "SHIFT/Rendering/FlatCartoon"
{
    Properties
    {
        [Header(General)]
        _Intensity ("Effect Intensity", Range(0, 1)) = 1

        [Header(Color Stylization)]
        _ColorLevels ("Color Levels", Range(2, 16)) = 5
        _PosterizeStrength ("Posterization", Range(0, 1)) = 0.85
        _Saturation ("Saturation", Range(0, 2)) = 1.4
        _Contrast ("Contrast", Range(0.5, 2)) = 1.15
        _Brightness ("Brightness", Range(-0.5, 0.5)) = 0.05

        [Header(Outlines)]
        _OutlineColor ("Outline Color", Color) = (0, 0, 0, 1)
        _OutlineStrength ("Outline Strength", Range(0, 1)) = 1
        _OutlineWidth ("Outline Width", Range(0.5, 6)) = 2.5
        _DepthThreshold ("Depth Threshold", Range(0.001, 0.2)) = 0.025
        _NormalThreshold ("Normal Threshold", Range(0.01, 2)) = 0.5
        _NormalStrength ("Normal Edge Strength", Range(0, 1)) = 0.5
        _Irregularity ("Line Irregularity", Range(0, 3)) = 0.4

        [Header(Restricted Palette)]
        _PaletteStrength ("Palette Strength", Range(0, 1)) = 0
        _PaletteA ("Black", Color) = (0, 0, 0, 1)
        _PaletteB ("Cream", Color) = (1, 0.973, 0.89, 1)
        _PaletteC ("Red", Color) = (1, 0.08, 0, 1)
        _PaletteD ("Green", Color) = (0.4, 0.55, 0.2, 1)
        _PaletteE ("Brown", Color) = (0.55, 0.35, 0.18, 1)
        _PaletteF ("Gray", Color) = (0.5, 0.5, 0.5, 1)

        [Header(Debug)]
        [Enum(Final,0,Outlines,1,Colors,2)]
        _DebugMode ("Debug Mode", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "FlatCartoon"

            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM

            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)

                float _Intensity;

                float _ColorLevels;
                float _PosterizeStrength;
                float _Saturation;
                float _Contrast;
                float _Brightness;

                float4 _OutlineColor;
                float _OutlineStrength;
                float _OutlineWidth;
                float _DepthThreshold;
                float _NormalThreshold;
                float _NormalStrength;
                float _Irregularity;

                float _PaletteStrength;
                float4 _PaletteA;
                float4 _PaletteB;
                float4 _PaletteC;
                float4 _PaletteD;
                float4 _PaletteE;
                float4 _PaletteF;

                float _DebugMode;

            CBUFFER_END

            // Small, static variations in outline placement.

            float Hash(float2 p)
            {
                return frac(
                    sin(dot(p, float2(127.1, 311.7)))
                    * 43758.5453
                );
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                return lerp(
                    lerp(Hash(i),
                         Hash(i + float2(1, 0)), u.x),
                    lerp(Hash(i + float2(0, 1)),
                         Hash(i + float2(1, 1)), u.x),
                    u.y
                );
            }

            // Supports perspective and orthographic cameras.

            float EyeDepth(float2 uv)
            {
                float raw = SampleSceneDepth(saturate(uv));

                if (unity_OrthoParams.w > 0.5)
                {
                    #if UNITY_REVERSED_Z
                        raw = 1.0 - raw;
                    #endif

                    return lerp(
                        _ProjectionParams.y,
                        _ProjectionParams.z,
                        raw
                    );
                }

                return LinearEyeDepth(raw, _ZBufferParams);
            }

            float DepthDifference(float a, float b)
            {
                return abs(a - b) /
                    max(min(a, b), 0.01);
            }

            // Geometry-based outlines.

            float GetOutline(float2 uv, float2 pixelSize)
            {
                float2 p = uv * _ScaledScreenParams.xy;

                float2 jitter = float2(
                    Noise(p * 0.08),
                    Noise(p * 0.08 + 23.7)
                ) - 0.5;

                uv = saturate(
                    uv + jitter * pixelSize * _Irregularity
                );

                float2 dx = float2(
                    pixelSize.x * _OutlineWidth, 0
                );

                float2 dy = float2(
                    0, pixelSize.y * _OutlineWidth
                );

                float d = EyeDepth(uv);

                float depthEdge = max(
                    max(
                        DepthDifference(d, EyeDepth(uv - dx)),
                        DepthDifference(d, EyeDepth(uv + dx))
                    ),
                    max(
                        DepthDifference(d, EyeDepth(uv - dy)),
                        DepthDifference(d, EyeDepth(uv + dy))
                    )
                );

                depthEdge = smoothstep(
                    _DepthThreshold,
                    _DepthThreshold * 1.5,
                    depthEdge
                );

                float3 n = SampleSceneNormals(uv);

                float3 nL =
                    SampleSceneNormals(saturate(uv - dx));

                float3 nR =
                    SampleSceneNormals(saturate(uv + dx));

                float3 nU =
                    SampleSceneNormals(saturate(uv + dy));

                float3 nD =
                    SampleSceneNormals(saturate(uv - dy));

                float normalEdge = max(
                    max(length(n - nL), length(n - nR)),
                    max(length(n - nU), length(n - nD))
                );

                normalEdge = smoothstep(
                    _NormalThreshold,
                    _NormalThreshold * 1.5,
                    normalEdge
                );

                return max(
                    depthEdge,
                    normalEdge * _NormalStrength
                );
            }

            // Reduce continuous colors to discrete levels.

            float3 Posterize(float3 color)
            {
                float levels = max(
                    round(_ColorLevels) - 1.0,
                    1.0
                );

                float3 quantized =
                    floor(color * levels + 0.5) / levels;

                return lerp(
                    color,
                    quantized,
                    _PosterizeStrength
                );
            }

            // Find the closest color in the custom palette.

            void ConsiderColor(
                float3 source,
                float3 candidate,
                inout float3 bestColor,
                inout float bestDistance)
            {
                float3 delta = source - candidate;
                float distanceSq = dot(delta, delta);

                if (distanceSq < bestDistance)
                {
                    bestDistance = distanceSq;
                    bestColor = candidate;
                }
            }

            float3 ApplyPalette(float3 color)
            {
                float3 bestColor = _PaletteA.rgb;
                float bestDistance = 100.0;

                ConsiderColor(
                    color, _PaletteA.rgb,
                    bestColor, bestDistance
                );

                ConsiderColor(
                    color, _PaletteB.rgb,
                    bestColor, bestDistance
                );

                ConsiderColor(
                    color, _PaletteC.rgb,
                    bestColor, bestDistance
                );

                ConsiderColor(
                    color, _PaletteD.rgb,
                    bestColor, bestDistance
                );

                ConsiderColor(
                    color, _PaletteE.rgb,
                    bestColor, bestDistance
                );

                ConsiderColor(
                    color, _PaletteF.rgb,
                    bestColor, bestDistance
                );

                return lerp(
                    color,
                    bestColor,
                    _PaletteStrength
                );
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;

                float2 screenUV =
                    input.positionCS.xy /
                    _ScaledScreenParams.xy;

                float2 pixelSize =
                    1.0 / _ScaledScreenParams.xy;

                float3 source = SAMPLE_TEXTURE2D_X(
                    _BlitTexture,
                    sampler_LinearClamp,
                    uv
                ).rgb;

                float3 color = saturate(source);

                // Saturation.

                float luminance = dot(
                    color,
                    float3(0.2126, 0.7152, 0.0722)
                );

                color = lerp(
                    luminance.xxx,
                    color,
                    _Saturation
                );

                // Contrast and brightness.

                color = saturate(
                    (color - 0.5) * _Contrast +
                    0.5 + _Brightness
                );

                // Flat color regions.

                color = Posterize(color);

                // Optional restricted color palette.

                if (_PaletteStrength > 0.001)
                {
                    color = ApplyPalette(color);
                }

                // Bold black outlines.

                float outline = GetOutline(
                    screenUV,
                    pixelSize
                );

                if (_DebugMode > 0.5 && _DebugMode < 1.5)
                    return half4((1.0 - outline).xxx, 1);

                if (_DebugMode > 1.5)
                    return half4(color, 1);

                color = lerp(
                    color,
                    _OutlineColor.rgb,
                    saturate(outline * _OutlineStrength)
                );

                float3 result = lerp(
                    source,
                    color,
                    _Intensity
                );

                return half4(result, 1);
            }

            ENDHLSL
        }
    }

    Fallback Off
}
