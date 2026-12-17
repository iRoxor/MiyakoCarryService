// SquadCombat.cs -- fork v19: the Unity side of a squad's shared target (the plan's A), its flank turn, the "spread:" lines and the
// SAIN target hook.
//
// Owner: one SquadCombat per player squad, held by TeamModes' squad entry and dropped with it at raid end. Callers: TeamModes.Pump
// ticks it (outside SAIN's own code, because it hands sightings to SAIN, which adds enemy records); TeamModes.MarkHostile records
// attacks in it and ContactReports (through TeamModes.ReportContact) the player's marks; TeamModes.GetGuardPost asks where a guard
// plan should face; EngageTactics reads the target and holds the flank turn; SainSelectEnemyPatch asks ForcedEnemy, ten times a
// second per carry bot. The rules are in Core/SquadFocus.cs and Core/FlankTurn.cs. Since fork v22 a bot holding a Go To or Hold
// Position area gets the target only within its fight radius of the area's anchor (not the player), and once every bot holds an
// area the choice ranks enemies by distance to the nearest anchor (Core/AreaHold.cs). Main thread only.
//
// Log lines with "Diagnostics: diagnostic log" on (read by .for-claude-to-reference/tools/mcs_cohesion_stats.py and mcs_fork_log_summary.py):
//   focus: squad target <enemy> (<reason>), <N> m from you; was <enemy|none>
//   focus: squad target none (<reason>); was <enemy>
//   focus: the old target <enemy> died        (fork v20, just before the "focus:" line of the change that replaced it)
//   spread: squad of <player>: <N> enemy(ies) fought, target <enemy|none> | <bot>: <d> m (<radius <r> m|no radius>), enemy
//     <enemy|none>, <on target|knows target|target unknown|no target>, <fighting|not fighting>, layer <layer>, decision
//     <combat>/<squad>/<self> | ...
// "spread:" is written every 5 s while the squad's mode is Combat; "fought" counts the different enemies that a bot with a SAIN
// combat or squad decision (and not under the C2 layer) has as its SAIN enemy. The radius is the bot's fight radius now.
// Reads and writes no files.

using System;
using System.Collections.Generic;
using System.Text;
using Comfort.Common;
using EFT;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Mgrs;
using MiyakoCarryService.Client.Misc;
using MiyakoCarryService.Client.Utils;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>One squad's shared target and flank turn; see the file header.</summary>
    internal sealed class SquadCombat
    {
        /// <summary>One enemy as gathered from the bots' SAIN records for one choice.</summary>
        private sealed class Gathered
        {
            public Player Enemy;
            public Vector3 Position;
            public float PositionAge = float.PositiveInfinity;
            public float SeenAge = float.PositiveInfinity;
        }

        /// <summary>Seconds between two choices of one squad's target (the plan's A1).</summary>
        private const float CHOICE_INTERVAL = 0.5f;

        /// <summary>The tunables of the shared target; the plugin's defaults, never changed. Shared by every squad.</summary>
        internal static readonly FocusSettings Settings = new();

        /// <summary>Scratch lists for one choice; main thread only, cleared after use.</summary>
        private static readonly Dictionary<string, Gathered> _gathered = new();
        private static readonly List<FocusCandidate> _candidates = new();
        private static readonly List<V3> _anchors = new();

        private static McsMgr McsMgr => field ??= MgrAccessor.Get<McsMgr>();

        /// <summary>When each enemy last attacked this squad; filled by TeamModes.MarkHostile.</summary>
        public readonly AttackLog Attacks = new();

        /// <summary>The squad's target choice.</summary>
        public readonly SquadFocus Focus = new();

        /// <summary>Whose turn it is to flank (EngageTactics).</summary>
        public readonly FlankTurn Flank = new();

        private readonly FacingTracker _facing = new();
        private readonly RateGate _spread = new();
        private readonly Dictionary<string, string> _names = new();
        private float _nextFocus;
        private bool _hasPlayerReport;
        private float _playerReportTime;
        private string _playerReportEnemy;
        private Player _target;
        private Vector3 _targetPosition;

        /// <summary>The "Combat: fight as one" setting; on before the settings are bound.</summary>
        public static bool FocusOn => ForkConfig.SquadFocus?.Value ?? true;

        /// <summary>The squad's target, or null (also null while the setting is off).</summary>
        public string TargetId => Focus.TargetId;

        /// <summary>The last known position of the target, when there is one.</summary>
        public bool TryGetTargetPosition(out Vector3 position)
        {
            position = _targetPosition;
            return Focus.TargetId != null;
        }

        /// <summary>Records the player's contact report (not a heard sound); <paramref name="enemyId"/> is null when it marked a spot only.</summary>
        public void NoteReport(string enemyId, float now)
        {
            _hasPlayerReport = true;
            _playerReportTime = now;
            _playerReportEnemy = enemyId;
        }

        /// <summary>
        /// Where a guard plan should face the target, and the plan key's version for it, per FacingRules.FaceTarget (in combat, with a
        /// target, no player contact report newer than 20 s). Side effect: updates the facing tracker.
        /// </summary>
        /// <param name="inCombat">The squad's mode is Combat.</param>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="position">The place to face.</param>
        /// <param name="version">Grows each time the place to face changes.</param>
        public bool TryGetFacing(bool inCombat, float now, out Vector3 position, out int version)
        {
            position = default;
            version = 0;
            if (!FacingRules.FaceTarget(inCombat, Focus.TargetId != null, _hasPlayerReport, now - _playerReportTime, Settings))
            {
                return false;
            }
            version = _facing.Update(Focus.TargetId, ToV3(_targetPosition), Settings.FacingMove);
            position = new Vector3(_facing.Anchor.X, _facing.Anchor.Y, _facing.Anchor.Z);
            return true;
        }

        /// <summary>
        /// One tick: chooses the target when due (every CHOICE_INTERVAL s) and, when it changes, hands every bot a squadmate
        /// sighting of it and writes the "focus:" line; then writes the "spread:" line when due in a fight. With the setting off the
        /// target is dropped without a line. Side effects: adds SAIN enemy records and known places, writes the log.
        /// </summary>
        /// <param name="player">The squad's player.</param>
        /// <param name="members">The squad's living carry bots.</param>
        /// <param name="inCombat">The squad's mode is Combat.</param>
        /// <param name="now">Game time in seconds.</param>
        public void Tick(Player player, List<BotOwner> members, bool inCombat, float now)
        {
            if (!FocusOn)
            {
                Focus.Reset();
                _target = null;
            }
            else if (now >= _nextFocus)
            {
                _nextFocus = now + CHOICE_INTERVAL;
                ChooseTarget(player, members, now);
            }

            if (inCombat && ForkConfig.DebugLog?.Value == true && _spread.Try(now, Settings.SpreadInterval))
            {
                LogSpread(player, members);
            }
        }

        /// <summary>
        /// The enemy SAIN should be pointed at instead of its own pick, or null to keep SAIN's pick (SquadHookRules). Never ticks
        /// anything: it runs inside SAIN's decision loop. Side effects: none.
        /// </summary>
        /// <param name="bot">SAIN's component for the bot.</param>
        /// <param name="pick">SAIN's own pick, or null.</param>
        public static Enemy ForcedEnemy(BotComponent bot, Enemy pick)
        {
            var botOwner = bot?.BotOwner;
            if (botOwner == null || !botOwner.IsMcsBotPlayer || !FocusOn)
            {
                return null;
            }
            var data = botOwner.GetMcsBotPlayerData();
            var lead = data?.McsAILeadPlayer;
            var player = data?.LeadPlayer;
            if (player == null || !TeamModes.TryGetSquad(lead, botOwner, out var combat, out var defend, out var defending))
            {
                return null;
            }

            var botId = botOwner.ProfileId;
            var stance = EngageTactics.CurrentStance(data.Fork);
            var wanted = SquadHookRules.Wanted(true, stance, defend.RoleOf(botId, defending), combat.TargetId, defend.CallerTargetOf(botId));
            var pickId = pick?.EnemyProfileId;
            if (wanted == null || wanted == pickId)
            {
                return null;
            }

            var target = bot.EnemyController?.GetEnemy(wanted, true);
            var known = target != null && target.EnemyKnown ? target.LastKnownPosition : null;
            if (!known.HasValue)
            {
                return null;
            }
            var keep = false;
            if (pick != null)
            {
                // Fork v20: also what the bot knows of the pick (never where it really is), for a close enemy it cannot see now.
                var pickKnown = pick.LastKnownPosition;
                keep = SquadHookRules.KeepSainPick(bot.Decision?.DogFightDecision?.DogFightActive == true, pick.IsVisible,
                    Vector3.Distance(botOwner.Position, pick.EnemyPosition),
                    pickKnown.HasValue ? Vector3.Distance(botOwner.Position, pickKnown.Value) : float.PositiveInfinity,
                    pick.TimeSinceLastKnownUpdated, combat.Attacks.SinceHitThisBot(botId, pickId, Time.time), Settings);
            }
            // Fork v22: the fight radius measures from the anchor of the area a bot holds, if any, not the player.
            var centre = AreaRules.Centre(data.Fork.Area, ToV3(player.Position));
            return SquadHookRules.ShouldOverride(wanted, pickId, true, Vector3.Distance(known.Value, new Vector3(centre.X, centre.Y, centre.Z)),
                EngageTactics.FightRadius(stance), keep, Settings) ? target : null;
        }

        /// <summary>
        /// Gathers the enemies the bots' SAIN records know, classifies them (Core/SquadFocus.cs), asks the target choice and handles
        /// a change.
        /// </summary>
        private void ChooseTarget(Player player, List<BotOwner> members, float now)
        {
            _gathered.Clear();
            _candidates.Clear();
            foreach (var member in members)
            {
                var enemies = SainBridge.GetSain(member)?.EnemyController?.Enemies;
                if (enemies == null)
                {
                    continue;
                }
                foreach (var enemy in enemies.Values)
                {
                    if (enemy == null || !enemy.EnemyKnown || !IsTargetable(enemy.EnemyPlayer, player))
                    {
                        continue;
                    }
                    var known = enemy.LastKnownPosition;
                    if (!known.HasValue)
                    {
                        continue;
                    }
                    var id = enemy.EnemyProfileId;
                    if (!_gathered.TryGetValue(id, out var gathered))
                    {
                        gathered = new Gathered { Enemy = enemy.EnemyPlayer };
                        _gathered[id] = gathered;
                    }
                    var age = enemy.TimeSinceLastKnownUpdated;
                    if (age < gathered.PositionAge)
                    {
                        gathered.PositionAge = age;
                        gathered.Position = known.Value;
                    }
                    var seen = enemy.IsVisible ? 0f : enemy.Seen ? enemy.TimeSinceSeen : float.PositiveInfinity;
                    gathered.SeenAge = Mathf.Min(gathered.SeenAge, seen);
                }
            }

            // Fork v22: enemies are ranked by distance to the player while any bot follows them; once every bot holds an area, by
            // distance to the nearest area's anchor (AreaRules.TargetDistance).
            var anyFollowing = false;
            _anchors.Clear();
            foreach (var member in members)
            {
                var area = member.GetMcsBotPlayerData()?.Fork.Area;
                if (area == null)
                {
                    anyFollowing = true;
                }
                else
                {
                    _anchors.Add(area.Anchor);
                }
            }
            foreach (var pair in _gathered)
            {
                var gathered = pair.Value;
                var sinceReport = _hasPlayerReport && _playerReportEnemy == pair.Key ? now - _playerReportTime : float.PositiveInfinity;
                _candidates.Add(new FocusCandidate
                {
                    Id = pair.Key,
                    Class = SquadFocusRules.Classify(Attacks.SinceShotAtYou(pair.Key, now), sinceReport, Attacks.SinceHitBot(pair.Key, now), gathered.SeenAge, Settings),
                    Distance = AreaRules.TargetDistance(ToV3(gathered.Position), ToV3(player.Position), anyFollowing, _anchors),
                    Alive = IsAlive(gathered.Enemy),
                });
            }

            var targetAlive = Focus.TargetId == null || IsTargetAlive(Focus.TargetId);
            var change = Focus.Update(now, _candidates, targetAlive, Settings);
            if (Focus.TargetId != null && _gathered.TryGetValue(Focus.TargetId, out var current))
            {
                _target = current.Enemy;
                _targetPosition = current.Position;
            }
            if (change.Changed)
            {
                if (change.Target != null && _target != null)
                {
                    _names[change.Target] = _target.Profile?.Nickname;
                    ShareWithSquad(members, _target, _targetPosition);
                }
                LogChange(change);
            }
            _gathered.Clear();
            _candidates.Clear();
        }

        /// <summary>Hands every bot a squadmate sighting of the new target at its last known position (the plan's A2).</summary>
        private static void ShareWithSquad(List<BotOwner> members, Player enemy, Vector3 position)
        {
            foreach (var member in members)
            {
                var bot = SainBridge.GetSain(member);
                if (bot != null)
                {
                    SainBridge.ShareSighting(bot, enemy, position);
                }
            }
        }

        /// <summary>
        /// Writes the "focus:" line for a change, with the diagnostic log on; before it, since fork v20, "focus: the old target
        /// <enemy> died" when the change follows a death (for a change to no target the reason already says so).
        /// </summary>
        private void LogChange(FocusChange change)
        {
            if (ForkConfig.DebugLog?.Value != true)
            {
                return;
            }
            if (change.PreviousDied && change.Target != null)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] focus: the old target {NameOf(change.Previous)} died");
            }
            var reason = SquadFocusRules.ReasonText(change.Reason);
            McsLogger.LogInfo(change.Target != null
                ? $"[{ForkLog.Tag}] focus: squad target {NameOf(change.Target)} ({reason}), {change.Distance:0} m from you; was {NameOf(change.Previous)}"
                : $"[{ForkLog.Tag}] focus: squad target none ({reason}); was {NameOf(change.Previous)}");
        }

        /// <summary>Writes the "spread:" line (see the file header).</summary>
        private void LogSpread(Player player, List<BotOwner> members)
        {
            var fought = new HashSet<string>();
            var entries = new StringBuilder();
            foreach (var member in members)
            {
                var data = member.GetMcsBotPlayerData();
                var sain = SainBridge.GetSain(member);
                var enemy = sain?.GoalEnemy;
                var enemyId = enemy?.EnemyProfileId;
                var decision = sain?.Decision;
                var fighting = enemyId != null && data?.Fork.C2Active != true && decision != null
                    && (decision.CurrentCombatDecision != ECombatDecision.None || decision.CurrentSquadDecision != ESquadDecision.None);
                if (fighting)
                {
                    fought.Add(enemyId);
                }
                var target = Focus.TargetId;
                var relation = target == null ? "no target"
                    : enemyId == target ? "on target"
                    : sain?.EnemyController?.GetEnemy(target, true)?.EnemyKnown == true ? "knows target" : "target unknown";
                var layer = member.Brain?.BaseBrain != null ? member.Brain.ActiveLayerName() : "-";
                var radius = data != null ? EngageTactics.FightRadius(EngageTactics.CurrentStance(data.Fork)) : float.PositiveInfinity;
                entries.Append(" | ").Append(ForkLog.BotName(member)).Append(": ")
                    .Append(Mathf.RoundToInt(Vector3.Distance(member.Position, player.Position))).Append(" m (")
                    .Append(float.IsPositiveInfinity(radius) ? "no radius" : "radius " + Mathf.RoundToInt(radius) + " m").Append("), enemy ")
                    .Append(enemy != null ? enemy.EnemyName : "none").Append(", ").Append(relation).Append(", ")
                    .Append(fighting ? "fighting" : "not fighting").Append(", layer ").Append(layer).Append(", decision ")
                    .Append(data?.Fork.FinalDecision ?? "-");
            }
            McsLogger.LogInfo($"[{ForkLog.Tag}] spread: squad of {player.Profile?.Nickname}: {fought.Count} enemy(ies) fought, target {NameOf(Focus.TargetId)}{entries}");
        }

        /// <summary>An enemy's nickname for a log line, from the targets seen so far; "none" for null.</summary>
        private string NameOf(string enemyId)
        {
            if (enemyId == null)
            {
                return "none";
            }
            if (_names.TryGetValue(enemyId, out var name) && name != null)
            {
                return name;
            }
            return Singleton<GameWorld>.Instance?.GetAlivePlayerByProfileID(enemyId)?.Profile?.Nickname ?? enemyId;
        }

        /// <summary>True for a player the squad may fight: not null, not a carry bot or the player, and not one MCS never fights.</summary>
        internal static bool IsTargetable(Player enemy, Player leadPlayer)
        {
            return enemy != null && enemy != leadPlayer && !McsMgr.IsMcsBotPlayer(enemy.ProfileId) && !Tools.IsForbiddenEnemy(enemy);
        }

        /// <summary>True while a player is alive.</summary>
        private static bool IsAlive(Player player)
        {
            return player?.HealthController?.IsAlive == true;
        }

        /// <summary>True unless the target is known to be dead: no longer among the living players.</summary>
        private static bool IsTargetAlive(string profileId)
        {
            var world = Singleton<GameWorld>.Instance;
            return world == null || world.GetAlivePlayerByProfileID(profileId) != null;
        }

        /// <summary>Unity vector to the core's vector.</summary>
        private static V3 ToV3(Vector3 v) => new(v.x, v.y, v.z);
    }
}
