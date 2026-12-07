Shader "Hidden/BS/Portal Distance Fog"
{
    Properties { _MainTex ("Scene color", 2D) = "black" {} }
    SubShader
    {
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment Fragment
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            UNITY_DECLARE_DEPTH_TEXTURE(_PortalFogDepth);
            float4x4 _PortalInvProjection;
            float4 _PortalFogSettings;
            half4 _PortalFogColor;

            half4 Fragment(v2f_img input) : SV_Target
            {
                half4 color = tex2D(_MainTex, input.uv);
                float depth = SAMPLE_DEPTH_TEXTURE(_PortalFogDepth, input.uv);
                #if UNITY_REVERSED_Z
                    if (depth <= 0.000001) return color;
                #else
                    if (depth >= 0.999999) return color;
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif
                float2 clipXY = input.uv * 2 - 1;
                #if UNITY_UV_STARTS_AT_TOP
                    clipXY.y = -clipXY.y;
                #endif
                float4 eye = mul(_PortalInvProjection, float4(clipXY, depth, 1));
                if (abs(eye.w) < .000001) return color;
                float distance = max(-eye.z / eye.w - _PortalFogSettings.x, 0);
                float densityDistance = _PortalFogSettings.w * distance;
                float visibility = _PortalFogSettings.y < 0
                    ? (_PortalFogSettings.y < -1 ? exp(-densityDistance * densityDistance) : exp(-densityDistance))
                    : saturate((_PortalFogSettings.z - distance) / max(_PortalFogSettings.z - _PortalFogSettings.y, .0001));
                color.rgb = lerp(_PortalFogColor.rgb, color.rgb, visibility);
                return color;
            }
            ENDCG
        }
    }
}
