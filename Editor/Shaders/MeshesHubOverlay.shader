// Draws the selected and hovered faces over the mesh. The depth offset is what keeps
// the highlight from fighting with the faces it is sitting exactly on top of.
//
// The depth test is left open for the material to set, because X-Ray mode turns it off:
// there the whole point is that a face buried inside the mesh still shows, and a highlight
// that is occluded by the very surface hiding the face would say nothing at all.
Shader "Hidden/MeshesHub/Overlay"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.6, 0.15, 0.55)
        _ZTest ("ZTest", Float) = 4
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest [_ZTest]
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Color;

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
                return _Color;
            }
            ENDCG
        }
    }

    Fallback Off
}
