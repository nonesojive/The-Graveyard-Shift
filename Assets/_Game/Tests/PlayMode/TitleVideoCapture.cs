using System.Collections;
using System.IO;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The full game's title backdrop (title/save/options Task 6; it grew out of the 2026-11-22 TitleDraftCapture spike):
    /// 33 s of a late-game night at 1280x720 / 30 fps, every node bought, the player out of shot with the view-model
    /// hidden, starting 5 s after nightfall. Frames go to <c>Review/title_video/frames/f0000.png</c>... Explicit, not a
    /// test. Batch: <c>-runTests -testPlatform PlayMode -testFilter TitleVideoCapture</c>.
    /// <para>The camera keeps the menu column clear (x &gt; 0.55 of the screen, y &lt; 0.75): it stays
    /// <see cref="EyeHeight"/> above the yard, higher than any minion with a full stack, and looks up by <see cref="Pitch"/>,
    /// which puts the horizon at 0.77 of the frame from the top; everything that moves on the ground is drawn below the
    /// horizon. Only the portal (on the left) and still silhouettes stand above it. Its path is periodic over
    /// <see cref="Period"/> (30 s), so frames 30-33 s see what frames 0-3 s saw and the crossfaded seam only blends the
    /// minions.</para>
    /// <para>Encode (ffmpeg, run from the project root; the last 3 s crossfade into the first 3 s, 30 s out):
    /// <code>ffmpeg -y -framerate 30 -i Review/title_video/frames/f%04d.png -filter_complex "[0:v]split[a][b];[a]trim=start=3:end=33,setpts=PTS-STARTPTS[main];[b]trim=start=0:end=3,setpts=PTS-STARTPTS[head];[main][head]xfade=transition=fade:duration=3:offset=27,format=yuv420p[v]" -map "[v]" -an -c:v libx264 -preset slow -crf 23 -movflags +faststart Assets/StreamingAssets/title_drift.mp4</code>
    /// Keep it at 15 MB or less: raise the CRF if not, never above 28.</para>
    /// </summary>
    public class TitleVideoCapture
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";
        const float Step = 1f / 30f;
        const int W = 1280, H = 720;
        const int Frames = 990;             // 33 s
        const float Period = 30f;           // the path repeats, so the 3 s crossfade joins like with like
        const float EyeHeight = 3.0f;       // above a zombie (1.8 m) with a stack on its head
        const float Pitch = 14f;            // degrees up: the horizon at 0.5 + 0.5 tan(14)/tan(25) = 0.77 from the top
        const float Fov = 50f;

        [UnityTest, Explicit("Renders the title drift's frames")]
        public IEnumerator TitleVideoCapture_Drift()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null;
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            Time.captureDeltaTime = Step;
            var dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "title_video", "frames");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            LateGameSetup.BuyEverything(s);
            LateGameSetup.LongNight(s);
            var stairTop = GameObject.Find("StairTop").transform.position;
            var portal = Object.FindFirstObjectByType<Portal>().transform.position;
            night.BeginNight();
            yield return night.UntilNightReady();
            // Out of shot, above ground (keeps the portal light on, the workshop light off), view-model hidden.
            player.Teleport(stairTop + new Vector3(0f, 0.1f, -1f), Quaternion.LookRotation(Vector3.back));
            var playerCam = player.GetComponentInChildren<Camera>();
            foreach (var r in playerCam.GetComponentsInChildren<Renderer>(true)) r.enabled = false;

            // Let the summons finish and the minions rise and start work: 5 s after nightfall.
            for (int i = 0; i < 150; i++) yield return null;

            var cam = new GameObject("TitleVideoCam").AddComponent<Camera>();
            cam.CopyFrom(playerCam);
            cam.fieldOfView = Fov;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            playerCam.enabled = false;

            // West side of the yard, looking north-east up at the portal; a slow sway along the yard and back.
            float ground = stairTop.y;
            Vector3 mid = Vector3.Lerp(stairTop, portal, 0.3f) + new Vector3(-11f, 0f, 0f);
            mid.y = ground + EyeHeight;
            Vector3 look = Vector3.Lerp(stairTop, portal, 0.72f) + new Vector3(2.5f, 0f, 0f);

            var rt = new RenderTexture(W, H, 24);
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            for (int f = 0; f < Frames; f++)
            {
                float phase = 2f * Mathf.PI * (f * Step) / Period;
                var pos = mid + new Vector3(0.6f * Mathf.Sin(phase + 0.8f), 0.12f * Mathf.Sin(2f * phase), 2.6f * Mathf.Sin(phase));
                var at = look + new Vector3(1.2f * Mathf.Sin(phase), 0f, 0f);
                var flat = at - pos;
                flat.y = 0f;
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(flat) * Quaternion.Euler(-Pitch, 0f, 0f));
                yield return null;
                Shot(cam, rt, tex, Path.Combine(dir, $"f{f:0000}.png"));
            }

            Object.Destroy(rt);
            Object.Destroy(tex);
            Time.captureDeltaTime = 0f;
            Assert.Pass("frames written to " + dir);
        }

        static void Shot(Camera cam, RenderTexture rt, Texture2D tex, string path)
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
