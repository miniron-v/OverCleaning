// 놓을 자리 표시(PlacementMarker)용. 바닥(uv.y=0)에서 가장 밝고 위(uv.y=1)로 갈수록
// 흐려지는 빛 벽에, 위로 흘러 올라가는 빛 띠를 얹어 마법진에서 빛이 솟는 모습을 낸다.
// 더해 그리기(Blend One One)로 배경 위에 빛을 얹고, 양면 모두 보인다.
Shader "OverCleaning/PlacementGlow"
{
    Properties
    {
        [HDR] _BaseColor ("Color", Color) = (0.45, 0.9, 1, 1)
        _FadePower ("Fade Power", Range(0.5, 6)) = 2
        _BandCount ("Band Count", Range(0, 8)) = 3
        _BandSpeed ("Band Speed", Range(0, 3)) = 0.6
        _BandStrength ("Band Strength", Range(0, 2)) = 0.8
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            // 한 픽셀에 한 번만 그린다. 벽이 만나는 모서리처럼 면이 화면에서 겹치는 곳이
            // 더해져 더 밝아지지 않게 한다. 먼저 그린 면이 그 픽셀을 차지한다.
            Stencil
            {
                Ref 64
                ReadMask 64
                WriteMask 64
                Comp NotEqual
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _FadePower;
                half _BandCount;
                half _BandSpeed;
                half _BandStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half height = input.uv.y;
                half fade = pow(saturate(1 - height), _FadePower);
                // 위로 흘러가는 빛 띠. 띠 하나의 앞쪽 끝만 밝게 해 솟아오르는 느낌을 준다.
                half band = smoothstep(0.75, 1, frac(height * _BandCount - _Time.y * _BandSpeed));
                half glow = fade * (1 + _BandStrength * band);
                return half4(_BaseColor.rgb * _BaseColor.a * glow, 1);
            }
            ENDHLSL
        }
    }
}
