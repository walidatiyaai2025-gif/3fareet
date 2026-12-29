Shader "Afareet/PostFx"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _BloomTex ("Bloom", 2D) = "black" {}
        _Threshold ("Bloom Threshold", Float) = 0.7
        _SoftKnee ("Bloom Soft Knee", Float) = 0.35
        _BlurDir ("Blur Direction", Vector) = (1, 0, 0, 0)
        _BloomIntensity ("Bloom Intensity", Float) = 0.9
        _BloomTint ("Bloom Tint", Color) = (1, 1, 1, 1)
        _Exposure ("Exposure", Float) = 1.04
        _Saturation ("Saturation", Float) = 1.14
        _Contrast ("Contrast", Float) = 1.08
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _ShadowTint ("Shadow Tint", Color) = (0, 0, 0, 1)
        _HighlightTint ("Highlight Tint", Color) = (1, 1, 1, 1)
        _Vignette ("Vignette (intensity, smoothness)", Vector) = (0.36, 0.54, 0, 0)
        _ChromaticAberration ("Chromatic Aberration", Float) = 0
        _SpeedLines ("Speed Lines", Float) = 0
        _RadialBlur ("Radial Blur (nitro, tier-scaled)", Range(0,1)) = 0
        _SpeedLineColor ("Speed Line Color", Color) = (0.65, 0.85, 1, 1)
        _Grain ("Film Grain", Float) = 0
        _Flash ("Edge Flash (rgb, amount)", Color) = (0, 0, 0, 0)
        _Aspect ("Aspect", Float) = 1.777
        _LutTex ("LUT 1024x32", 2D) = "black" {}
        _LutAmount ("LUT Amount", Range(0,1)) = 0
        _AcesAmount ("ACES Amount", Range(0,1)) = 0
    }
    SubShader
    {
        // LOD 100 on purpose: the Low quality profile caps Shader.maximumLOD
        // at 150, and this chain must survive on every tier (quality scaling
        // happens through render-target size / pass count in C#, not LOD).
        LOD 100
        Cull Off ZWrite Off ZTest Always

        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        float4 _MainTex_TexelSize;
        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
        v2f vert(appdata_img v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = v.texcoord;
            #if UNITY_UV_STARTS_AT_TOP
            if (_MainTex_TexelSize.y < 0) o.uv.y = 1 - o.uv.y;
            #endif
            return o;
        }
        ENDCG

        // Pass 0: bright-pass with soft knee + 4-tap box downsample.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float _Threshold;
            float _SoftKnee;
            fixed4 frag(v2f i) : SV_Target
            {
                float2 t = _MainTex_TexelSize.xy;
                float3 c = tex2D(_MainTex, i.uv + t * float2(-1, -1)).rgb
                         + tex2D(_MainTex, i.uv + t * float2( 1, -1)).rgb
                         + tex2D(_MainTex, i.uv + t * float2(-1,  1)).rgb
                         + tex2D(_MainTex, i.uv + t * float2( 1,  1)).rgb;
                c *= 0.25;
                float luma = max(c.r, max(c.g, c.b));
                float knee = _Threshold * _SoftKnee;
                float soft = clamp(luma - _Threshold + knee, 0.0, 2.0 * knee);
                soft = soft * soft / (4.0 * knee + 0.00001);
                float contribution = max(soft, luma - _Threshold) / max(luma, 0.00001);
                return fixed4(c * contribution, 1);
            }
            ENDCG
        }

        // Pass 1: separable 9-tap gaussian blur; _BlurDir picks the axis and
        // the spread (texel units of the SOURCE texture).
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 _BlurDir;
            fixed4 frag(v2f i) : SV_Target
            {
                float2 step = _MainTex_TexelSize.xy * _BlurDir.xy;
                float3 c = tex2D(_MainTex, i.uv).rgb * 0.227027;
                c += tex2D(_MainTex, i.uv + step * 1.3846).rgb * 0.3162162;
                c += tex2D(_MainTex, i.uv - step * 1.3846).rgb * 0.3162162;
                c += tex2D(_MainTex, i.uv + step * 3.2308).rgb * 0.0702703;
                c += tex2D(_MainTex, i.uv - step * 3.2308).rgb * 0.0702703;
                return fixed4(c, 1);
            }
            ENDCG
        }

        // Pass 2: composite — bloom, split-tone grade, ACES tonemap +
        // procedural LUT (folded in from the advanced-graphics stack;
        // this shader/pass is the single post owner), vignette,
        // chromatic aberration, procedural speed lines, edge flash, grain.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            sampler2D _BloomTex;
            float _BloomIntensity;
            fixed4 _BloomTint;
            float _Exposure;
            float _Saturation;
            float _Contrast;
            fixed4 _Tint;
            fixed4 _ShadowTint;
            fixed4 _HighlightTint;
            float4 _Vignette;
            float _ChromaticAberration;
            float _SpeedLines;
            float _RadialBlur;
            fixed4 _SpeedLineColor;
            float _Grain;
            fixed4 _Flash;
            float _Aspect;
            sampler2D _LutTex;
            float _LutAmount;
            float _AcesAmount;

            float3 AcesFilm(float3 x)
            {
                return saturate((x * (2.51 * x + 0.03)) /
                                (x * (2.43 * x + 0.59) + 0.14));
            }

            float3 ApplyLut(float3 c)
            {
                c = saturate(c);
                float blue = c.b * 31.0;
                float b0 = floor(blue);
                float b1 = min(b0 + 1.0, 31.0);
                float2 uv0 = float2((b0 * 32.0 + c.r * 31.0 + 0.5) / 1024.0,
                                    (c.g * 31.0 + 0.5) / 32.0);
                float2 uv1 = float2((b1 * 32.0 + c.r * 31.0 + 0.5) / 1024.0,
                                    (c.g * 31.0 + 0.5) / 32.0);
                return lerp(tex2D(_LutTex, uv0).rgb,
                            tex2D(_LutTex, uv1).rgb, frac(blue));
            }

            float hash12(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // Scene sample with optional CA fringe (nitro/impact only,
            // amount resolved in C#; 0 = clean single tap).
            float3 SampleScene(float2 uv, float2 centered, float dist)
            {
                if (_ChromaticAberration > 0.0001)
                {
                    float2 offset = centered * _ChromaticAberration * dist;
                    return float3(tex2D(_MainTex, uv + offset).r,
                                  tex2D(_MainTex, uv).g,
                                  tex2D(_MainTex, uv - offset).b);
                }
                return tex2D(_MainTex, uv).rgb;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 centered = i.uv - 0.5;
                float2 radial = float2(centered.x * _Aspect, centered.y);
                float dist = length(radial) * 1.4142;

                float3 color = SampleScene(i.uv, centered, dist);
                // Radial (motion) blur at nitro (NFS §4/§10): 3 extra
                // taps toward frame centre, periphery-weighted so the
                // car/road centre stays sharp. Strength is tier-scaled
                // and reduced-motion-gated in C# (Low = 0 = no taps).
                if (_RadialBlur > 0.001)
                {
                    float mask = smoothstep(0.25, 1.0, dist);
                    float2 step = -centered * _RadialBlur * 0.045 * mask;
                    color = color * 0.4
                        + SampleScene(i.uv + step, centered, dist) * 0.3
                        + SampleScene(i.uv + step * 2.0, centered, dist) * 0.2
                        + SampleScene(i.uv + step * 3.0, centered, dist) * 0.1;
                }

                color += tex2D(_BloomTex, i.uv).rgb * _BloomTint.rgb * _BloomIntensity;

                // Grade: exposure -> split tone -> contrast -> saturation.
                color *= _Exposure * _Tint.rgb;
                float luma = dot(color, float3(0.2126, 0.7152, 0.0722));
                color += _ShadowTint.rgb * (1.0 - saturate(luma)) * 0.35;
                color *= lerp(float3(1, 1, 1), _HighlightTint.rgb, saturate(luma));
                color = (color - 0.5) * _Contrast + 0.5;
                luma = dot(color, float3(0.2126, 0.7152, 0.0722));
                color = lerp(luma.xxx, color, _Saturation);

                // Advanced grade fold-in: ACES filmic roll-off for HDR
                // emissives, then the procedural LUT. Amounts are
                // tier-scaled in C# (Low blends less); at 0 the composite
                // is exactly the pre-merge grade.
                if (_AcesAmount > 0.001)
                    color = lerp(color, AcesFilm(max(color, 0.0)), _AcesAmount);
                if (_LutAmount > 0.001)
                    color = lerp(color, ApplyLut(color), _LutAmount);

                // Speed lines: angular streak cells rushing outward, masked
                // to the periphery so the car and road centre stay clean.
                if (_SpeedLines > 0.001)
                {
                    float angle = atan2(radial.y, radial.x);
                    float cells = 90.0;
                    float cell = floor((angle / 6.28318 + 0.5) * cells);
                    float cellHash = hash12(float2(cell, 7.0));
                    float dash = frac(dist * 1.6 - _Time.y * (2.2 + cellHash * 1.6) + cellHash * 9.0);
                    float streak = smoothstep(0.0, 0.25, dash) * smoothstep(0.85, 0.45, dash);
                    float mask = smoothstep(0.42, 0.95, dist) * step(0.45, cellHash);
                    color += _SpeedLineColor.rgb * streak * mask * _SpeedLines * 0.35;
                }

                // Vignette.
                float vignette = smoothstep(1.25, _Vignette.y, dist * _Vignette.x * 2.2);
                color *= lerp(1.0, vignette, saturate(_Vignette.x + 0.35));

                // Impact / near-miss edge flash.
                color += _Flash.rgb * _Flash.a * smoothstep(0.35, 1.05, dist);

                if (_Grain > 0.0001)
                {
                    float grain = hash12(i.uv * _ScreenParams.xy + frac(_Time.y) * 371.0) - 0.5;
                    color += grain * _Grain;
                }

                return fixed4(color, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
