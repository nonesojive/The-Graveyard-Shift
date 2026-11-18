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

        /// <summary>Faint green wisps circling the floating lantern (local to it, so they ride with it).</summary>
        public static void LanternWisps(Transform lantern, float radius)
        {
            var ps = NewSystem("NecroWisps", lantern, Vector3.zero, Glow(), world: false);
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.8f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
            main.startColor = NecroGreen;
            main.maxParticles = 40;
            var em = ps.emission;
            em.rateOverTime = 14f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.radiusThickness = 0.3f;
            shape.rotation = new Vector3(90f, 0f, 0f); // ring round the lantern's vertical axis
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalY = new ParticleSystem.MinMaxCurve(2.2f, 3.2f);
            vel.y = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(NecroGreen, new Color(0.6f, 1f, 0.8f));
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f));
            ps.Play();
        }

        // ───────────────────────────── the portal ─────────────────────────────

        public struct PortalVfx
        {
            public ParticleSystem SwallowBurst;
            public Material Trail;
        }

        /// <summary>
        /// The portal's necro energy: motes drawn into the swirl from a ring round it (<paramref name="swirl"/>, the
        /// spinning Visual, facing <paramref name="facing"/>), embers rising off the dais
        /// (<paramref name="dais"/>, its top centre, <paramref name="daisSize"/> wide x deep), and the swallow burst.
        /// </summary>
        public static PortalVfx Portal(Transform portalRoot, Vector3 swirlWorld, Quaternion facing, float swirlRadius, Vector3 daisTopWorld, Vector2 daisSize)
        {
            var glow = Glow();
            var root = new GameObject("NecroVfx").transform;
            root.SetParent(portalRoot, false);

            // Inflow: a ring of motes round the swirl, falling inward and round as they go.
            var inflow = NewSystem("Inflow", root, Vector3.zero, glow, world: false);
            inflow.transform.SetPositionAndRotation(swirlWorld, facing);
            {
                var main = inflow.main;
                main.loop = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.1f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.2f);
                main.startColor = new ParticleSystem.MinMaxGradient(NecroGreen, new Color(0.75f, 1f, 0.6f));
                main.maxParticles = 160;
                var em = inflow.emission;
                em.rateOverTime = 55f;
                var shape = inflow.shape;
                shape.shapeType = ParticleSystemShapeType.Circle; // in the local XY plane: the swirl's face
                shape.radius = swirlRadius * 1.25f;
                shape.radiusThickness = 0.35f;
                var vel = inflow.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.Local;
                vel.radial = new ParticleSystem.MinMaxCurve(-1.6f, -2.4f);
                vel.orbitalZ = new ParticleSystem.MinMaxCurve(0.9f, 1.4f);
                vel.z = new ParticleSystem.MinMaxCurve(0.1f, 0.4f); // and a little into the arch (local +z, away from the yard)
                vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
                vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
                var col = inflow.colorOverLifetime;
                col.enabled = true;
                col.color = Fade(new Color(0.3f, 0.9f, 0.5f), new Color(0.85f, 1f, 0.85f));
                var size = inflow.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.15f));
                var r = inflow.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.12f;
                r.lengthScale = 1.4f;
                inflow.Play();
            }

            // Embers off the dais, drifting up and toward the swirl.
            var embers = NewSystem("DaisEmbers", root, Vector3.zero, glow, world: true);
            embers.transform.SetPositionAndRotation(daisTopWorld + Vector3.up * 0.05f, Quaternion.identity);
            {
                var main = embers.main;
                main.loop = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.4f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f);
                main.startColor = new ParticleSystem.MinMaxGradient(NecroGreen, new Color(0.55f, 1f, 0.75f));
                main.maxParticles = 120;
                var em = embers.emission;
                em.rateOverTime = 22f;
                var shape = embers.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(daisSize.x * 0.9f, 0.02f, daisSize.y * 0.9f);
                shape.rotation = new Vector3(-90f, 0f, 0f); // emit upward
                var toSwirl = swirlWorld - daisTopWorld;
                toSwirl.y = 0f;
                var force = embers.forceOverLifetime;
                force.enabled = true;
                force.space = ParticleSystemSimulationSpace.World;
                force.x = new ParticleSystem.MinMaxCurve(toSwirl.normalized.x * 0.25f);
                force.y = new ParticleSystem.MinMaxCurve(0.35f);
                force.z = new ParticleSystem.MinMaxCurve(toSwirl.normalized.z * 0.25f);
                var noise = embers.noise;
                noise.enabled = true;
                noise.strength = 0.25f;
                noise.frequency = 0.6f;
                var col = embers.colorOverLifetime;
                col.enabled = true;
                col.color = Fade(NecroGreen, new Color(0.7f, 1f, 0.8f));
                embers.Play();
            }

            // The burst when it swallows something (emitted by Portal.Swallow).
            var burst = NewSystem("SwallowBurst", root, Vector3.zero, glow, world: true);
            burst.transform.position = swirlWorld;
            {
                var main = burst.main;
                main.loop = false;
                main.playOnAwake = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
                main.startColor = new ParticleSystem.MinMaxGradient(NecroGreen, new Color(0.9f, 1f, 0.9f));
                main.maxParticles = 120;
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
    }
}
