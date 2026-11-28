using System.Collections;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Smelting;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GraveyardShift.Tests.Marketing
{
    /// <summary>
    /// Game states for marketing captures (plan Task 2): Night 1 (nothing bought), the demo at its cap, the full late
    /// game. Each loads the Graveyard scene, sets the edition, buys, starts a long night and waits until it is ready and
    /// settled. The demo state asserts nothing full-game shows (Review Focus 1).
    /// </summary>
    public static class MarketingStates
    {
        public const string Scene = "Assets/_Game/Scenes/Graveyard.unity";

        public sealed class Ctx
        {
            public GameSession Session;
            public NightController Night;
            public FirstPersonMotor Player;
            public Camera PlayerCam;
            public Vector3 StairTop;
            public Vector3 Portal;
            /// <summary>Flat unit vector from the stair top toward the portal (the yard's long axis).</summary>
            public Vector3 Fwd;
            public Vector3 Right;
        }

        public static IEnumerator Load(EditionKind edition, bool buy, Ctx ctx, int settleFrames = 150,
                                       System.Action<GameSession> extra = null, bool longNight = true)
        {
            Edition.Current = edition;
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null;
            MarketingShot.UsePcQuality();
            ctx.Session = GameSession.Current;
            ctx.Night = Object.FindFirstObjectByType<NightController>();
            ctx.Player = Object.FindFirstObjectByType<FirstPersonMotor>();
            ctx.PlayerCam = ctx.Player.GetComponentInChildren<Camera>();
            ctx.StairTop = GameObject.Find("StairTop").transform.position;
            ctx.Portal = Object.FindFirstObjectByType<Portal>().transform.position;
            var f = ctx.Portal - ctx.StairTop; f.y = 0f;
            ctx.Fwd = f.normalized;
            ctx.Right = Vector3.Cross(Vector3.up, ctx.Fwd);
            if (buy) LateGameSetup.BuyEverything(ctx.Session);
            extra?.Invoke(ctx.Session);
            if (longNight) LateGameSetup.LongNight(ctx.Session); // off for HUD shots: the timer would read 1667:25
            Time.captureDeltaTime = 1f / 30f;
            ctx.Night.BeginNight();
            yield return ctx.Night.UntilNightReady();
            // Above ground so the portal light is on; out of the director's shots.
            ctx.Player.Teleport(ctx.StairTop + new Vector3(0f, 0.1f, 0f) - ctx.Fwd, Quaternion.LookRotation(ctx.Fwd));
            for (int i = 0; i < settleFrames; i++) yield return null;
            if (edition == EditionKind.Demo)
                foreach (var s in Object.FindObjectsByType<Smelter>(FindObjectsSortMode.None))
                    Assert.IsFalse(s.Built, "demo capture shows a built smelter");
        }

        public static IEnumerator Night1(Ctx ctx) => Load(EditionKind.Demo, false, ctx);
        public static IEnumerator Demo(Ctx ctx) => Load(EditionKind.Demo, true, ctx);
        public static IEnumerator Full(Ctx ctx) => Load(EditionKind.Full, true, ctx);

        /// <summary>Buys the first upgrade whose asset name contains <paramref name="nameContains"/> (e.g. "Intern").</summary>
        public static void BuyOne(GameSession s, string nameContains)
        {
            foreach (GraveyardShift.Core.Economy.Resource r in System.Enum.GetValues(typeof(GraveyardShift.Core.Economy.Resource)))
                s.Wallet.Add(r, 1000);
            foreach (var u in s.Config.upgrades)
                if (u != null && u.name.Contains(nameContains) && s.Upgrades.TryPurchase(u)) return;
            Assert.Fail("could not buy an upgrade named *" + nameContains + "*");
        }

        /// <summary>A believable wallet for the HUD and the paper (BuyEverything leaves 999B, and lifetime past the win).</summary>
        public static void PlausibleWallet(GameSession s, double power, double metal, double wood)
        {
            s.Wallet.ResetAll();
            s.Wallet.Add(GraveyardShift.Core.Economy.Resource.Power, power);
            s.Wallet.Add(GraveyardShift.Core.Economy.Resource.Metal, metal);
            s.Wallet.Add(GraveyardShift.Core.Economy.Resource.Wood, wood);
        }

        public static void HidePlayerModel(Ctx ctx, bool hide)
        {
            foreach (var r in ctx.PlayerCam.GetComponentsInChildren<Renderer>(true)) r.enabled = !hide;
        }
    }
}
