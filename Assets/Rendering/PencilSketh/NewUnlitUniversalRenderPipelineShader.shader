
Shader "SHIFT/Rendering/PencilSketch"
{
    Properties
    {
        [Header(General)]
        _Intensity ("Effect Intensity", Range(0, 1)) = 1
        _ColorRetention ("Color Retention", Range(0, 1)) = 0.15
        _Contrast ("Contrast", Range(0.5, 2)) = 1.1

        [Header(Paper and Ink)]
        _PaperColor ("Paper Color", Color) = (0.95, 0.93, 0.88, 1)
        _InkColor ("Ink Color", Color) = (0.08, 0.07, 0.06, 1)
        _PaperGrain ("Paper Grain", Range(0, 0.2)) = 0.045
        _ToneStrength ("Smooth Shading", Range(0, 1)) = 0.25

        [Header(Outlines)]
        _OutlineStrength ("Outline Strength", Range(0, 1)) = 0.85
        _OutlineWidth ("Outline Width", Range(0.5, 4)) = 1.2
        _DepthThreshold ("Depth Threshold", Range(0.001, 0.1)) = 0.015
        _NormalThreshold ("Normal Threshold", Range(0.01, 1)) = 0.2
        _Roughness ("Line Roughness", Range(0, 3)) = 0.8

        [Header(Hatching)]
        _HatchStrength ("Hatch Strength", Range(0, 1)) = 0.65
        _HatchSpacing ("Hatch Spacing", Range(3, 20)) = 7
        _StrokeWidth ("Stroke Width", Range(0.2, 2)) = 0.8
        _ShadowThreshold ("Shadow Threshold", Range(0, 1)) = 0.7

        [Header(Debug)]
        [Enum(Final,0,Outlines,1,Hatching,2,Luminance,3)]
        _DebugMode ("Debug Mode", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "PencilSketch"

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
                float _ColorRetention;
                float _Contrast;

                float4 _PaperColor;
                float4 _InkColor;
                float _PaperGrain;
                float _ToneStrength;

                float _OutlineStrength;
                float _OutlineWidth;
                float _DepthThreshold;
                float _NormalThreshold;
                float _Roughness;

                float _HatchStrength;
                float _HatchSpacing;
                float _StrokeWidth;
                float _ShadowThreshold;

                float _DebugMode;
            CBUFFER_END

            // Deterministic noise. No time dependency.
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
                    lerp(Hash(i), Hash(i + float2(1, 0)), u.x),
                    lerp(Hash(i + float2(0, 1)),
                         Hash(i + float2(1, 1)), u.x),
                    u.y
                );
            }

            float EyeDepth(float2 uv)
            {
                float raw = SampleSceneDepth(saturate(uv));

                // Support orthographic and perspective cameras.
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

            float GetOutline(
                float2 uv,
                float2 pixelSize,
                float2 pixelPosition)
            {
                // Slightly displace the outline samples.
                float2 jitter = float2(
                    Noise(pixelPosition * 0.14),
                    Noise(pixelPosition * 0.14 + 31.7)
                ) - 0.5;

                uv = saturate(
                    uv + jitter * pixelSize * _Roughness
                );

                float2 dx = float2(
                    pixelSize.x * _OutlineWidth, 0
                );

                float2 dy = float2(
                    0, pixelSize.y * _OutlineWidth
                );

                float d = EyeDepth(uv);

                float dL = EyeDepth(uv - dx);
                float dR = EyeDepth(uv + dx);
                float dU = EyeDepth(uv + dy);
                float dD = EyeDepth(uv - dy);

                float depthEdge = max(
                    max(DepthDifference(d, dL),
                        DepthDifference(d, dR)),
                    max(DepthDifference(d, dU),
                        DepthDifference(d, dD))
                );

                depthEdge = smoothstep(
                    _DepthThreshold,
                    _DepthThreshold * 2.0,
                    depthEdge
                );

                float3 n = SampleSceneNormals(uv);

                float3 nL = SampleSceneNormals(saturate(uv - dx));
                float3 nR = SampleSceneNormals(saturate(uv + dx));
                float3 nU = SampleSceneNormals(saturate(uv + dy));
                float3 nD = SampleSceneNormals(saturate(uv - dy));

                float normalEdge = max(
                    max(length(n - nL), length(n - nR)),
                    max(length(n - nU), length(n - nD))
                );

                normalEdge = smoothstep(
                    _NormalThreshold,
                    _NormalThreshold * 2.0,
                    normalEdge
                );

                float edge = max(depthEdge, normalEdge);

                // Vary the darkness along the pencil stroke.
                float pressure = lerp(
                    0.65, 1.0,
                    Noise(pixelPosition * 0.25)
                );

                return edge * pressure;
            }

            float HatchLine(float coordinate, float spacing)
            {
                float distanceToLine =
                    abs(frac(coordinate / spacing + 0.5) - 0.5)
                    * spacing;

                return 1.0 - smoothstep(
                    max(0.0, _StrokeWidth - 0.5),
                    _StrokeWidth + 0.5,
                    distanceToLine
                );
            }

            float GetHatching(float2 p, float luminance)
            {
                float wobble =
                    (Noise(p * 0.06) - 0.5)
                    * _Roughness * 2.0;

                float darkness = 1.0 - luminance;
                float start = 1.0 - _ShadowThreshold;

                // First layer: diagonal pencil strokes.
                float h1 = HatchLine(
                    (p.x + p.y) * 0.7071 + wobble,
                    _HatchSpacing
                );

                h1 *= smoothstep(
                    start,
                    min(start + 0.2, 1.0001),
                    darkness
                );

                // Second layer: crosshatching in darker areas.
                float h2 = HatchLine(
                    (p.x - p.y) * 0.7071 + wobble,
                    _HatchSpacing
                );

                h2 *= smoothstep(0.50, 0.72, darkness);

                // Third layer: dense strokes in deep shadows.
                float h3 = HatchLine(
                    p.x + p.y * 0.2 + wobble,
                    _HatchSpacing * 0.8
                );

                h3 *= smoothstep(0.75, 0.95, darkness);

                float hatch =
                    1.0 - (1.0 - h1)
                        * (1.0 - h2)
                        * (1.0 - h3);

                float pressure = lerp(
                    0.6, 1.0,
                    Noise(p * 0.18)
                );

                return hatch * pressure;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;
                float2 screenUV =
                    input.positionCS.xy / _ScaledScreenParams.xy;

                float2 pixelSize =
                    1.0 / _ScaledScreenParams.xy;

                float2 p = input.positionCS.xy;

                float3 source = SAMPLE_TEXTURE2D_X(
                    _BlitTexture,
                    sampler_LinearClamp,
                    uv
                ).rgb;

                float luminance = dot(
                    source,
                    float3(0.2126, 0.7152, 0.0722)
                );

                luminance = saturate(
                    (luminance - 0.5) * _Contrast + 0.5
                );

                float outline =
                    GetOutline(screenUV, pixelSize, p);

                float hatch =
                    GetHatching(p, luminance);

                // Inspect individual shader components.
                if (_DebugMode > 0.5 && _DebugMode < 1.5)
                    return half4((1.0 - outline).xxx, 1);

                if (_DebugMode > 1.5 && _DebugMode < 2.5)
                    return half4((1.0 - hatch).xxx, 1);

                if (_DebugMode > 2.5)
                    return half4(luminance.xxx, 1);

                // Paper with some retained scene shading.
                float3 paper = _PaperColor.rgb;

                float3 baseColor = lerp(
                    paper,
                    _InkColor.rgb,
                    (1.0 - luminance) * _ToneStrength
                );

                baseColor = lerp(
                    baseColor,
                    source * paper,
                    _ColorRetention
                );

                // Combine pencil marks and outlines.
                float marks = 1.0 -
                    (1.0 - outline * _OutlineStrength) *
                    (1.0 - hatch * _HatchStrength);

                float3 sketch = lerp(
                    baseColor,
                    _InkColor.rgb,
                    saturate(marks)
                );

                // Fine and coarse paper texture.
                float grain =
                    (Hash(floor(p)) - 0.5) * 0.7 +
                    (Noise(p * 0.2) - 0.5) * 0.3;

                sketch += grain * _PaperGrain;

                float3 result = lerp(
                    source,
                    saturate(sketch),
                    _Intensity
                );

                return half4(result, 1.0);
            }

            ENDHLSL
        }
    }

    Fallback Off
}
