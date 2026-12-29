Shader "Afareet/Glass"
{
    Properties
    {
        // Tinted transparent glass (AAA materials, worker1). Alpha is
        // fresnel-driven: near-clear face-on so the car interior (dash,
        // wheel, seats on the interior submesh) reads through it, and
        // reflective/opaque at grazing angles like real automotive glass.
        _Color ("Tint (rgb, base alpha)", Color) = (0.05, 0.14, 0.20, 0.34)
        _ReflectionColor ("Reflection Tint", Color) = (0.35, 0.55, 0.75, 1)
        _FresnelPower ("Fresnel Power", Range(0.5, 8)) = 2.6
        _Glossiness ("Smoothness", Range(0, 1)) = 0.96
        _UseVertexColor ("Use Vertex Color", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        LOD 150
        // ZWrite Off + back-face culling: the opaque interior renders
        // first, then the near glass blends over it; the far side of a
        // closed glasshouse loft is culled so it cannot double-darken.
        Cull Back
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; };
            struct v2f
            {
                float4 vertex : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                LIGHTING_COORDS(2, 3)
                UNITY_FOG_COORDS(4)
                float3 vertexLight : TEXCOORD5;
                fixed4 color : COLOR;
            };
            fixed4 _Color;
            fixed4 _ReflectionColor;
            half _FresnelPower;
            half _Glossiness;
            half _UseVertexColor;
            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color;
                #ifdef VERTEXLIGHT_ON
                o.vertexLight = Shade4PointLights(unity_4LightPosX0, unity_4LightPosY0, unity_4LightPosZ0,
                    unity_LightColor[0].rgb, unity_LightColor[1].rgb, unity_LightColor[2].rgb, unity_LightColor[3].rgb,
                    unity_4LightAtten0, o.worldPos, o.normal);
                #else
                o.vertexLight = float3(0, 0, 0);
                #endif
                TRANSFER_VERTEX_TO_FRAGMENT(o);
                UNITY_TRANSFER_FOG(o, o.vertex);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float ndv = saturate(dot(n, viewDir));
                float fresnel = pow(1.0 - ndv, _FresnelPower);
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float3 halfDir = normalize(l + viewDir);
                float specular = pow(saturate(dot(n, halfDir)), lerp(32, 384, _Glossiness));
                float3 ambient = ShadeSH9(float4(n, 1));
                float3 tint = _Color.rgb * lerp(float3(1, 1, 1), i.color.rgb, _UseVertexColor);
                // Sky/street reflection approximation: ambient + reflection
                // tint weighted by fresnel, plus the key-light streak and
                // practical (vertex) lights so neon slides over the glass.
                float3 rgb = tint * (0.35 + ambient)
                    + _ReflectionColor.rgb * fresnel * (0.45 + ambient)
                    + specular * _LightColor0.rgb * atten
                    + i.vertexLight * (0.25 + fresnel);
                float alpha = saturate(_Color.a + fresnel * (1.0 - _Color.a) * 0.85);
                UNITY_APPLY_FOG(i.fogCoord, rgb);
                return fixed4(rgb, alpha);
            }
            ENDCG
        }
    }
    Fallback "Transparent/VertexLit"
}
