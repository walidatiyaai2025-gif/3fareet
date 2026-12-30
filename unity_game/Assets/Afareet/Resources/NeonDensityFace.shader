Shader "Afareet/NeonDensityFace"
{
    // Original procedural billboard/shop face: vertex colour is the brand
    // colour, world-space diagonal bands + a soft top glow give the lit
    // printed-vinyl read without any texture or UVs (merged batch has
    // none). Unlit + fog so it pops like a backlit sign at night.
    Properties
    {
        _Intensity ("Intensity", Float) = 1.15
    }
    SubShader
    {
        LOD 100
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float3 worldPos : TEXCOORD0;
                UNITY_FOG_COORDS(1)
            };
            float _Intensity;
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float band = sin((i.worldPos.x + i.worldPos.y * 1.7) * 0.55) * 0.5 + 0.5;
                float sheen = 0.72 + band * 0.38;
                float topGlow = saturate(i.worldPos.y * 0.045);
                fixed3 col = i.color.rgb * sheen * _Intensity
                           + i.color.rgb * topGlow * 0.25;
                // Dark printed base so neon strokes on top stay readable.
                col = lerp(fixed3(0.03, 0.04, 0.08), col, 0.55);
                fixed4 result = fixed4(col, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, result);
                return result;
            }
            ENDCG
        }
    }
    FallBack Off
}
