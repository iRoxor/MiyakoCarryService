// EngageTactics.cs -- applies each carry bot's combat stance: its SAIN personality, its search delay and,
// in the aggressive stances, the flank-and-cover or rush tactics.
//
// Since fork v11 the stance (Core/Stance.cs) drives everything here; the Engage Enemy orders, the
// allowed-personalities setting and the order time limits are gone. EnsureStance and Apply are called by
// DecisionPolicy from SAIN's decision prefix, about ten times a second per bot; OnFlankLeg by C2Gate; CurrentStance by
// DecisionPolicy, ForkCommands, SainGrenadePatch, HoldFireGate, SquadCombat and ForkDebug; FightRadius by DecisionPolicy, C2Gate
// and SquadCombat. Writes the bot's fork state (applied stance, tactics, flank leg, role), the squad's flank turn (SquadCombat) and,
// through SainBridge, SAIN's personality and search delay for the bot. Reads the bot's health through DecisionPolicy (fork v20,
// OnFlankLeg). Reads and writes no files.
//
// Per stance (the user's spec, 2026-11-08, and mapping choice, 2026-11-09):
//   - Passive (fork v18), Reactive (the v11 Passive) and Defensive: SAIN's Normal personality, SAIN's own search delay, no tactics.
//   - Aggressive: Chad (in the user's preset: searches after ~16 s, pushes enemies that are reloading or
//     hurt), search delay cut to TACTICAL_SEARCH_DELAY, and the tactics the old Engage Enemy ran, as a team since fork v19:
//       - at most one flanker at a time among the squad's Aggressive bots (a lone bot may flank; the player is its base of fire).
//         The turn passes in profile-id order (Core/FlankTurn.cs): when a leg ends, the holder idles 5 s, or finds no route.
//         Before v19 the first bot was the base of fire and every other one flanked;
//       - every other bot is base of fire: while the flanker is moving it does not advance, and lays SAIN's suppressing fire
//         when SAIN has a suppression point, otherwise holds in cover; with nobody flanking it keeps SAIN's decisions (within
//         the fight radius). The first of them says "Covering fire!" once per flank;
//       - flanker: walks a flank leg (run by McsGuardLayer) to a point picked by C2Nav.TryPickFlankSpot,
//         then SAIN searches the last known position from there. SAIN has no flanking of its own
//         (checked in SAIN 4.5.1). Since fork v19 a leg goes only against the squad's target (SquadCombat), and a running one
//         is dropped when the squad takes another. Since fork v17 the leash bounds the legs (Core/LeashRules.cs): none is planned
//         during a recall's no-chase grace, while the chase leash is returning the bot, when the bot is past 0.8 of the
//         leash range from the player or the enemy past the whole range; a leg's end lies within 0.8 of the range;
//         a running leg ends as Leash past the range and is dropped when a recall begins or its grace runs. Since fork v19 a
//         bot under the Defend Me hold plans none, and a running leg is dropped when the hold applies. Since fork v20 a wounded
//         bot (below the "wounded bots stop chasing below" health; Core/SquadRadius.cs) plans none, drops a running leg as
//         Wounded, and hands its turn on at once. Since fork v21.1 a point is searched only for an enemy within 40 m, needs a
//         walk of at most 1.6 times the straight distance and 30 m (Core/FlankTurn.cs), and a running leg is dropped as EnemyGone
//         once its enemy is no longer a living player.
//   - Hyper-aggressive: GigaChad or Wreckless (the reckless-personality setting), search delay cut to
//     RECKLESS_SEARCH_DELAY; SAIN does the rest, as the old Engage Enemy Wrecklessly did.
// The leash per stance is applied by DecisionPolicy, not here. Since fork v22 a bot holding a Go To or Hold Position area
// measures the flank rules' distances (the bot's, the enemy's and the leg's end, against the leash range) from its area's
// anchor instead of the player, and C2Gate passes OnFlankLeg the distance from the anchor.

using System.Collections.Generic;
using Comfort.Common;
using EFT;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Datas;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Mgrs;
using MiyakoCarryService.Client.Models;
using MiyakoCarryService.Client.Utils;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>Stance personalities and the aggressive stances' tactics. Main thread only.</summary>
    internal static class EngageTactics
    {
        /// <summary>Search delay (s) in the Aggressive stance: a short pause, then the approach.</summary>
        private const float TACTICAL_SEARCH_DELAY = 3f;

        /// <summary>Search delay (s) in the Hyper-aggressive stance: straight in, as Wreckless's preset value 0.1 s.</summary>
        private const float RECKLESS_SEARCH_DELAY = 0.1f;

        /// <summary>Seconds after a hit or a near miss during which a flank leg counts as under fire.</summary>
        private const float UNDER_FIRE_WINDOW = 1.5f;

        /// <summary>Metres to the flank point beyond which the bot sprints the leg.</summary>
        public const float FLANK_SPRINT_DISTANCE = 15f;

        /// <summary>Lowest ammo ratio at which the base of fire lays suppressing fire.</summary>
        private const float SUPPRESS_MIN_AMMO = 0.3f;

        private static readonly EngageSettings _settings = new();
        private static readonly List<BotOwner> _orderedBots = new();
        private static readonly List<FlankMember> _flankMembers = new();

        /// <summary>Fork v19: the flank turn's tunables (Core/FlankTurn.cs), the defaults.</summary>
        private static readonly FlankTurnSettings _turnSettings = new();

        /// <summary>Fork v17: the leash-near-flank-legs tunables (Core/LeashRules.cs), the defaults; shared with C2Gate's leash pull.</summary>
        private static readonly LeashRuleSettings _leashRules = new();

        /// <summary>
        /// Fork v17: the stance tunables RangeLimit and FightRadius read, refreshed from the "Aggressive: leash" and (v19) "Combat:
        /// fight radius" settings before each use.
        /// </summary>
        private static readonly StanceSettings _rangeStance = new();

        private static McsMgr McsMgr => field ??= MgrAccessor.Get<McsMgr>();

        /// <summary>Fork v17: the leash-near-flank-legs tunables (Core/LeashRules.cs), read by C2Gate for the leash pull.</summary>
        internal static LeashRuleSettings LeashTunables => _leashRules;

        /// <summary>
        /// The bot's stance now: its own override when it has one (this raid only), otherwise the squad
        /// stance in the "Stance" setting (Defensive before the settings are bound).
        /// </summary>
        public static CarryStance CurrentStance(BotForkState fork)
        {
            return StanceRules.Effective(ForkConfig.Stance?.Value ?? CarryStance.Defensive, fork?.StanceOverride);
        }

        /// <summary>
        /// Fork v17: the stance's leash range from the player (m): the "Aggressive: leash" setting for Aggressive, float.PositiveInfinity
        /// for Hyper-aggressive, 0 for Passive, Reactive and Defensive (the timed leash; Passive's is the no-chase kind). The flank rules, the flank leg's leash test and the
        /// leash pull (C2Gate) read it.
        /// </summary>
        public static float RangeLimit(CarryStance stance)
        {
            _rangeStance.AggressiveLeash = ForkConfig.AggressiveLeash?.Value ?? _rangeStance.AggressiveLeash;
            return StanceRules.RangeLimit(stance, _rangeStance);
        }

        /// <summary>
        /// Fork v19: the stance's fight radius from the player (m), from the "Combat: fight radius" setting (Passive, Reactive,
        /// Defensive) or the "Aggressive: leash" setting (Aggressive); infinity for Hyper-aggressive.
        /// </summary>
        public static float FightRadius(CarryStance stance)
        {
            _rangeStance.AggressiveLeash = ForkConfig.AggressiveLeash?.Value ?? _rangeStance.AggressiveLeash;
            _rangeStance.FightRadius = ForkConfig.FightRadius?.Value ?? _rangeStance.FightRadius;
            return StanceRules.FightRadius(stance, _rangeStance);
        }

        /// <summary>
        /// Keeps the bot's SAIN side in line with its stance, on every decision: when the stance changed
        /// since the last call, picks its personality (GigaChad or Wreckless drawn once for
        /// Hyper-aggressive), sets or restores the search delay, starts or ends the aggressive tactics,
        /// and logs the change with the diagnostic log on. On every call it puts the personality back if
        /// SAIN changed it (SAIN re-rolls personalities when its preset is reloaded). Returns the stance.
        /// </summary>
        public static CarryStance EnsureStance(BotComponent bot, BotOwner botOwner, BotForkState fork, float now)
        {
            var stance = CurrentStance(fork);
            var current = SainBridge.GetPersonality(bot);
            if (current != null && !fork.HasSainRoll)
            {
                fork.HasSainRoll = true;
                fork.SainRolledPersonality = current.Value;
            }

            if (!fork.HasStance || fork.Stance != stance)
            {
                var first = !fork.HasStance;
                var previous = fork.Stance;
                fork.HasStance = true;
                fork.Stance = stance;
                fork.StancePersonality = StanceRules.Personality(stance) switch
                {
                    StancePersonality.Chad => EPersonality.Chad,
                    StancePersonality.Reckless => PickRecklessPersonality(),
                    _ => EPersonality.Normal,
                };
                var kind = StanceRules.Tactics(stance);
                if (kind == EngageKind.None)
                {
                    fork.Engage.Cancel();
                    fork.EngageRole = "";
                    SainBridge.RestoreTimeBeforeSearch(bot);
                }
                else
                {
                    if (fork.Engage.Kind != kind)
                    {
                        fork.Engage.Begin(kind, now);
                        fork.EngageRole = "";
                    }
                    SainBridge.SetTimeBeforeSearch(bot, kind == EngageKind.Tactical ? TACTICAL_SEARCH_DELAY : RECKLESS_SEARCH_DELAY);
                }
                LogDebug(botOwner, first
                    ? $"stance {stance} ({fork.StancePersonality}; SAIN rolled {(fork.HasSainRoll ? fork.SainRolledPersonality.ToString() : "?")})"
                    : $"stance {previous} -> {stance} ({fork.StancePersonality})");
            }

            if (current != null && current.Value != fork.StancePersonality)
            {
                SainBridge.TryApplyPersonality(bot, fork.StancePersonality);
            }
            return stance;
        }

        /// <summary>
        /// Applies the aggressive stances' tactics to one set of SAIN decisions, editing them in place.
        /// Returns true while the bot's stance runs tactics (Aggressive or Hyper-aggressive), so the
        /// caller skips the rules for the cautious stances. Side effects: plans and advances flank legs,
        /// records the bot's role, and re-applies the shortened search delay.
        /// </summary>
        /// <param name="bot">SAIN's component for the bot.</param>
        /// <param name="botOwner">The carry bot.</param>
        /// <param name="data">Its MCS data.</param>
        /// <param name="solo">SAIN's combat decision.</param>
        /// <param name="squad">SAIN's squad decision.</param>
        /// <param name="enemy">The enemy SAIN is deciding about; may be null.</param>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="wounded">Fork v20: the bot is too hurt to chase or flank (SquadDecisionRules.IsWounded).</param>
        /// <param name="reason">Overlay text describing what the tactics did, or null.</param>
        public static bool Apply(BotComponent bot, BotOwner botOwner, McsBotPlayerData data,
            ref ECombatDecision solo, ref ESquadDecision squad, Enemy enemy, float now, bool wounded, out string reason)
        {
            reason = null;
            var fork = data.Fork;
            var order = fork.Engage;
            if (!order.Active)
            {
                fork.EngageRole = "";
                return false;
            }

            SainBridge.SetTimeBeforeSearch(bot, order.Kind == EngageKind.Tactical ? TACTICAL_SEARCH_DELAY : RECKLESS_SEARCH_DELAY);
            if (order.Kind == EngageKind.Reckless)
            {
                fork.EngageRole = "rush";
                reason = "hyper-aggressive: rush";
                return true;
            }

            var visible = enemy != null && enemy.IsVisible;
            var underFire = SainBridge.IsUnderFire(data, now, UNDER_FIRE_WINDOW);

            // Fork v17: the leash. The tactical kind is the Aggressive stance, whose range is the "Aggressive: leash" setting. Since
            // fork v22 its distances measure from the anchor of the area a bot holds, if any (AreaRules.Centre), not the player.
            var lead = data.LeadPlayer;
            var centre = fork.Area != null || lead != null ? RuleCentre(fork, lead) : botOwner.Position;
            var botToPlayer = lead != null || fork.Area != null ? Vector3.Distance(botOwner.Position, centre) : 0f;
            var rangeLimit = RangeLimit(CurrentStance(fork));
            var graceRunning = fork.Leash.GraceLeft(now) > 0f;
            // Fork v19: the Defend Me hold, the squad's target and its flank turn.
            var held = TeamModes.TryGetHold(data.McsAILeadPlayer, botOwner, out _);
            var squadCombat = TeamModes.CombatOf(data.McsAILeadPlayer);
            var focusOn = SquadCombat.FocusOn;
            var targetId = squadCombat?.TargetId;

            if (order.FlankActive)
            {
                var flankPoint = ToVector3(order.FlankPoint);
                FlankEnd flankEnd;
                if (TryDropFlank(order, graceRunning, held, wounded, focusOn, targetId, fork.FlankEnemyId, out var dropped))
                {
                    flankEnd = dropped;
                }
                else
                {
                    flankEnd = order.UpdateFlank(now, Vector3.Distance(botOwner.Position, flankPoint), visible, underFire, botToPlayer, rangeLimit, _settings);
                }
                if (flankEnd == FlankEnd.None)
                {
                    solo = ECombatDecision.None;
                    squad = ESquadDecision.None;
                    fork.EngageRole = order.FlankSide < 0 ? "flank L" : "flank R";
                    reason = "aggressive: flanking";
                    return true;
                }
                LogDebug(botOwner, $"flank leg ended: {flankEnd}");
            }

            GetRole(botOwner, data, squadCombat?.Flank, now, out var isFlanker, out var count, out var anyFlanking, out var coveringVoice);
            // Fork v20: a wounded turn holder hands its turn on at once instead of idling it away.
            if (FlankRules.HandsOnTurn(isFlanker, wounded))
            {
                squadCombat?.Flank.Pass();
            }
            if (count >= 2 && !isFlanker)
            {
                fork.EngageRole = "cover";
                reason = "aggressive: base of fire";
                if (!visible && anyFlanking)
                {
                    if (enemy?.SuppressionTarget != null && bot.Decision.SelfActionDecisions.AmmoRatio >= SUPPRESS_MIN_AMMO)
                    {
                        squad = ESquadDecision.Suppress;
                        reason = "aggressive: suppressing";
                    }
                    else if (solo is ECombatDecision.Search or ECombatDecision.RushEnemy or ECombatDecision.MoveToEngage or ECombatDecision.None)
                    {
                        solo = ECombatDecision.SeekCover;
                        reason = "aggressive: holding for the flank";
                    }
                    if (squad is ESquadDecision.GroupSearch or ESquadDecision.Help or ESquadDecision.PushSuppressedEnemy)
                    {
                        squad = ESquadDecision.None;
                    }
                }
                if (anyFlanking && coveringVoice && !fork.CoveringAnnounced)
                {
                    Say(botOwner, EPhraseTrigger.Covering, "McsFork/CoveringFire");
                }
                fork.CoveringAnnounced = anyFlanking;
                return true;
            }

            fork.EngageRole = "push";
            reason = "aggressive: push";
            fork.CoveringAnnounced = false;
            var lastKnown = enemy?.KnownPlaces?.LastKnownPosition;
            if (ForkConfig.EngageFlanking.Value && lastKnown.HasValue && !visible && !underFire)
            {
                var anchor = ToV3(lastKnown.Value);
                var enemyToPlayer = lead != null || fork.Area != null ? Vector3.Distance(lastKnown.Value, centre) : 0f;
                var enemyId = enemy.EnemyProfileId;
                // Fork v17: no leg while the grace runs, while the leash is bringing the bot back, or near the edge of the range.
                // Fork v19: only the squad's one flanker, only against the squad's target, never while holding a Defend spot.
                // Fork v20: never while wounded.
                if (order.ShouldPlanFlank(anchor, _settings)
                    && FlankRules.MayPlan(isFlanker, anyFlanking, held, focusOn, targetId, enemyId, wounded)
                    && LeashRules.CanPlanFlank(graceRunning, fork.Leash.Returning, botToPlayer, enemyToPlayer, rangeLimit, _leashRules))
                {
                    var spotLimit = lead != null || fork.Area != null ? LeashRules.FlankSpotLimit(rangeLimit, _leashRules) : float.PositiveInfinity;
                    if (C2Nav.TryPickFlankSpot(botOwner.Position, lastKnown.Value, 0, centre, spotLimit, _settings, out var spot, out var side,
                        out var walk))
                    {
                        order.BeginFlank(ToV3(spot), anchor, side, now);
                        fork.FlankEnemyId = enemyId;
                        solo = ECombatDecision.None;
                        squad = ESquadDecision.None;
                        fork.EngageRole = side < 0 ? "flank L" : "flank R";
                        reason = "aggressive: flank start";
                        Say(botOwner, EPhraseTrigger.Gogogo, side < 0 ? "McsFork/FlankLeft" : "McsFork/FlankRight");
                        LogDebug(botOwner, $"flanking {(side < 0 ? "left" : "right")} to {spot} against {lastKnown.Value}, {walk:0} m walk");
                    }
                    else
                    {
                        order.MarkFlankUnavailable(anchor);
                        squadCombat?.Flank.Pass();
                        LogDebug(botOwner, "no flank route; pushing straight");
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// Fork v22: what the leash rules measure from: the bot's held area's anchor, else the player's position (AreaRules.Centre).
        /// Call with a player or an area.
        /// </summary>
        private static Vector3 RuleCentre(BotForkState fork, Player lead)
        {
            return ToVector3(AreaRules.Centre(fork.Area, lead != null ? ToV3(lead.Position) : default));
        }

        /// <summary>
        /// Fork v19 (v17 had the first reason only): ends a running flank leg for a reason the leg itself does not test
        /// (Core/FlankTurn.cs FlankRules.DropReason): the recall's no-flank grace is running (before v17 the grace saw only
        /// chases), the Defend Me hold applies to the bot, the bot is wounded (fork v20), the leg's enemy is gone (fork v21.1), or the
        /// squad has moved to another target. Writes the bot's flank state.
        /// </summary>
        /// <param name="why">The reason it was dropped.</param>
        /// <returns>True when the leg was dropped.</returns>
        private static bool TryDropFlank(EngageOrder order, bool graceRunning, bool held, bool wounded, bool focusOn, string targetId,
            string legEnemyId, out FlankEnd why)
        {
            why = FlankRules.DropReason(graceRunning, held, wounded, IsLegEnemyAlive(legEnemyId), focusOn, targetId, legEnemyId);
            return why != FlankEnd.None && order.EndFlank(why);
        }

        /// <summary>
        /// Fork v21.1: whether the enemy a flank leg was planned against is still a living player (the game world's list of them);
        /// true for a leg with no enemy id, and without a game world, so a leg is never dropped on a guess.
        /// </summary>
        private static bool IsLegEnemyAlive(string legEnemyId)
        {
            if (legEnemyId == null)
            {
                return true;
            }
            var world = Singleton<GameWorld>.Instance;
            return world == null || world.GetAlivePlayerByProfileID(legEnemyId) != null;
        }

        /// <summary>
        /// Whether the bot is walking a flank leg, which keeps the C2 layer off whatever the squad's mode
        /// (called by C2Gate). Also ends a leg that no SAIN decision is ticking: on arrival, after the
        /// leg's time limit, when the bot's stance no longer runs tactics, since fork v17, when the
        /// bot is beyond the stance's leash range from the player or a recall's no-flank grace is running,
        /// since fork v19, when the Defend Me hold applies to the bot or the squad has another target, and,
        /// since fork v20, when the bot is wounded. Logs a leg that ends here.
        /// </summary>
        /// <param name="botOwner">The carry bot.</param>
        /// <param name="data">Its MCS data.</param>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="distanceToPlayer">Metres from the bot to the player (fork v22: to its area's anchor when it holds one).</param>
        public static bool OnFlankLeg(BotOwner botOwner, McsBotPlayerData data, float now, float distanceToPlayer)
        {
            var fork = data.Fork;
            var order = fork.Engage;
            if (!order.FlankActive)
            {
                return false;
            }
            var stance = CurrentStance(fork);
            if (StanceRules.Tactics(stance) == EngageKind.None)
            {
                order.Cancel();
                fork.EngageRole = "";
                LogDebug(botOwner, "flank leg dropped: stance changed");
                return false;
            }
            if (TryDropFlank(order, fork.Leash.GraceLeft(now) > 0f, TeamModes.TryGetHold(data.McsAILeadPlayer, botOwner, out _),
                    DecisionPolicy.IsWounded(botOwner, stance), SquadCombat.FocusOn, TeamModes.CombatOf(data.McsAILeadPlayer)?.TargetId,
                    fork.FlankEnemyId, out var dropped))
            {
                LogDebug(botOwner, $"flank leg ended: {dropped}");
                return false;
            }
            var end = order.UpdateFlank(now, Vector3.Distance(botOwner.Position, ToVector3(order.FlankPoint)), false, false, distanceToPlayer, RangeLimit(stance), _settings);
            if (end != FlankEnd.None)
            {
                LogDebug(botOwner, $"flank leg ended: {end}");
            }
            return order.FlankActive;
        }

        /// <summary>GigaChad or Wreckless, per the reckless-personality setting (Random flips a coin).</summary>
        private static EPersonality PickRecklessPersonality()
        {
            return (ForkConfig.RecklessStyle?.Value ?? ERecklessStyle.Random) switch
            {
                ERecklessStyle.GigaChad => EPersonality.GigaChad,
                ERecklessStyle.Wreckless => EPersonality.Wreckless,
                _ => Random.value < 0.5f ? EPersonality.GigaChad : EPersonality.Wreckless,
            };
        }

        /// <summary>
        /// This bot's role among the squad's bots running the tactical kind (Aggressive stance), ordered by profile id: whether it is
        /// the one flanker (fork v19, FlankTurn; a lone one always), how many there are, whether another of them is walking a flank
        /// leg, and whether it is the covering voice (the first of them that is not the flanker). Advances the squad's flank turn.
        /// </summary>
        private static void GetRole(BotOwner self, McsBotPlayerData data, FlankTurn turn, float now, out bool isFlanker, out int count,
            out bool anyOtherFlanking, out bool coveringVoice)
        {
            anyOtherFlanking = false;
            _orderedBots.Clear();
            foreach (var member in McsMgr.GetAllAliveMcsSquadMembersByMcsLeadId(data.LeadPlayer.ProfileId))
            {
                var owner = member?.AIData?.BotOwner;
                var engage = owner?.GetMcsBotPlayerData()?.Fork.Engage;
                if (engage == null || engage.Kind != EngageKind.Tactical)
                {
                    continue;
                }
                _orderedBots.Add(owner);
                if (owner != self && engage.FlankActive)
                {
                    anyOtherFlanking = true;
                }
            }
            _orderedBots.Sort((a, b) => string.CompareOrdinal(a.ProfileId, b.ProfileId));
            count = _orderedBots.Count;
            _flankMembers.Clear();
            foreach (var owner in _orderedBots)
            {
                _flankMembers.Add(new FlankMember { Id = owner.ProfileId, LegRunning = owner.GetMcsBotPlayerData().Fork.Engage.FlankActive });
            }
            var holder = turn?.Update(now, _flankMembers, _turnSettings);
            isFlanker = FlankRules.IsFlanker(self.ProfileId, holder, count);
            coveringVoice = false;
            foreach (var owner in _orderedBots)
            {
                if (owner.ProfileId != holder)
                {
                    coveringVoice = owner == self;
                    break;
                }
            }
            _orderedBots.Clear();
            _flankMembers.Clear();
        }

        /// <summary>Has the bot say a voice line with a fork subtitle.</summary>
        private static void Say(BotOwner botOwner, EPhraseTrigger trigger, string key)
        {
            botOwner.TalkMsg(new McsMsg { PhraseTrigger = trigger, Keys = [key] });
        }

        /// <summary>Writes a stance or tactics event to the BepInEx log when the fork's debug log is on.</summary>
        private static void LogDebug(BotOwner botOwner, string text)
        {
            if (ForkConfig.DebugLog?.Value == true)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] {ForkLog.BotName(botOwner)}: {text}");
            }
        }

        /// <summary>Unity vector to the core's vector.</summary>
        private static V3 ToV3(Vector3 v) => new(v.x, v.y, v.z);

        /// <summary>The core's vector to a Unity vector.</summary>
        private static Vector3 ToVector3(V3 v) => new(v.X, v.Y, v.Z);
    }
}
