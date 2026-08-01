// The see-through surface for X-Ray mode. Every layer of the mesh adds a little light
// rather than hiding what is behind it, so a shape buried inside another one can be made
// out, and the selection drawn on top of this is visible wherever it actually is.
//
// Brighter where the surface turns away from the camera, which is what gives a silhouette
// its edge and keeps a flat wall from reading as a solid slab of grey. Queued ahead of the
// overlays so the highlight always lands on top of it rather than being sorted against it.
Shader "Hidden/MeshesHub/XRay"
{
    Properties
    {
        _Color ("Color", Color) = (0.62, 0.68, 0.78, 1)
        _Strength ("Strength", Float) = 0.15
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-100" }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Color;
            float _Strength;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.worldNormal);
                float3 toEye = normalize(_WorldSpaceCameraPos - i.worldPos);

                // Facing the camera dead on contributes almost nothing, edges contribute
                // most. Without this every layer washes out into the same flat haze.
                float rim = pow(1.0 - saturate(abs(dot(n, toEye))), 2.0);
                float amount = _Strength * (0.35 + 1.65 * rim);

                // Not premultiplied: the blend is SrcAlpha One, so it applies the amount
                // itself. Handing it a colour already scaled by that amount would square
                // it and leave the mesh all but invisible.
                return float4(_Color.rgb, amount);
            }
            ENDCG
        }
    }

    Fallback Off
}
