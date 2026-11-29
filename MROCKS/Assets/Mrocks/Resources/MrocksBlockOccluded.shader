// MROCKS の配置済みブロック本体用シェーダ（ライティングあり・現実の深度で遮蔽）。
//
// なぜ SDK の EnvironmentDepth/OcclusionLit を使わないか:
//   SDK の OcclusionLit は「SOFT_OCCLUSION キーワードが有効なら無条件に output *= occlusion」
//   する。EnvironmentDepthManager は SetOcclusionShaderKeywords を PreprocessDepthTexture より
//   先に呼ぶため、最初のフレームは「キーワード有効・前処理テクスチャ未生成」になり、
//   CalculateEnvironmentDepthSoftOcclusion が 0 を返して **output *= 0 = 完全に不可視** になる。
//   実機ではこれがそのまま「ブロックが見えない」になっていた（Simulator は IsSupported == false
//   でキーワードが立たないため再現しない）。
//
// このシェーダの方針:
//   - 遮蔽は SDK のグローバルキーワードではなく、自前のグローバル float
//     _OcclusionEnabled（MROCKS.Platform.Quest の EnvironmentDepthOcclusionProvider が制御）
//     が 1 のときだけ適用する。0 なら素通し（output を書き換えない）。
//   - 深度が届いていない間は C# 側が 0 を入れるので、**不可視にならない**。
//   - 深度テクスチャの供給元は引き続き EnvironmentDepthManager（OcclusionShadersMode = None）。
//   - SOFT_OCCLUSION は SDK が前処理テクスチャを生成するときだけ使える（None では生成されない）。
//     したがって HARD 相当（二値）の判定を自前でコンパイルし、_OcclusionEnabled で ON/OFF する。
//
// 色は _BaseColor（マテリアルごとに持つ）。SRP Batcher と両立させるため
// MaterialPropertyBlock は使わない（色 × 透明度ごとにマテリアルを用意する）。
// ブレンドは SDK の OcclusionLit と同じ乗算済み（One OneMinusSrcAlpha）。
// したがって渡す色の RGB は α 倍済みでなければならない（BlockAppearanceResolver）。

Shader "MROCKS/BlockOccluded"
{
    Properties
    {
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.25
        _Metallic ("Metallic", Range(0, 1)) = 0
        _EnvironmentDepthBias ("Environment Depth Bias", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            // SDK の OcclusionLit と同じ乗算済みブレンド（パススルーの透明背景と合成するため）。
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing

            // Universal Render Pipeline keywords（SDK の OcclusionLit と同じ組み合わせ）
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Smoothness;
                half _Metallic;
                float _EnvironmentDepthBias;
            CBUFFER_END

            // 遮蔽の ON/OFF。グローバル float（Shader.SetGlobalFloat）。
            // UnityPerMaterial の外に置く（マテリアルごとの値ではない）。
            float _OcclusionEnabled;

            // HARD_OCCLUSION を自前で定義して、SDK の遮蔽マクロを常にコンパイルさせる。
            // グローバルキーワード（HARD_OCCLUSION / SOFT_OCCLUSION）には依存しない
            // （EnvironmentDepthManager.OcclusionShadersMode = None のまま）。
            // ON/OFF は _OcclusionEnabled の実行時分岐で行う。
            #ifndef HARD_OCCLUSION
            #define HARD_OCCLUSION
            #endif
            #include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/URP/EnvironmentOcclusionURP.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                // 環境深度の再投影に使う。SDK のマクロがこの名前（posWorld）を要求する。
                float3 posWorld : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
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

                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionCS = positionInputs.positionCS;
                output.posWorld = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;

                // SDK のマクロで世界座標を渡す（posWorld と同じ値）。
                META_DEPTH_INITIALIZE_VERTEX_OUTPUT(output, input.positionOS.xyz);

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                InputData lightingInput = (InputData)0;
                lightingInput.positionWS = input.posWorld;
                lightingInput.normalWS = normalize(input.normalWS);
                lightingInput.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.posWorld);
                lightingInput.shadowCoord = TransformWorldToShadowCoord(input.posWorld);
                lightingInput.positionCS = input.positionCS;

                SurfaceData surfaceInput = (SurfaceData)0;
                surfaceInput.albedo = _BaseColor.rgb;
                surfaceInput.alpha = _BaseColor.a;
                surfaceInput.specular = half3(0, 0, 0);
                surfaceInput.normalTS = half3(0, 0, 1);
                surfaceInput.metallic = _Metallic;
                surfaceInput.smoothness = _Smoothness;
                surfaceInput.occlusion = 1.0;
                surfaceInput.emission = 0;
                surfaceInput.clearCoatMask = 0;
                surfaceInput.clearCoatSmoothness = 0;

                half4 finalColor = UniversalFragmentPBR(lightingInput, surfaceInput);

                // 深度が準備できているときだけ遮蔽する。
                // 0 のときは output を書き換えない（= 遮蔽なしで必ず見える）。
                if (_OcclusionEnabled > 0.5)
                {
                    META_DEPTH_OCCLUDE_OUTPUT_PREMULTIPLY(input, finalColor, _EnvironmentDepthBias);
                }

                return finalColor;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            // SRP Batcher はシェーダ内の全パスが同じ UnityPerMaterial レイアウトを持つことを要求する。
            // ForwardLit パスと同じ宣言を置く（影パスだけ宣言が無いとシェーダ全体が非対応になる）。
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Smoothness;
                half _Metallic;
                float _EnvironmentDepthBias;
            CBUFFER_END

            // URP の ShadowUtils が毎パス設定する（ShadowCasterPass.hlsl と同じ宣言）。
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                positionCS = ApplyShadowClamping(positionCS);
                output.positionCS = positionCS;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
