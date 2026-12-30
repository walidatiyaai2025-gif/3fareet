Shader "Afareet/CarPresentationSpeedLines"
{
    // Procedural radial speed streaks on a camera-parented quad.
    // Streaks live near the screen edges (centre stays clear for the
    // road), scroll outward with _Scroll, overall alpha from policy
    // (tier + reduced-motion gated in CarPresentationPolicy).
    Properties
    {
        _Alpha ("Alpha", Range(0,1)) = 0
        _Scroll ("Scroll Speed", Float) = 1
        _Color ("Streak Colour", Color) = (0.8,0.9,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+200" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            ZTest Always
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            half _Alpha, _Scroll;
            fixed4 _Color;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }
            half hash1(half n) { return frac(sin(n) * 43758.5453); }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 c = i.uv - 0.5;
                c.x *= 1.6; // widen so streaks favour left/right edges
                float r = length(c) * 2.0;
                float angle = atan2(c.y, c.x);
                // Angular cells = individual streaks, each with its own
                // phase/speed so they do not pulse in lockstep.
                float cell = floor((angle / 6.28318 + 0.5) * 90.0);
                float cellRand = hash1(cell);
                float radialScroll = frac(r * 1.4 - _Time.y * _Scroll * (0.7 + cellRand));
                float streak = smoothstep(0.0, 0.25, radialScroll) *
                               smoothstep(1.0, 0.55, radialScroll);
                // Wide clear centre: streaks hug the extreme edges only,
                // so HUD corners and the road ahead stay readable.
                float edgeMask = smoothstep(0.62, 1.15, r);
                float a = streak * edgeMask * _Alpha * (0.25 + 0.5 * cellRand);
                return fixed4(_Color.rgb, a);
            }
            ENDCG
        }
    }
}
