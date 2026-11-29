// MROCKS の「遮蔽しない素の Unlit」シェーダ（グリッド線・原点マーカー用）。
//
// なぜ自前で持つか（実機 2026-11-29 / findings.md §22）:
//   Shader.Find("Universal Render Pipeline/Unlit") は**実機ビルドで null を返す**。
//   URP の Unlit はどのマテリアルからも参照されておらず、
//   GraphicsSettings.m_AlwaysIncludedShaders にも入っていないため、プレイヤービルドから
//   除外される。エディタの Shader.Find はプロジェクト内の全シェーダを検索できるので
//   再現せず、「エディタでは正常・実機だけ描画されない」という症状になっていた。
//   new Material(null) が ArgumentNullException を投げ、WorldRenderer.Render が
//   ブロック描画ループに到達しない = ブロックが 1 個も描かれない、という連鎖もしていた。
//
//   Resources/ 配下のシェーダは Player ビルドに必ず含まれる。したがって
//   BlockMaterials.FallbackShaderName / GridShaderName もこのシェーダを指す。
//
// 要件（グリッド線・原点マーカーを 1 ドローコールで描くための最小構成）:
//   - URP の UniversalForward パス（ShaderGraph ではない手書き HLSL）
//   - _BaseColor プロパティ（BlockMaterials が色を設定する）
//   - Cull Off（線・板ポリゴンをどちらから見ても描く）
//   - ZWrite Off / 通常 α ブレンド（パススルーの透明背景と合成する）
//   - 両眼対応（UNITY_VERTEX_OUTPUT_STEREO / UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX）
//   - 遮蔽しない（グリッドは「目安」なので現実の手で隠れる必要が無い・設計 04 T7）
//
// ブレンドは通常 α（SrcAlpha OneMinusSrcAlpha）。したがって _BaseColor.rgb は
// α 倍せずに渡す（BlockAppearanceResolver の透明ブランチと同じ扱い）。

Shader "MROCKS/Unlit"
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

        // パススルーの透明背景と合成する。両眼（Single Pass Instanced）でも同じ式。
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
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
