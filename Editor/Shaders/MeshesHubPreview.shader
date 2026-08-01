// Shading for the workbench viewport when no material has been put on a submesh.
// Deliberately lights itself from two fixed directions rather than from scene lights,
// so it looks the same whichever render pipeline the project is on.
Shader "Hidden/MeshesHub/Preview"
{
    Properties
    {
        _Color ("Color", Color) = (0.78, 0.78, 0.82, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }

        Pass
        {
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Color;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.worldNormal);
                float key = saturate(dot(n, normalize(float3(0.4, 0.7, -0.6))));
                float fill = saturate(dot(n, normalize(float3(-0.6, 0.1, 0.5))));
                float shade = 0.22 + 0.62 * key + 0.22 * fill;
                return float4(_Color.rgb * shade, 1.0);
            }
            ENDCG
        }
    }

    Fallback Off
}
