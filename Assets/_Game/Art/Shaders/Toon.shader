// Graveyard Shift toon shader (URP 17). One material for everything that uses the shared palette.
// Banded diffuse from the main light + every additional light (the lantern and the portal),
// trilight/SH ambient, palette-driven emission, and an inverted-hull outline pass.
Shader "GraveyardShift/Toon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Palette (Base)", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        _EmissionMap ("Palette (Emission)", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Strength", Color) = (2,2,2,1)
        _ShadowTint ("Shadow Tint", Color) = (0.45,0.4,0.65,1)
        // The least light anything gets, as a fraction of the shadow tint (critic, 2026-11-18: props outside a
        // light pool went pure black). Silhouettes stay readable at night.
        _ShadowFloor ("Shadow Floor", Range(0,1.5)) = 0.62
        _Bands ("Light Bands", Range(1,5)) = 2
        _BandSoftness ("Band Softness", Range(0.001,0.3)) = 0.04
        _RimColor ("Rim Color", Color) = (0.55,0.6,1,1)
        _RimPower ("Rim Power", Range(0.5,8)) = 3
        _RimStrength ("Rim Strength", Range(0,1)) = 0.12
        _OutlineColor ("Outline Color", Color) = (0.08,0.05,0.12,1)
        _OutlineWidth ("Outline Width", Range(0,0.02)) = 0.004
        // Ground materials set Comp to NotEqual (Ref 1): they don't draw where a grave opening
        // (GraveyardShift/GraveOpening) marked the screen, so the pit under it shows. Everything else: Always.
        // Ground mode (visual pass, 2026-11-18): the albedo is painted in world space instead of read from
        // _BaseMap: banded grass, dirt patches, and paths / worn ground from _GroundMap (R path, G worn),
        // a top-down map of the layout baked by the editor's GroundPainter. Keyword _GROUNDMODE.
        [Toggle(_GROUNDMODE)] _GroundMode ("Ground Mode", Float) = 0
        _GrassDark ("Grass Dark", Color) = (0.18,0.32,0.21,1)
        _GrassMid ("Grass Mid", Color) = (0.25,0.42,0.24,1)
        _GrassLight ("Grass Dry", Color) = (0.31,0.35,0.2,1)
        _Dirt ("Dirt", Color) = (0.35,0.25,0.19,1)
        _DirtDark ("Dirt Dark", Color) = (0.29,0.21,0.16,1)
        _PathColor ("Path", Color) = (0.42,0.34,0.26,1)
        _PatchScale ("Patch Scale (per m)", Float) = 0.11
        _DirtAmount ("Dirt Threshold", Range(0,1.2)) = 0.74
        _GroundMap ("Ground Map (R path, G worn, B outside the yard)", 2D) = "black" {}
        _OuterColor ("Outer Ground", Color) = (0.1,0.13,0.15,1)
        _OuterDarken ("Outer Darken", Range(0,1)) = 0
        _GroundMapRect ("Ground Map Rect (x0, z0, w, d)", Vector) = (0,0,1,1)
        // Silhouette mode (piece 4, Task 13, "silhouettes far, fog near"): the skyline's low-detail stand-ins, drawn past
        // the fog to the 350 m far clip. Their fog is capped at 0.85 (min(linear fog, 0.85)) so the shape keeps its
        // outline against the sky, and above _SilhouetteBase metres its fog colour blends toward the sky's horizon
        // colour (_SkyHorizon, set from M_NightSky's _Horizon) over _SilhouetteFade metres. Keyword _SILHOUETTE.
        [Toggle(_SILHOUETTE)] _Silhouette ("Silhouette", Float) = 0
        _SkyHorizon ("Sky Horizon (silhouette fog above the base height)", Color) = (0.169,0.165,0.29,1)
        _SilhouetteBase ("Silhouette Fog Height Base (m)", Float) = 8
        _SilhouetteFade ("Silhouette Fog Height Fade (m)", Float) = 16
        [IntRange] _StencilRef ("Stencil Ref", Range(0,255)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comp", Float) = 8
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Stencil { Ref [_StencilRef] ReadMask [_StencilRef] Comp [_StencilComp] }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor, _EmissionColor, _ShadowTint, _RimColor, _OutlineColor;
            half _Bands, _BandSoftness, _RimPower, _RimStrength, _OutlineWidth, _ShadowFloor;
            half4 _GrassDark, _GrassMid, _GrassLight, _Dirt, _DirtDark, _PathColor;
            float4 _GroundMapRect, _GroundMap_TexelSize;
            half _PatchScale, _DirtAmount, _GroundMode, _OuterDarken;
            half4 _OuterColor;
            half4 _SkyHorizon;
            float _SilhouetteBase, _SilhouetteFade;
        CBUFFER_END

        // The silhouette's fog (Task 13): the fog amount capped at 0.85, so at least 15% of the shape's own colour shows
        // however far it is (for linear fog, MixFogColor's factor is 1 - fog amount), and above _SilhouetteBase metres
        // the colour it fogs toward blends from the fog colour to the sky's horizon colour.
        half3 SilhouetteFog(half3 col, half fogFactor, float heightWS)
        {
            half h = saturate((heightWS - _SilhouetteBase) / max(_SilhouetteFade, 0.001));
            half3 toward = lerp(unity_FogColor.rgb, _SkyHorizon.rgb, h);
            return MixFogColor(col, toward, max(fogFactor, half(0.15)));
        }
        ENDHLSL

        Pass
        {
            Name "ToonForward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _GROUNDMODE
            #pragma shader_feature_local _SILHOUETTE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_EmissionMap);
            TEXTURE2D(_GroundMap); SAMPLER(sampler_GroundMap);
            // Which districts are open (playtest fixes, critic pass 17: locked districts read as stains): one slot per
            // DistrictMap placement, 1 open, 0 locked, set as globals by DistrictMap (never by a material, so unset means
            // locked). The ground map's alpha holds placement index + 1 over each district's footprint.
            float4 _DistrictOpen0, _DistrictOpen1, _DistrictOpen2, _DistrictOpen3;
            float4 _DistrictOpen4, _DistrictOpen5, _DistrictOpen6, _DistrictOpen7;

            float DistrictOpen(float di)
            {
                // 32 slots: eight float4, slot i in component i % 4 of vector i / 4.
                float4 k = float4(0, 1, 2, 3);
                float4 a = _DistrictOpen0 * step(abs(k - di), 0.5) + _DistrictOpen1 * step(abs(k + 4.0 - di), 0.5)
                         + _DistrictOpen2 * step(abs(k + 8.0 - di), 0.5) + _DistrictOpen3 * step(abs(k + 12.0 - di), 0.5)
                         + _DistrictOpen4 * step(abs(k + 16.0 - di), 0.5) + _DistrictOpen5 * step(abs(k + 20.0 - di), 0.5)
                         + _DistrictOpen6 * step(abs(k + 24.0 - di), 0.5) + _DistrictOpen7 * step(abs(k + 28.0 - di), 0.5);
                return a.x + a.y + a.z + a.w;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float a = Hash21(i), b = Hash21(i + float2(1, 0)), c = Hash21(i + float2(0, 1)), d = Hash21(i + 1);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm(float2 p) { return ValueNoise(p) * 0.55 + ValueNoise(p * 2.13 + 7.1) * 0.3 + ValueNoise(p * 4.37 + 3.3) * 0.15; }

            // Stylised ground: hard-edged bands of grass, dirt patches, speckled paths. Hard steps, not blends,
            // so it reads as painted low-poly ground rather than a photo texture.
            half3 GroundAlbedo(float3 wp)
            {
                float2 xz = wp.xz;
                float big = Fbm(xz * _PatchScale);
                float mid = Fbm(xz * _PatchScale * 4.0 + 13.0);
                float fine = ValueNoise(xz * 3.1);
                float g = big * 0.6 + mid * 0.4;
                half3 grass = lerp(_GrassDark.rgb, _GrassMid.rgb, smoothstep(0.38, 0.46, g));
                grass = lerp(grass, _GrassLight.rgb, smoothstep(0.56, 0.64, g));
                grass = lerp(grass, _GrassDark.rgb * 0.82, step(0.8, fine) * 0.75);
                half3 dirtCol = lerp(_DirtDark.rgb, _Dirt.rgb, step(0.5, mid));
                float dv = big + (mid - 0.5) * 0.3;
                // Two steps, not one: a ragged in-between band softens the patch edges (no camouflage blobs).
                float edge = ValueNoise(xz * 2.3 + 9.0);
                float dirt = smoothstep(_DirtAmount - 0.03 - 0.03 * edge, _DirtAmount + 0.04, dv);
                half3 col = lerp(grass, dirtCol, dirt);
                // Fine breakup at half-metre scale: pebbles and dark clods on bare ground, light flecks in grass.
                float peb = ValueNoise(xz * 6.5 + 21.0);
                float clod = step(0.8, peb);
                float fleck = step(0.86, ValueNoise(xz * 9.7 + 3.0));

                float2 muv = (xz - _GroundMapRect.xy) / _GroundMapRect.zw;
                float inMap = (all(muv >= 0) && all(muv <= 1)) ? 1.0 : 0.0;
                half4 m = SAMPLE_TEXTURE2D(_GroundMap, sampler_GroundMap, muv) * inMap;
                // A locked district is dormant meadow: no turned earth round its plots and hardly any wear, until it opens.
                // The alpha is a district index, not a blend: read one texel of mip 0 at its centre (bilinear at a texel
                // centre returns that texel exactly), so neither mipmaps nor filtering average two districts' indices at
                // a fence or in the distance (they did: worn bands over locked land). RGB keeps its mips and filtering.
                // A texel-centre LOD sample, not an inline point sampler, which WebGL does not support.
                float2 texel = clamp(floor(muv * _GroundMap_TexelSize.zw), 0.0, _GroundMap_TexelSize.zw - 1.0);
                float idx = SAMPLE_TEXTURE2D_LOD(_GroundMap, sampler_GroundMap, (texel + 0.5) * _GroundMap_TexelSize.xy, 0).a * inMap;
                float di = floor(idx * 255.0 + 0.5) - 1.0;
                if (di >= 0.0 && DistrictOpen(di) < 0.5) m.g = min(m.g, 0.12);
                float wobble = (mid - 0.5) * 0.45;
                float path = smoothstep(0.44, 0.56, m.r + wobble);
                float worn = smoothstep(0.42, 0.58, m.g + wobble * 1.3);
                float bare = step(0.8, m.g + wobble * 0.5);                 // turned earth close round the graves
                half3 wornCol = lerp(lerp(grass, dirtCol, 0.6), dirtCol * 0.85, bare);
                col = lerp(col, wornCol, worn * (1.0 - path));
                float earth = saturate(dirt + worn);
                col *= lerp(1.0, 0.62, clod * earth);                        // clods on earth
                col = lerp(col, col * 1.36, fleck * (1.0 - earth) * 0.85);   // dry blades in grass
                col = lerp(col, col * 1.42, step(0.93, peb) * earth);       // pale pebbles
                half3 pathCol = lerp(_PathColor.rgb, _PathColor.rgb * 0.74, step(0.72, fine));
                pathCol = lerp(pathCol, _PathColor.rgb * 1.25, step(0.9, ValueNoise(xz * 7.3 + 5.0)));
                col = lerp(col, pathCol, path);
                // Beyond the yard the land sinks toward the fog, so the lit yard reads against a dark distance.
                return lerp(col, _OuterColor.rgb, m.b * _OuterDarken);
            }

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half fog : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half Band(half ndl)
            {
                half x = saturate(ndl) * _Bands;
                half b = floor(x);
                return (b + smoothstep(0.5 - _BandSoftness, 0.5 + _BandSoftness, frac(x))) / _Bands;
            }

            half3 ToonLight(Light l, half3 n)
            {
                half lit = Band(dot(n, l.direction)) * l.shadowAttenuation;
                return l.color * l.distanceAttenuation * lerp(_ShadowTint.rgb * 0.15, 1.0, lit);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 n = normalize(i.normalWS);
                #if defined(_GROUNDMODE)
                // Still multiplied by _BaseMap (white on ground materials): the emission map shares its sampler.
                half3 albedo = GroundAlbedo(i.positionWS) * _BaseColor.rgb * SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                #else
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                #endif
                half3 emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_BaseMap, i.uv).rgb * _EmissionColor.rgb;

                half3 light = SampleSH(n) * lerp(_ShadowTint.rgb, 1.0, 0.5);
                half3 floorLight = _ShadowTint.rgb * _ShadowFloor;

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                light += ToonLight(mainLight, n);

                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = n;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint count = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                UNITY_LOOP for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++)
                {
                    Light l = GetAdditionalLight(li, i.positionWS, half4(1,1,1,1));
                    light += ToonLight(l, n);
                }
                #endif
                LIGHT_LOOP_BEGIN(count)
                    Light l = GetAdditionalLight(lightIndex, i.positionWS, half4(1,1,1,1));
                    light += ToonLight(l, n);
                LIGHT_LOOP_END
                #endif

                light = max(light, floorLight);

                half3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                half rim = pow(1.0 - saturate(dot(n, v)), _RimPower) * _RimStrength;

                half3 col = albedo * light + _RimColor.rgb * rim + emission;
                #if defined(_SILHOUETTE)
                col = SilhouetteFog(col, i.fog, i.positionWS.y);
                #else
                col = MixFog(col, i.fog);
                #endif
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            // Its own light mode, drawn by the renderers' ToonOutline feature just before the opaques (late-game test,
            // 2026-11-19): as SRPDefaultUnlit it ran inside the forward loop, so every object switched shader twice
            // (2,700 SetPass calls a frame; 100 without it). Drawn first, as before, so a surface covers its own outline.
            Tags { "LightMode"="ToonOutline" }
            Cull Front

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _SILHOUETTE

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; half fog : TEXCOORD0; float heightWS : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                float4 cs = TransformObjectToHClip(i.positionOS.xyz);
                float3 nCS = mul((float3x3)UNITY_MATRIX_VP, TransformObjectToWorldNormal(i.normalOS));
                // Constant screen-space width, scaled by distance so far objects don't get fat lines.
                float2 offset = normalize(nCS.xy) * _OutlineWidth * cs.w;
                offset.x *= _ScreenParams.y / _ScreenParams.x;
                cs.xy += offset * min(1.0, 6.0 / max(cs.w, 0.001));
                o.positionCS = cs;
                o.fog = ComputeFogFactor(cs.z);
                o.heightWS = TransformObjectToWorld(i.positionOS.xyz).y;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                #if defined(_SILHOUETTE)
                return half4(SilhouetteFog(_OutlineColor.rgb, i.fog, i.heightWS), 1);
                #else
                return half4(MixFog(_OutlineColor.rgb, i.fog), 1);
                #endif
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Simple Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Simple Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Simple Lit/DepthNormals"
    }
    FallBack Off
}
