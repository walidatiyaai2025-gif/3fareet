Shader "Afareet/NeonNightSkyline"
{
    // City-light horizon dome: blue haze, warm sodium core band,
    // procedural distant window sparkle. One draw call, depth-write
    // off, drawn before geometry so facades overdraw it.
    Properties
    {
        _GlowIntensity ("Glow Intensity", Float) = 0.85
        _FogColor ("Fog / Haze Colour", Color) = (0.09,0.11,0.26,1)
    }
    SubShader
    {
        Tags { "RenderType"="Background" "Queue"="Background" }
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
            float _GlowIntensity;
            fixed4 _FogColor;
            float _NeonNightSkylineGlow;
            float _NeonNightHorizonWarmth;
            float hash21(float2 p)
            {
                p = frac(p * float2(234.34, 435.345));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float h = i.uv.y; // 0 horizon .. 1 zenith of the band
                float glow = max(_GlowIntensity, _NeonNightSkylineGlow);
                // Sodium core at the horizon cooling to blue haze above.
                fixed3 horizon = fixed3(0.42, 0.26, 0.18) *
                    max(_NeonNightHorizonWarmth, 0.35);
                fixed3 mid = _FogColor.rgb * 1.6;
                fixed3 top = fixed3(0.02, 0.10, 0.14);
                fixed3 col = lerp(horizon, mid, smoothstep(0.0, 0.28, h));
                col = lerp(col, top, smoothstep(0.25, 0.85, h));
                // Distant lit windows: sparse warm/cyan sparkle low down.
                float2 grid = float2(i.uv.x * 720.0, h * 46.0);
                float cell = hash21(floor(grid));
                float2 f = frac(grid);
                float windowMask = step(0.93, cell) *
                    step(0.25, f.x) * step(f.x, 0.75) *
                    step(0.3, f.y) * step(f.y, 0.8) *
                    smoothstep(0.30, 0.05, h);
                fixed3 windowCol = lerp(fixed3(1.0,0.75,0.4),
                                        fixed3(0.4,0.85,1.0), step(0.97, cell));
                col += windowCol * windowMask * 0.8;
                // Neon district tint patches along the horizon.
                float district = hash21(float2(floor(i.uv.x * 36.0), 7.0));
                fixed3 tint = lerp(fixed3(0.9,0.15,0.5), fixed3(0.1,0.8,1.0),
                                   step(0.5, district));
                col += tint * smoothstep(0.16, 0.0, h) *
                       smoothstep(0.75, 0.95, district) * 0.35;
                return fixed4(col * glow, 1.0);
            }
            ENDCG
        }
    }
}
