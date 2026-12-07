using System;
using System.Collections.Generic;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Rng;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// A feature a tip is about. "Fresh" (see <see cref="TipState.Fresh"/>) means the player can reach it (its node is in the
    /// edition and its prerequisites are owned) and has not used it yet.
    /// </summary>
    [Flags]
    public enum TipFeature
    {
        None = 0,
        Grasp = 1 << 0,
        /// <summary>No tip since the core-loop web (2026-12-04): the districts' Open nodes are gone. Kept so the flags keep their values.</summary>
        Districts = 1 << 1,
        Smelter = 1 << 2,
        DiggingTool = 1 << 3,
        Axe = 1 << 4,
        Pick = 1 << 5,
        OvertimePay = 1 << 6,
        Ledger = 1 << 7,
        /// <summary>The Coffin Contract's bench: fresh once built, while the contract is young (<see cref="TipStateBuilder.BenchTipUntil"/>).</summary>
        CoffinBench = 1 << 8,
        /// <summary>Raise Dead is owned and the player has never raised anyone (the powers, piece 2).</summary>
        RaiseDead = 1 << 9,
        /// <summary>A spectral tool is owned and its spell has never been cast.</summary>
        SpectralTools = 1 << 10,
        /// <summary>A second minion type is owned and Q has never been pressed.</summary>
        MinionTypes = 1 << 11,
    }

    /// <summary>
    /// What the "Tip of the Night" picker needs to know, plain data so it is testable (post-playtest pass, 2026-11-21).
    /// <see cref="TipStateBuilder.From"/> builds it from the live session.
    /// </summary>
    public struct TipState
    {
        /// <summary>The Windows full game. The demo never gets a tip about the smelter, Overtime Pay or the Ledger.</summary>
        public bool FullGame;
        /// <summary>Features the player can reach and has not used yet.</summary>
        public TipFeature Fresh;
        /// <summary>Index into <see cref="NewsletterTips.All"/> of the previous night's tip, so it is not repeated; -1 for none.</summary>
        public int LastTip;
    }

    public sealed class NewsletterTip
    {
        string _text, _key;
        /// <summary>The tip's words: its <c>en.csv</c> line when it has a key, else the literal it was made with.</summary>
        public string Text => _key != null ? Loc.Get(_key) : _text;
        /// <summary>The feature it is about; None for the general and basic tips.</summary>
        public readonly TipFeature Feature;
        /// <summary>In the pool for the early nights (1-3).</summary>
        public readonly bool Basic;
        /// <summary>About content the browser demo cannot reach.</summary>
        public readonly bool FullOnly;
        public NewsletterTip(string text, TipFeature feature = TipFeature.None, bool basic = false, bool fullOnly = false)
        {
            _text = text; Feature = feature; Basic = basic; FullOnly = fullOnly;
        }
        /// <summary>A tip whose words live in <c>en.csv</c> under <paramref name="locKey"/>.</summary>
        public static NewsletterTip Keyed(string locKey, TipFeature feature = TipFeature.None, bool basic = false, bool fullOnly = false) =>
            new NewsletterTip(null, feature, basic, fullOnly) { _key = locKey };
    }

    /// <summary>
    /// "Tip of the Night": a short piece of real guidance in the paper's memo voice. Nights 1-3 draw from the basics only.
    /// Later nights prefer a tip about something the player can reach but has not used (the Grasp, a tool, the
    /// smelter, Overtime Pay, the Ledger) and fall back to the general tips. Never the same tip two nights running. The pick is
    /// from a stream seeded by the night's seed (run seed plus night), so a seed prints the same tip; no UnityEngine.Random.
    /// Copy is checked against the code: keys (F, E, 1-4), costs and rules are as of 2026-11-21; the economy, node names and
    /// areas against the core-loop web (Power the only currency, materials to shift orders) as of 2026-12-05.
    /// </summary>
    public static class NewsletterTips
    {
        /// <summary>The last night of the basics-only stretch.</summary>
        public const int EarlyNights = 3;

        public const string ContractTipBench = "Four planks and four nails make a crate of coffins. Set them on the bench and get sawing.";
        public const string ContractTipCarpenters = "Carpenters work the bench through overtime. Haulers will take the crates in.";

        public static readonly IReadOnlyList<NewsletterTip> All = new NewsletterTip[]
        {
            // ── Basics (nights 1-3).
            // Core-loop rebuild (2026-12-04): Power is the only currency; materials fill the shift order.
            new("Remains pay Power. Grave goods, grave markers and branches are materials: set them on the portal base to fill the shift order. Meet it for a Power bonus and a promotion mark.", basic: true),
            new("Loot pays only once it rests on the portal's glowing base. Face the base and press E while aiming at nothing to toss the top of your stack onto it.", basic: true),
            new("If E answers \"Too full\", that item will not fit in your arms. Set your stack on the portal base first, then come back for it.", basic: true),
            new("Your shift ends when you walk back down the crypt stairs, not when the timer does. Anything still in your arms at that point is lost, so set it on the base first.", basic: true),
            new("Every shallow grave has a wooden grave marker. Aim at the marker, not the grave, and punch it out for a Splintered Grave Marker (1 Wood); the grave can still be dug.", basic: true),
            NewsletterTip.Keyed("newsletter.tip.upgradeCounter", basic: true),
            new("Digging a grave out leaves its loot lying in the pit. Aim at it and press E to pick it up.", basic: true),
            new("Dead trees in the yard can be felled bare-handed for Dead Branches (2 Wood each). They stay down for the rest of the run.", basic: true),
            new("Slow Dawn nodes add seconds to the night, and the first one is cheap. A longer night is more Power.", basic: true),
            new("Your arms hold a limited number of slots, and a corpse takes more room than a bone. An empty stack can always take one item, however big.", basic: true),
            new("Hold F for the Necromancer's Grasp: loose loot within 4 m flies into your arms, as much as fits. It puts your tool away for you.", basic: true),

            // ── General.
            new("When the timer ends, your minions work on for a grace period (10 seconds to start), set down what they carry, then sink back into the ground. Zombie haulers keep hauling until you clock off."),
            new("In overtime the HUD counts what is left to haul, lying or on the way. Once it says \"Nothing left to haul\", return to the crypt and clock off."),
            new("Keys 1 to 4 (or the mouse wheel) switch between hands, digging tool, axe and pick, once you own them. Each tool works only its own job; hands do everything, slowly."),

            // ── About what is reachable and not yet used.
            // The Grasp is every intern's from the first shift (owner's playtest, 2026-11-27); the tip pitches its boosts.
            // Checked against Editor/CoreLoopContent.cs (2026-12-05). The districts' Open nodes are gone with the web
            // rebuild, so their tip is retired (TipFeature.Districts is never fresh now).
            new("Long Grasp nodes, in the Grasp area of the tree, reach the Necromancer's Grasp 1.5 m further each. Swift Grasp makes the loot fly to you faster.", TipFeature.Grasp),
            new("Bare hands dig slowly. The Garden Spade, in the Tools area of the tree, is the first digging tool and doubles your digging power.", TipFeature.DiggingTool),
            new("A Hatchet chops trees and grave markers faster than bare hands. It is in the Tools area of the tree; press 3 to hold it.", TipFeature.Axe),
            new("An Old Pick mines ore and breaks headstones faster than bare hands. It is in the Tools area of the tree; press 4 to hold it.", TipFeature.Pick),
            new("Build the Smelter (after the Old Pick and a promotion) and feed its hearth ore and wood. Ingots come out for the shift orders. The hearth holds 8 of each.", TipFeature.Smelter, fullOnly: true),
            new("Overtime Pay nodes, off Raise Dead, lengthen the minions' grace after the timer. The first adds 10 seconds.", TipFeature.OvertimePay, fullOnly: true),
            new("The Night Watchman's Ledger keeps the loose loot lying in the yard when you clock off for the next night. Anything carried or in the air is lost as before.", TipFeature.Ledger, fullOnly: true),

            // ── The powers (piece 2): each fresh while owned and unused, naming its action (default keys, as the other tips do).
            new("Hold R over undug graves to raise the dead. Each grave you use is left empty, and the minion climbs out to work. It costs mana, and only so many can be out at once.", TipFeature.RaiseDead),
            new("Take out the shovel, axe or pick, then hold the right mouse button. A ring grows, and the ghost tool works everything inside it from afar. It costs mana for each target.", TipFeature.SpectralTools),
            new("Press Q to change which kind of minion Raise Dead raises. Haulers carry, diggers dig, loggers chop, miners mine, carpenters work the coffin bench, and interns do a bit of everything.", TipFeature.MinionTypes),

            // ── The Coffin Contract (full game only; the bench comes after the smelter). Copy: ContractCopy's owner edits these.
            new(ContractTipBench, TipFeature.CoffinBench, fullOnly: true),
            new(ContractTipCarpenters, TipFeature.CoffinBench, fullOnly: true),
        };

        /// <summary>The longest tip, for the paper's fit test.</summary>
        public static NewsletterTip Longest
        {
            get
            {
                var best = All[0];
                foreach (var t in All) if (t.Text.Length > best.Text.Length) best = t;
                return best;
            }
        }

        /// <summary>
        /// Picks the tip for <paramref name="night"/> (index into <see cref="All"/>). <paramref name="seed"/> is the night's seed
        /// (the run seed already folded with the night), so the pick is the same every time for a run and night.
        /// </summary>
        public static int Pick(int night, ulong seed, in TipState state)
        {
            var rng = new RngStream(seed ^ RunRng.Fnv1a64("tip"));
            var pool = new List<int>(All.Count);
            if (night > EarlyNights)
            {
                for (int i = 0; i < All.Count; i++)
                {
                    var t = All[i];
                    if (i != state.LastTip && Allowed(t, state) && t.Feature != TipFeature.None && (state.Fresh & t.Feature) != 0) pool.Add(i);
                }
            }
            if (pool.Count == 0)
            {
                bool early = night <= EarlyNights;
                for (int i = 0; i < All.Count; i++)
                {
                    var t = All[i];
                    if (i == state.LastTip || !Allowed(t, state) || t.Feature != TipFeature.None) continue;
                    if (early && !t.Basic) continue;
                    pool.Add(i);
                }
            }
            return pool[rng.Range(0, pool.Count)];
        }

        static bool Allowed(NewsletterTip t, in TipState s) => s.FullGame || !t.FullOnly;
    }
}
