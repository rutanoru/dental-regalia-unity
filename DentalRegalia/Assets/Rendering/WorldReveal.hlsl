// 主人公のまわりを円く「網目抜き」する(建物の裏に入っても主人公が見えるように)。
// 値はグローバル(WorldReveal.cs が毎フレーム入れる)なので SRP Batcher を壊さない。
#ifndef DR_WORLD_REVEAL_INCLUDED
#define DR_WORLD_REVEAL_INCLUDED

// LinearToSRGB / SRGBToLinear。DepthOnly などの パスは 自分では 読み込んでいない
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

float4 _DRRevealPosWS;   // xyz = 主人公の胸のあたり(ワールド), w = 1 で有効
float4 _DRRevealParams;  // x = 半径(ワールド), y = 残す割合(0.35 なら 35% 残る), z = 手前とみなす奥行きの差, w = 縁のぼかし(0..1)
float _DRMaxLit;         // > 0 なら 光を受けた色を 元の絵 × この値 で頭打ちにする(WorldLighting が迷宮で 1 を入れる)
float4 _DRRevealShape;   // x = 画面の下(手前)へ伸ばす長さ(半径の倍数。手前の家の屋根で足もとの道が隠れないように)
// 人物の板だけが MaterialPropertyBlock で入れる(UnityPerMaterial の外。入れない物は 0)
float _DRNoReveal;       // 1 = 網目抜きしない(人物。主人公の前に立つ人物が網目に透けないよう)
float _DRFade;           // 0..1 = 消えている割合(TK の e.alpha の 1 - alpha)。網目(4x4 Bayer)で表す
// 台本の 間: 話し手・主人公を 隠している 物(家・木)の 囲み(ワールド座標)。中の 物を まるごと 網目で 薄くする(WorldReveal.cs)
float _DRBoxCount;
float4 _DRBoxMin[8];    // xyz = 囲みの 小さい 角、w = 薄くする 量(0..1)
float4 _DRBoxMax[8];    // xyz = 大きい 角、w = 残す 割合

// 迷宮の 暗さ(TK dungeon2.js dgAmbient の 写し)。WorldLighting.cs が 毎フレーム入れる
float4 _DRDark;          // x = 暗さ(0..1), y = 1 で有効(迷宮)・2 で 夜(光の 計算の あとに 重ねる DRNight), z = 紫を重ねる濃さ(TK: r>=7 は rgba(20,0,40,0.18)), w = 立てた板の高さを 地図の升へ直す係数
float4 _DRDarkCol;       // 暗がりの色(sRGB)
float _DRHoleCount;
float4 _DRHoles[16];     // xy = ワールドの x,z, z = 半径(升), w = 抜く量(0..1)

// alb(線形)を TK と同じ 計算(sRGB の 重ね)で 暗くする
half3 DRDarken(half3 alb, float3 ws)
{
    float2 q = float2(ws.x, ws.z + ws.y * _DRDark.w);
    float k = _DRDark.x;
    for (int i = 0; i < 16; i++)
    {
        if ((float)i >= _DRHoleCount) break;
        float4 h = _DRHoles[i];
        float d = distance(q, h.xy) / max(h.z, 0.01);
        k *= 1.0 - h.w * saturate((1.0 - d) / 0.82);
    }
    float3 c = LinearToSRGB(saturate(alb));
    c = lerp(c, _DRDarkCol.rgb, k);
    c = lerp(c, float3(20.0, 0.0, 40.0) / 255.0, _DRDark.z);
    return SRGBToLinear(c);
}

// 夜の 部屋・黒い 月の 町(TK nakama.js shade)。光を 受けた 色 lit(線形)に、灯りの まわりだけ 残して 暗がりの 色を 重ね、灯りの 色を 足す
half3 DRNight(half3 lit, float3 ws)
{
    float2 q = float2(ws.x, ws.z + ws.y * _DRDark.w);
    float k = _DRDark.x, glow = 0.0;
    for (int i = 0; i < 16; i++)
    {
        if ((float)i >= _DRHoleCount) break;
        float4 h = _DRHoles[i];
        float d = distance(q, h.xy) / max(h.z, 0.01);
        // 抜き方: 中心 1、半径の 45% で 0.6、縁で 0
        float s = d < 0.45 ? lerp(1.0, 0.6, d / 0.45) : lerp(0.6, 0.0, saturate((d - 0.45) / 0.55));
        k *= 1.0 - h.w * s;
        if (h.w > 0.5) glow += 0.42 * _DRDark.x * saturate(1.0 - d / 0.9);   // 主人公の まわり(0.42)は 色を 足さない
    }
    float3 c = LinearToSRGB(saturate(lit));
    c = lerp(c, _DRDarkCol.rgb, k) + float3(1.0, 0.65, 0.29) * glow;
    return SRGBToLinear(saturate(c));
}

// 4x4 Bayer
float DRBayer4(uint2 p)
{
    const float m[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    return (m[(p.y & 3) * 4 + (p.x & 3)] + 0.5) / 16.0;
}

void DRRevealClip(float4 positionCS)
{
    if (_DRFade > 0.0) clip((1.0 - _DRFade) - DRBayer4((uint2)positionCS.xy));
    if (_DRNoReveal > 0.5) return;
    if (_DRBoxCount > 0.5)
    {
        // 画面の 位置と 深さから ワールド座標(URP の 深さからの 復元と 同じ 手順)
        float2 suv = positionCS.xy / _ScaledScreenParams.xy;
    #if UNITY_REVERSED_Z
        float dz = positionCS.z;
    #else
        float dz = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, positionCS.z);
    #endif
        float3 ws = ComputeWorldSpacePosition(suv, dz, UNITY_MATRIX_I_VP);
        float keepB = 1.0;
        for (int i = 0; i < 8; i++)
        {
            if ((float)i >= _DRBoxCount) break;
            float3 lo = _DRBoxMin[i].xyz - 0.02, hi = _DRBoxMax[i].xyz + 0.02;
            if (all(ws >= lo) && all(ws <= hi)) keepB = min(keepB, lerp(1.0, _DRBoxMax[i].w, _DRBoxMin[i].w));
        }
        if (keepB < 1.0) clip(keepB - DRBayer4((uint2)positionCS.xy));
    }
    if (_DRRevealPosWS.w < 0.5) return;
    float4 pc = TransformWorldToHClip(_DRRevealPosWS.xyz);
    if (pc.w <= 0.0) return;
    float fragDepth = LinearEyeDepth(positionCS.z, _ZBufferParams);
    if (fragDepth > pc.w - _DRRevealParams.z) return;            // 主人公より奥(または同じ)なら そのまま
    float4 sp = ComputeScreenPos(pc);
    float2 puv = sp.xy / sp.w;
    float2 uv = GetNormalizedScreenSpaceUV(positionCS);
    float2 dpx = (uv - puv) * _ScaledScreenParams.xy;
    float rpx = _DRRevealParams.x * _ScaledScreenParams.y * 0.5 * UNITY_MATRIX_P[1][1] / pc.w;
    // 円を画面の下(手前)へ伸ばした形(カプセル)
    if (dpx.y < 0.0) dpx.y = min(0.0, dpx.y + _DRRevealShape.x * rpx);
    float d = length(dpx) / max(rpx, 1.0);
    if (d >= 1.0) return;
    // 低い 所(宝箱・寝台・机・木の 根もと)は 主人公を ほとんど 隠さないので 抜かない(高さ 0.9〜1.3 升の 間で なめらかに)
#if UNITY_REVERSED_Z
    float rz = positionCS.z;
#else
    float rz = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, positionCS.z);
#endif
    float hi = ComputeWorldSpacePosition(positionCS.xy / _ScaledScreenParams.xy, rz, UNITY_MATRIX_I_VP).y;
    if (hi < 0.9) return;
    float keep = lerp(_DRRevealParams.y, 1.0, smoothstep(1.0 - _DRRevealParams.w, 1.0, d));
    keep *= smoothstep(0.2, 0.5, d);   // 主人公の 真上は まるごと 抜く(網目が 顔に かからないように)
    keep = lerp(1.0, keep, smoothstep(0.9, 1.3, hi));
    clip(keep - DRBayer4((uint2)positionCS.xy) + 1e-4);
}
#endif
