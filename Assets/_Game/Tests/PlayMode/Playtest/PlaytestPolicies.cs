using System;
using System.Collections.Generic;
using System.Linq;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Smelting;
using UnityEngine;

namespace GraveyardShift.Tests.Playtest
{
    // The bot's decisions, as small strategy classes picked by name from the profile. Each sees the bot only through
    // IBotView (read-only state), so they are unit-tested with a fake (PlaytestPolicyTests); none of them moves the
    // player or touches the game: PlaytestBot carries a decision out through the player's own verbs. Shopping is
    // PersonaShop (runtime, editor-only), shared with the sim's persona mode.

    /// <summary>What a policy may read about the bot.</summary>
    public interface IBotView
    {
        Vector3 Position { get; }
        System.Random Rng { get; }
        int CarryCount { get; }
        int CarryUsed { get; }
        int CarryCapacity { get; }
        bool CarryFull { get; }
        /// <summary>Holding a body of 3 slots or more.</summary>
        bool CarryHasBig { get; }
        /// <summary>An item of this many slots would go on the stack now (an empty stack takes anything).</summary>
        bool Fits(int slots);
        float OvertimeSeconds { get; }
        /// <summary>Extra metres a walk down to the stairs takes if it goes via the portal first.</summary>
        float PortalDetour { get; }
        /// <summary>What the carried stack would pay (Power + Metal + Wood at today's multipliers).</summary>
        double CarriedValue { get; }
        /// <summary>Items paid in at the portal (by anyone) in the last <paramref name="seconds"/> of game time.</summary>
        int LandedInLast(float seconds);
        /// <summary>Items paid in per second while tonight's timer ran (the sim's clock-off pace).</summary>
        float RunningPace { get; }
        Equip ToolFor(WorkKind kind);
        bool IsBlacklisted(object o);
    }

    public enum TargetKind { Grave, Breakable, Loot, Explore }

    /// <summary>Something the bot can go and do: dig a grave, break a cross/tree/vein, pick up loose loot, wander.</summary>
    public sealed class BotTarget
    {
        public TargetKind Kind;
        public Grave Grave;
        public Breakable Breakable;
        public LootPickup Loot;
        public Vector3 Point;
        public double Value;
        /// <summary>Slots of the smallest piece it gives (loot: its own): "does the next one fit" asks about this.</summary>
        public int MinSlots = 1;
        /// <summary>Seconds of work it needs with the best tool owned (0 for loot); filled by Candidates.</summary>
        public float WorkSeconds;

        public Vector3 Position => Kind switch
        {
            TargetKind.Grave => Grave != null ? Grave.transform.position : Point,
            TargetKind.Breakable => Breakable != null ? Breakable.transform.position : Point,
            TargetKind.Loot => Loot != null ? Loot.transform.position : Point,
            _ => Point,
        };

        public bool Alive => Kind switch
        {
            TargetKind.Grave => Grave != null && Grave.IsDiggable,
            TargetKind.Breakable => Breakable != null && Breakable.IsWorkable,
            TargetKind.Loot => Loot != null && Loot.IsCollectable && Loot.ClaimedBy == null,
            _ => true,
        };

        public string Label => Kind switch
        {
            TargetKind.Grave => Grave != null ? Grave.Label : "grave",
            TargetKind.Breakable => Breakable != null ? Breakable.Label : "breakable",
            TargetKind.Loot => Loot != null && Loot.Item.Def != null ? Loot.Item.Def.displayName : "loot",
            _ => "explore",
        };

        public bool IsTreeOrOre => Kind == TargetKind.Breakable;
        public WorkKind BreakKind => Breakable != null ? Breakable.Kind : WorkKind.Wood;
    }

    /// <summary>What there is to do, with values, smallest drops and work times.</summary>
    public static class Candidates
    {
        /// <summary>Every live target the bot knows about (not blacklisted, not being worked by a minion).</summary>
        public static List<BotTarget> All(IBotView bot, bool includeWork)
        {
            var list = new List<BotTarget>();
            var s = GameSession.Current;
            var stats = s.Stats;
            if (includeWork)
            {
                foreach (var g in Grave.All)
                {
                    if (g == null || !g.IsDiggable || g.ClaimedBy != null || bot.IsBlacklisted(g)) continue;
                    var t = new BotTarget { Kind = TargetKind.Grave, Grave = g, Value = GraveValue(g.Type, stats), MinSlots = GraveMinSlots(g.Type) };
                    t.WorkSeconds = WorkSeconds(bot, t);
                    list.Add(t);
                }
                foreach (var b in WorkRegistry.Breakables)
                {
                    if (b == null || !b.IsWorkable || b.ClaimedBy != null || bot.IsBlacklisted(b)) continue;
                    if (b.GetComponentInParent<Grave>() != null) continue; // crosses are worked as part of their grave
                    var t = new BotTarget { Kind = TargetKind.Breakable, Breakable = b, Value = DropsValue(b, stats), MinSlots = DropsMinSlots(b) };
                    t.WorkSeconds = WorkSeconds(bot, t);
                    list.Add(t);
                }
            }
            foreach (var p in LootPickup.Loose)
            {
                if (!FreeLoot(p) || bot.IsBlacklisted(p) || !bot.Fits(p.Item.Slots)) continue;
                var v = LootValue.Evaluate(p.Item, stats);
                list.Add(new BotTarget { Kind = TargetKind.Loot, Loot = p, Value = v.power + v.metal + v.wood, MinSlots = p.Item.Slots });
            }
            return list;
        }

        public static bool FreeLoot(LootPickup p)
        {
            if (p == null || !p.IsCollectable || p.ClaimedBy != null) return false;
            if (Portal.Active != null && Portal.Active.IsOnBase(p.transform.position)) return false;
            if (GraveyardShift.Gameplay.Stations.Station.AnyHolds(p)) return false;
            return true;
        }

        static readonly Dictionary<GraveTypeDef, double> s_graveValue = new();

        /// <summary>Expected Power+Metal+Wood of a grave of this type (its remains table, plus goods at their chance, plus its cross).</summary>
        public static double GraveValue(GraveTypeDef t, Core.Stats.StatSheet stats)
        {
            if (t == null) return 1;
            if (s_graveValue.TryGetValue(t, out var v)) return v;
            double Ev(LootEntry[] table)
            {
                double w = 0, sum = 0;
                if (table == null) return 0;
                foreach (var e in table)
                {
                    if (e.loot == null || e.weight <= 0) continue;
                    var r = LootValue.Evaluate(new LootItem(e.loot), stats);
                    sum += e.weight * (r.power + r.metal + r.wood);
                    w += e.weight;
                }
                return w > 0 ? sum / w : 0;
            }
            v = Ev(t.remainsTable) + t.goodsRolls * t.goodsChance * Ev(t.goodsTable);
            if (t.markerLoot != null) { var m = LootValue.Evaluate(new LootItem(t.markerLoot), stats); v += m.power + m.metal + m.wood; }
            return s_graveValue[t] = v;
        }

        /// <summary>The smallest remains a grave of this type can hold (every grave holds one set of remains).</summary>
        public static int GraveMinSlots(GraveTypeDef t)
        {
            int min = int.MaxValue;
            if (t != null && t.remainsTable != null)
                foreach (var e in t.remainsTable) if (e.loot != null && e.weight > 0) min = Math.Min(min, e.loot.slots);
            return min == int.MaxValue ? 1 : min;
        }

        public static int DropsMinSlots(Breakable b)
        {
            int min = int.MaxValue;
            if (b.Drops != null) foreach (var d in b.Drops) if (d != null) min = Math.Min(min, d.slots);
            return min == int.MaxValue ? 1 : min;
        }

        public static double DropsValue(Breakable b, Core.Stats.StatSheet stats)
        {
            double v = 0;
            if (b.Drops != null)
                foreach (var d in b.Drops) if (d != null) { var r = LootValue.Evaluate(new LootItem(d), stats); v += r.power + r.metal + r.wood; }
            return v;
        }

        /// <summary>Seconds of work a target takes with the best tool owned (0 for loot).</summary>
        public static float WorkSeconds(IBotView bot, BotTarget t)
        {
            if (t.Kind != TargetKind.Grave && t.Kind != TargetKind.Breakable) return 0f;
            var stats = GameSession.Current.Stats;
            if (t.Kind == TargetKind.Grave)
            {
                var tool = bot.ToolFor(WorkKind.Grave);
                float rate = PlayerVerbs.SpeedFor(tool, stats) * PlayerVerbs.SwingFor(tool, stats);
                float dig = t.Grave.Type != null ? t.Grave.Type.digTime * (1f - t.Grave.Progress) : 2f;
                // The marker's own kind: a shallow grave's wooden marker (wood), a headstone (metal, 2026-11-27).
                var wood = bot.ToolFor(t.Grave.Type != null ? t.Grave.Type.markerKind : WorkKind.Wood);
                float cross = t.Grave.Type != null && t.Grave.Type.markerWork > 0
                    ? t.Grave.Type.markerWork / Mathf.Max(0.05f, PlayerVerbs.SpeedFor(wood, stats) * PlayerVerbs.SwingFor(wood, stats)) : 0f;
                return dig / Mathf.Max(0.05f, rate) + cross;
            }
            var bt = bot.ToolFor(t.Breakable.Kind);
            float r = PlayerVerbs.SpeedFor(bt, stats) * PlayerVerbs.SwingFor(bt, stats);
            return t.Breakable.Work * (1f - t.Breakable.Progress) / Mathf.Max(0.05f, r);
        }

        public static void ResetCache() => s_graveValue.Clear();
    }

    // ───────────────────────────── skill and waste ─────────────────────────────

    /// <summary>
    /// How skill (0-1) and wasteSeconds (idle seconds per game minute) shape the hands, as plain numbers (tested).
    /// </summary>
    public static class BotSkill
    {
        /// <summary>Pause before acting on a decision (seconds): slower at low skill, plus dithering from waste.</summary>
        public static float DecisionDelay(float skill, float waste, System.Random rng) =>
            (1f - skill) * 1.2f * (0.5f + (float)rng.NextDouble()) + waste / 60f * 2f * (float)rng.NextDouble();

        /// <summary>Aim wobble (degrees, peak).</summary>
        public static float JitterDegrees(float skill) => (1f - skill) * 2.2f;

        /// <summary>Turn speed (degrees a second).</summary>
        public static float TurnSpeed(float skill) => Mathf.Lerp(220f, 720f, skill);

        /// <summary>Chance a press of E lands off the loot (with something in hand, E then tosses the top of the stack).</summary>
        public static float MissChance(float skill) => (1f - skill) * 0.15f;

        /// <summary>Chance of a hesitation (a slow press) before E.</summary>
        public static float FumbleChance(float skill) => (1f - skill) * 0.25f;

        /// <summary>Times a second the hold on the swing slips (let go in the wind-up, so the stroke is lost).</summary>
        public static float SlipRate(float skill) => (1f - skill) * 0.6f;

        /// <summary>Times a second the hand stops mid-work to look around (only while waste is owed).</summary>
        public static float PauseRate(float waste) => waste / 60f * 0.25f;

        /// <summary>Chance a decision is a wander instead (per decision).</summary>
        public static double ExploreChance(float exploreRate) => Math.Max(0f, exploreRate) * 0.12;
    }

    // ───────────────────────────── target choice ─────────────────────────────

    public interface ITargetPolicy { BotTarget Choose(IBotView bot, List<BotTarget> candidates); }

    public static class TargetPolicies
    {
        public static ITargetPolicy For(string name) => name switch
        {
            "valuable" => new ValuableTargets(),
            "mixed" => new MixedTargets(),
            _ => new NearestTargets(),
        };

        public static float Distance(IBotView bot, BotTarget t)
        {
            var d = t.Position - bot.Position;
            d.y = 0f;
            return d.magnitude;
        }

        /// <summary>Trees and ore only when a tool for them is owned (a bare-handed tree is 8-12 s), unless nothing else is left.</summary>
        public static bool WorthBreaking(IBotView bot, BotTarget t, bool anyGraves) =>
            !t.IsTreeOrOre || !anyGraves || bot.ToolFor(t.BreakKind) != Equip.Hands;
    }

    /// <summary>The nearest grave, loose loot or (with a tool, or when the graves are gone) tree or vein.</summary>
    public sealed class NearestTargets : ITargetPolicy
    {
        public BotTarget Choose(IBotView bot, List<BotTarget> c)
        {
            bool graves = c.Any(t => t.Kind == TargetKind.Grave);
            return c.Where(t => TargetPolicies.WorthBreaking(bot, t, graves)).OrderBy(t => TargetPolicies.Distance(bot, t)).FirstOrDefault();
        }
    }

    /// <summary>The most value per second: expected value / (walk + work).</summary>
    public sealed class ValuableTargets : ITargetPolicy
    {
        public BotTarget Choose(IBotView bot, List<BotTarget> c)
        {
            bool graves = c.Any(t => t.Kind == TargetKind.Grave);
            return c.Where(t => TargetPolicies.WorthBreaking(bot, t, graves))
                    .OrderByDescending(t => t.Value / (TargetPolicies.Distance(bot, t) / 4.5 + t.WorkSeconds + 1.0))
                    .FirstOrDefault();
        }
    }

    /// <summary>Value per second with a random lean, trees and ore taken bare-handed too.</summary>
    public sealed class MixedTargets : ITargetPolicy
    {
        public BotTarget Choose(IBotView bot, List<BotTarget> c) =>
            c.OrderByDescending(t => (t.Value + 0.5) / (TargetPolicies.Distance(bot, t) / 4.5 + t.WorkSeconds + 1.0) * (0.5 + bot.Rng.NextDouble()))
             .FirstOrDefault();
    }

    // ───────────────────────────── carrying ─────────────────────────────

    public interface ICarryPolicy
    {
        /// <summary>Walk to the portal now? <paramref name="nextFits"/>: some target's smallest piece still fits the stack.</summary>
        bool ShouldDeposit(IBotView bot, bool nextFits, out string reason);
        /// <summary>Only go for targets whose smallest piece fits (else their loot would be left lying).</summary>
        bool OnlyFittingTargets { get; }
    }

    public static class CarryPolicies
    {
        public static ICarryPolicy For(string name) => name switch
        {
            "tripEarly" => new TripEarly(),
            "greedy" => new Greedy(),
            _ => new DepositWhenFull(),
        };
    }

    /// <summary>Haul when the stack is full or nothing more would fit on it.</summary>
    public sealed class DepositWhenFull : ICarryPolicy
    {
        public bool OnlyFittingTargets => true;
        public bool ShouldDeposit(IBotView bot, bool nextFits, out string reason)
        {
            reason = bot.CarryFull ? "stack full" : "nothing left that fits on the stack";
            return bot.CarryCount > 0 && (bot.CarryFull || !nextFits);
        }
    }

    /// <summary>Haul as soon as the stack is half full or holds a big body.</summary>
    public sealed class TripEarly : ICarryPolicy
    {
        public bool OnlyFittingTargets => true;
        public bool ShouldDeposit(IBotView bot, bool nextFits, out string reason)
        {
            reason = bot.CarryFull ? "stack full" : !nextFits ? "nothing left that fits" : bot.CarryHasBig ? "holding a big body" : "stack half full";
            return bot.CarryCount > 0 && (bot.CarryFull || !nextFits || bot.CarryUsed * 2 >= bot.CarryCapacity || bot.CarryHasBig);
        }
    }

    /// <summary>
    /// Keep stacking: haul only when the stack is literally full; meanwhile keep working targets even if their loot
    /// won't fit yet (it is left lying to fetch later), and in overtime keep hauling to the policy's end.
    /// </summary>
    public sealed class Greedy : ICarryPolicy
    {
        public bool OnlyFittingTargets => false;
        public bool ShouldDeposit(IBotView bot, bool nextFits, out string reason)
        {
            reason = "stack full";
            return bot.CarryCount > 0 && bot.CarryFull;
        }
    }

    // ───────────────────────────── overtime and clocking off ─────────────────────────────

    public interface IOvertimePolicy
    {
        /// <summary>In overtime: head down the stairs now (anything still carried is lost)?</summary>
        bool ShouldLeave(IBotView bot, bool lootLeftToFetch, out string reason);
        /// <summary>In overtime: keep fetching loose loot (else set down what is held, then go)?</summary>
        bool KeepsHauling(IBotView bot);
    }

    public static class OvertimePolicies
    {
        /// <summary>The sim's overtime cap (ProgressionSim.DefaultOvertimeCap, 75 s real).</summary>
        public const float Cap = ProgressionSim.DefaultOvertimeCap;
        /// <summary>The sim's clock-off look-ahead and pace share (ProgressionSim.DefaultClockOffWindow/Pace).</summary>
        public const float Window = ProgressionSim.DefaultClockOffWindow, PaceShare = ProgressionSim.DefaultClockOffPace;
        /// <summary>After the cap, seconds allowed to walk the held stack to the base before going down regardless.</summary>
        public const float WrapUp = 45f;

        public static IOvertimePolicy For(string name) => name switch
        {
            "haulThenLeave" => new HaulThenLeave(),
            "stayToCap" => new StayToCap(),
            _ => new LeaveAtTimer(),
        };
    }

    /// <summary>
    /// When the whistle goes, set the stack down on the base and go (overtime has no clock: walking to the portal first
    /// loses nothing). Only a stack worth under 1 goes down the stairs with you.
    /// </summary>
    public sealed class LeaveAtTimer : IOvertimePolicy
    {
        public const double NotWorthIt = 1.0;
        public bool KeepsHauling(IBotView bot) => false;
        public bool ShouldLeave(IBotView bot, bool lootLeftToFetch, out string reason)
        {
            if (bot.CarryCount == 0) { reason = "timer's up, hands empty"; return true; }
            if (bot.CarriedValue < NotWorthIt) { reason = $"timer's up; my stack is worth {bot.CarriedValue:0.#}, not worth the walk to the portal"; return true; }
            if (bot.OvertimeSeconds > OvertimePolicies.Cap + OvertimePolicies.WrapUp) { reason = "overtime cap (could not set the stack down in time)"; return true; }
            reason = "setting my stack down first";
            return false;
        }
    }

    /// <summary>
    /// Haul what is lying about; once my hands are empty, walk down by the sim's trickle rule: after a 15 s look, when
    /// fewer pieces landed in the last 15 s than half the pace they landed at while the timer ran (or nothing is left
    /// for me and nothing landed). At the 75 s cap: stop fetching, set the held stack on the base (worth 1 or more), go.
    /// </summary>
    public sealed class HaulThenLeave : IOvertimePolicy
    {
        public bool KeepsHauling(IBotView bot) => bot.OvertimeSeconds <= OvertimePolicies.Cap;
        public bool ShouldLeave(IBotView bot, bool lootLeftToFetch, out string reason)
        {
            if (bot.OvertimeSeconds > OvertimePolicies.Cap)
            {
                if (bot.CarryCount > 0 && bot.CarriedValue >= LeaveAtTimer.NotWorthIt && bot.OvertimeSeconds <= OvertimePolicies.Cap + OvertimePolicies.WrapUp)
                { reason = "overtime cap: setting my stack down first"; return false; }
                reason = bot.CarryCount > 0 ? "overtime cap (could not set the stack down in time)" : "overtime cap";
                return true;
            }
            if (bot.CarryCount > 0) { reason = "still holding loot"; return false; }
            int landed = bot.LandedInLast(OvertimePolicies.Window);
            if (!lootLeftToFetch && landed == 0) { reason = "nothing left for me to haul and nothing landing"; return true; }
            if (bot.OvertimeSeconds >= OvertimePolicies.Window)
            {
                float need = OvertimePolicies.PaceShare * bot.RunningPace * OvertimePolicies.Window;
                if (landed < need) { reason = $"hauls trickling in: {landed} landed in the last {OvertimePolicies.Window:0} s, under half the night's pace ({need:0.#})"; return true; }
            }
            reason = lootLeftToFetch ? "loot still lying" : "hauls still landing";
            return false;
        }
    }

    /// <summary>Stay to the cap, hauling; whatever is still in hand at the cap goes down the stairs with you (and is lost).</summary>
    public sealed class StayToCap : IOvertimePolicy
    {
        public bool KeepsHauling(IBotView bot) => true;
        public bool ShouldLeave(IBotView bot, bool lootLeftToFetch, out string reason)
        {
            reason = bot.OvertimeSeconds > OvertimePolicies.Cap ? "stayed to the overtime cap" : "staying to the cap";
            return bot.OvertimeSeconds > OvertimePolicies.Cap;
        }
    }
}
