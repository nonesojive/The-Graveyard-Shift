// The mouth of an open grave. Draws nothing visible: before any opaque geometry it marks its pixels in the
// stencil buffer (Ref _StencilRef: 1 at yard level, GroundStencil per floor), and ground materials (Toon with Stencil Comp = NotEqual) skip those pixels, so the
// pit modelled under the ground shows through. Nothing else reads the stencil.
Shader "GraveyardShift/GraveOpening"
{
    Properties
    {
        // GroundStencil.ForFloor: 1 yard level, 2 sunken, 4 raised (a bit each). Ground on a floor skips only its own floor's openings.
        [IntRange] _StencilRef ("Stencil Ref", Range(0,255)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry-10" }

        Pass
        {
            Name "GraveOpening"
            Tags { "LightMode"="UniversalForward" }
            ColorMask 0
            ZWrite Off
            ZTest Always
            Cull Off
            Stencil { Ref [_StencilRef] WriteMask [_StencilRef] Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
