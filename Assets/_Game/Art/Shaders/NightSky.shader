// The night sky (visual pass, 2026-11-18): an unlit skybox with a three-stop gradient that meets the fog colour
// at the horizon, a moon with a soft halo, twinkling stars, slow posterised clouds lit on the moon side, and
// two bands of silhouettes on the horizon (far hills, near pines) so the world doesn't end in a flat line.
// Everything is computed from the view direction: no textures, one pass, cheap enough for WebGL.
Shader "GraveyardShift/NightSky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.043,0.039,0.102,1)
        _Mid ("Mid", Color) = (0.11,0.102,0.227,1)
        _Horizon ("Horizon (= fog colour)", Color) = (0.165,0.157,0.282,1)
        _MoonDir ("Moon Direction", Vector) = (0.55,0.42,-0.72,0)
        _MoonColor ("Moon", Color) = (0.95,0.92,0.79,1)
        _MoonRadius ("Moon Radius (radians)", Float) = 0.06
        _HaloColor ("Halo", Color) = (0.55,0.55,0.75,1)
        _StarGrid ("Star Grid", Float) = 90
        _StarAmount ("Star Amount", Range(0,0.2)) = 0.06
        _CloudColor ("Cloud", Color) = (0.2,0.185,0.36,1)
        _CloudRim ("Cloud Moonlit Rim", Color) = (0.36,0.345,0.53,1)
        _CloudCover ("Cloud Cover", Range(0,1)) = 0.42
        _HillColor ("Far Hills", Color) = (0.165,0.157,0.31,1)
        _TreeMid ("Mid Pines", Color) = (0.118,0.11,0.22,1)
        _TreeColor ("Near Pines", Color) = (0.078,0.075,0.15,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _Mid, _Horizon, _MoonColor, _HaloColor, _CloudColor, _CloudRim, _HillColor, _TreeColor, _TreeMid;
                float4 _MoonDir;
                float _MoonRadius, _StarGrid, _StarAmount, _CloudCover;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.dir = i.positionOS.xyz;
                return o;
            }

            float Hash31(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Hash11(float x) { return frac(sin(x * 127.1) * 43758.5453); }

            float Noise2(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float a = Hash11(dot(i, float2(1.0, 57.0)));
                float b = Hash11(dot(i + float2(1, 0), float2(1.0, 57.0)));
                float c = Hash11(dot(i + float2(0, 1), float2(1.0, 57.0)));
                float d = Hash11(dot(i + float2(1, 1), float2(1.0, 57.0)));
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm2(float2 p) { return Noise2(p) * 0.55 + Noise2(p * 2.07 + 3.1) * 0.3 + Noise2(p * 4.31 + 7.7) * 0.15; }

            // Height of a silhouette band at azimuth `az` (radians): one tree per cell, placed off-centre, of varying
            // width and height, some cells empty, and now and then a bare dead tree (a thin spike) instead of a pine.
            float Pines(float az, float count, float baseH, float peakH, float seed)
            {
                float x = az * count / 6.2831853;
                float cell = floor(x), f = frac(x);
                float h = Hash11(cell + seed), c = 0.5 + (Hash11(cell + seed + 7.0) - 0.5) * 0.5;
                float w = 0.32 + 0.4 * Hash11(cell + seed + 13.0);
                bool dead = Hash11(cell + seed + 29.0) > 0.88;
                w = dead ? w * 0.25 : w;
                float tri = saturate(1.0 - abs(f - c) / w);
                float height = peakH * (0.55 + 0.9 * h) * (dead ? 1.3 : 1.0);
                return baseH + tri * height * step(0.12, h);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float y = d.y;
                half3 col = lerp(_Horizon.rgb, _Mid.rgb, smoothstep(0.0, 0.28, y));
                col = lerp(col, _Zenith.rgb, smoothstep(0.28, 0.95, y));

                // Stars: one candidate per grid cell on the sphere, faded out toward the horizon, twinkling.
                float3 g = d * _StarGrid;
                float3 cell = floor(g);
                float h = Hash31(cell);
                float3 centre = cell + 0.5 + (float3(Hash31(cell + 11.0), Hash31(cell + 23.0), Hash31(cell + 37.0)) - 0.5) * 0.7;
                float dist = length(g - centre);
                float star = step(1.0 - _StarAmount, h) * smoothstep(0.16 + h * 0.08, 0.0, dist);
                star *= 0.6 + 0.4 * sin(_Time.y * (1.3 + h * 3.0) + h * 60.0);
                star *= smoothstep(0.08, 0.35, y);

                // Moon and halo.
                float3 md = normalize(_MoonDir.xyz);
                float cosA = dot(d, md);
                float edge = cos(_MoonRadius);
                float disc = smoothstep(edge - 0.00012, edge + 0.00012, cosA);
                float3 side = normalize(d - md * cosA + 1e-5);
                float craters = Noise2((d.xy - md.xy) * 140.0);
                half3 moon = _MoonColor.rgb * (0.86 + 0.14 * step(0.55, craters));
                float halo = pow(saturate(cosA), 900.0) * 0.55 + pow(saturate(cosA), 60.0) * 0.18;
                // A clear ring of light about three discs wide (critic, 2026-11-18).
                halo += smoothstep(cos(_MoonRadius * 3.2), edge, cosA) * 0.15;

                col += _HaloColor.rgb * halo;
                col += star * (1.0 - disc);
                col = lerp(col, moon, disc);

                // Clouds: posterised noise on a dome above the camera, drifting; a brighter rim on the moon side.
                float cloud = 0.0, rim = 0.0;
                if (y > 0.0)
                {
                    // Small drifting clouds high in the sky, kept off the horizon so they never read as hills.
                    float2 uv = d.xz / (y + 0.35) * float2(0.35, 1.1) + _Time.y * float2(0.006, 0.002);
                    float n = Fbm2(uv);
                    float t = 0.66 - _CloudCover * 0.12;
                    cloud = step(t, n) * smoothstep(0.3, 0.5, y);
                    rim = step(t, n) - step(t + 0.04, n);
                }
                float2 flat = normalize(d.xz + 1e-5), mflat = normalize(md.xz + 1e-5);
                float moonSide = saturate(dot(flat, mflat) * 0.5 + 0.5);
                half3 cloudCol = lerp(_CloudColor.rgb, _CloudRim.rgb, rim * moonSide * moonSide);
                col = lerp(col, cloudCol, cloud * 0.92);

                // Thin wisps of cloud drifting across the moon's part of the sky (critic, 2026-11-18: no clouds
                // read from the yard). Long stretched bands in moon-relative coordinates, brightest near the moon,
                // so some pass in front of its disc.
                float3 mr = normalize(cross(float3(0, 1, 0), md));
                float3 mu = cross(md, mr);
                float2 m2 = float2(dot(d, mr), dot(d, mu));
                float near = smoothstep(0.62, 0.12, length(m2)) * step(0.0, cosA);
                float wn = Fbm2(float2(m2.x * 2.6 + _Time.y * 0.004, m2.y * 15.0 + m2.x * 1.3));
                float wisp = step(0.6, wn) * near;
                float wispEdge = (step(0.6, wn) - step(0.66, wn)) * near;
                half3 wispCol = lerp(_CloudColor.rgb, _CloudRim.rgb * 1.35, saturate(1.0 - length(m2) * 1.6));
                wispCol = lerp(wispCol, _CloudRim.rgb * 1.7, wispEdge * 0.6);
                col = lerp(col, wispCol, wisp * 0.82);

                // Horizon silhouettes: far hills, then a row of pines in front.
                float az = atan2(d.x, d.z);
                float hill = 0.035 + 0.03 * Noise2(float2(az * 3.0, 0.5)) + 0.02 * Noise2(float2(az * 9.0, 2.5));
                col = lerp(col, _HillColor.rgb, step(y, hill));
                // Three rows of trees, each darker and nearer: back, middle, front. A church spire far off to the west.
                col = lerp(col, lerp(_HillColor.rgb, _TreeMid.rgb, 0.35), step(y, Pines(az, 70.0, 0.03, 0.05, 41.0)));
                float spire = saturate(1.0 - abs(az + 1.15) / 0.012) * 0.11 + saturate(1.0 - abs(az + 1.15) / 0.05) * 0.05;
                col = lerp(col, _TreeMid.rgb, step(y, 0.04 + spire) * step(abs(az + 1.15), 0.05));
                col = lerp(col, _TreeMid.rgb, step(y, Pines(az + 0.02, 110.0, 0.018, 0.055, 17.0)));
                col = lerp(col, _TreeColor.rgb, step(y, Pines(az + 0.031, 160.0, 0.006, 0.045, 3.0)));
                col = y < 0.0 ? _Horizon.rgb : col;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
