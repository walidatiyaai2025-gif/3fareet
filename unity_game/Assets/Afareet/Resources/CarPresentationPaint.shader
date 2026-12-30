Shader "Afareet/CarPresentationPaint"
{
    // Original clearcoat car paint for the neon-night presentation layer:
    // glossy base + clearcoat lobe + environment-cube reflections +
    // optional metallic flake, vertex-colour compatible so procedural
    // body/wheel meshes keep their baked shading. Built-in RP, ForwardBase
    // + ForwardAdd so streetlight vertex/point lights still rake the paint.
    Properties
    {
        _Color ("Paint Colour", Color) = (0.34,0.07,0.72,1)
        _Metallic ("Metallic", Range(0,1)) = 0.12
        _Smoothness ("Smoothness", Range(0,1)) = 0.95
        _Clearcoat ("Clearcoat", Range(0,1)) = 1
        _ClearcoatSmoothness ("Clearcoat Smoothness", Range(0,1)) = 0.98
        _EnvReflection ("Env Reflection Strength", Range(0,2)) = 1.35
        _FlakeStrength ("Metallic Flake", Range(0,1)) = 0.45
        _VertexColorStrength ("Vertex Colour Strength", Range(0,1)) = 0.7
        _SidewallDetail ("Tire Sidewall Detail", Range(0,1)) = 0
        _EmissionColor ("Emission", Color) = (0,0,0,0)
        _RimColor ("Rim Colour", Color) = (0,0,0,0)
        _RimStrength ("Rim Strength", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 250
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

            fixed4 _Color;
            half _Metallic, _Smoothness, _Clearcoat, _ClearcoatSmoothness;
            half _EnvReflection, _FlakeStrength, _VertexColorStrength;
            half _SidewallDetail;
            fixed4 _EmissionColor;
            fixed4 _RimColor;
            half _RimStrength;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                fixed4 color : TEXCOORD3;
                LIGHTING_COORDS(4,5)
                UNITY_FOG_COORDS(6)
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.color = v.color;
                TRANSFER_VERTEX_TO_FRAGMENT(o);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            half hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 N = normalize(i.normal);
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float ndv = saturate(dot(N, V));
                float ndl = saturate(dot(N, L));
                float fresnel = pow(1.0 - ndv, 5.0);

                fixed3 albedo = _Color.rgb *
                    lerp(fixed3(1,1,1), i.color.rgb, _VertexColorStrength);

                // Tire sidewall hint: raised ring + segmented lettering
                // dashes from UV radius/angle, only when enabled.
                if (_SidewallDetail > 0.01)
                {
                    float2 c = i.uv - 0.5;
                    float r = length(c) * 2.0;
                    float ring = smoothstep(0.06, 0.0, abs(r - 0.72));
                    float angle = atan2(c.y, c.x);
                    float dashes = step(0.55, frac(angle * 7.639)) *
                                   smoothstep(0.05, 0.0, abs(r - 0.58));
                    albedo += (ring * 0.05 + dashes * 0.09) * _SidewallDetail;
                }

                // Metallic flake sparkle (view-dependent glints).
                float flake = step(0.997 - _FlakeStrength * 0.01,
                                   hash21(floor(i.worldPos.xz * 220.0) +
                                          floor(i.worldPos.yy * 220.0)));
                albedo += flake * _FlakeStrength * 0.6 * ndv;

                // Environment reflection: scene probe / skybox cube.
                float3 reflDir = reflect(-V, N);
                half mip = (1.0 - _Smoothness) * 6.0;
                half4 envSample = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, reflDir, mip);
                fixed3 env = DecodeHDR(envSample, unity_SpecCube0_HDR);
                fixed3 envTint = lerp(fixed3(1,1,1), albedo, _Metallic);
                fixed3 reflection = env * envTint * _EnvReflection *
                    (0.25 + 0.75 * fresnel + _Metallic * 0.45);

                // Clearcoat: sharp second lobe over the base.
                float3 H = normalize(L + V);
                float specPower = exp2(_Smoothness * 10.0 + 1.0);
                float coatPower = exp2(_ClearcoatSmoothness * 12.0 + 1.0);
                fixed3 specular = _LightColor0.rgb * ndl *
                    (pow(saturate(dot(N, H)), specPower) * (0.35 + _Metallic) +
                     pow(saturate(dot(N, H)), coatPower) * _Clearcoat * 1.6);

                fixed3 ambient = ShadeSH9(fixed4(N, 1.0)) * albedo;
                fixed3 diffuse = albedo * _LightColor0.rgb * ndl *
                    (1.0 - _Metallic * 0.75);
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);

                // Fresnel rim in the paint hue: silhouette separation
                // from dark road/buildings where env reflection is ~0.
                fixed3 rim = _RimColor.rgb * _RimStrength *
                    pow(1.0 - ndv, 3.0);
                fixed3 col = ambient + (diffuse + specular) * atten +
                             reflection + _EmissionColor.rgb + rim;
                UNITY_APPLY_FOG(i.fogCoord, col);
                return fixed4(col, 1.0);
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ForwardAdd" }
            Blend One One
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            fixed4 _Color;
            half _Metallic, _Smoothness, _Clearcoat, _ClearcoatSmoothness;
            half _VertexColorStrength;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 normal : TEXCOORD1;
                fixed4 color : TEXCOORD2;
                LIGHTING_COORDS(3,4)
                UNITY_FOG_COORDS(5)
            };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.color = v.color;
                TRANSFER_VERTEX_TO_FRAGMENT(o);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 N = normalize(i.normal);
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 lightVec = _WorldSpaceLightPos0.xyz - i.worldPos * _WorldSpaceLightPos0.w;
                float3 L = normalize(lightVec);
                float ndl = saturate(dot(N, L));
                float3 H = normalize(L + V);
                fixed3 albedo = _Color.rgb *
                    lerp(fixed3(1,1,1), i.color.rgb, _VertexColorStrength);
                float specPower = exp2(_Smoothness * 10.0 + 1.0);
                float coatPower = exp2(_ClearcoatSmoothness * 12.0 + 1.0);
                fixed3 col = _LightColor0.rgb * ndl *
                    (albedo * (1.0 - _Metallic * 0.75) +
                     pow(saturate(dot(N, H)), specPower) * 0.4 +
                     pow(saturate(dot(N, H)), coatPower) * _Clearcoat * 1.6);
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                col *= atten;
                UNITY_APPLY_FOG(i.fogCoord, col);
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
    FallBack "Diffuse"
}
