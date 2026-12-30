Shader "Afareet/GradePerfGrade"
{
    // Drop-in replacement composite for the SINGLE post owner
    // (AfareetPostFxPass). Same pass indices and uniform names as
    // Afareet/PostFx, plus _ShadowLift/_BlackPoint/_SplitTone/
    // _AcesExposure/_AcesKnee. The owner loads ONE of the two shaders;
    // never run both chains (see Scripts/Rendering/GradePerf/
    // MERGE_NOTES.md). Grade math mirrors NightGradePolicy.GradeRgb.
    // Original grade only; no third-party assets or branding.
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _BloomTex ("Bloom", 2D) = "black" {}
        _Threshold ("Bloom Threshold", Float) = 0.68
        _SoftKnee ("Bloom Soft Knee", Float) = 0.35
        _BlurDir ("Blur Direction", Vector) = (1.6, 0, 0, 0)
        _BloomIntensity ("Bloom Intensity", Float) = 0.92
        _BloomTint ("Bloom Tint", Color) = (1, 1, 1, 1)
        _Exposure ("Exposure", Float) = 1.09
        _Saturation ("Saturation", Float) = 1.18
        _Contrast ("Contrast", Float) = 1.08
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _ShadowTint ("Shadow Tint (teal)", Color) = (0.008, 0.048, 0.078, 1)
        _HighlightTint ("Highlight Tint (orange)", Color) = (1.10, 0.98, 0.86, 1)
        _ShadowLift ("Shadow Lift", Float) = 0.042
        _BlackPoint ("Black Point", Float) = 0.015
        _SplitTone ("Split Tone Strength", Float) = 0.6
        _Vignette ("Vignette (intensity, smoothness)", Vector) = (0.34, 0.58, 0, 0)
        _ChromaticAberration ("Chromatic Aberration", Float) = 0
        _SpeedLines ("Speed Lines", Float) = 0
        _SpeedLineColor ("Speed Line Color", Color) = (0.65, 0.85, 1, 1)
        _Grain ("Film Grain", Float) = 0
        _Flash ("Edge Flash (rgb, amount)", Color) = (0, 0, 0, 0)
        _Aspect ("Aspect", Float) = 1.777
        _LutTex ("LUT 1024x32", 2D) = "black" {}
        _LutAmount ("LUT Amount", Range(0,1)) = 0.82
        _AcesAmount ("ACES Shoulder Amount", Range(0,1)) = 0.8
        _AcesExposure ("ACES Exposure", Float) = 1.25
        _AcesKnee ("ACES Knee", Float) = 0.55
    }
    SubShader
    {
        // LOD 100: must survive the Low profile's Shader.maximumLOD cap;
        // tier scaling happens through RT size / pass count in C#.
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

        // Pass 0: bright-pass with soft knee + 4-tap box downsample
        // (identical contract to Afareet/PostFx pass 0).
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

        // Pass 1: separable 9-tap gaussian blur (identical contract to
        // Afareet/PostFx pass 1; _BlurDir carries axis + step scale,
        // Ultra widens the step instead of adding iterations).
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

        // Pass 2: composite. Order mirrors NightGradePolicy.GradeRgb:
        // bloom add -> exposure -> shadow lift/black point -> split
        // tone -> contrast about night pivot 0.42 -> saturation ->
        // ACES shoulder (identity below knee) -> LUT -> speed lines ->
        // vignette -> flash -> grain.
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
            float _ShadowLift;
            float _BlackPoint;
            float _SplitTone;
            float4 _Vignette;
            float _ChromaticAberration;
            float _SpeedLines;
            fixed4 _SpeedLineColor;
            float _Grain;
            fixed4 _Flash;
            float _Aspect;
            sampler2D _LutTex;
            float _LutAmount;
            float _AcesAmount;
            float _AcesExposure;
            float _AcesKnee;

            float AcesFilm(float x)
            {
                return saturate((x * (2.51 * x + 0.03)) /
                                (x * (2.43 * x + 0.59) + 0.14));
            }

            // Shoulder-only ACES: midtones untouched (full-frame ACES in
            // gamma space lifts them toward grey = washed), highlights
            // roll off filmically, 1.0 stays 1.0.
            float3 AcesShoulder(float3 c)
            {
                float norm = AcesFilm(_AcesExposure);
                float3 filmic = float3(
                    AcesFilm(max(c.r, 0.0) * _AcesExposure),
                    AcesFilm(max(c.g, 0.0) * _AcesExposure),
                    AcesFilm(max(c.b, 0.0) * _AcesExposure)) / max(norm, 0.0001);
                float3 t = smoothstep(_AcesKnee, 1.0, c) * _AcesAmount;
                return lerp(c, filmic, t);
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

            fixed4 frag(v2f i) : SV_Target
            {
                float2 centered = i.uv - 0.5;
                float2 radial = float2(centered.x * _Aspect, centered.y);
                float dist = length(radial) * 1.4142;

                float3 color;
                if (_ChromaticAberration > 0.0001)
                {
                    float2 offset = centered * _ChromaticAberration * dist;
                    color.r = tex2D(_MainTex, i.uv + offset).r;
                    color.g = tex2D(_MainTex, i.uv).g;
                    color.b = tex2D(_MainTex, i.uv - offset).b;
                }
                else
                {
                    color = tex2D(_MainTex, i.uv).rgb;
                }

                color += tex2D(_BloomTex, i.uv).rgb * _BloomTint.rgb * _BloomIntensity;

                // Exposure, then open the shadows without greying them:
                // lift fades with brightness, black point re-anchors.
                color *= _Exposure * _Tint.rgb;
                color += _ShadowLift * (1.0 - saturate(color));
                color = (color - _BlackPoint) / (1.0 - _BlackPoint);

                // Split tone: teal shadows, orange highlights, both
                // luma-squared so midtones stay clean.
                float luma = dot(color, float3(0.2126, 0.7152, 0.0722));
                float shadowW = 1.0 - saturate(luma);
                shadowW *= shadowW * _SplitTone;
                float highlightW = saturate(luma);
                highlightW *= highlightW * _SplitTone;
                color += _ShadowTint.rgb * shadowW;
                color *= lerp(float3(1, 1, 1), _HighlightTint.rgb, highlightW);

                // Contrast about a night pivot (0.42 < 0.5): the slope
                // bites highlights/mids, not the shadow floor.
                color = (color - 0.42) * _Contrast + 0.42;
                luma = dot(color, float3(0.2126, 0.7152, 0.0722));
                color = lerp(luma.xxx, color, _Saturation);

                if (_AcesAmount > 0.001)
                    color = AcesShoulder(color);
                if (_LutAmount > 0.001)
                    color = lerp(color, ApplyLut(color), _LutAmount);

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

                // Vignette: gentler falloff than Afareet/PostFx so
                // corners darken for focus without crushing to black.
                float vignette = smoothstep(1.35, _Vignette.y, dist * _Vignette.x * 2.0);
                color *= lerp(1.0, vignette, saturate(_Vignette.x + 0.30));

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
