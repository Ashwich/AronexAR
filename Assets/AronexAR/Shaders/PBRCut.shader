// Textured model with metal / smoothness / shadow map, normal map and optional gun skin. See AronexPBR.cginc.
Shader "Aronex/PBRCut"
{
    Properties
    {
        _MainTex ("Colour", 2D) = "white" {}
        _BumpMap ("Normals", 2D) = "bump" {}
        _MaskTex ("Metal (R), smoothness (G), shadow (B)", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Bump ("Normal strength", Range(0,2)) = 1
        _Gloss ("Smoothness scale", Range(0,1)) = 1
        _SkinTex ("Skin pattern", 2D) = "white" {}
        _SkinColor ("Skin colour", Color) = (1,1,1,1)
        _Skin ("Skin amount", Range(0,1)) = 0
        _SkinMetal ("Skin metal", Range(0,1)) = 0.3
        _SkinSmooth ("Skin smoothness", Range(0,1)) = 0.5
        _Flash ("Hit flash", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard
        #pragma target 3.0
        #define ARONEX_CUT
        #include "AronexPBR.cginc"
        ENDCG
    }
    FallBack "Standard"
}
