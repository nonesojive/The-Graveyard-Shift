// The intro's full-screen effect (intro/onboarding Task 10): one quad drawn straight into clip space over the whole
// view, no lights. It does every screen-wide beat from _Black, _Radius, _Tunnel, _TunnelTime and _Flash (set each
// frame by IntroSequence through a property block):
//   - black: the fade in (0-2 s) and the crash hold (12.5-15 s), alpha over the scene;
//   - the light: a disc of white-hot light _Radius screen heights across, centred, with a soft halo and a chromatic
//     rainbow fringe round its edge (red inside to violet outside, swept across a flat-topped band at the rim that
//     widens as the disc grows);
//   - the tunnel inside the light: polar coordinates, depth = k / r scrolled by _TunnelTime, so rings and speed-streaks
//     rush outward from the bright far end; hues cycle with depth and angle (the wormhole's rainbow), darker at the rim;
//   - the flash: everything to white.
// Premultiplied alpha (Blend One OneMinusSrcAlpha): rgb is the light added, alpha how much of the scene it covers.
// HDR values over 1 feed the scene's bloom. Cheap: two value noises and one atan2 per pixel, WebGL 2 safe.
Shader "GraveyardShift/WormholeTunnel"
{
    Properties
    {
        _Black ("Black", Range(0,1)) = 0
        _Radius ("Light Radius (screen heights)", Float) = 0
        _Tunnel ("Tunnel", Range(0,1)) = 0
        _TunnelTime ("Tunnel Time", Float) = 0
        _Flash ("Flash", Range(0,1)) = 0
        _Fringe ("Fringe Width", Float) = 0.09
        _Speed ("Tunnel Speed", Float) = 3.2
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" "IgnoreProjector"="True" "RenderPipeline"="UniversalPipeline" "PreviewType"="Plane" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "Wormhole"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Black, _Radius, _Tunnel, _TunnelTime, _Flash, _Fringe, _Speed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                // The quad's corners straight to the screen's corners, whatever the camera (the transform only keeps
                // the renderer in view so it is not culled).
                float2 ndc = i.uv * 2.0 - 1.0;
                o.positionCS = float4(ndc.x, ndc.y * _ProjectionParams.x, UNITY_NEAR_CLIP_VALUE, 1.0);
                o.uv = i.uv;
                return o;
            }

            float3 Rainbow(float h)
            {
                return saturate(abs(frac(h + float3(0.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0) - 1.0);
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // Value noise that repeats every `period` cells in x (round the tunnel), so the angle shows no seam.
            float Noise(float2 p, float period)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float x0 = i.x - period * floor(i.x / period);
                float x1 = x0 + 1.0;
                x1 -= period * floor(x1 / period);
                float a = Hash(float2(x0, i.y)), b = Hash(float2(x1, i.y));
                float c = Hash(float2(x0, i.y + 1.0)), d = Hash(float2(x1, i.y + 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float3 TunnelColour(float2 p, float r)
            {
                float ang = atan2(p.y, p.x) * (1.0 / 6.2831853) + 0.5;  // 0..1 round the screen
                float depth = 0.32 / max(r, 0.003) + _TunnelTime * _Speed;
                float twist = ang + depth * 0.035;                       // a slow corkscrew
                float rings = Noise(float2(frac(twist) * 24.0, depth * 1.6), 24.0);
                float streak = Noise(float2(frac(twist) * 64.0, depth * 0.3), 64.0);
                streak = streak * streak * streak;
                float3 hue = Rainbow(depth * 0.07 + twist * 2.0);
                // Bright rings rushing out from the far end give the tunnel its walls.
                float band = pow(0.5 + 0.5 * sin(depth * 6.2831853 * 0.55), 8.0);
                float3 c = lerp(hue, float3(1, 1, 1), 0.08) * (0.12 + 0.7 * rings + 0.9 * band) + streak * 0.8;
                float farEnd = exp(-r * 12.0);
                c = c * smoothstep(0.02, 0.22, r) + float3(1.0, 0.97, 0.92) * farEnd * 1.6;
                return c * lerp(1.0, 0.5, smoothstep(0.65, 1.1, r));      // darker toward the rim
            }

            half4 frag(Varyings i) : SV_Target
            {
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 p = (i.uv - 0.5) * float2(aspect, 1.0);
                float r = length(p);
                float R = _Radius;
                float lit = step(0.00001, R);

                float soft = 0.002 + R * 0.05;
                float mask = (1.0 - smoothstep(R - soft, R + soft, r)) * lit;

                // The rainbow fringe: a band across the rim, red inside to violet outside.
                float w = _Fringe * (0.15 + R) + 0.004;
                // A flat-topped band (full strength across most of its width, soft only at its two edges), so every hue
                // from red (inside) to violet (outside) shows at full strength, not just the cyan at its middle.
                float d = abs(r - R) / w;
                float band = 1.0 - smoothstep(0.75, 1.0, d);
                float hue = saturate((r - (R - 0.75 * w)) / (1.5 * w)) * 0.82; // the whole sweep inside the flat part
                float3 fringe = Rainbow(hue) * band * 1.8 * lit;
                // A soft halo so the pinpoint reads before it has grown.
                float halo = exp(-max(r - R, 0.0) / (0.012 + R * 0.3)) * 0.3 * lit;

                float3 core = float3(1.0, 0.96, 0.9) * (1.15 + 0.6 * exp(-r / max(R, 0.002) * 2.5));
                float3 inside = _Tunnel > 0.001 ? lerp(core, TunnelColour(p, r), _Tunnel) : core;

                // The fringe is drawn over the rim (inside and out), the halo only outside it.
                float3 rgb = inside * mask * (1.0 - band * 0.92) + fringe + float3(1.0, 0.95, 0.9) * halo * (1.0 - mask) * (1.0 - band);
                float a = max(_Black, mask);
                rgb = lerp(rgb, float3(1.3, 1.3, 1.3), _Flash);
                a = lerp(a, 1.0, _Flash);
                return half4(rgb, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
