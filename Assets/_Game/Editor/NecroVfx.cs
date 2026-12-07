using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// The Necromancer's magic and the work effects (owner, 2026-11-18), built in code with the scene:
    ///   the green wisps round the floating lantern;
    ///   the portal: motes pulled into the swirl from all round it, embers rising off the dais, a burst when it
    ///   swallows something, and the trail material for loot being drawn in;
    ///   the strike bursts: dirt from graves, chips from wood, sparks from ore.
    /// All URP Particles/Unlit (no lights: the realtime-light budget stays at two). Assets go in Art/Vfx/.
    /// </summary>
    public static class NecroVfx
    {
        const string Dir = "Assets/_Game/Art/Vfx";
        static readonly Color NecroGreen = new(0.38f, 1f, 0.55f, 1f);
        /// <summary>
        /// The hand lantern's warm necro green (night-6 playtest, 2026-11-21: "yellow looks weird ... shifted a bit more
        /// to green"): a yellow-green, hue ~85 deg, so it reads as a lit lantern and stays apart from the portal's green.
        /// The glass (ViewModelSetup), this halo, wisps and motes and the realtime light (GreyboxSetup) move together.
        /// </summary>
        public static readonly Color LanternGreen = new(0.74f, 1f, 0.4f, 1f);

        // ───────────────────────────── shared assets ─────────────────────────────

        /// <summary>A soft round dot (white, alpha falling off to the edge), for every glowing mote.</summary>
        public static Texture2D SoftDot()
        {
            string path = $"{Dir}/T_SoftDot.png";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex != null) return tex;
            Directory.CreateDirectory(Dir);
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - r);
                a = a * a * (3f - 2f * a);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Additive glow (motes, sparks, trails). Colour comes from the particles / trail.</summary>
        public static Material Glow() => Particle("M_Vfx_Glow", additive: true, SoftDot());

        /// <summary>Additive glow with an HDR base colour, so bloom catches it (portal streaks, wisps).</summary>
        public static Material Hot()
        {
            var m = Particle("M_Vfx_GlowHot", additive: true, SoftDot());
            m.SetColor("_BaseColor", new Color(1.2f, 2.6f, 1.4f, 1f)); // green, so it blooms green, not white
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A soft glow disc in one colour (the lantern's halo).</summary>
        static Material Tinted(string name, Color colour)
        {
            var m = Particle(name, additive: true, SoftDot());
            m.SetColor("_BaseColor", colour);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Plain alpha-blended, for solid bits (dirt, chips) drawn as little meshes.</summary>
        public static Material Solid() => Particle("M_Vfx_Solid", additive: false, null);

        static Material Particle(string name, bool additive, Texture tex)
        {
            Directory.CreateDirectory(Dir);
            string path = $"{Dir}/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            if (additive)
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 2f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.One);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                m.SetFloat("_Surface", 0f);
                m.SetOverrideTag("RenderType", "Opaque");
                m.SetFloat("_SrcBlend", (float)BlendMode.One);
                m.SetFloat("_DstBlend", (float)BlendMode.Zero);
                m.SetFloat("_ZWrite", 1f);
                m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Geometry;
            }
            m.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Mesh Cube()
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(tmp);
            return mesh;
        }

        static ParticleSystem NewSystem(string name, Transform parent, Vector3 localPos, Material mat, bool world)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.playOnAwake = true;
            main.maxParticles = 200;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static ParticleSystem.MinMaxGradient Fade(Color a, Color b)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            return new ParticleSystem.MinMaxGradient(g);
        }

        // ───────────────────────────── the lantern ─────────────────────────────

        /// <summary>
        /// The magic that holds the floating lantern up (critic, pass 6: it has to read as held by magic, not as a
        /// lamp in the world): a soft green halo behind it, three bright wisps orbiting it with trails, and fine
        /// motes drifting off. All local to the float point, so they ride with it.
        /// </summary>
        public static void LanternWisps(Transform lantern, float radius)
        {
            // Halo: a camera-facing soft disc just behind the lantern (the float point is camera-local, so an
            // unrotated quad always faces the lens).
            var halo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            halo.name = "Halo";
            Object.DestroyImmediate(halo.GetComponent<Collider>());
            halo.transform.SetParent(lantern, false);
            halo.transform.localPosition = new Vector3(0f, 0f, 0.06f);
            halo.transform.localScale = Vector3.one * radius * 3.2f; // critic pass 9: it flooded the corner
            var hr = halo.GetComponent<MeshRenderer>();
            hr.sharedMaterial = Tinted("M_Vfx_LanternHalo", new Color(LanternGreen.r, LanternGreen.g, LanternGreen.b, 0.22f)); // warm green (night-6 playtest; #3CFF6A before), half strength (pass 10)
            hr.shadowCastingMode = ShadowCastingMode.Off;
            hr.receiveShadows = false;

            // Three wisps on a ring round the lantern, each leaving a fading trail.
            var glow = Glow();
            var wisps = NewSystem("NecroWisps", lantern, Vector3.zero, glow, world: false);
            {
                var main = wisps.main;
                main.loop = true;
                main.prewarm = true;
                main.duration = 3f;
                main.startLifetime = 3f;
                main.startSpeed = 0f;
                main.startSize = radius * 0.16f;
                main.startColor = new Color(0.84f, 1f, 0.6f, 0.85f); // pale warm green (night-6 playtest; #9CFF9C before)
                main.maxParticles = 6;
                var em = wisps.emission;
                em.rateOverTime = 0f;
                em.SetBursts(new[] { new ParticleSystem.Burst(0f, 3) });
                var shape = wisps.shape;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = radius;
                shape.radiusThickness = 0f;
                shape.arcMode = ParticleSystemShapeMultiModeValue.BurstSpread;
                shape.arcSpread = 0.333f;
                shape.rotation = new Vector3(90f, 0f, 0f);
                var vel = wisps.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.Local;
                // Each module's x/y/z and orbital x/y/z must share one curve mode (else Unity errors every frame).
                vel.orbitalX = new ParticleSystem.MinMaxCurve(0f);
                vel.orbitalY = new ParticleSystem.MinMaxCurve(3.4f);
                vel.orbitalZ = new ParticleSystem.MinMaxCurve(0f);
                var flat = AnimationCurve.Constant(0f, 1f, 0f);
                vel.x = new ParticleSystem.MinMaxCurve(1f, flat);
                vel.z = new ParticleSystem.MinMaxCurve(1f, flat);
                // A gentle bob as they go round.
                vel.y = new ParticleSystem.MinMaxCurve(radius * 0.9f, new AnimationCurve(
                    new Keyframe(0f, 0f), new Keyframe(0.25f, 1f), new Keyframe(0.5f, 0f), new Keyframe(0.75f, -1f), new Keyframe(1f, 0f)));
                var col = wisps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(1f, 0.92f), new GradientAlphaKey(0f, 1f) });
                col.color = new ParticleSystem.MinMaxGradient(g);
                var trails = wisps.trails;
                trails.enabled = true;
                trails.mode = ParticleSystemTrailMode.PerParticle;
                trails.ratio = 1f;
                trails.lifetime = 0.16f;
                trails.minVertexDistance = 0.004f;
                trails.worldSpace = false;
                trails.dieWithParticles = true;
                trails.inheritParticleColor = true;
                trails.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
                trails.colorOverTrail = new ParticleSystem.MinMaxGradient(new Color(0.74f, 1f, 0.42f, 0.9f), new Color(0.5f, 0.82f, 0.26f, 0f));
                var r = wisps.GetComponent<ParticleSystemRenderer>();
                r.trailMaterial = glow;
                wisps.Play();
            }

            // Fine motes drifting up and off.
            var motes = NewSystem("NecroMotes", lantern, Vector3.zero, Glow(), world: false);
            {
                var main = motes.main;
                main.loop = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.5f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(radius * 0.1f, radius * 0.22f);
                main.startColor = LanternGreen;
                main.maxParticles = 40;
                var em = motes.emission;
                em.rateOverTime = 16f;
                var shape = motes.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = radius * 0.8f;
                var vel = motes.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.Local;
                vel.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f);
                vel.orbitalY = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
                vel.orbitalZ = new ParticleSystem.MinMaxCurve(0f, 0f);
                vel.y = new ParticleSystem.MinMaxCurve(radius * 0.4f, radius * 0.9f);
                vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
                vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                var col = motes.colorOverLifetime;
                col.enabled = true;
                col.color = Fade(LanternGreen, new Color(0.86f, 1f, 0.66f));
                motes.Play();
            }
        }

        // ───────────────────────────── the portal ─────────────────────────────

        public struct PortalVfx
        {
            public ParticleSystem SwallowBurst;
            public Material Trail;
        }

        /// <summary>
        /// The portal's necro energy (critic, pass 6: make it read as suction): bright streaks spiralling into the
        /// swirl, a pale pulsing core, green light spilling onto the stone ring, embers rising well off the dais, a
        /// round rune glowing on the dais (instead of the slab's painted rectangles), and the swallow burst.
        /// <paramref name="swirlWorld"/> is the swirl's centre; the swirl faces the yard (-Z). Bloom picks up the
        /// hot material (HDR base colour).
        /// </summary>
        public static PortalVfx Portal(Transform portalRoot, Vector3 swirlWorld, Quaternion facing, float swirlRadius, Vector3 daisTopWorld, Vector2 daisSize)
        {
            var glow = Glow();
            var hot = Hot();
            var root = new GameObject("NecroVfx").transform;
            root.SetParent(portalRoot, false);

            // Inflow: streaks from a wide ring, falling inward and round, stretched along their motion.
            var inflow = NewSystem("Inflow", root, Vector3.zero, hot, world: false);
            inflow.transform.SetPositionAndRotation(swirlWorld + Vector3.back * 0.25f, facing);
            {
                var main = inflow.main;
                main.loop = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.6f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.14f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.45f, 1f, 0.55f), new Color(0.85f, 1f, 0.75f));
                main.maxParticles = 400;
                var em = inflow.emission;
                em.rateOverTime = 150f;
                var shape = inflow.shape;
                shape.shapeType = ParticleSystemShapeType.Circle; // in the local XY plane: the swirl's face
                shape.radius = swirlRadius * 1.5f;
                shape.radiusThickness = 0.45f;
                var vel = inflow.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.Local;
                vel.radial = new ParticleSystem.MinMaxCurve(-2.4f, -3.4f);
                vel.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f);
                vel.orbitalY = new ParticleSystem.MinMaxCurve(0f, 0f);
                vel.orbitalZ = new ParticleSystem.MinMaxCurve(1.1f, 1.7f);
                vel.z = new ParticleSystem.MinMaxCurve(0.1f, 0.4f); // and a little into the arch (local +z, away from the yard)
                vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
                vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
                var col = inflow.colorOverLifetime;
                col.enabled = true;
                col.color = Fade(new Color(0.35f, 0.95f, 0.5f), new Color(0.95f, 1f, 0.9f));
                var size = inflow.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.8f, 1f, 0.25f));
                var r = inflow.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.09f;
                r.lengthScale = 2.2f;
                inflow.Play();
            }

            // Core: soft pale discs pulsing at the centre of the swirl.
            var core = NewSystem("Core", root, Vector3.zero, glow, world: false);
            core.transform.SetPositionAndRotation(swirlWorld + Vector3.back * 0.35f, facing);
            {
                var main = core.main;
                main.loop = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 1.8f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(swirlRadius * 0.4f, swirlRadius * 0.62f);
                // Capped green-white (pass 10): additive discs stacked up to a white hotspot over the painted vortex.
                main.startColor = new Color(0.42f, 0.8f, 0.48f, 0.2f);
                main.maxParticles = 20;
                var em = core.emission;
                em.rateOverTime = 4.5f;
                var shape = core.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.1f;
                var col = core.colorOverLifetime;
                col.enabled = true;
                col.color = Fade(new Color(0.75f, 1f, 0.8f), new Color(0.45f, 0.95f, 0.55f));
                var size = core.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.1f));
                core.Play();
            }

            // Rim: big faint green glows along the ring, so the light spills onto the stone.
            var rim = NewSystem("RimGlow", root, Vector3.zero, glow, world: false);
            rim.transform.SetPositionAndRotation(swirlWorld + Vector3.back * 0.45f, facing);
            {
                var main = rim.main;
                main.loop = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.4f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(swirlRadius * 0.45f, swirlRadius * 0.7f);
                main.startColor = new Color(0.3f, 1f, 0.45f, 0.22f);
                main.maxParticles = 60;
                var em = rim.emission;
                em.rateOverTime = 22f;
                var shape = rim.shape;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = swirlRadius * 1.02f;
                shape.radiusThickness = 0.05f;
                var col = rim.colorOverLifetime;
                col.enabled = true;
                col.color = Fade(new Color(0.3f, 1f, 0.45f), new Color(0.3f, 1f, 0.45f));
                rim.Play();
            }

            // Embers rising well off the dais, drifting toward the swirl.
            var embers = NewSystem("DaisEmbers", root, Vector3.zero, hot, world: true);
            embers.transform.SetPositionAndRotation(daisTopWorld + Vector3.up * 0.05f, Quaternion.identity);
            {
                var main = embers.main;
                main.loop = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 2.8f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 1.3f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
                main.startColor = new ParticleSystem.MinMaxGradient(NecroGreen, new Color(0.7f, 1f, 0.8f));
                main.maxParticles = 200;
                var em = embers.emission;
                em.rateOverTime = 70f;
                var shape = embers.shape;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = Mathf.Min(daisSize.x, daisSize.y) * 0.45f;
                shape.radiusThickness = 0.25f;
                shape.rotation = new Vector3(-90f, 0f, 0f); // flat on the dais, emitting upward
                var toSwirl = swirlWorld - daisTopWorld;
                toSwirl.y = 0f;
                var force = embers.forceOverLifetime;
                force.enabled = true;
                force.space = ParticleSystemSimulationSpace.World;
                force.x = new ParticleSystem.MinMaxCurve(toSwirl.normalized.x * 0.35f);
                force.y = new ParticleSystem.MinMaxCurve(0.25f);
                force.z = new ParticleSystem.MinMaxCurve(toSwirl.normalized.z * 0.35f);
                var noise = embers.noise;
                noise.enabled = true;
                noise.strength = 0.3f;
                noise.frequency = 0.6f;
                var col = embers.colorOverLifetime;
                col.enabled = true;
                col.color = Fade(NecroGreen, new Color(0.75f, 1f, 0.85f));
                var r = embers.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.06f;
                r.lengthScale = 1.5f;
                embers.Play();
            }

            // The round rune on the dais, where loot is set down.
            var rune = GameObject.CreatePrimitive(PrimitiveType.Quad);
            rune.name = "DaisRune";
            Object.DestroyImmediate(rune.GetComponent<Collider>());
            rune.transform.SetParent(root, false);
            rune.transform.SetPositionAndRotation(daisTopWorld + Vector3.up * 0.02f, Quaternion.Euler(90f, 0f, 0f));
            float runeSize = Mathf.Min(daisSize.x, daisSize.y) * 0.95f;
            rune.transform.localScale = new Vector3(runeSize, runeSize, 1f);
            var rr = rune.GetComponent<MeshRenderer>();
            rr.sharedMaterial = RuneMaterial();
            rr.shadowCastingMode = ShadowCastingMode.Off;
            rr.receiveShadows = false;
            var spin = rune.AddComponent<GraveyardShift.Gameplay.Spin>();
            spin.Set(Vector3.forward, 8f);

            // The burst when it swallows something (emitted by Portal.Swallow).
            var burst = NewSystem("SwallowBurst", root, Vector3.zero, hot, world: true);
            burst.transform.position = swirlWorld + Vector3.back * 0.3f;
            {
                var main = burst.main;
                main.loop = false;
                main.playOnAwake = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.26f);
                main.startColor = new ParticleSystem.MinMaxGradient(NecroGreen, new Color(0.9f, 1f, 0.9f));
                main.maxParticles = 160;
                var em = burst.emission;
                em.rateOverTime = 0f;
                var shape = burst.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.35f;
                var limit = burst.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.dampen = 0.25f;
                limit.limit = 0.6f;
                var col = burst.colorOverLifetime;
                col.enabled = true;
                col.color = Fade(new Color(0.9f, 1f, 0.9f), NecroGreen);
                var r = burst.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.08f;
                r.lengthScale = 1.2f;
            }

            return new PortalVfx { SwallowBurst = burst, Trail = glow };
        }

        /// <summary>A rune circle (two rings, glyph ticks between them, a soft centre), additive green.</summary>
        static Material RuneMaterial()
        {
            string path = $"{Dir}/T_RuneCircle_Eye.png";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null)
            {
                Directory.CreateDirectory(Dir);
                const int n = 256;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    float a = 0f;
                    a = Mathf.Max(a, Band(r, 0.9f, 0.045f));                 // outer ring
                    a = Mathf.Max(a, Band(r, 0.66f, 0.032f));                // inner ring
                    // The Necromancer's eye in the middle, like the keystone: an almond outline and a pupil.
                    float ex = dx / 0.42f, ey = dy / 0.2f;
                    float lid = Mathf.Abs(ey) - (1f - ex * ex);              // < 0 inside the almond
                    if (Mathf.Abs(ex) < 1f) a = Mathf.Max(a, Mathf.Clamp01(1f - Mathf.Abs(lid) / 0.12f));
                    a = Mathf.Max(a, Mathf.Clamp01(1f - (r - 0.1f) / 0.03f));   // pupil
                    // Twelve glyph ticks between the rings, alternating long and short.
                    float seg = ang / (Mathf.PI * 2f) * 12f;
                    float f = Mathf.Abs(seg - Mathf.Round(seg));
                    bool longTick = ((int)Mathf.Round(seg) & 1) == 0;
                    if (r > 0.7f && r < (longTick ? 0.86f : 0.79f)) a = Mathf.Max(a, Mathf.Clamp01(1f - f * 12f));
                    // Small dots on the inner ring's inside, and a faint fill.
                    float seg2 = ang / (Mathf.PI * 2f) * 24f;
                    float f2 = Mathf.Abs(seg2 - Mathf.Round(seg2));
                    a = Mathf.Max(a, Band(r, 0.58f, 0.02f) * Mathf.Clamp01(1f - f2 * 8f));
                    a = Mathf.Max(a, Mathf.Clamp01(1f - r / 0.66f) * 0.12f);
                    a *= Mathf.Clamp01((1f - r) * 12f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                File.WriteAllBytes(path, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(path);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            var m = Particle("M_Vfx_DaisRune", additive: true, tex);
            m.SetColor("_BaseColor", new Color(0.42f, 1.45f, 0.62f, 1f)); // pale green, not blown to white (pass 10)
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A locked district gate's seal (piece 4, concept a1-gate): the portal's rune circle with the Necromancer's eye.</summary>
        public static Material GateSeal() => RuneMaterial();

        /// <summary>A district gate's chains, studs and glow line (owner's concept 12): solid unlit necro green, bright enough for bloom.</summary>
        public static Material GateGlow()
        {
            var m = Particle("M_Vfx_GateGlow", additive: false, null);
            m.SetColor("_BaseColor", new Color(0.16f, 1.05f, 0.24f, 1f)); // lime-emerald just over the bloom threshold (owner's survey, 2026-12-07: 2.6 was "too bright")
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The ground rune in front of a locked gate: the portal's plain rune circle, additive green.</summary>
        public static Material GateRune()
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/T_RuneCircle.png");
            var m = Particle("M_Vfx_GateRune", additive: true, tex);
            m.SetColor("_BaseColor", new Color(0.3f, 1.6f, 0.42f, 1f));
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The keystone eye over a district gate: the eye rune circle in the gate's lime green (its own copy: the dais keeps its pale one).</summary>
        public static Material GateEye()
        {
            RuneMaterial(); // makes T_RuneCircle_Eye.png if it is missing
            var m = Particle("M_Vfx_GateEye", additive: true, AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/T_RuneCircle_Eye.png"));
            m.SetColor("_BaseColor", new Color(0.35f, 2.4f, 0.5f, 1f));
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A soft green halo behind a locked gate's seal (additive soft dot; no light).</summary>
        public static Material GateHalo()
        {
            var m = Particle("M_Vfx_GateHalo", additive: true, SoftDot());
            m.SetColor("_BaseColor", new Color(0.25f, 1.1f, 0.35f, 0.12f)); // faint: the halo blew the seal out (owner's survey)
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The swirl in a locked gate's seal: <see cref="GateSwirlTexture"/>, additive green (it turns in play).</summary>
        public static Material GateSwirl()
        {
            var m = Particle("M_Vfx_GateSwirl", additive: true, GateSwirlTexture());
            m.SetColor("_BaseColor", new Color(0.14f, 1.5f, 0.24f, 1f)); // saturated and under the blow-out, so the arms read as they turn (owner's survey, 2026-12-07)
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// <c>T_GateSwirl.png</c>: three spiral arms winding into a bright core, inside a soft disc, fading at the rim. Made here
        /// every build (the same pixels each time); white, the colour is the material's.
        /// </summary>
        static Texture2D GateSwirlTexture()
        {
            string path = $"{Dir}/T_GateSwirl.png";
            Directory.CreateDirectory(Dir);
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                // Three arms: the angle wound by the radius; a band where the wound angle is near an arm.
                float wound = ang + r * 7.5f;
                float arm = Mathf.Cos(wound * 3f) * 0.5f + 0.5f;
                float a = Mathf.Pow(arm, 3f) * Mathf.Clamp01(1f - r) * 1.1f;
                a = Mathf.Max(a, Mathf.Clamp01(1f - r / 0.22f) * 0.95f);          // the core
                a = Mathf.Max(a, Mathf.Clamp01(1f - r / 0.95f) * 0.18f);          // the soft disc, a dim green fill so the arms stand out
                a *= Mathf.Clamp01((1f - r) * 10f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a)));
            }
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// The green burst when a district gate breaks open (piece 4): necro motes and a few rune sparks flung out of the
        /// gap, played once by <c>DistrictGate</c> (Play: one burst, no loop). World space, under 60 particles, no light.
        /// </summary>
        public static ParticleSystem GateBurst(Transform gate)
        {
            var old = gate.Find("OpenBurst");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var burst = NewSystem("OpenBurst", gate, new Vector3(0f, 1.8f, 0.3f), Hot(), world: true);
            var main = burst.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 0.4f;
            // Fine sparks streaking out of the seal (critics, round 1: big soft blobs read as a smudge).
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.36f, 1f, 0.48f, 1f), new Color(0.12f, 0.66f, 0.29f, 1f));
            main.gravityModifier = 0.25f;
            main.maxParticles = 120;
            var em = burst.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 110) });
            var pr = burst.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.06f;
            pr.lengthScale = 1.5f;
            var shape = burst.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.9f;
            var col = burst.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(NecroGreen, new Color(0.2f, 0.8f, 0.4f, 1f));
            return burst;
        }

        static float Band(float r, float at, float half) => Mathf.Clamp01(1f - Mathf.Abs(r - at) / half);

        // ───────────────────────────── strikes ─────────────────────────────

        public struct Strikes
        {
            public ParticleSystem Dirt, Chips, Sparks;
        }

        /// <summary>The three strike bursts, world-space so they stay where the blow landed. Emitted by StrikeEffects.</summary>
        public static Strikes StrikeBursts(Transform parent)
        {
            var root = new GameObject("StrikeVfx").transform;
            root.SetParent(parent, false);
            var cube = Cube();
            var solid = Solid();

            var dirt = Chunks("Dirt", root, cube, solid, new Color(0.24f, 0.17f, 0.12f), new Color(0.36f, 0.26f, 0.18f),
                speed: (1.8f, 3.8f), size: (0.05f, 0.12f), life: (0.6f, 1f), gravity: 2.4f, angle: 32f, flat: false);
            var chips = Chunks("Chips", root, cube, solid, new Color(0.5f, 0.38f, 0.26f), new Color(0.72f, 0.58f, 0.4f),
                speed: (1.8f, 3.6f), size: (0.05f, 0.1f), life: (0.6f, 1f), gravity: 2.2f, angle: 40f, flat: true);

            var sparks = NewSystem("Sparks", root, Vector3.zero, Glow(), world: true);
            {
                var main = sparks.main;
                main.loop = false;
                main.playOnAwake = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.4f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 7f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.045f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.35f), new Color(1f, 0.95f, 0.7f));
                main.gravityModifier = 1.2f;
                var em = sparks.emission;
                em.rateOverTime = 0f;
                var shape = sparks.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 45f;
                shape.radius = 0.02f;
                var r = sparks.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.04f;
                r.lengthScale = 1f;
            }
            return new Strikes { Dirt = dirt, Chips = chips, Sparks = sparks };
        }

        static ParticleSystem Chunks(string name, Transform parent, Mesh mesh, Material mat, Color a, Color b,
            (float, float) speed, (float, float) size, (float, float) life, float gravity, float angle, bool flat)
        {
            var ps = NewSystem(name, parent, Vector3.zero, mat, world: true);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.Item1, life.Item2);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.Item1, speed.Item2);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.gravityModifier = gravity;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            if (flat)
            {
                main.startSize3D = true;
                main.startSizeX = new ParticleSystem.MinMaxCurve(size.Item1 * 1.4f, size.Item2 * 1.4f);
                main.startSizeY = new ParticleSystem.MinMaxCurve(size.Item1 * 0.3f, size.Item2 * 0.3f);
                main.startSizeZ = new ParticleSystem.MinMaxCurve(size.Item1, size.Item2);
            }
            else main.startSize = new ParticleSystem.MinMaxCurve(size.Item1, size.Item2);
            var em = ps.emission;
            em.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = angle;
            shape.radius = 0.06f;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-8f, 8f);
            rot.y = new ParticleSystem.MinMaxCurve(-8f, 8f);
            rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.4f));
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = mesh;
            return ps;
        }

        // ───────────────────────────── the smelter ─────────────────────────────

        public struct SmelterVfx
        {
            public ParticleSystem Smoke, Embers;
        }

        /// <summary>
        /// The smelter's fire (2026-11-19): soft grey-violet smoke puffing up from the chimney while it smelts (the
        /// Smelter starts and stops it) and a burst of hot orange embers out of the mouth as each ingot pops out.
        /// </summary>
        public static SmelterVfx Smelter(Transform parent, Vector3 chimneyTopWorld, Vector3 mouthWorld)
        {
            var smoke = NewSystem("ChimneySmoke", parent, Vector3.zero, SmokeMaterial(), world: true);
            smoke.transform.position = chimneyTopWorld;
            smoke.transform.rotation = Quaternion.Euler(-90f, 0f, 0f); // the cone points up
            {
                var main = smoke.main;
                main.loop = true;
                main.playOnAwake = false;
                // Critic pass 16: thicker, paler, bigger and longer-lived, so it reads against the dark north wall and
                // climbs past the plinth toward the sky (3-4 m of rise), drifting a little east, off the portal.
                // ~50 alive at once (WebGL).
                main.startLifetime = new ParticleSystem.MinMaxCurve(4.2f, 5.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 0.9f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.36f, 0.56f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.88f, 0.86f, 0.88f), new Color(1f, 1f, 1f));
                main.maxParticles = 64;
                var em = smoke.emission;
                em.rateOverTime = 10f;
                var shape = smoke.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 8f;
                shape.radius = 0.1f;
                var noise = smoke.noise;
                noise.enabled = true;
                noise.strength = 0.25f;
                noise.frequency = 0.4f;
                // A slow sideways drift (world space). Each axis the same curve mode (constant), and orbital too,
                // or Unity logs an error every frame.
                var vel = smoke.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(0.22f);
                vel.y = new ParticleSystem.MinMaxCurve(0f);
                vel.z = new ParticleSystem.MinMaxCurve(-0.06f);
                vel.orbitalX = new ParticleSystem.MinMaxCurve(0f);
                vel.orbitalY = new ParticleSystem.MinMaxCurve(0f);
                vel.orbitalZ = new ParticleSystem.MinMaxCurve(0f);
                var sz = smoke.sizeOverLifetime;
                sz.enabled = true;
                sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 2.6f)); // capped: late-life overdraw
                var col = smoke.colorOverLifetime;
                col.enabled = true;
                // Warm and pale at the chimney (#C9A88A), fading to a cool grey-violet (#6A6680) as it thins.
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(new Color(0.79f, 0.66f, 0.54f), 0f), new GradientColorKey(new Color(0.62f, 0.6f, 0.66f), 0.45f), new GradientColorKey(new Color(0.42f, 0.4f, 0.5f), 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.62f, 0.1f), new GradientAlphaKey(0.42f, 0.55f), new GradientAlphaKey(0f, 1f) });
                col.color = new ParticleSystem.MinMaxGradient(g);
                var rot = smoke.rotationOverLifetime;
                rot.enabled = true;
                rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            }

            var embers = NewSystem("IngotEmbers", parent, Vector3.zero, EmberMaterial(), world: true);
            embers.transform.position = mouthWorld;
            {
                var main = embers.main;
                main.loop = false;
                main.playOnAwake = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.2f), new Color(1f, 0.85f, 0.45f));
                main.gravityModifier = 0.6f;
                main.maxParticles = 80;
                var em = embers.emission;
                em.rateOverTime = 0f;
                var shape = embers.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.15f;
                var col = embers.colorOverLifetime;
                col.enabled = true;
                col.color = Fade(new Color(1f, 0.9f, 0.6f), new Color(1f, 0.35f, 0.1f));
                var r = embers.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.05f;
                r.lengthScale = 1.3f;
            }
            return new SmelterVfx { Smoke = smoke, Embers = embers };
        }

        /// <summary>
        /// The hearth's ground mark (critic pass 16: the portal's eye read as a second deposit point): its own glyph,
        /// <see cref="FlameRuneTexture"/>, in the forge orange of the mouth (#FF8A3A family).
        /// </summary>
        public static Material HearthRune()
        {
            var m = Particle("M_Vfx_HearthRune", additive: true, FlameRuneTexture());
            m.SetColor("_BaseColor", new Color(1.25f, 0.6f, 0.2f, 0.85f));
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// <c>T_RuneCircle_Flame.png</c>: two rings with eight ticks between them and, in the middle, a crucible (a
        /// bowl and its rim) with a flame rising out of it, outlined, its core filled. Made here every build (the
        /// same pixels each time); white, the colour is the material's.
        /// </summary>
        static Texture2D FlameRuneTexture()
        {
            string path = $"{Dir}/T_RuneCircle_Flame.png";
            Directory.CreateDirectory(Dir);
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float a = 0f;
                a = Mathf.Max(a, Band(r, 0.9f, 0.045f));   // outer ring
                a = Mathf.Max(a, Band(r, 0.7f, 0.03f));    // inner ring
                // Eight ticks between the rings.
                float seg = ang / (Mathf.PI * 2f) * 8f;
                float f = Mathf.Abs(seg - Mathf.Round(seg));
                if (r > 0.74f && r < 0.86f) a = Mathf.Max(a, Mathf.Clamp01(1f - f * 9f));

                // The crucible: the lower half of a circle and a rim across its top.
                const float bowlY = -0.1f, bowlR = 0.34f;
                float bx = dx, by = dy - bowlY;
                float br = Mathf.Sqrt(bx * bx + by * by);
                if (by < 0.01f) a = Mathf.Max(a, Band(br, bowlR, 0.04f));
                if (Mathf.Abs(dx) < 0.44f) a = Mathf.Max(a, Band(dy, bowlY, 0.03f) * Mathf.Clamp01((0.44f - Mathf.Abs(dx)) * 30f));

                // The flame: broad at the base, pointed at the top, leaning a little; outline plus a filled core.
                const float baseY = -0.24f, height = 0.74f;
                float u = (dy - baseY) / height;
                if (u > 0f && u < 1f)
                {
                    float w = 0.24f * Mathf.Pow(1f - u, 0.9f) * Mathf.Sqrt(u) * 1.9f;
                    float cx = 0.05f * Mathf.Sin(u * Mathf.PI * 1.4f) * u;
                    float d = Mathf.Abs(dx - cx) - w;                     // < 0 inside
                    a = Mathf.Max(a, Mathf.Clamp01(1f - Mathf.Abs(d) / 0.035f));
                    float inner = 0.5f * w;
                    float v = (dy - baseY - 0.06f) / (height * 0.62f);  // the core: a smaller flame inside
                    if (v > 0f && v < 1f)
                    {
                        float wi = 0.24f * Mathf.Pow(1f - v, 0.9f) * Mathf.Sqrt(v) * 1.9f * 0.48f;
                        if (Mathf.Abs(dx - cx) < wi) a = Mathf.Max(a, 0.85f);
                    }
                    if (d < 0f && inner >= 0f) a = Mathf.Max(a, 0.22f); // a soft fill inside the outline
                }
                a = Mathf.Max(a, Mathf.Clamp01(1f - r / 0.7f) * 0.1f);    // a faint glow inside the rings
                a *= Mathf.Clamp01((1f - r) * 12f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// The nail press's sparks (crafting stations, Task 6): a short burst of hot orange sparks off the anvil as each
        /// keg of nails comes out (the Station emits it; it never loops). The smelter's ember look, smaller and flatter,
        /// under 40 particles alive.
        /// </summary>
        public static ParticleSystem Sparks(Transform parent, Vector3 anvilTopWorld)
        {
            var sparks = NewSystem("PressSparks", parent, Vector3.zero, EmberMaterial(), world: true);
            sparks.transform.position = anvilTopWorld;
            var main = sparks.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.6f, 0.25f), new Color(1f, 0.9f, 0.55f));
            main.gravityModifier = 0.9f;
            main.maxParticles = 40;
            var em = sparks.emission;
            em.rateOverTime = 0f;
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.12f;
            var col = sparks.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(new Color(1f, 0.9f, 0.6f), new Color(1f, 0.35f, 0.1f));
            var r = sparks.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.05f;
            r.lengthScale = 1.3f;
            return sparks;
        }

        public struct BenchVfx
        {
            public ParticleSystem Dust, Puff;
        }

        /// <summary>
        /// The coffin bench (Coffin Contract, Task 3), kept small: a thin drift of pale sawdust off the bench top while
        /// someone works it (the CoffinBench starts and stops it) and a puff of dust as each crate comes off. Alpha
        /// smoke material in sawdust tints, no lights, under 60 particles alive.
        /// </summary>
        public static BenchVfx Bench(Transform parent, Vector3 benchTopWorld, Vector2 benchSize)
        {
            var dust = NewSystem("Sawdust", parent, Vector3.zero, SmokeMaterial(), world: true);
            dust.transform.position = benchTopWorld;
            dust.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            {
                var main = dust.main;
                main.loop = true;
                main.playOnAwake = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.86f, 0.74f, 0.55f), new Color(0.95f, 0.88f, 0.72f));
                main.gravityModifier = 0.05f;
                main.maxParticles = 40;
                var em = dust.emission;
                em.rateOverTime = 14f;
                var shape = dust.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(benchSize.x * 0.8f, benchSize.y * 0.6f, 0.05f);
                var col = dust.colorOverLifetime;
                col.enabled = true;
                col.color = Fade(new Color(0.95f, 0.86f, 0.68f), new Color(0.7f, 0.62f, 0.5f));
            }

            var puff = NewSystem("CratePuff", parent, Vector3.zero, SmokeMaterial(), world: true);
            puff.transform.position = benchTopWorld;
            {
                var main = puff.main;
                main.loop = false;
                main.playOnAwake = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.3f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.84f, 0.74f, 0.58f), new Color(0.95f, 0.9f, 0.78f));
                main.gravityModifier = -0.05f;
                main.maxParticles = 40;
                var em = puff.emission;
                em.rateOverTime = 0f;
                var shape = puff.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.25f;
                var sz = puff.sizeOverLifetime;
                sz.enabled = true;
                sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 2.2f));
                var col = puff.colorOverLifetime;
                col.enabled = true;
                col.color = Fade(new Color(0.92f, 0.84f, 0.68f), new Color(0.6f, 0.55f, 0.5f));
            }
            return new BenchVfx { Dust = dust, Puff = puff };
        }

        /// <summary>Hot orange sparks (HDR, so bloom catches them).</summary>
        static Material EmberMaterial()
        {
            var m = Particle("M_Vfx_EmberHot", additive: true, SoftDot());
            m.SetColor("_BaseColor", new Color(2.6f, 1.3f, 0.45f, 1f));
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Soft alpha-blended smoke (not additive: it darkens the sky behind it a little).</summary>
        static Material SmokeMaterial()
        {
            var m = Particle("M_Vfx_Smoke", additive: true, SoftDot());
            m.SetFloat("_Blend", 0f); // alpha
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ───────────────────────────── the loot cue ─────────────────────────────

        /// <summary>
        /// The loot cue's glints (playtest, 2026-11-20: loose loot was hard to see): one world-space system for every
        /// loose item, emitted by <see cref="Gameplay.LootGlints"/> (a soft green halo pulse and a rising mote per
        /// item about every 1.3 s). No emission of its own, no lights; an HDR green base so the motes catch the bloom.
        /// </summary>
        public static Gameplay.LootGlints LootGlints(Transform parent)
        {
            var mat = Tinted("M_Vfx_LootGlint", new Color(1f, 2.2f, 1.2f, 1f));
            var ps = NewSystem("LootGlints", parent, Vector3.zero, mat, world: true);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.maxParticles = 1200;
            main.startSpeed = 0f;
            main.startLifetime = 1.4f;
            main.gravityModifier = 0f;
            var em = ps.emission;
            em.rateOverTime = 0f;
            var shape = ps.shape;
            shape.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1f));
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.maxParticleSize = 0.5f;
            var glints = ps.gameObject.AddComponent<Gameplay.LootGlints>();
            var so = new SerializedObject(glints);
            so.FindProperty("glints").objectReferenceValue = ps;
            so.ApplyModifiedPropertiesWithoutUndo();
            return glints;
        }
    }
}
