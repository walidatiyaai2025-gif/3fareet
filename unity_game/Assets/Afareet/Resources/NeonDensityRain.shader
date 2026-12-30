Shader "Afareet/NeonDensityRain"
{
    // Textured rain streaks: procedural gradient texture (bright core,
    // feathered ends) on stretched billboards, additive-leaning alpha so
    // streaks catch neon colour instead of reading as grey squares.
    Properties
    {
        _MainTex ("Streak", 2D) = "white" {}
        _Color ("Color", Color) = (0.72, 0.84, 1, 0.55)
    }
    SubShader
    {
        LOD 100
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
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
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            sampler2D _MainTex;
            fixed4 _Color;
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color * _Color;
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                fixed4 col = i.color;
                col.a *= tex.a;
                col.rgb += tex.a * 0.25;
                return col;
            }
            ENDCG
        }
    }
    FallBack Off
}
