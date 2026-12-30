Shader "Afareet/SoftParticle"
{
    Properties
    {
        _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 1
        // Blend factors are material properties so one shader serves the
        // alpha-blended systems (smoke, dust, spray: SrcAlpha/OneMinusSrcAlpha
        // = 5/10) and the additive systems (flames, sparks, glow: SrcAlpha/One
        // = 5/1). The sprite texture is a procedural radial falloff generated
        // in VfxMaterials — this is the grey-square fix: the previous pass
        // created materials from unreferenced built-in particle shaders with
        // no texture, so every billboard rendered as a solid square.
        _SrcBlend ("Src Blend", Float) = 5
        _DstBlend ("Dst Blend", Float) = 10
    }
    SubShader
    {
        LOD 100
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend [_SrcBlend] [_DstBlend]
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                UNITY_FOG_COORDS(1)
            };
            sampler2D _MainTex;
            fixed4 _Color;
            float _Intensity;
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                fixed4 color = fixed4(i.color.rgb * _Intensity, i.color.a * tex.a);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, color, fixed4(0, 0, 0, 0));
                return color;
            }
            ENDCG
        }
    }
    Fallback Off
}
