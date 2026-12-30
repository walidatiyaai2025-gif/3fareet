Shader "Afareet/NeonNightStreak"
{
    // Additive soft light streak quad (NeonLightStreaks pool).
    Properties
    {
        _Color ("Colour (alpha = intensity)", Color) = (1,0.8,0.5,0.5)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+20" }
        Blend One One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            fixed4 _Color;
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 c = i.uv - 0.5;
                // Long horizontal falloff, tight vertical core.
                float falloff = exp(-c.x * c.x * 7.0) * exp(-c.y * c.y * 38.0);
                float core = exp(-c.x * c.x * 22.0) * exp(-c.y * c.y * 90.0);
                fixed3 col = (_Color.rgb * falloff + fixed3(1,1,1) * core * 0.35)
                             * _Color.a;
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
}
