Shader "Afareet/RuntimeLit"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo (procedural, code-generated)", 2D) = "white" {}
        _EmissionColor ("Emission", Color) = (0,0,0,0)
        _EmissionMap ("Emission Map", 2D) = "white" {}
        _Metallic ("Metallic", Range(0,1)) = 0
        _Glossiness ("Smoothness", Range(0,1)) = 0.5
        // AAA materials (worker1): opt-in per material, defaults reproduce
        // the pre-AAA look exactly so existing RuntimeMaterials.Lit callers
        // are unchanged. _UseVertexColor multiplies albedo by the mesh
        // COLOR stream (car-builder baked AO / environment variation);
        // meshes without a COLOR stream read as white.
        _UseVertexColor ("Use Vertex Color", Range(0,1)) = 0
        // Clearcoat: a second, untinted, tight specular lobe with Schlick
        // fresnel over the base lobe -- the wet-look car-paint layer.
        _Clearcoat ("Clearcoat", Range(0,1)) = 0
        _ClearcoatSmoothness ("Clearcoat Smoothness", Range(0,1)) = 0.92
        // Grazing-angle rim (paint edge light, trim catch-light).
        _FresnelColor ("Fresnel Color", Color) = (0,0,0,0)
        _FresnelPower ("Fresnel Power", Range(0.5,8)) = 3
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 150
        // U3D-LGT-001/002: trilight ambient (ShadeSH9) + moon key with shadow
        // attenuation + fog. Previously a hardcoded diffuse floor flattened
        // every surface and fog was ignored by this shader.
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
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 vertex : SV_POSITION; float3 normal : TEXCOORD0; float3 worldPos : TEXCOORD1; LIGHTING_COORDS(2,3) UNITY_FOG_COORDS(4) float3 vertexLight : TEXCOORD5; float2 uv : TEXCOORD6; fixed4 color : COLOR; };
            fixed4 _Color; fixed4 _EmissionColor; half _Metallic; half _Glossiness;
            sampler2D _MainTex; float4 _MainTex_ST;
            sampler2D _EmissionMap; float4 _EmissionMap_ST;
            half _UseVertexColor; half _Clearcoat; half _ClearcoatSmoothness;
            fixed4 _FresnelColor; half _FresnelPower;
            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.normal = UnityObjectToWorldNormal(v.normal); o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex); o.color = v.color;
                // ForceVertex practicals/vehicle accents land in the 4-light
                // vertex set; without this they were enabled but invisible.
                #ifdef VERTEXLIGHT_ON
                o.vertexLight = Shade4PointLights(unity_4LightPosX0, unity_4LightPosY0, unity_4LightPosZ0, unity_LightColor[0].rgb, unity_LightColor[1].rgb, unity_LightColor[2].rgb, unity_LightColor[3].rgb, unity_4LightAtten0, o.worldPos, o.normal);
                #else
                o.vertexLight = float3(0, 0, 0);
                #endif
                TRANSFER_VERTEX_TO_FRAGMENT(o); UNITY_TRANSFER_FOG(o, o.vertex); return o; }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float3 albedo = _Color.rgb * tex2D(_MainTex, i.uv).rgb;
                albedo *= lerp(float3(1, 1, 1), i.color.rgb, _UseVertexColor);
                // Wrapped diffuse: sodium city bounce means moon-opposed
                // facades keep ~12% key instead of falling to pure ambient
                // (the pitch-black/wireframe look in the first device video).
                float diffuse = saturate(dot(n, l) * 0.65 + 0.35);
                diffuse *= diffuse;
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 halfDir = normalize(l + viewDir);
                float ndh = saturate(dot(n, halfDir));
                float specular = pow(ndh, lerp(8, 96, _Glossiness)) * _Metallic;
                // Clearcoat lobe: untinted, tighter, fresnel-weighted so it
                // flares at grazing angles like lacquer over base paint.
                float fresnel = pow(1.0 - saturate(dot(n, viewDir)), 5.0);
                float coatF = lerp(0.04, 1.0, fresnel) * _Clearcoat;
                float coat = pow(ndh, lerp(64, 512, _ClearcoatSmoothness)) * coatF;
                float3 ambient = ShadeSH9(float4(n, 1));
                float3 emission = _EmissionColor.rgb * tex2D(_EmissionMap, i.uv).rgb;
                // Default white map keeps legacy flat emission intact;
                // facade materials bind a lit-window map instead.
                float3 rim = _FresnelColor.rgb * pow(1.0 - saturate(dot(n, viewDir)), _FresnelPower);
                float3 color = albedo * (ambient + i.vertexLight + diffuse * _LightColor0.rgb * atten)
                    + (specular + coat) * _LightColor0.rgb * atten
                    + coat * ambient * 2.0 + rim + emission;
                UNITY_APPLY_FOG(i.fogCoord, color);
                return fixed4(color, 1);
            }
            ENDCG
        }
        // Street/shop/window/headlight practicals: previously no ForwardAdd
        // pass existed, so point/spot lights never lit these surfaces.
        // Emission is base-pass only so it is never added twice.
        Pass
        {
            Tags { "LightMode"="ForwardAdd" }
            Blend One One
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdadd
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 vertex : SV_POSITION; float3 normal : TEXCOORD0; float3 worldPos : TEXCOORD1; LIGHTING_COORDS(2,3) UNITY_FOG_COORDS(4) float2 uv : TEXCOORD5; fixed4 color : COLOR; };
            fixed4 _Color; half _Metallic; half _Glossiness;
            sampler2D _MainTex; float4 _MainTex_ST;
            half _UseVertexColor; half _Clearcoat; half _ClearcoatSmoothness;
            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.normal = UnityObjectToWorldNormal(v.normal); o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz; o.uv = TRANSFORM_TEX(v.uv, _MainTex); o.color = v.color; TRANSFER_VERTEX_TO_FRAGMENT(o); UNITY_TRANSFER_FOG(o, o.vertex); return o; }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 l = normalize(_WorldSpaceLightPos0.xyz - i.worldPos * _WorldSpaceLightPos0.w);
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float3 albedo = _Color.rgb * tex2D(_MainTex, i.uv).rgb;
                albedo *= lerp(float3(1, 1, 1), i.color.rgb, _UseVertexColor);
                float diffuse = saturate(dot(n, l));
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 halfDir = normalize(l + viewDir);
                float ndh = saturate(dot(n, halfDir));
                float specular = pow(ndh, lerp(8, 96, _Glossiness)) * _Metallic;
                float fresnel = pow(1.0 - saturate(dot(n, viewDir)), 5.0);
                float coat = pow(ndh, lerp(64, 512, _ClearcoatSmoothness))
                    * lerp(0.04, 1.0, fresnel) * _Clearcoat;
                float3 color = (albedo * diffuse + specular + coat) * _LightColor0.rgb * atten;
                UNITY_APPLY_FOG_COLOR(i.fogCoord, color, fixed4(0, 0, 0, 0));
                return fixed4(color, 1);
            }
            ENDCG
        }
    }
    Fallback "VertexLit"
}
