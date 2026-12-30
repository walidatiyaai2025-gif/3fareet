Shader "Afareet/NeonNightWetAsphalt"
{
    // Wet neon-street asphalt: darkened albedo, puddle mask, fresnel
    // planar reflection with anisotropic vertical smear (lamp/sign
    // streaks in the road), saturated fake-env fallback on Low tier
    // (no planar camera). Reads the globals PlanarReflectionPass and
    // NeonNightBootstrap already publish; original procedural look.
    Properties
    {
        _Color ("Asphalt Tint", Color) = (0.10,0.11,0.15,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _Wetness ("Wetness (material floor)", Range(0,1)) = 0.85
        _Smoothness ("Smoothness", Range(0,1)) = 0.9
        _ReflectionStrength ("Reflection Strength", Range(0,1)) = 0.9
        _PuddleScale ("Puddle Noise Scale", Float) = 0.08
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float4 reflClip : TEXCOORD3;
                LIGHTING_COORDS(4,5)
                UNITY_FOG_COORDS(6)
            };

            fixed4 _Color;
            sampler2D _MainTex; float4 _MainTex_ST;
            sampler2D _BumpMap;
            half _Wetness; half _Smoothness; half _ReflectionStrength;
            float _PuddleScale;
            sampler2D _AfareetPlanarReflection;
            float4x4 _AfareetReflectionMatrix;
            float _AfareetReflectionStrength;
            float _NeonNightWetness;
            float _NeonNightReflectionStrength;
            float _NeonNightReflectionDistort;

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1,0)), f.x),
                            lerp(hash21(i + float2(0,1)), hash21(i + float2(1,1)), f.x), f.y);
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.reflClip = mul(_AfareetReflectionMatrix, float4(o.worldPos, 1.0));
                TRANSFER_VERTEX_TO_FRAGMENT(o);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float wet = max(_Wetness, _NeonNightWetness);
                // Puddles: smooth mirror patches inside damp asphalt.
                float puddle = smoothstep(0.55, 0.8,
                    noise(i.worldPos.xz * _PuddleScale) * 0.65 +
                    noise(i.worldPos.xz * _PuddleScale * 3.7) * 0.35);
                float localWet = saturate(wet * (0.55 + 0.45 * puddle) + puddle * 0.25);

                fixed3 albedo = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                albedo *= lerp(1.0, 0.55, localWet); // wet asphalt darkens

                float3 tn = UnpackNormal(tex2D(_BumpMap, i.uv));
                float3 n = normalize(i.normal + float3(tn.x, 0.0, tn.y) *
                                     (1.0 - localWet * 0.75));
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float ndv = saturate(dot(n, viewDir));
                float fresnel = pow(1.0 - ndv, 3.0);
                float reflAmount = max(_ReflectionStrength,
                    _NeonNightReflectionStrength) * localWet *
                    _Smoothness * (0.38 + 0.62 * fresnel);

                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                half ndotl = saturate(dot(n, lightDir));
                half atten = LIGHT_ATTENUATION(i);
                fixed3 diffuse = albedo * (ShadeSH9(half4(n, 1.0)) +
                    _LightColor0.rgb * ndotl * atten);

                fixed3 reflection = fixed3(0,0,0);
                if (i.reflClip.w > 0.001 && _AfareetReflectionStrength > 0.001)
                {
                    float2 ruv = i.reflClip.xy / i.reflClip.w * 0.5 + 0.5;
                    #if UNITY_UV_STARTS_AT_TOP
                        ruv.y = 1.0 - ruv.y;
                    #endif
                    float distort = max(_NeonNightReflectionDistort, 0.02) *
                                    (1.0 - puddle * 0.7);
                    ruv += tn.xy * distort;
                    // Anisotropic smear: taps stretched toward the viewer
                    // in reflection space = vertical light streaks.
                    fixed3 acc = tex2D(_AfareetPlanarReflection, saturate(ruv)).rgb * 0.4;
                    acc += tex2D(_AfareetPlanarReflection,
                        saturate(ruv + float2(0.0, distort * 1.6))).rgb * 0.3;
                    acc += tex2D(_AfareetPlanarReflection,
                        saturate(ruv + float2(0.0, distort * 3.4))).rgb * 0.2;
                    acc += tex2D(_AfareetPlanarReflection,
                        saturate(ruv - float2(0.0, distort * 1.2))).rgb * 0.1;
                    reflection = acc * _AfareetReflectionStrength * 2.0;
                }
                else
                {
                    // Low tier fake: saturated city-glow env so the road
                    // still reads wet-neon without a reflection camera.
                    float3 r = reflect(-viewDir, n);
                    fixed3 sky = lerp(fixed3(0.05,0.06,0.16),
                                      fixed3(0.20,0.10,0.28), saturate(r.y));
                    float blobs = noise(float2(atan2(r.x, r.z) * 6.0, r.y * 3.0));
                    fixed3 neon = lerp(fixed3(0.9,0.15,0.5), fixed3(0.1,0.8,1.0),
                                       step(0.5, blobs)) * smoothstep(0.55, 0.95, blobs);
                    reflection = sky + neon * 0.55;
                }

                fixed4 col = fixed4(diffuse + reflection * reflAmount, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
    FallBack "Afareet/Pbr"
}
