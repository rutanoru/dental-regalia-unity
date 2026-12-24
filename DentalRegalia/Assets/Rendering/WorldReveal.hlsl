// 主人公のまわりを円く「網目抜き」する(建物の裏に入っても主人公が見えるように)。
// 値はグローバル(WorldReveal.cs が毎フレーム入れる)なので SRP Batcher を壊さない。
#ifndef DR_WORLD_REVEAL_INCLUDED
#define DR_WORLD_REVEAL_INCLUDED

float4 _DRRevealPosWS;   // xyz = 主人公の胸のあたり(ワールド), w = 1 で有効
float4 _DRRevealParams;  // x = 半径(ワールド), y = 残す割合(0.35 なら 35% 残る), z = 手前とみなす奥行きの差, w = 縁のぼかし(0..1)
float _DRMaxLit;         // > 0 なら 光を受けた色を 元の絵 × この値 で頭打ちにする(WorldLighting が迷宮で 1 を入れる)
float4 _DRRevealShape;   // x = 画面の下(手前)へ伸ばす長さ(半径の倍数。手前の家の屋根で足もとの道が隠れないように)
// 人物の板だけが MaterialPropertyBlock で入れる(UnityPerMaterial の外。入れない物は 0)
float _DRNoReveal;       // 1 = 網目抜きしない(人物。主人公の前に立つ人物が網目に透けないよう)
float _DRFade;           // 0..1 = 消えている割合(TK の e.alpha の 1 - alpha)。網目(4x4 Bayer)で表す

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
    float keep = lerp(_DRRevealParams.y, 1.0, smoothstep(1.0 - _DRRevealParams.w, 1.0, d));
    clip(keep - DRBayer4((uint2)positionCS.xy));
}
#endif
