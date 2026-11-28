using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.Tests.Marketing
{
    /// <summary>One camera key for a marketing shot: time (s), position, look-at point, vertical FOV.</summary>
    public sealed class CamKey
    {
        public float t;
        public Vector3 pos;
        public Vector3 lookAt;
        public float fov = 50f;
        public CamKey(float t, Vector3 pos, Vector3 lookAt, float fov = 50f) { this.t = t; this.pos = pos; this.lookAt = lookAt; this.fov = fov; }
    }

    /// <summary>
    /// Renders marketing frames from a director camera (Marketing/spec.md, plan Task 2). PC quality, post-processing and
    /// FXAA on, the camera copied from the player's. Explicit capture tests only; never part of the normal suite.
    /// </summary>
    public static class MarketingShot
    {
        public static readonly string Root = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Marketing");

        public static void UsePcQuality()
        {
            var names = QualitySettings.names;
            int i = Array.IndexOf(names, "PC");
            if (i < 0) throw new InvalidOperationException("no PC quality level");
            QualitySettings.SetQualityLevel(i, true);
        }

        public static Camera MakeCamera(Camera from)
        {
            var cam = new GameObject("MarketingCam").AddComponent<Camera>();
            cam.CopyFrom(from);
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, 200f);
            return cam;
        }

        /// <summary>Catmull-Rom through the keys' positions and look-at points, time eased with smoothstep per span.</summary>
        public static void Pose(Camera cam, IReadOnlyList<CamKey> keys, float t)
        {
            if (keys.Count == 1) { Apply(cam, keys[0].pos, keys[0].lookAt, keys[0].fov); return; }
            int i = 0;
            while (i < keys.Count - 2 && t > keys[i + 1].t) i++;
            var a = keys[Mathf.Max(0, i - 1)]; var b = keys[i]; var c = keys[i + 1]; var d = keys[Mathf.Min(keys.Count - 1, i + 2)];
            float u = Mathf.Clamp01((t - b.t) / Mathf.Max(1e-4f, c.t - b.t));
            u = u * u * (3f - 2f * u);
            Apply(cam, CatmullRom(a.pos, b.pos, c.pos, d.pos, u), CatmullRom(a.lookAt, b.lookAt, c.lookAt, d.lookAt, u), Mathf.Lerp(b.fov, c.fov, u));
        }

        static void Apply(Camera cam, Vector3 pos, Vector3 at, float fov)
        {
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(at - pos));
            cam.fieldOfView = fov;
        }

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t) =>
            0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t + (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t);

        /// <summary>
        /// Steps the game at 1/fps (or slower for slow motion: <paramref name="simScale"/> 0.25 = quarter speed) and writes
        /// f0000.png... to <paramref name="outDir"/>; the camera follows <paramref name="keys"/> on the output clock.
        /// Three warm-up frames run first so the first written frame already moves.
        /// </summary>
        public static IEnumerator Render(string outDir, int w, int h, float seconds, IReadOnlyList<CamKey> keys, Camera from,
                                         float fps = 30f, float simScale = 1f, Action<int> perFrame = null) =>
            Render(outDir, w, h, seconds, (Func<float, CamKey>)null, from, fps, simScale, perFrame, keys);

        /// <summary>As above, but the camera pose comes from <paramref name="pose"/>(t) each output frame (follow shots).</summary>
        public static IEnumerator Render(string outDir, int w, int h, float seconds, Func<float, CamKey> pose, Camera from,
                                         float fps = 30f, float simScale = 1f, Action<int> perFrame = null,
                                         IReadOnlyList<CamKey> keys = null)
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            Directory.CreateDirectory(outDir);
            UsePcQuality();
            var cam = MakeCamera(from);
            from.enabled = false;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            float oldDelta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = simScale / fps;
                int frames = Mathf.RoundToInt(seconds * fps);
                for (int f = -3; f < frames; f++)
                {
                    float t = Mathf.Max(0, f) / fps;
                    if (keys != null) Pose(cam, keys, t);
                    else { var k = pose(t); Apply(cam, k.pos, k.lookAt, k.fov); }
                    perFrame?.Invoke(f);
                    yield return null;
                    if (f >= 0) Save(cam, rt, tex, Path.Combine(outDir, $"f{f:0000}.png"));
                }
            }
            finally
            {
                Time.captureDeltaTime = oldDelta;
                from.enabled = true;
                UnityEngine.Object.Destroy(cam.gameObject);
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(tex);
            }
        }

        /// <summary>One still at w x h from a single key (no stepping).</summary>
        public static void Still(string path, int w, int h, CamKey key, Camera from)
        {
            UsePcQuality();
            var cam = MakeCamera(from);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            try
            {
                Apply(cam, key.pos, key.lookAt, key.fov);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                Save(cam, rt, tex, path);
            }
            finally
            {
                UnityEngine.Object.Destroy(cam.gameObject);
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(tex);
            }
        }

        /// <summary>Renders an existing camera (the player's, with its view-model) to a PNG at w x h.</summary>
        public static void StillFrom(Camera cam, string path, int w, int h)
        {
            UsePcQuality();
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var data = cam.GetUniversalAdditionalCameraData();
            bool post = data.renderPostProcessing;
            try
            {
                data.renderPostProcessing = true;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                Save(cam, rt, tex, path);
            }
            finally
            {
                data.renderPostProcessing = post;
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(tex);
            }
        }

        static void Save(Camera cam, RenderTexture rt, Texture2D tex, string path)
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
        }
    }
}
