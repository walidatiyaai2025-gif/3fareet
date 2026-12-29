Shader "Afareet/GlowCone"
{
    Properties
    {
        _Color ("Color", Color) = (0.75, 0.88, 1, 1)
        _Intensity ("Intensity", Float) = 0.55
        // 0 = volumetric light cone (length fade on UV.y, view-angle fade),
        // 1 = radial glow sprite / ground streak (radial falloff on UV).
        _Mode ("Mode", Float) = 0
    }
    SubShader
    {
        LOD 100
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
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
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                float3 worldNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
            };
            fixed4 _Color;
            float _Intensity;
            float _Mode;
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float alpha;
                if (_Mode < 0.5)
                {
                    // Cone: bright at the lamp (uv.y = 0), fading along its
                    // length; silhouette edges fade via the view angle so
                    // the cone never shows a hard shell rim.
                    float lengthFade = pow(1.0 - i.uv.y, 1.8);
                    float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                    float facing = abs(dot(normalize(i.worldNormal), viewDir));
                    float rimFade = pow(1.0 - facing, 1.5);
                    alpha = lengthFade * rimFade;
                }
                else
                {
                    float2 centered = i.uv - 0.5;
                    float d = length(centered) * 2.0;
                    alpha = pow(saturate(1.0 - d), 2.2);
                }
                return fixed4(i.color.rgb * _Intensity, alpha * i.color.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
