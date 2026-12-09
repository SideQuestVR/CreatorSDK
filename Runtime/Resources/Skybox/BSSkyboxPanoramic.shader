// The sky a page sets with the Skybox setting (BSSkybox): one equirectangular (360 x 180) image around
// the world. In Resources so it is always in the build and Shader.Find reaches it.
Shader "Banter/SkyboxPanoramic"
{
    Properties
    {
        _MainTex ("Panorama (equirectangular)", 2D) = "grey" {}
        _Exposure ("Exposure", Range(0, 8)) = 1
        _Rotation ("Rotation", Range(0, 360)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            half _Exposure;
            float _Rotation;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                // Turned about Y by _Rotation, as Skybox/Panoramic does.
                float a = radians(_Rotation);
                float s = sin(a), c = cos(a);
                o.dir = float3(c * v.vertex.x - s * v.vertex.z, v.vertex.y, s * v.vertex.x + c * v.vertex.z);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // Skybox/Panoramic's own mapping (ToRadialCoords), so images look as they do there.
                float3 n = normalize(i.dir);
                float latitude = acos(clamp(n.y, -1, 1));
                float longitude = atan2(n.z, n.x);
                float2 uv = float2(0.5, 1.0) - float2(longitude, latitude) * float2(0.5 / UNITY_PI, 1.0 / UNITY_PI);
                // Level 0 on purpose: the wrap in longitude would make mip selection pick a tiny level
                // along that seam and draw a line down the sky.
                fixed4 colour = tex2Dlod(_MainTex, float4(uv, 0, 0));
                return fixed4(colour.rgb * _Exposure, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
