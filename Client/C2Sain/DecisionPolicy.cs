// DecisionPolicy.cs -- rewrites SAIN's decisions for carry bots.
//
// Called by SainSetDecisionsPatch, a prefix on SAIN's private
// BotDecisionManager.SetDecisions, about ten times a second per bot. SAIN has
// no supported way to override decisions (its force settings are DEBUG-only in
// 4.5.1), so this is the one point that sees every decision. Writes the bot's
// fork state (leash, overlay text) and may stop SAIN's search. Reads and
// writes no files.
//
// Policy, in order (since fork v11 the bot's stance, Core/Stance.cs, decides much of it):
//   0. The bot's SAIN side is kept in line with its stance (EngageTactics.EnsureStance):
//      personality, search delay, aggressive tactics on or off.
//   1. While the C2 layer is active SAIN's decisions are not executed; the leash
//      is reset so time spent under C2 does not count as chasing (while a recall
//      runs, since fork v17, only the chase timer is reset: the return state stays).
//   2. Reactive, until the squad is released (TeamModes.IsReactiveReleased: a bot or the player
//      shot at, or the player firing at an enemy): every combat and squad decision becomes None,
//      so the bot holds fire and lets enemies pass. (Reactive is what Passive was before fork v18.)
//      Passive (fork v18, ApplyPassive, rules in Core/HoldFire.cs): a decision stands only when
//      its enemy is hostile (attacked the squad first) and within the Passive range of the bot;
//      otherwise it becomes None. A decision that stands loses its chases, grenade throws, cover
//      shifts and suppressive fire. SainShootGatePatch backs this up per shot.
//   3. A grenade throw in a stance without grenades (Passive, Reactive, Defensive) becomes
//      StandAndShoot (enemy visible) or SeekCover. SainGrenadePatch already stops SAIN's thrower;
//      this is the backstop for the decision itself.
//   4. Hold Position, in every stance: decisions that move the bot are replaced by StandAndShoot
//      (enemy visible) or Freeze (stay and listen). Since fork v22 not for a bot holding a Go To or Hold
//      Position area (BotForkState.Area), which goes on to rules 5-8 under the Defend hold around its area
//      post, with the leash and the fight radius measured from the area's anchor.
//   5. Aggressive and Hyper-aggressive run their tactics (EngageTactics.Apply: flank legs,
//      covering fire, or the rush). Since fork v20 a wounded bot (rule 8's test) gets no flank
//      leg, drops one it is walking and hands its turn on.
//   6. Passive, Reactive and Defensive: an enemy the bot never saw itself (heard, or reported by a
//      squadmate or the player) may not be chased.
//   7. The chase leash (ChaseLeash), per stance: Reactive and Defensive 3-5 s per chase, cut at once
//      if another enemy appears, then no chasing until the bot is back with the player; Aggressive
//      free within the "Aggressive: leash" range of the player; Hyper-aggressive no limit; Passive
//      none at all (a net behind rule 2, which has already removed the chases).
//   8. Fork v19, the squad rules (Core/SquadRadius.cs SquadDecisionRules), when Hold Position is off:
//      a Defend Me bot holding its spot (or a helper on its way to its support spot) stands or freezes
//      instead of chasing or moving to cover away from it, and gets None when already farther than the
//      hold radius (the Guard layer walks it back); since fork v20 it freezes (SAIN's own Freeze too)
//      only while its enemy was seen or heard in the last 4 s, then gets None, so the Guard layer holds
//      and scans. Then (fork v20) a bot below "Combat: wounded bots stop chasing below" of its health,
//      Hyper-aggressive excepted, takes cover instead of chasing: a combat chase becomes SeekCover and a
//      squad chase None. Then a chase whose destination (the enemy's last known position) lies beyond the
//      stance's fight radius from the player is vetoed; a SeekCover (a wounded bot's too) to a cover point
//      beyond it becomes None. ShiftCover's cover point cannot be read when the decision is made (SAIN
//      picks it inside the action), so only the hold judges it, by where the bot stands. A wounded bot's
//      chase never starts the leash's timer (rule 7). Last, since fork v21 and with "Guard: keep
//      doorways clear" on, a SeekCover whose cover point lies in a door zone another carry bot stands in
//      or is moving to becomes None, latched for a few seconds as the radius veto is.
// A vetoed solo chase becomes StandAndShoot when the enemy is visible, otherwise
// None, so SAIN's layers stand down and the Guard layer walks the bot back.

using System;
using EFT;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Datas;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Utils;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>The fork's rules for SAIN decisions on carry bots.</summary>
    internal static class DecisionPolicy
    {
        /// <summary>The leash tunables, refreshed from the settings and the bot's stance before each use.</summary>
        private static readonly ChaseLeashSettings _leashSettings = new();

        /// <summary>The stance tunables, refreshed from the settings before each use.</summary>
        private static readonly StanceSettings _stanceSettings = new();

        /// <summary>Fork v19: the squad rules' tunables (Core/SquadRadius.cs), the defaults.</summary>
        private static readonly SquadDecisionSettings _squadSettings = new();

        /// <summary>
        /// Applies the policy to one set of decisions, editing them in place.
        /// </summary>
        /// <param name="bot">SAIN's component for the bot whose decisions these are.</param>
        /// <param name="solo">SAIN's combat decision.</param>
        /// <param name="squad">SAIN's squad decision.</param>
        /// <param name="self">SAIN's self-action decision (heal, reload); never changed here.</param>
        /// <param name="enemy">The enemy the decision is about; may be null.</param>
        public static void Apply(BotComponent bot, ref ECombatDecision solo, ref ESquadDecision squad, ref ESelfActionType self, Enemy enemy)
        {
            var botOwner = bot?.BotOwner;
            if (botOwner == null || !botOwner.IsMcsBotPlayer)
            {
                return;
            }

            var data = botOwner.GetMcsBotPlayerData();
            if (data == null)
            {
                return;
            }

            var fork = data.Fork;
            var now = Time.time;
            fork.RawDecision = $"{solo}/{squad}/{self}";
            var stance = EngageTactics.EnsureStance(bot, botOwner, fork, now);
            var leashSettings = RefreshSettings(stance);

            if (fork.C2Active)
            {
                if (fork.BreakOff.Active)
                {
                    // Fork v17: a recall holds the bot. Forget the chase timer but keep the return state: the call below, with its
                    // dummy distance of 0, cleared it on every decision, so a recall that then gave up left nothing to bar chases.
                    fork.Leash.EndChase();
                }
                else
                {
                    fork.Leash.ShouldVeto(now, false, 0, 0f, leashSettings);
                }
                fork.FinalDecision = fork.RawDecision;
                fork.VetoReason = "C2 in charge";
                return;
            }

            string passiveReason = null;
            if (StanceRules.HoldsFireByRange(stance))
            {
                if (ApplyPassive(botOwner, data, fork, now, leashSettings, ref solo, ref squad, self, enemy, out passiveReason))
                {
                    return;
                }
            }
            else if (StanceRules.HoldsFireUntilReleased(stance) && !TeamModes.IsReactiveReleased(data.McsAILeadPlayer))
            {
                fork.Leash.ShouldVeto(now, false, 0, 0f, leashSettings);
                var holding = solo != ECombatDecision.None || squad != ESquadDecision.None;
                solo = ECombatDecision.None;
                squad = ESquadDecision.None;
                fork.FinalDecision = $"{solo}/{squad}/{self}";
                fork.VetoReason = holding ? "reactive: holding fire" : "reactive";
                return;
            }

            var soloChase = solo is ECombatDecision.RushEnemy or ECombatDecision.Search or ECombatDecision.MoveToEngage;
            var squadChase = squad is ESquadDecision.GroupSearch or ESquadDecision.Help or ESquadDecision.PushSuppressedEnemy;
            var visible = enemy != null && enemy.IsVisible;
            string reason = passiveReason;

            if (solo == ECombatDecision.ThrowGrenade && !StanceRules.AllowsGrenades(stance))
            {
                solo = visible ? ECombatDecision.StandAndShoot : ECombatDecision.SeekCover;
                reason = $"no grenades ({stance})";
            }

            // Fork v22: a bot holding a Go To or Hold Position area keeps MCS's ShouldHoldPosition intent but is under the Defend hold
            // around its area post (rule 8) instead of this rule, and every distance below measures from its area's anchor.
            if (data.HasIntent(Intents.ShouldHoldPosition) && fork.Area == null)
            {
                var soloMoves = soloChase || solo is ECombatDecision.ShiftCover or ECombatDecision.SeekCover or ECombatDecision.Retreat;
                if (soloMoves)
                {
                    solo = visible ? ECombatDecision.StandAndShoot : ECombatDecision.Freeze;
                    reason = "holding position";
                }
                if (squadChase)
                {
                    squad = ESquadDecision.None;
                    reason = "holding position";
                }
            }
            else
            {
                // Fork v20 (rules 5 and 8): a wounded bot's chase becomes cover, and it is not sent on a flank (addendum I5).
                var healthShare = HealthShare(botOwner);
                var woundedBelow = WoundedBelow();
                var wounded = SquadDecisionRules.IsWounded(healthShare, woundedBelow, stance);
                if (EngageTactics.Apply(bot, botOwner, data, ref solo, ref squad, enemy, now, wounded, out var tacticsReason))
                {
                    reason = tacticsReason ?? reason;
                    soloChase = solo is ECombatDecision.RushEnemy or ECombatDecision.Search or ECombatDecision.MoveToEngage;
                    squadChase = squad is ESquadDecision.GroupSearch or ESquadDecision.Help or ESquadDecision.PushSuppressedEnemy;
                }
                var isChase = soloChase || squadChase;
                var heardOnly = enemy != null && !enemy.Seen && !StanceRules.ChasesUnseen(stance);
                var centre = RuleCentre(data, fork);
                var distance = centre.HasValue ? Vector3.Distance(botOwner.Position, centre.Value) : 0f;
                var wasReturning = fork.Leash.Returning;
                // Fork v19: the Defend Me hold and the fight radius, judged below (rule 8).
                var held = TeamModes.TryGetHold(data.McsAILeadPlayer, botOwner, out var anchor);
                var radius = EngageTactics.FightRadius(stance);
                var lastKnown = enemy?.KnownPlaces?.LastKnownPosition;
                var beyondRadius = lastKnown.HasValue && centre.HasValue && RadiusRules.Beyond(Vector3.Distance(lastKnown.Value, centre.Value), radius);
                // A chase that is vetoed outright (heard only, held at a Defend spot, ending beyond the radius, or a wounded bot's) must
                // not start the leash's timer.
                var leashVeto = fork.Leash.ShouldVeto(now, isChase && !heardOnly && !held && !beyondRadius && !wounded, SainBridge.CountKnownEnemies(bot), distance, leashSettings);

                if (isChase && (heardOnly || leashVeto))
                {
                    if (soloChase)
                    {
                        solo = visible ? ECombatDecision.StandAndShoot : ECombatDecision.None;
                    }
                    if (squadChase)
                    {
                        squad = ESquadDecision.None;
                    }
                    reason = heardOnly ? "not seen by the bot"
                        : fork.Leash.GraceLeft(now) > 0f ? "break-off grace"
                        : leashSettings.RangeLimit > 0f ? $"leash {leashSettings.RangeLimit:0} m"
                        : "chase limit";

                    if (fork.Leash.Returning && !wasReturning)
                    {
                        SainBridge.StopSearch(bot, enemy);
                        if (ForkConfig.DebugLog.Value)
                        {
                            McsLogger.LogInfo($"[{ForkLog.Tag}] {ForkLog.BotName(botOwner)}: chase cut at {distance:0} m from the player ({stance})");
                        }
                    }
                }
                var health = new HealthInput { Share = healthShare, WoundedBelow = woundedBelow, Stance = stance };
                var sinceKnown = enemy != null ? enemy.TimeSinceLastKnownUpdated : float.PositiveInfinity;
                ApplySquadRules(bot, botOwner, data, fork, now, centre, radius, held, anchor, lastKnown, visible, sinceKnown, health, ref solo, ref squad, ref reason);
            }

            fork.FinalDecision = $"{solo}/{squad}/{self}";
            fork.VetoReason = reason ?? "";
        }

        /// <summary>
        /// Fork v18: the new Passive stance's rule for one set of SAIN decisions (Core/HoldFire.cs HoldFireRules.Judge). With
        /// the enemy missing, beyond the Passive range or not hostile, both decisions become None and the call returns true
        /// (the caller stops). Otherwise the decisions lose their chases, grenade throws, cover shifts and suppressive fire
        /// and the call returns false, so the rest of the policy (Hold Position, the no-chase leash) still runs. A fault in
        /// reading the enemy counts as "no enemy": the bot holds fire. Side effects: edits the decisions, writes the bot's
        /// fork state (overlay text, the leash's chase timer) and, with the diagnostic log on, writes the "passive: ... held
        /// fire at ..." and "passive: ... engaged hostile ..." lines.
        /// </summary>
        /// <param name="botOwner">The carry bot.</param>
        /// <param name="data">Its MCS data.</param>
        /// <param name="fork">Its fork state.</param>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="leashSettings">The bot's leash settings (the no-chase kind, for Passive).</param>
        /// <param name="solo">SAIN's combat decision, edited in place.</param>
        /// <param name="squad">SAIN's squad decision, edited in place.</param>
        /// <param name="self">SAIN's self-action decision, never changed.</param>
        /// <param name="enemy">The enemy the decision is about; may be null.</param>
        /// <param name="reason">The overlay text for a decision that was changed, or null.</param>
        private static bool ApplyPassive(BotOwner botOwner, McsBotPlayerData data, BotForkState fork, float now, ChaseLeashSettings leashSettings,
            ref ECombatDecision solo, ref ESquadDecision squad, ESelfActionType self, Enemy enemy, out string reason)
        {
            reason = null;
            var range = _stanceSettings.PassiveRange;
            var exists = false;
            var distance = float.PositiveInfinity;
            var hostile = false;
            string enemyId = null;
            if (enemy != null)
            {
                try
                {
                    enemyId = enemy.EnemyProfileId;
                    distance = Vector3.Distance(botOwner.Position, enemy.EnemyPosition);
                    hostile = TeamModes.IsHostile(data.McsAILeadPlayer, enemyId);
                    exists = true;
                }
                catch (Exception e)
                {
                    if (!_loggedPassiveFault)
                    {
                        _loggedPassiveFault = true;
                        McsLogger.LogError(e);
                    }
                }
            }

            var verdict = HoldFireRules.Judge(SoloKind(solo), SquadKind(squad), exists, distance, range, hostile);
            var debug = ForkConfig.DebugLog?.Value == true;
            if (verdict.Reason != HoldReason.None)
            {
                var holding = solo != ECombatDecision.None || squad != ESquadDecision.None;
                solo = ECombatDecision.None;
                squad = ESquadDecision.None;
                fork.Leash.ShouldVeto(now, false, 0, 0f, leashSettings);
                fork.FinalDecision = $"{solo}/{squad}/{self}";
                var text = HoldFireRules.ReasonText(verdict.Reason, range);
                fork.VetoReason = holding ? "passive: " + text : "passive";
                if (holding && exists && debug && fork.PassiveLog.HeldFireDue(enemyId, now))
                {
                    McsLogger.LogInfo($"[{ForkLog.Tag}] passive: {ForkLog.BotName(botOwner)} held fire at {enemy.EnemyName}, {distance:0} m away ({text})");
                }
                return true;
            }

            var visible = enemy.IsVisible;
            var proceeds = solo != ECombatDecision.None || squad != ESquadDecision.None;
            if (verdict.Solo != SoloChange.Keep || verdict.Squad != SquadChange.Keep)
            {
                reason = verdict.Solo == SoloChange.ToStandOrCover ? "passive: no grenades" : "passive: no chasing or suppressing";
            }
            switch (verdict.Solo)
            {
                case SoloChange.ToNone:
                    solo = ECombatDecision.None;
                    break;
                case SoloChange.ToStandOrCover:
                    solo = visible ? ECombatDecision.StandAndShoot : ECombatDecision.SeekCover;
                    break;
                case SoloChange.ToStandOrNone:
                    solo = visible ? ECombatDecision.StandAndShoot : ECombatDecision.None;
                    break;
            }
            if (verdict.Squad == SquadChange.ToNone)
            {
                squad = ESquadDecision.None;
            }
            if (proceeds && debug && fork.PassiveLog.FirstEngagement(enemyId))
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] passive: {ForkLog.BotName(botOwner)} engaged hostile {enemy.EnemyName}, {distance:0} m away");
            }
            return false;
        }

        /// <summary>
        /// Fork v22: what the leash and the fight radius measure from: the bot's held area's anchor, else the player's position
        /// (AreaRules.Centre); null with neither an area nor a player.
        /// </summary>
        private static Vector3? RuleCentre(McsBotPlayerData data, BotForkState fork)
        {
            var lead = data.LeadPlayer;
            if (fork.Area == null && lead == null)
            {
                return null;
            }
            var centre = AreaRules.Centre(fork.Area, lead != null ? FollowWatch.ToV3(lead.Position) : default);
            return new Vector3(centre.X, centre.Y, centre.Z);
        }

        /// <summary>A bot's wounds, as the squad rules read them (fork v20).</summary>
        private struct HealthInput
        {
            public float Share;
            public float WoundedBelow;
            public CarryStance Stance;
        }

        /// <summary>True once a fault reading a bot's health was logged (the first only).</summary>
        private static bool _loggedHealthFault;

        /// <summary>The "Combat: wounded bots stop chasing below" setting as a share of full health (default 0.5; 0 = off).</summary>
        private static float WoundedBelow()
        {
            return (ForkConfig.WoundedShare?.Value ?? 50) / 100f;
        }

        /// <summary>
        /// Fork v20: whether a carry bot is too hurt to chase or flank now (SquadDecisionRules.IsWounded with its health and the
        /// "wounded bots stop chasing below" setting). EngageTactics.OnFlankLeg asks it outside SAIN's decisions.
        /// </summary>
        /// <param name="botOwner">The carry bot.</param>
        /// <param name="stance">Its stance.</param>
        internal static bool IsWounded(BotOwner botOwner, CarryStance stance)
        {
            return SquadDecisionRules.IsWounded(HealthShare(botOwner), WoundedBelow(), stance);
        }

        /// <summary>
        /// Fork v20: a bot's health as a share of its maximum, all body parts together (the game's HealthController, Common: 440 of
        /// 440 at full); 1 when it cannot be read, so a fault never stops a bot chasing.
        /// </summary>
        /// <param name="botOwner">The carry bot.</param>
        private static float HealthShare(BotOwner botOwner)
        {
            try
            {
                var health = botOwner.GetPlayer.HealthController.GetBodyPartHealth(EBodyPart.Common, false);
                return health.Maximum > 0f ? health.Current / health.Maximum : 1f;
            }
            catch (Exception e)
            {
                if (!_loggedHealthFault)
                {
                    _loggedHealthFault = true;
                    McsLogger.LogError(e);
                }
                return 1f;
            }
        }

        /// <summary>
        /// Fork v19: applies the Defend Me hold, the fight radius, (fork v20) the wounded rule and (fork v21) the held doorway to one
        /// decision (Core/SquadRadius.cs SquadDecisionRules). Reads SAIN's cover point for a SeekCover, and for a wounded bot's chase
        /// that would become one (the point it is moving to, else the one in use); other cover points are unknown when the decision is
        /// made. Side effects: edits the decisions and the overlay reason, writes the bot's cover latches and, for a refused doorway,
        /// the "cover: ... refused cover in a doorway ..." line.
        /// </summary>
        /// <param name="bot">SAIN's component for the bot.</param>
        /// <param name="botOwner">The carry bot.</param>
        /// <param name="data">Its MCS data.</param>
        /// <param name="fork">Its fork state.</param>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="centre">What the fight radius measures from (fork v22, <see cref="RuleCentre"/>), or null.</param>
        /// <param name="radius">The stance's fight radius (m).</param>
        /// <param name="held">The bot is under the Defend Me hold.</param>
        /// <param name="anchor">The spot the hold is around.</param>
        /// <param name="lastKnown">The enemy's last known position, where a chase would end.</param>
        /// <param name="visible">The bot sees the decision's enemy.</param>
        /// <param name="sinceKnown">Seconds since the bot last saw or heard that enemy (infinity for never, or with no enemy).</param>
        /// <param name="health">The bot's health share, the wounded threshold and its stance.</param>
        /// <param name="solo">SAIN's combat decision, edited in place.</param>
        /// <param name="squad">SAIN's squad decision, edited in place.</param>
        /// <param name="reason">The overlay text, replaced when a rule changes a decision.</param>
        private static void ApplySquadRules(BotComponent bot, BotOwner botOwner, McsBotPlayerData data, BotForkState fork, float now, Vector3? centre,
            float radius, bool held, Vector3 anchor, Vector3? lastKnown, bool visible, float sinceKnown, HealthInput health,
            ref ECombatDecision solo, ref ESquadDecision squad, ref string reason)
        {
            Vector3? cover = null;
            var woundedChase = SquadDecisionRules.IsWounded(health.Share, health.WoundedBelow, health.Stance) && RadiusRules.IsSoloChase(SoloKind(solo));
            if (solo == ECombatDecision.SeekCover || woundedChase)
            {
                var coverClass = bot.Cover;
                var point = coverClass?.CoverPoint_MovingTo ?? coverClass?.CoverInUse;
                cover = point?.Position;
            }
            // Fork v21: a cover point in a doorway another carry bot holds (off with "Guard: keep doorways clear" off).
            var holder = cover.HasValue ? DoorwayClear.HolderOf(data, cover.Value) : null;
            if (holder != null)
            {
                fork.DoorHolder = holder;
            }
            var input = new SquadDecisionInput
            {
                Solo = SoloKind(solo),
                Squad = SquadKind(squad),
                Visible = visible,
                Radius = radius,
                DestinationKnown = lastKnown.HasValue && centre.HasValue,
                DestinationToPlayer = lastKnown.HasValue && centre.HasValue ? Vector3.Distance(lastKnown.Value, centre.Value) : 0f,
                CoverKnown = cover.HasValue && centre.HasValue,
                CoverToPlayer = cover.HasValue && centre.HasValue ? Vector3.Distance(cover.Value, centre.Value) : 0f,
                CoverToAnchor = cover.HasValue && held ? Vector3.Distance(cover.Value, anchor) : 0f,
                Held = held,
                BotToAnchor = held ? Vector3.Distance(botOwner.Position, anchor) : 0f,
                HoldRadius = ForkConfig.DefendHoldRadius?.Value ?? 8f,
                SinceKnown = sinceKnown,
                HealthShare = health.Share,
                WoundedBelow = health.WoundedBelow,
                Stance = health.Stance,
                CoverDoorHeld = holder != null,
            };
            var verdict = SquadDecisionRules.Judge(now, input, fork.CoverLatch, _squadSettings, DoorwayClear.On ? fork.DoorCoverLatch : null);
            switch (verdict.Solo)
            {
                case SoloOut.ToNone:
                    solo = ECombatDecision.None;
                    break;
                case SoloOut.ToStand:
                    solo = ECombatDecision.StandAndShoot;
                    break;
                case SoloOut.ToFreeze:
                    solo = ECombatDecision.Freeze;
                    break;
                case SoloOut.ToSeekCover:
                    solo = ECombatDecision.SeekCover;
                    break;
            }
            if (verdict.Squad == SquadOut.ToNone)
            {
                squad = ESquadDecision.None;
            }
            reason = verdict.Reason switch
            {
                SquadRuleReason.DefendHold => "defend: holding the spot",
                SquadRuleReason.ChaseBeyondRadius => $"beyond the fight radius ({radius:0} m)",
                SquadRuleReason.CoverBeyondRadius => "cover beyond the fight radius",
                SquadRuleReason.Wounded => SquadDecisionRules.WoundedText(health.Share),
                SquadRuleReason.CoverDoorway => SquadDecisionRules.DOORWAY_REASON,
                _ => reason,
            };
            if (verdict.Reason == SquadRuleReason.CoverDoorway)
            {
                DoorwayClear.LogRefused(botOwner, fork, fork.DoorHolder, now);
            }
        }

        /// <summary>SAIN's combat decisions by number, mapped by name to Core's mirror (HfSolo); built once.</summary>
        private static readonly HfSolo[] _soloKinds = BuildKinds<ECombatDecision, HfSolo>(HfSolo.Other);

        /// <summary>SAIN's squad decisions by number, mapped by name to Core's mirror (HfSquad); built once.</summary>
        private static readonly HfSquad[] _squadKinds = BuildKinds<ESquadDecision, HfSquad>(HfSquad.Other);

        /// <summary>True once a fault reading the enemy for the Passive rule was logged (the first only).</summary>
        private static bool _loggedPassiveFault;

        /// <summary>
        /// Builds the lookup from a SAIN decision's number to the Core enum value with the same name. A SAIN name Core lacks
        /// maps to <paramref name="other"/>, which the Passive rule keeps as it is (and silences with everything else when the
        /// enemy is out of bounds).
        /// </summary>
        /// <param name="other">The Core value for a name it does not know.</param>
        private static TCore[] BuildKinds<TSain, TCore>(TCore other) where TSain : struct, Enum where TCore : struct, Enum
        {
            var values = (TSain[])Enum.GetValues(typeof(TSain));
            var highest = 0;
            foreach (var value in values)
            {
                highest = Math.Max(highest, Convert.ToInt32(value));
            }
            var map = new TCore[highest + 1];
            for (var i = 0; i < map.Length; i++)
            {
                map[i] = other;
            }
            foreach (var value in values)
            {
                if (Enum.TryParse<TCore>(value.ToString(), out var mirrored))
                {
                    map[Convert.ToInt32(value)] = mirrored;
                }
            }
            return map;
        }

        /// <summary>Core's name for a SAIN combat decision (<see cref="HfSolo.Other"/> when it has none).</summary>
        private static HfSolo SoloKind(ECombatDecision decision)
        {
            var index = (int)decision;
            return index >= 0 && index < _soloKinds.Length ? _soloKinds[index] : HfSolo.Other;
        }

        /// <summary>Core's name for a SAIN squad decision (<see cref="HfSquad.Other"/> when it has none).</summary>
        private static HfSquad SquadKind(ESquadDecision decision)
        {
            var index = (int)decision;
            return index >= 0 && index < _squadKinds.Length ? _squadKinds[index] : HfSquad.Other;
        }

        /// <summary>
        /// Copies the BepInEx leash and stance values into the shared settings objects, sets the leash's
        /// range for <paramref name="stance"/>, and returns the leash settings.
        /// </summary>
        private static ChaseLeashSettings RefreshSettings(CarryStance stance)
        {
            if (ForkConfig.ChaseMinSeconds != null)
            {
                _leashSettings.ChaseMinSeconds = ForkConfig.ChaseMinSeconds.Value;
                _leashSettings.ChaseMaxSeconds = ForkConfig.ChaseMaxSeconds.Value;
                _leashSettings.ReturnRadius = ForkConfig.ReturnRadius.Value;
                _stanceSettings.AggressiveLeash = ForkConfig.AggressiveLeash.Value;
                _stanceSettings.PassiveRange = ForkConfig.PassiveRange.Value;
            }
            StanceRules.ApplyLeash(stance, _stanceSettings, _leashSettings);
            return _leashSettings;
        }
    }
}
