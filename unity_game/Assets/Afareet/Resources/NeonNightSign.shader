Shader "Afareet/NeonNightSign"
{
    // Neon tube sign: white-hot core fading to saturated colour at the
    // tube edge (fresnel), capped HDR emission fed by NeonNightBootstrap
    // globals, subtle deterministic flicker, plus an additive halo shell
    // expanded along normals. For stroke/box sign geometry; original
    // invented Arabic names only (NeonSignCatalog), no real brands.
    Properties
    {
        _Color ("Tube Colour (saturated)", Color) = (1,0.15,0.55,1)
        _Emission ("Emission (material floor)", Float) = 2.8
        _HaloScale ("Halo Expansion (m)", Float) = 0.045
        _HaloIntensity ("Halo Intensity", Range(0,1)) = 0.35
        _FlickerSeed ("Flicker Seed", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 normal : TEXCOORD1;
                UNITY_FOG_COORDS(2)
            };
            fixed4 _Color; float _Emission; float _FlickerSeed;
            float _NeonNightEmission; float _NeonNightSignFlicker;
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float ndv = saturate(dot(normalize(i.normal), viewDir));
                // Core-to-edge: facing = near-white hot, grazing = pure hue.
                fixed3 tube = lerp(_Color.rgb, fixed3(1,1,1), pow(ndv, 3.0) * 0.55);
                float emission = max(_Emission, _NeonNightEmission);
                float stepT = floor(_Time.y * 7.0);
                float h = frac(sin((_FlickerSeed * 31.0 + stepT) * 12.9898) * 43758.5453);
                float dip = smoothstep(0.82, 1.0, h);
                float flicker = 1.0 - saturate(_NeonNightSignFlicker) * dip;
                fixed4 col = fixed4(tube * emission * flicker, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
        Pass
        {
            // Additive halo shell.
            Tags { "LightMode"="ForwardBase" }
            Blend One One
            ZWrite Off
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 pos : SV_POSITION; float ndv : TEXCOORD0; };
            fixed4 _Color; float _HaloScale; float _HaloIntensity;
            float _NeonNightEmission;
            v2f vert(appdata v)
            {
                v2f o;
                float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 n = UnityObjectToWorldNormal(v.normal);
                worldPos += n * _HaloScale;
                o.pos = mul(UNITY_MATRIX_VP, float4(worldPos, 1.0));
                float3 viewDir = normalize(_WorldSpaceCameraPos - worldPos);
                o.ndv = saturate(dot(n, viewDir));
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float rim = pow(1.0 - i.ndv, 2.0);
                float e = max(_NeonNightEmission, 1.0) * 0.22;
                return fixed4(_Color.rgb * rim * _HaloIntensity * e, 1.0);
            }
            ENDCG
        }
    }
    FallBack "Afareet/RuntimeLit"
}
