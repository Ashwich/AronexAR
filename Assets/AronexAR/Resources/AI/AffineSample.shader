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
            float _Gamma;             // < 1 lifts a dark or backlit picture, > 1 tames a washed-out one
            float _Lo, _Hi;           // auto levels: the picture's darkest / brightest values stretched to 0..1

            fixed4 frag (v2f_img i) : SV_Target
            {
                float ox = i.uv.x * _Size.z, oy = (1.0 - i.uv.y) * _Size.z;
                float sx = _Ax.x * ox + _Ax.y * oy + _Ax.z;
                float sy = _Ay.x * ox + _Ay.y * oy + _Ay.z;
                float2 uv = float2(sx / _Size.x, 1.0 - sy / _Size.y);
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) return fixed4(0, 0, 0, 1);
                fixed4 c = tex2D(_MainTex, uv);
                float hi = _Hi > _Lo + 0.02 ? _Hi : 1.0, lo = _Hi > _Lo + 0.02 ? _Lo : 0.0;
                c.rgb = saturate((c.rgb - lo) / (hi - lo));
                c.rgb = pow(c.rgb, _Gamma > 0.01 ? _Gamma : 1.0);
                return c;
            }
            ENDCG
        }
    }
}
