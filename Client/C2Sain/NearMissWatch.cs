// NearMissWatch.cs -- fork v20: what a bullet passing near the squad does, and the "near miss:" line (the rules are Core/NearMiss.cs).
//
// Caller: Patches/Bots/PlayHitEffectPatch.cs, once for every hit point of every bullet fired by anyone outside the squads, on the
// host. Reads the shooter's position, fire port and game goal enemy, and every living carry bot's and squad player's position.
// For a carry bot the path passes within 2.5 m of, whoever the shooter aims at (what MCS meant to do, and never did):
// LastShotAtTime (the bot counts as shot at: its squad goes into combat, Reactive releases, a flank stops), a little suppression,
// the shooter added to the bot's group, and MCS's call to the squad (CalcGoalEnemy: SAIN bots get a squadmate sighting). The
// shooter is marked hostile (TeamModes.MarkHostile: new Passive may answer it, and it counts as shooting at you in the squad's
// target choice) only when its goal enemy is that squad's player or one of its carry bots: for a bot, ShotNearBot; for the
// player, ShotNearPlayer.
//
// Writes, only while "Debug: diagnostic log" is on, at most one line per shooter every 10 s (read by
// .for-claude-to-reference/tools/mcs_cohesion_stats.py and mcs_fork_log_summary.py; append words, never reword):
//   near miss: <enemy> -> <bot|you>, <d> m from its path (aiming at <you|name|nobody>)
// naming the person the path passed closest to. Holds the one NearMissLog; BrainMgr.OnRaidEnded calls Clear(). Reads and writes no
// files.

using System.Collections.Generic;
using Comfort.Common;
using EFT;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Mgrs;
using MiyakoCarryService.Client.Misc;
using MiyakoCarryService.Client.Utils;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>The Unity side of the near-miss rule; see the file header. Main thread only.</summary>
    internal static class NearMissWatch
    {
        /// <summary>A fire port farther than this (m) from its owner is taken to be stale and not used.</summary>
        private const float FIRE_PORT_MAX_OFFSET = 3f;

        private static readonly NearMissLog _log = new();

        /// <summary>The squads a near miss of the current bullet must call to its shooter; cleared after each bullet.</summary>
        private static readonly List<McsAILeadPlayer> _calls = new();

        private static McsMgr McsMgr => field ??= MgrAccessor.Get<McsMgr>();

        /// <summary>The person a bullet's path passed closest to, for the log line.</summary>
        private struct Nearest
        {
            public bool Found;
            public float Metres;
            public Player Bot;
            public McsAILeadPlayer Lead;
        }

        /// <summary>
        /// Applies the near-miss rule to one bullet (see the file header). Side effects: marks carry bots shot at, adds the shooter
        /// to their groups, calls the squads to it, marks it hostile, and writes the log line.
        /// </summary>
        /// <param name="shooter">Who fired it; not a squad member.</param>
        /// <param name="hitPoint">Where it hit.</param>
        public static void Handle(IPlayer shooter, Vector3 hitPoint)
        {
            var from = FireFrom(shooter);
            var path = FollowWatch.ToV3(from);
            var hit = FollowWatch.ToV3(hitPoint);
            var now = Time.time;
            var aimId = AimOf(shooter);
            var nearest = new Nearest { Metres = float.PositiveInfinity };
            _calls.Clear();

            foreach (var mcsBotPlayer in McsMgr.GetAllAliveMcsBotPlayer())
            {
                var metres = NearMiss.PathDistance(path, hit, FollowWatch.ToV3(mcsBotPlayer.Position));
                if (!NearMiss.IsNear(metres))
                {
                    continue;
                }
                var botOwner = mcsBotPlayer.AIData?.BotOwner;
                var mcsBotPlayerData = botOwner?.GetMcsBotPlayerData();
                if (metres < nearest.Metres)
                {
                    nearest = new Nearest { Found = true, Metres = metres, Bot = mcsBotPlayer, Lead = mcsBotPlayerData?.McsAILeadPlayer };
                }
                if (mcsBotPlayerData != null)
                {
                    mcsBotPlayerData.LastShotAtTime = now;
                    mcsBotPlayerData.AddSuppressionFromNearMiss();
                    if (AimsAt(mcsBotPlayerData.McsAILeadPlayer, aimId))
                    {
                        MarkHostile(mcsBotPlayerData.McsAILeadPlayer, shooter, HostileCause.ShotNearBot);
                    }
                }

                if (!Tools.TryMakeRoomForEnemy(mcsBotPlayer.BotsGroup))
                {
                    continue;
                }
                mcsBotPlayer.BotsGroup.AddEnemy(shooter, EBotEnemyCause.callForHelp1);
                var mcsLeadPlayer = McsMgr.GetMcsLeadPlayerByMcsBotPlayerId(mcsBotPlayer.ProfileId);
                var mcsAILeadPlayer = mcsLeadPlayer != null ? McsMgr.GetMcsAILeadPlayerByMcsLeadPlayerId(mcsLeadPlayer.ProfileId) : null;
                if (mcsAILeadPlayer != null && !_calls.Contains(mcsAILeadPlayer))
                {
                    _calls.Add(mcsAILeadPlayer);
                }
            }

            foreach (var mcsAILeadPlayer in McsMgr.GetAllMcsAILeadPlayer())
            {
                var leadPlayer = mcsAILeadPlayer?.McsLeadPlayer;
                if (leadPlayer == null || leadPlayer.HealthController?.IsAlive != true)
                {
                    continue;
                }
                var metres = NearMiss.PathDistance(path, hit, FollowWatch.ToV3(leadPlayer.Position));
                if (!NearMiss.IsNear(metres))
                {
                    continue;
                }
                if (metres < nearest.Metres)
                {
                    nearest = new Nearest { Found = true, Metres = metres, Lead = mcsAILeadPlayer };
                }
                if (AimsAt(mcsAILeadPlayer, aimId))
                {
                    MarkHostile(mcsAILeadPlayer, shooter, HostileCause.ShotNearPlayer);
                }
            }

            if (_calls.Count > 0 && shooter is Player shooterPlayer)
            {
                // MCS's call: once per squad for this bullet (upstream made the same call once per bot near it).
                foreach (var mcsAILeadPlayer in _calls)
                {
                    mcsAILeadPlayer.CalcGoalEnemy(shooterPlayer);
                }
            }
            _calls.Clear();

            if (nearest.Found && ForkConfig.DebugLog?.Value == true && _log.Due(shooter.ProfileId, now))
            {
                var target = nearest.Bot != null ? ForkLog.BotName(nearest.Bot) : "you";
                McsLogger.LogInfo($"[{ForkLog.Tag}] near miss: {shooter.Profile?.Nickname} -> {target}, {nearest.Metres:0.0} m from its path "
                    + $"(aiming at {DescribeAim(nearest.Lead, aimId)})");
            }
        }

        /// <summary>Forgets the log's rate limit. Called at raid end.</summary>
        public static void Clear()
        {
            _log.Clear();
            _calls.Clear();
        }

        /// <summary>
        /// Where a bullet is taken to have been fired from: the shooter's weapon's fire port when one can be read and it lies near
        /// them, else their position + 1.4 m (Core/NearMiss.SHOOTER_HEIGHT). A shot is judged when it hits, so a long shot's start
        /// is where the shooter's weapon is by then.
        /// </summary>
        private static Vector3 FireFrom(IPlayer shooter)
        {
            var position = shooter.Position;
            try
            {
                var port = shooter.PlayerBones?.Fireport;
                if (port != null && port.Original != null)
                {
                    var at = port.position;
                    if ((at - position).sqrMagnitude <= FIRE_PORT_MAX_OFFSET * FIRE_PORT_MAX_OFFSET)
                    {
                        return at;
                    }
                }
            }
            catch (System.Exception)
            {
                // A weapon being swapped or destroyed; the position serves.
            }
            return position + Vector3.up * NearMiss.SHOOTER_HEIGHT;
        }

        /// <summary>The profile id of the shooter's game goal enemy, or null (a human shooter, or a bot with none).</summary>
        private static string AimOf(IPlayer shooter)
        {
            return shooter.AIData?.BotOwner?.Memory?.GoalEnemy?.Person?.ProfileId;
        }

        /// <summary>True when the aimed-at id is the squad's player or one of its carry bots (Core/NearMiss.AimsAtSquad).</summary>
        private static bool AimsAt(McsAILeadPlayer lead, string aimId)
        {
            var player = lead?.McsLeadPlayer;
            if (player == null || aimId == null)
            {
                return false;
            }
            var bots = new HashSet<string>();
            foreach (var member in McsMgr.GetAllMcsSquadMembersByMcsLeadId(player.ProfileId))
            {
                bots.Add(member.ProfileId);
            }
            return NearMiss.AimsAtSquad(aimId, player.ProfileId, bots);
        }

        /// <summary>"you" for the squad's player, a carry bot's log name, another player's nickname, or "nobody".</summary>
        private static string DescribeAim(McsAILeadPlayer lead, string aimId)
        {
            if (aimId == null)
            {
                return "nobody";
            }
            if (lead?.McsLeadPlayer != null && lead.McsLeadPlayer.ProfileId == aimId)
            {
                return "you";
            }
            var aimed = Singleton<GameWorld>.Instance?.GetAlivePlayerByProfileID(aimId);
            return aimed != null ? ForkLog.BotName(aimed) : aimId;
        }

        /// <summary>
        /// Fork v18: marks the shooter hostile to the squad (TeamModes.MarkHostile), unless it is one the fork never fights (the BTR
        /// gunner, Zryachiy and his guards). Never throws into the caller: a fault is dropped.
        /// </summary>
        /// <param name="lead">The squad's lead object; null marks nothing.</param>
        /// <param name="shooter">Whoever fired the bullet.</param>
        /// <param name="cause">ShotNearBot or ShotNearPlayer.</param>
        private static void MarkHostile(McsAILeadPlayer lead, IPlayer shooter, HostileCause cause)
        {
            try
            {
                if (lead != null && shooter != null && !Tools.IsForbiddenEnemy(shooter))
                {
                    TeamModes.MarkHostile(lead, shooter.ProfileId, shooter.Profile?.Nickname, cause);
                }
            }
            catch (System.Exception)
            {
                // The hit effect belongs to the game; a failure to note an attacker must not break it.
            }
        }
    }
}
