Shader "Afareet/CarPresentationGlow"
{
    // Additive textured glow for underglow pools, lamp/brake halos and
    // exhaust flame cones. _MainTex is always the soft radial sprite
    // (bound by CarPaintMaterialFactory.AdditiveGlow) and the fragment
    // also applies a radial UV falloff, so no quad/cone can ever render
    // as an untextured grey square even if the texture fails to bind.
    Properties
    {
        _MainTex ("Soft Sprite", 2D) = "white" {}
        _Color ("Glow Colour (HDR via intensity)", Color) = (1,1,1,1)
        _Softness ("Radial Softness", Range(0.5,4)) = 1.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+100" "IgnoreProjector"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            fixed4 _Color;
            half _Softness;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                float2 c = i.uv - 0.5;
                // Elliptical falloff suits the stretched underglow pool and
                // the flame cone (v along length) alike.
                float radial = saturate(1.0 - length(c) * 2.0);
                float falloff = pow(radial, _Softness);
                fixed3 col = _Color.rgb * tex.rgb * falloff;
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
}
