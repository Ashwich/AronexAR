// Copies part of the camera picture into a model's input square: output pixel (x, y counted from the top)
// maps to frame pixel A * (x, y, 1). Outside the picture is black.
Shader "Hidden/Aronex/AffineSample"
{
    Properties { _MainTex ("Frame", 2D) = "black" {} }
    SubShader
    {
        ZTest Always Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Ax, _Ay, _Size;   // _Size = (frame w, frame h, output size, 0)

            fixed4 frag (v2f_img i) : SV_Target
            {
                float ox = i.uv.x * _Size.z, oy = (1.0 - i.uv.y) * _Size.z;
                float sx = _Ax.x * ox + _Ax.y * oy + _Ax.z;
                float sy = _Ay.x * ox + _Ay.y * oy + _Ay.z;
                float2 uv = float2(sx / _Size.x, 1.0 - sy / _Size.y);
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) return fixed4(0, 0, 0, 1);
                return tex2D(_MainTex, uv);
            }
            ENDCG
        }
    }
}
