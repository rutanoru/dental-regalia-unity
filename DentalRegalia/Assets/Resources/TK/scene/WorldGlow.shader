// 迷宮の 灯りの まわりの 色の 光(TK dungeon2.js animDraw の 'lighter'。松明・水晶・溶岩の 照り返し)。
// 灯り 1 つ = 地面の 四角 1 枚を 1 つの メッシュに まとめて 1 回で 描く(WorldLighting.Glow.cs)
Shader "DentalRegalia/WorldGlow"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZTest LEqual
            ZWrite Off
            Cull Off
            Offset -1, -1
            Blend One One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 seed : TEXCOORD1; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half3 col : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                float t = _Time.y, s = v.seed.x;
                // TK: kind ? 0.09 + 0.035 sin(now/800 + s) : 0.12 + 0.05 sin(now/130 + s) + 0.03 sin(now/47 + 3s)
                float a = v.seed.y > 0.5 ? 0.09 + 0.035 * sin(t * 1.25 + s) : 0.12 + 0.05 * sin(t * 7.692 + s) + 0.03 * sin(t * 21.277 + s * 3.0);
                o.col = v.color.rgb * a;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 c = i.col * saturate(1.0 - length(i.uv));
                // TK は sRGB の 値に 足す。線形の 画面へ 足す とき、暗い 床(sRGB 0.2〜0.35)で 同じ 明るさに なる 近似
                return half4(c * (0.5 + c), 0.0);
            }
            ENDHLSL
        }
    }
}
