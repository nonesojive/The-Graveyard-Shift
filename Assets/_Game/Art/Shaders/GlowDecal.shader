// A pool of fake light on the ground (visual pass, 2026-11-18): an additive, unlit quad with a soft radial
// falloff, laid flat under lanterns, candles and the portal. Two realtime lights is the budget, so every
// other "light" in the yard is one of these plus its emissive source. Fogged like everything else.
Shader "GraveyardShift/GlowDecal"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1,0.7,0.28,0.25)
        _Falloff ("Falloff", Range(0.5,6)) = 2.2
        _Wobble ("Flicker", Range(0,0.5)) = 0.08
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" "RenderPipeline"="UniversalPipeline" }
        Blend One One
        ZWrite Off
        Cull Off
        Offset -1, -1

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Falloff, _Wobble;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half fog : TEXCOORD1; float seed : TEXCOORD2; };

            Varyings vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                float3 w = TransformObjectToWorld(float3(0, 0, 0));
                o.seed = frac(sin(dot(w.xz, float2(12.9898, 78.233))) * 43758.5453) * 6.28;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float r = length(i.uv - 0.5) * 2.0;
                half a = pow(saturate(1.0 - r), _Falloff);
                half flicker = 1.0 + _Wobble * (sin(_Time.y * 7.0 + i.seed) * 0.6 + sin(_Time.y * 13.0 + i.seed * 2.0) * 0.4);
                half3 c = _Color.rgb * _Color.a * a * flicker;
                // Additive: fade the glow out with fog instead of mixing it toward the fog colour.
                c *= ComputeFogIntensity(i.fog);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
