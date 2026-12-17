// Standard lit surface multiplied by mesh vertex colours (decay, blood, dirt painted in Blender)
// and a small tiling detail texture (pores / fabric grain).
Shader "Aronex/ZombieVC"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Detail", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0,1)) = 0.3
        _Metallic ("Metallic", Range(0,1)) = 0
        _Wet ("Blood wetness", Range(0,1)) = 0.6
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex;
        fixed4 _Color;
        half _Glossiness, _Metallic, _Wet;
        struct Input { float2 uv_MainTex; float4 color : COLOR; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed3 d = tex2D(_MainTex, IN.uv_MainTex).rgb;
            fixed3 vc = IN.color.rgb;
            o.Albedo = _Color.rgb * vc * d;
            // Blood (red-dominant vertex colour) is glossy and wet.
            half blood = saturate((vc.r - vc.g) * 2.2);
            o.Smoothness = lerp(_Glossiness, 0.85, blood * _Wet);
            o.Metallic = _Metallic;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
