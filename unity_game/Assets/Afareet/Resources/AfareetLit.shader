Shader "Afareet/RuntimeLit"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _EmissionColor ("Emission", Color) = (0,0,0,0)
        _Metallic ("Metallic", Range(0,1)) = 0
        _Glossiness ("Smoothness", Range(0,1)) = 0.5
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
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 vertex : SV_POSITION; float3 normal : TEXCOORD0; float3 worldPos : TEXCOORD1; LIGHTING_COORDS(2,3) UNITY_FOG_COORDS(4) float3 vertexLight : TEXCOORD5; };
            fixed4 _Color; fixed4 _EmissionColor; half _Metallic; half _Glossiness;
            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.normal = UnityObjectToWorldNormal(v.normal); o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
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
                // Wrapped diffuse: sodium city bounce means moon-opposed
                // facades keep ~12% key instead of falling to pure ambient
                // (the pitch-black/wireframe look in the first device video).
                float diffuse = saturate(dot(n, l) * 0.65 + 0.35);
                diffuse *= diffuse;
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 halfDir = normalize(l + viewDir);
                float specular = pow(saturate(dot(n, halfDir)), lerp(8, 96, _Glossiness)) * _Metallic;
                float3 ambient = ShadeSH9(float4(n, 1));
                float3 color = _Color.rgb * (ambient + i.vertexLight + diffuse * _LightColor0.rgb * atten) + specular * _LightColor0.rgb * atten + _EmissionColor.rgb;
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
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 vertex : SV_POSITION; float3 normal : TEXCOORD0; float3 worldPos : TEXCOORD1; LIGHTING_COORDS(2,3) UNITY_FOG_COORDS(4) };
            fixed4 _Color; half _Metallic; half _Glossiness;
            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.normal = UnityObjectToWorldNormal(v.normal); o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz; TRANSFER_VERTEX_TO_FRAGMENT(o); UNITY_TRANSFER_FOG(o, o.vertex); return o; }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 l = normalize(_WorldSpaceLightPos0.xyz - i.worldPos * _WorldSpaceLightPos0.w);
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float diffuse = saturate(dot(n, l));
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 halfDir = normalize(l + viewDir);
                float specular = pow(saturate(dot(n, halfDir)), lerp(8, 96, _Glossiness)) * _Metallic;
                float3 color = (_Color.rgb * diffuse + specular) * _LightColor0.rgb * atten;
                UNITY_APPLY_FOG_COLOR(i.fogCoord, color, fixed4(0, 0, 0, 0));
                return fixed4(color, 1);
            }
            ENDCG
        }
    }
    Fallback "VertexLit"
}
