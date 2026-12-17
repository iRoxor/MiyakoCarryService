// DoorwayClear.cs -- fork v21: the Unity side of keeping doorways clear: the 2 s stand in a threshold, the in-fight cover rule's
// view of the other bots, and the two lines.
//
// Callers: PlayerDataMgr.RecordDoorways calls Tick twice a second while a raid is on (the stand of each carry bot, into
// BotForkState.DoorStand); McsGuardLayer and McsBrainLayer take a due stand and, in McsBrainLayer, ask InZone before a bot stops;
// DecisionPolicy asks HolderOf for the cover rule and writes the refusal line (LogRefused); TeamModes asks On and reports faults.
// Everything here is off while "Guard: keep doorways clear" is off. The rules are Core/DoorClear.cs and Core/DoorZones.cs.
//
// Writes, while "Diagnostics: diagnostic log" is on, to the BepInEx log (read by .for-claude-to-reference/tools/mcs_cohesion_stats.py and
// mcs_fork_log_summary.py):
//   doorway: <bot> moved out of a doorway (follow spot|post)
//   cover: <bot> refused cover in a doorway <other> holds        (at most once per bot every 10 s)
// and, with the log on or off, one error line "<what> failed: ..." at most every 30 s for a fault, after which the caller keeps
// build 20's behaviour. Reads and writes no files.

using System;
using System.Collections.Generic;
using EFT;
using MiyakoCarryService.Client.Bots.Brain.Layers;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.C2Sain.Layers;
using MiyakoCarryService.Client.Datas;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Mgrs;
using MiyakoCarryService.Client.Utils;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>Keeping doorways clear in the game; see the file header. Main thread only.</summary>
    internal static class DoorwayClear
    {
        /// <summary>Seconds between two error lines from the doorway rules, so a fault cannot flood the log.</summary>
        private const float ERROR_LOG_INTERVAL = 30f;

        /// <summary>The doorway rules' tunables, the defaults; read by the layers too.</summary>
        public static readonly DoorPlanSettings Settings = new();

        // Scratch lists of the zones around a point and of the other bots' points: filled and read within one call.
        private static readonly List<DoorZone> _zones = new();
        private static readonly HashSet<string> _seen = new();
        private static readonly List<V3> _held = new();
        private static readonly List<BotOwner> _holders = new();
        private static float _nextErrorLog;

        private static McsMgr McsMgr => field ??= MgrAccessor.Get<McsMgr>();

        /// <summary>True while "Guard: keep doorways clear" is on (the default).</summary>
        public static bool On => ForkConfig.KeepDoorsClear?.Value != false;

        /// <summary>
        /// One sample, twice a second: updates each carry bot's stand in a doorway (Core/DoorClear.cs). A bot counts while the Guard
        /// layer or the C2 layer drives it (the C2 layer not while recalling it or keeping it in formation); one on a command of its
        /// own (C2Gate.C2TaskIntents) or at its long-angle post is exempt. Writes BotForkState.DoorStand. Never throws.
        /// </summary>
        /// <param name="datas">Every carry bot's MCS data.</param>
        public static void Tick(List<McsBotPlayerData> datas)
        {
            try
            {
                var on = On;
                var now = Time.time;
                foreach (var data in datas)
                {
                    var fork = data?.Fork;
                    if (fork == null)
                    {
                        continue;
                    }
                    var bot = data.BotOwner;
                    var brain = bot?.Brain;
                    if (!on || bot == null || brain?.BaseBrain == null || data.Player?.HealthController?.IsAlive != true)
                    {
                        fork.DoorStand.Reset();
                        continue;
                    }
                    var layer = brain.ActiveLayerName();
                    var guard = layer == nameof(McsGuardLayer);
                    // The C2 layer's follow takes a stand only outside a recall and out of formation (McsBrainLayer.TryLeaveDoorway),
                    // so those are exempt there; the Guard layer holds its posts whatever the formation setting.
                    var exempt = (!guard && (layer != nameof(McsBrainLayer) || fork.BreakOff.Active || data.HasIntent(Intents.ShouldKeepFormation)))
                        || data.HasAnyIntent(C2Gate.C2TaskIntents)
                        || (guard && AtLongAngle(fork, bot.Position));
                    var position = bot.Position;
                    fork.DoorStand.Update(now, FollowWatch.ToV3(position), !exempt && InThreshold(data, position), exempt, Settings);
                }
            }
            catch (Exception e)
            {
                Fault("the doorway stand watch (DoorZones)", e);
            }
        }

        /// <summary>
        /// Whether a bot stands in a door zone (threshold or funnel) now: in one of the zones around the player, or of a door near the
        /// bot. False with the rules off or after a fault.
        /// </summary>
        /// <param name="data">The carry bot.</param>
        public static bool InZone(McsBotPlayerData data)
        {
            var bot = data?.BotOwner;
            return bot != null && On && Part(data, bot.Position) != DoorPart.Outside;
        }

        /// <summary>
        /// The in-fight cover rule: the name of another living carry bot of the squad that stands in, or is moving into, a door zone
        /// holding the cover point; null when none does, the rules are off or reading failed. A bot's destinations are its SAIN
        /// mover's (while SAIN moves it), the cover point it is moving to and the game mover's target.
        /// </summary>
        /// <param name="data">The deciding bot.</param>
        /// <param name="cover">SAIN's cover point for it.</param>
        public static string HolderOf(McsBotPlayerData data, Vector3 cover)
        {
            if (!On || data?.LeadPlayer == null || data.BotOwner == null)
            {
                return null;
            }
            try
            {
                CollectZones(data, cover);
                if (_zones.Count == 0)
                {
                    return null;
                }
                _held.Clear();
                _holders.Clear();
                foreach (var member in McsMgr.GetAllAliveMcsSquadMembersByMcsLeadId(data.LeadPlayer.ProfileId))
                {
                    var other = member?.AIData?.BotOwner;
                    if (other == null || other.ProfileId == data.BotOwner.ProfileId)
                    {
                        continue;
                    }
                    Hold(other, other.Position);
                    var sain = SainBridge.GetSain(other);
                    if (sain != null && sain.SAINLayersActive && sain.Mover != null && sain.Mover.Moving && sain.Mover.ActivePath != null)
                    {
                        Hold(other, sain.Mover.ActivePath.Destination);
                    }
                    var movingTo = sain?.Cover?.CoverPoint_MovingTo;
                    if (movingTo != null)
                    {
                        Hold(other, movingTo.Position);
                    }
                    var target = other.Mover != null && other.Mover.IsMoving ? other.Mover.TargetPoint : null;
                    if (target.HasValue)
                    {
                        Hold(other, target.Value);
                    }
                }
                var holder = DoorZones.Holder(_zones, FollowWatch.ToV3(cover), _held);
                return holder >= 0 ? ForkLog.BotName(_holders[holder]) : null;
            }
            catch (Exception e)
            {
                Fault("the doorway cover rule (DoorZones)", e);
                return null;
            }
        }

        /// <summary>Writes the "doorway: X moved out of a doorway (...)" line with the diagnostic log on.</summary>
        public static void LogMovedOut(McsBotPlayerData data, DoorMove how)
        {
            if (ForkConfig.DebugLog?.Value == true)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] {DoorClearRules.MovedOutText(ForkLog.BotName(data.Player), how)}");
            }
        }

        /// <summary>Writes the "cover: X refused cover in a doorway Y holds" line with the diagnostic log on, at most once per bot every 10 s.</summary>
        /// <param name="botOwner">The refused bot.</param>
        /// <param name="fork">Its fork state (the line's limit).</param>
        /// <param name="holder">The name of the bot holding the doorway.</param>
        /// <param name="now">Game time in seconds.</param>
        public static void LogRefused(BotOwner botOwner, BotForkState fork, string holder, float now)
        {
            if (ForkConfig.DebugLog?.Value == true && holder != null && fork.DoorRefusals.Due(now))
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] {DoorClearRules.RefusedText(ForkLog.BotName(botOwner), holder)}");
            }
        }

        /// <summary>Writes one error line for a fault in the doorway rules, at most one every 30 s. Never throws.</summary>
        /// <param name="what">What was running, for the line.</param>
        /// <param name="e">The exception.</param>
        public static void Fault(string what, Exception e)
        {
            try
            {
                if (Time.time >= _nextErrorLog)
                {
                    _nextErrorLog = Time.time + ERROR_LOG_INTERVAL;
                    McsLogger.LogError($"[{ForkLog.Tag}] {what} failed: {e}");
                }
            }
            catch (Exception)
            {
                // Logging itself failed; there is nothing left to report to.
            }
        }

        /// <summary>True when a point lies in the threshold of a door zone around the player or near the bot.</summary>
        private static bool InThreshold(McsBotPlayerData data, Vector3 point)
        {
            return Part(data, point) == DoorPart.Threshold;
        }

        /// <summary>
        /// Where a point lies among the zones around the player (TeamModes.DoorsOf) and of the doors near it: Threshold before
        /// Funnel before Outside.
        /// </summary>
        private static DoorPart Part(McsBotPlayerData data, Vector3 point)
        {
            try
            {
                var at = FollowWatch.ToV3(point);
                var result = DoorPart.Outside;
                CollectZones(data, point);
                foreach (var zone in _zones)
                {
                    var part = DoorZones.Contains(zone, at);
                    if (part == DoorPart.Threshold)
                    {
                        return part;
                    }
                    result = part == DoorPart.Funnel ? part : result;
                }
                return result;
            }
            catch (Exception e)
            {
                Fault("the doorway test (DoorZones)", e);
                return DoorPart.Outside;
            }
        }

        /// <summary>Fills _zones with the squad's zones around the player and the zones of the doors around a point.</summary>
        private static void CollectZones(McsBotPlayerData data, Vector3 point)
        {
            _zones.Clear();
            _seen.Clear();
            var squad = TeamModes.DoorsOf(data.McsAILeadPlayer);
            for (var i = 0; squad != null && i < squad.Count; i++)
            {
                _zones.Add(squad[i].Zone);
            }
            DoorZoneSource.AddAround(data.BotOwner, point, DoorZoneSource.POINT_VOXELS, _seen, _zones);
        }

        /// <summary>Records one point another bot holds, with the bot.</summary>
        private static void Hold(BotOwner bot, Vector3 point)
        {
            _held.Add(FollowWatch.ToV3(point));
            _holders.Add(bot);
        }

        /// <summary>True while a bot stands at its long-angle post.</summary>
        private static bool AtLongAngle(BotForkState fork, Vector3 position)
        {
            return fork.HasGuardSpot && fork.GuardPostTag == PostTag.LongAngle
                && (fork.Arrival.Arrived || (position - fork.GuardSpot).sqrMagnitude <= 1.25f * 1.25f);
        }
    }
}
