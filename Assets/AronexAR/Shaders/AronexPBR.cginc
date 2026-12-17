// Shared by Aronex/PBR (guns, hands, zombies) and Aronex/PBRCut (zombies climbing through the floor).
#ifndef ARONEX_PBR
#define ARONEX_PBR
sampler2D _MainTex, _BumpMap, _MaskTex, _SkinTex;
fixed4 _Color, _SkinColor;
half _Skin, _SkinMetal, _SkinSmooth, _Bump, _Flash, _Gloss;

struct Input
{
    float2 uv_MainTex;
    float2 uv2_SkinTex;
#ifdef ARONEX_CUT
    float3 worldPos;
#endif
};

#ifdef ARONEX_CUT
float _AronexFloorY;
#endif

void surf (Input IN, inout SurfaceOutputStandard o)
{
#ifdef ARONEX_CUT
    clip(IN.worldPos.y - _AronexFloorY);
#endif
    fixed3 c = tex2D(_MainTex, IN.uv_MainTex).rgb;
    fixed3 mask = tex2D(_MaskTex, IN.uv_MainTex).rgb;      // metal, smoothness, contact shadow
    // Skins: the pattern replaces the paint but keeps its fine detail (engravings, edges, dirt).
    half lum = dot(c, half3(0.3, 0.59, 0.11));
    half soft = dot(tex2Dbias(_MainTex, float4(IN.uv_MainTex, 0, 5)).rgb, half3(0.3, 0.59, 0.11));
    fixed3 skin = tex2D(_SkinTex, IN.uv2_SkinTex).rgb * _SkinColor.rgb * clamp((lum + 0.03) / (soft + 0.03), 0.35, 1.5);
    o.Albedo = lerp(c, skin, _Skin) * _Color.rgb;
    o.Metallic = lerp(mask.r, _SkinMetal, _Skin);
    o.Smoothness = lerp(mask.g, _SkinSmooth, _Skin * 0.7) * _Gloss;
    o.Occlusion = mask.b;
    half3 n = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));
    n.xy *= _Bump;
    o.Normal = normalize(n);
    o.Emission = (o.Albedo * 0.6 + 0.25) * _Flash;
}
#endif
