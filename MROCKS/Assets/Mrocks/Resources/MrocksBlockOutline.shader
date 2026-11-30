// MROCKS の「透明度 0% のブロック」用シェーダ（輪郭だけ描く・現実の深度で遮蔽）。
//
// 遮蔽は SDK の標準経路（EnvironmentDepthManager.OcclusionShadersMode = SoftOcclusion）に乗る。
// 遮蔽の種類は SDK のグローバルキーワードが決めるので、#pragma multi_compile で
// 両方のバリアントを常に持つ（MrocksBlockOccluded.shader と同じ方針）。
// キーワードが立っていないときは SDK のマクロが素通しになる。
//
// 二重の安全弁: SDK のキーワードが無い / グローバル float _OcclusionEnabled が 0 の
// どちらかで遮蔽は掛からない（深度未準備でブロックが消えない）。
//
// ブレンドは SDK の OcclusionUnlit と同じ通常 α ブレンド。したがって _BaseColor.rgb は
// α 倍せずに渡す（BlockAppearanceResolver.Resolve の透明ブランチ）。

Shader "MROCKS/BlockOutline"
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

        // パススルーの透明背景と合成するため、SDK の OcclusionUnlit と同じ 2 系統のブレンド。
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Back

        Pass
        {
            Name "OutlineLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing

            // 遮蔽の種類は SDK が管理するグローバルキーワードで決まる。
            // どちらも立っていなければマクロは「何もしない」展開になる。
            #pragma multi_compile _ HARD_OCCLUSION SOFT_OCCLUSION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            // 深度テクスチャを受信済みか（MROCKS.Platform.Quest が 0 / 1 を設定する）。
            float _OcclusionEnabled;

            #include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/URP/EnvironmentOcclusionURP.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                // SDK のマクロが要求する名前（posWorld）。
                float3 posWorld : TEXCOORD1;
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
                output.posWorld = TransformObjectToWorld(input.positionOS.xyz);

                META_DEPTH_INITIALIZE_VERTEX_OUTPUT(output, input.positionOS.xyz);

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 finalColor = _BaseColor;

                // 深度が準備できているときだけ遮蔽する（0 なら素通し）。
                if (_OcclusionEnabled > 0.5)
                {
                    META_DEPTH_OCCLUDE_OUTPUT_PREMULTIPLY(input, finalColor, 0);
                }
                return finalColor;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
