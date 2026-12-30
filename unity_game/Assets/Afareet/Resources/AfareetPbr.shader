Shader "Afareet/Pbr"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo (procedural PBR)", 2D) = "white" {}
        _BumpMap ("Normal (procedural)", 2D) = "bump" {}
        _MaskMap ("Mask metallic/AO/roughness", 2D) = "white" {}
        _EmissionMap ("Emission", 2D) = "black" {}
        _EmissionColor ("Emission Color (HDR)", Color) = (0,0,0,0)
        _DetailTex ("Detail Albedo", 2D) = "gray" {}
        _DetailScale ("Detail Scale", Float) = 8
        _Metallic ("Metallic Scale", Range(0,1)) = 1
        _Smoothness ("Smoothness Scale", Range(0,1)) = 1
        _ReflectionStrength ("Planar Reflection Strength", Range(0,1)) = 0.5
        _Wetness ("Wetness (reflection + darkening)", Range(0,1)) = 0
        // Default for non-instanced draws (road/water/glass meshes);
        // DrawMeshInstanced overrides it per instance via property block.
        // Without this the instanced-prop uniform defaults to black and
        // every non-instanced PBR surface renders black.
        _InstanceColor ("Instance Color", Color) = (1,1,1,1)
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
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float3 tangent : TEXCOORD3;
                float3 bitangent : TEXCOORD4;
                float4 reflClip : TEXCOORD5;
                LIGHTING_COORDS(6,7)
                UNITY_FOG_COORDS(8)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            fixed4 _Color;
            sampler2D _MainTex; float4 _MainTex_ST;
            sampler2D _BumpMap;
            sampler2D _MaskMap;
            sampler2D _EmissionMap; fixed4 _EmissionColor;
            sampler2D _DetailTex; float _DetailScale;
            half _Metallic; half _Smoothness;
            half _ReflectionStrength; half _Wetness;
            sampler2D _AfareetPlanarReflection;
            float4x4 _AfareetReflectionMatrix;
            float _AfareetReflectionStrength;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _InstanceColor)
            UNITY_INSTANCING_BUFFER_END(Props)

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.tangent = UnityObjectToWorldDir(v.tangent.xyz);
                o.bitangent = cross(o.normal, o.tangent) * v.tangent.w;
                o.reflClip = mul(_AfareetReflectionMatrix, float4(o.worldPos, 1.0));
                TRANSFER_VERTEX_TO_FRAGMENT(o);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                fixed4 instanceColor = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceColor);
                fixed3 albedo = tex2D(_MainTex, i.uv).rgb * _Color.rgb * instanceColor.rgb;
                fixed3 detail = tex2D(_DetailTex, i.uv * _DetailScale).rgb;
                albedo *= detail * 2.0;
                albedo *= lerp(1.0, 0.62, _Wetness);

                float3 tn = UnpackNormal(tex2D(_BumpMap, i.uv));
                float3 n = normalize(i.tangent * tn.x + i.bitangent * tn.y + i.normal * tn.z);
                fixed3 mask = tex2D(_MaskMap, i.uv).rgb;
                half metallic = mask.r * _Metallic;
                half ao = mask.g;
                half roughness = saturate(mask.b * (2.0 - _Smoothness) * lerp(1.0, 0.35, _Wetness));
                half smoothness = 1.0 - roughness;

                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                half ndotl = saturate(dot(n, lightDir));
                half atten = LIGHT_ATTENUATION(i);
                fixed3 ambient = ShadeSH9(half4(n, 1.0)) * ao;
                fixed3 diffuse = albedo * (ambient + _LightColor0.rgb * ndotl * atten);

                // GGX-ish specular.
                float3 h = normalize(lightDir + viewDir);
                half ndoth = saturate(dot(n, h));
                half alpha = max(roughness * roughness, 0.002);
                half d = alpha * alpha / pow(ndoth * ndoth * (alpha * alpha - 1.0) + 1.0, 2.0);
                half fresnel = pow(1.0 - saturate(dot(n, viewDir)), 5.0);
                fixed3 f0 = lerp(fixed3(0.04, 0.04, 0.04), albedo, metallic);
                fixed3 specular = _LightColor0.rgb * d * ndotl * atten *
                    lerp(f0, fixed3(1,1,1), fresnel) * 0.25;

                // Planar reflection (projective) or fake env fallback.
                fixed3 reflection = fixed3(0,0,0);
                half reflAmount = _ReflectionStrength * _AfareetReflectionStrength *
                    smoothness * lerp(0.35, 1.0, _Wetness);
                if (i.reflClip.w > 0.001)
                {
                    float2 ruv = i.reflClip.xy / i.reflClip.w * 0.5 + 0.5;
                    #if UNITY_UV_STARTS_AT_TOP
                        ruv.y = 1.0 - ruv.y;
                    #endif
                    float2 distort = tn.xy * roughness * 0.08;
                    reflection = tex2D(_AfareetPlanarReflection,
                        saturate(ruv + distort)).rgb;
                }
                else
                {
                    reflection = ShadeSH9(half4(reflect(-viewDir, n), 1.0));
                }
                fixed3 env = reflection * reflAmount * lerp(1.0, albedo, metallic);

                fixed3 emission = tex2D(_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                fixed4 col = fixed4(diffuse * (1.0 - metallic * 0.85) + specular + env + emission, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
    FallBack "Afareet/RuntimeLit"
}
