Shader "Afareet/VolumetricCone"
{
    Properties
    {
        _Color ("Color (rgb, intensity)", Color) = (1, 0.85, 0.6, 0.6)
        _Softness ("Edge Softness", Range(0.1, 4)) = 1.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+10" "IgnoreProjector"="True" }
        LOD 100
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 viewDir : TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };

            fixed4 _Color;
            half _Softness;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.viewDir = normalize(_WorldSpaceCameraPos - o.worldPos);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Height fade (uv.y: 1 apex -> 0 base) + radial soft edge
                // approximated by height-weighted falloff; additive shells
                // read as light shafts without raymarching.
                half heightFade = pow(saturate(i.uv.y), 1.4);
                half baseFade = smoothstep(0.0, 0.18, i.uv.y);
                half dist = length(_WorldSpaceCameraPos - i.worldPos);
                half nearFade = smoothstep(0.4, 2.2, dist);
                half intensity = _Color.a * heightFade * baseFade * nearFade * 0.16;
                fixed4 col = fixed4(_Color.rgb * intensity, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
    FallBack Off
}
