// MROCKS のプレビュー輪郭用シェーダ。
//
// 「発光して見える」輪郭を、ビルドで確実に動く形で提供する。
//
// なぜ URP Unlit を使わないか:
//   - URP Unlit に _EmissionColor は無い（_BaseColor / _BaseMap / _Cutoff だけ）。
//   - URP Unlit の透明パスは #pragma shader_feature_local_fragment の
//     _SURFACE_TYPE_TRANSPARENT で切り替わる。shader_feature_local は
//     「ビルドに含まれるマテリアルがそのキーワードを使っていなければ剥がされる」ため、
//     実行時にプロパティを書き換えて加算合成にする方式はビルドでマゼンタになる恐れがある。
//   - このシェーダは Resources/ 配下にあり常にビルドへ含まれる。
//
// 合成式は加算（Blend SrcAlpha One）。_BaseColor.a がそのまま「足す量」になる。
//
// Cull Front で「わずかに大きい箱の裏面」だけを描く。本体が深度を書くので、
// 裏面は本体シルエットの内側で深度テストに落ち、外側の帯だけが加算される（輪郭線）。
// 前面まで描くと本体全体が加算で白っぽくなり、ブロックの色が読めなくなる。

Shader "MROCKS/PreviewGlow"
{
    Properties
    {
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        // 加算合成。ピクセルシェーダの戻り値を SrcAlpha 倍して加算する。
        Blend SrcAlpha One
        ZWrite Off
        ZTest LEqual
        Cull Front

        Pass
        {
            Name "PreviewGlow"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                // Single Pass Instanced で両眼に描くために必須。
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                return _BaseColor;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
