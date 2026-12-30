Shader "Afareet/AdvancedPost"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _BloomTex ("Bloom", 2D) = "black" {}
        _LutTex ("LUT 1024x32", 2D) = "black" {}
        _Threshold ("Bloom Threshold", Float) = 0.72
        _SoftKnee ("Bloom Soft Knee", Float) = 0.4
        _BlurDir ("Blur Direction", Vector) = (1,0,0,0)
        _BloomIntensity ("Bloom Intensity", Float) = 0.85
        _Exposure ("Exposure", Float) = 1.06
        _Saturation ("Saturation", Float) = 1.16
        _Contrast ("Contrast", Float) = 1.09
        _Tint ("Tint", Color) = (1,1,1,1)
        _Grain ("Film Grain", Float) = 0.025
        _TimeSeed ("Time Seed", Float) = 0
    }
    SubShader
    {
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

        // Pass 0: emissive bright-pass, soft knee (neon/headlight bloom).
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float _Threshold;
            float _SoftKnee;
            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 c = tex2D(_MainTex, i.uv).rgb;
                float lum = max(c.r, max(c.g, c.b));
                float knee = _Threshold * _SoftKnee + 0.0001;
                float soft = clamp(lum - _Threshold + knee, 0.0, 2.0 * knee);
                soft = soft * soft / (4.0 * knee + 0.0001);
                float contribution = max(soft, lum - _Threshold) / max(lum, 0.0001);
                return fixed4(c * saturate(contribution), 1.0);
            }
            ENDCG
        }

        // Pass 1: separable 9-tap gaussian blur (mip pyramid steps).
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 _BlurDir;
            fixed4 frag(v2f i) : SV_Target
            {
                float2 step = _BlurDir.xy * _MainTex_TexelSize.xy;
                fixed3 c = tex2D(_MainTex, i.uv).rgb * 0.227;
                c += tex2D(_MainTex, i.uv + step * 1.0).rgb * 0.194;
                c += tex2D(_MainTex, i.uv - step * 1.0).rgb * 0.194;
                c += tex2D(_MainTex, i.uv + step * 2.0).rgb * 0.121;
                c += tex2D(_MainTex, i.uv - step * 2.0).rgb * 0.121;
                c += tex2D(_MainTex, i.uv + step * 3.0).rgb * 0.054;
                c += tex2D(_MainTex, i.uv - step * 3.0).rgb * 0.054;
                c += tex2D(_MainTex, i.uv + step * 4.0).rgb * 0.016;
                c += tex2D(_MainTex, i.uv - step * 4.0).rgb * 0.016;
                return fixed4(c, 1.0);
            }
            ENDCG
        }

        // Pass 2: composite bloom + ACES + LUT grade + grain.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            sampler2D _BloomTex;
            sampler2D _LutTex;
            float _BloomIntensity;
            float _Exposure;
            float _Saturation;
            float _Contrast;
            fixed4 _Tint;
            float _Grain;
            float _TimeSeed;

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
            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 c = tex2D(_MainTex, i.uv).rgb;
                c += tex2D(_BloomTex, i.uv).rgb * _BloomIntensity;
                c *= _Exposure * _Tint.rgb;
                c = AcesFilm(c);
                float lum = dot(c, float3(0.299, 0.587, 0.114));
                c = lerp(lum.xxx, c, _Saturation);
                c = saturate((c - 0.5) * _Contrast + 0.5);
                c = ApplyLut(c);
                c += (Hash(i.uv * 913.7 + _TimeSeed) - 0.5) * _Grain;
                return fixed4(saturate(c), 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
