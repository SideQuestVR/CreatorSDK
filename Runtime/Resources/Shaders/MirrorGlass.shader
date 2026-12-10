Shader "BS/Mirror Glass"
{
    Properties
    {
        [HDR] _RimColor ("LED Rim", Color) = (0.57, 0.88, 1, 1)
        [HideInInspector] _MirrorOpen ("Reflection Reveal", Range(0, 1)) = 0
        [HideInInspector] _SeeThrough ("See Through", Float) = 0
        [HideInInspector] _SrcBlend ("Source Blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination Blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth Write", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            Name "MirrorGlass"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(EyeTexL);
            SAMPLER(samplerEyeTexL);
            TEXTURE2D(EyeTexR);
            SAMPLER(samplerEyeTexR);

            CBUFFER_START(UnityPerMaterial)
                half4 _RimColor;
                float _MirrorOpen;
                float _SeeThrough;
            CBUFFER_END

            float4x4 EyeViewMatrixL;
            float4x4 EyeViewMatrixR;
            float4x4 EyeProjMatrixL;
            float4x4 EyeProjMatrixR;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 reflectionCS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                float4 world = float4(TransformObjectToWorld(input.positionOS), 1);
                output.reflectionCS = unity_StereoEyeIndex == 0
                    ? mul(EyeProjMatrixL, mul(EyeViewMatrixL, world))
                    : mul(EyeProjMatrixR, mul(EyeViewMatrixR, world));
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                const float radius = .08;
                float2 corner = abs(input.uv - .5) - (.5 - radius);
                float edge = radius - length(max(corner, 0)) - min(max(corner.x, corner.y), 0);
                float aa = max(fwidth(edge), .0005);
                half glassMask = smoothstep(.028 - aa, .028 + aa, edge);
                half led = 1 - smoothstep(.003, .003 + aa, abs(edge - .014));
                half glow = exp2(-abs(edge - .014) * 260);

                half3 rim = lerp(half3(.021, .028, .036), half3(.068, .088, .102), smoothstep(0, .012, edge));
                rim += _RimColor.rgb * (led * lerp(.40, 1.0, _MirrorOpen) + glow * .055);

                half sweep = smoothstep(0, .24, _MirrorOpen * 1.24 - abs(input.uv.y * 2 - 1));
                half reveal = _MirrorOpen * sweep;
                half3 glass = lerp(half3(.018, .027, .039), half3(.043, .061, .080), input.uv.y);
                half glassAlpha = lerp(1, .24, _SeeThrough);
                if (reveal > 0 && glassMask > 0 && input.reflectionCS.w > 0)
                {
                    float2 uv = saturate(input.reflectionCS.xy / input.reflectionCS.w * .5 + .5);
                    half4 reflection = unity_StereoEyeIndex == 0
                        ? SAMPLE_TEXTURE2D(EyeTexL, samplerEyeTexL, uv)
                        : SAMPLE_TEXTURE2D(EyeTexR, samplerEyeTexR, uv);
                    glass = lerp(glass, reflection.rgb, reveal);
                    glassAlpha = lerp(glassAlpha, lerp(1, reflection.a, _SeeThrough), reveal);
                }
                return half4(lerp(rim, glass, glassMask), lerp(1, glassAlpha, glassMask));
            }
            ENDHLSL
        }
    }
}
