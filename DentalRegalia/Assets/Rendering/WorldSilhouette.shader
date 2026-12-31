// 建物などの裏に隠れた部分だけ、主人公を薄い影絵で重ねる(ZTest Greater・半透明)。
// 板の絵(_BaseMap)の形を使う。_BaseMap_ST はキャラの MaterialPropertyBlock(コマ)をそのまま使う。
Shader "DentalRegalia/WorldSilhouette"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1,1,1,1)
        _SilColor("Silhouette Color", Color) = (0.55, 0.75, 1.0, 0.45)
        _Cutoff("Alpha Cutoff", Range(0,1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Silhouette"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZTest Greater
            ZWrite Off
            Cull Off
            Stencil { Ref 4 ReadMask 4 Comp NotEqual }   // 手前に いるのが 人物なら 重ねない(建物・木の 裏だけ)
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _SilColor;
                half _Cutoff;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float wy : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws); o.wy = ws.y;
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                clip(i.wy - 0.03);   // 足もとが 地面の下へ 少し入った分は 描かない(足の下に 白い線が 出るため)
                half a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a;
                clip(a - _Cutoff);
                // 柵の 柱などに 足もとだけ 掛かった 所は 重ねない(水色の 四角に 見える)。体まで 隠れた ときに 出す
                return half4(_SilColor.rgb, _SilColor.a * smoothstep(0.25, 0.5, i.wy));
            }
            ENDHLSL
        }
    }
}
