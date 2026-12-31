// 黒い 月の 間(fall && !clear)の 部屋の 床と 壁の 絵(TK interior.js prerenderRoom2 の ph === 1):
// 窓を 夜の 紫に 塗って 欠けた 月を 置き、窓から 差していた 光を 引く。地図を 組む 時に 1 度だけ 描く(WorldRoomDark.cs)
Shader "Hidden/DentalRegalia/RoomDark"
{
    Properties { _MainTex ("Tex", 2D) = "white" {} }
    SubShader
    {
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _Size; float4 _Win; float4 _Opt;   // Size: 絵の 幅・高さ(px)、Win: 窓の 升 x(無い所は -99)、Opt: 紙の窓, 寒い国
            float3 toG(float3 c) { return LinearToGammaSpace(c); }
            float inQuad(float2 p, float x)
            {
                // (8,96)-(40,96)-(64,202)-(24,202)
                float k = (p.y - 96.0) / 106.0; if (k < 0.0 || k > 1.0) return 0.0;
                float d = p.x - x; return d >= 8.0 + 16.0 * k && d <= 40.0 + 24.0 * k ? 1.0 : 0.0;
            }
            float4 frag(v2f_img i) : SV_Target
            {
                float4 t = tex2D(_MainTex, i.uv); float3 c = toG(t.rgb);
                float2 p = float2(i.uv.x, 1.0 - i.uv.y) * _Size.xy;
                float3 ray = _Opt.y > 0.5 ? float3(220, 235, 255) / 255.0 : float3(1.0, 240.0 / 255.0, 200.0 / 255.0); float ra = _Opt.y > 0.5 ? 0.10 : 0.11;
                for (int n = 0; n < 4; n++)
                {
                    float x = _Win[n] * 48.0; if (x < 0.0) continue;
                    if (inQuad(p, x) > 0.5) c = max(0.0, (c - ray * ra) / (1.0 - ra));
                    if (_Opt.x > 0.5) continue;
                    if (p.x >= x + 10.0 && p.x < x + 38.0 && p.y >= 18.0 && p.y < 68.0)
                    {
                        c = lerp(c, float3(40, 20, 80) / 255.0, 0.75);
                        float r = distance(p, float2(x + 30.0, 30.0));
                        if (r < 5.0) c = float3(18, 10, 30) / 255.0;
                        c = lerp(c, float3(200, 160, 255) / 255.0, 0.6 * saturate(1.0 - abs(r - 6.0)));
                    }
                }
                return float4(GammaToLinearSpace(c), t.a);
            }
            ENDHLSL
        }
    }
}
