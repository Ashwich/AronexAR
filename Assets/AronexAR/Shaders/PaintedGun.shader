// Guns painted by Tools/blender/paint.py. The painting lives on the second UV set; skins and the fine surface
// grain use the first (box-projected) one, so a skin wraps evenly and still gets the painting's worn edges.
Shader "Aronex/PaintedGun"
{
    Properties
    {
        _MainTex ("Painting (RGB), shading (A)", 2D) = "white" {}
        _MaskTex ("Metal (R), smoothness (G), glow (B)", 2D) = "black" {}
        _SkinTex ("Skin pattern", 2D) = "white" {}
        _BumpMap ("Surface grain", 2D) = "bump" {}
        _Color ("Skin colour", Color) = (1,1,1,1)
        _Skin ("Skin amount", Range(0,1)) = 0
        _SkinMetal ("Skin metal", Range(0,1)) = 0.2
        _SkinSmooth ("Skin smoothness", Range(0,1)) = 0.45
        _Bump ("Grain strength", Range(0,2)) = 0.4
        _Glow ("Glow strength", Range(0,6)) = 1.6
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard
        #pragma target 3.0

        sampler2D _MainTex, _MaskTex, _SkinTex, _BumpMap;
        fixed4 _Color;
        half _Skin, _SkinMetal, _SkinSmooth, _Bump, _Glow;

        struct Input
        {
            float2 uv2_MainTex;
            float2 uv_SkinTex;
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 paint = tex2D(_MainTex, IN.uv2_MainTex);
            fixed4 mask = tex2D(_MaskTex, IN.uv2_MainTex);
            fixed3 skin = tex2D(_SkinTex, IN.uv_SkinTex).rgb * _Color.rgb * (paint.a * 2);
            o.Albedo = lerp(paint.rgb, saturate(skin), _Skin);
            o.Metallic = lerp(mask.r, _SkinMetal, _Skin);
            o.Smoothness = lerp(mask.g, _SkinSmooth, _Skin);
            half3 n = UnpackNormal(tex2D(_BumpMap, IN.uv_SkinTex));
            n.xy *= _Bump;
            o.Normal = normalize(n);
            o.Emission = paint.rgb * (mask.b * _Glow * (1 - _Skin));
        }
        ENDCG
    }
    FallBack "Standard"
}
