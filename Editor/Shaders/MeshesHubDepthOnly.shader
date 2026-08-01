// Fills the depth buffer with the mesh before anything is drawn into colour.
//
// Materials dropped into Preview Look are often transparent, and a transparent material
// writes no depth. Without this the highlight on a face pointing away from the camera is
// never occluded by the face in front of it, so it bleeds through and reads as the wrong
// faces being selected. Queued ahead of Geometry so it always lands first.
Shader "Hidden/MeshesHub/DepthOnly"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry-100" }

        Pass
        {
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                return 0;
            }
            ENDCG
        }
    }

    Fallback Off
}
