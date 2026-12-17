// NearMissWatch.cs -- fork v20: what a bullet passing near the squad does, and the "near miss:" line (the rules are Core/NearMiss.cs).
//
// Caller: Patches/Bots/PlayHitEffectPatch.cs, once for every hit point of every bullet fired by anyone outside the squads, on the
// host. Reads the bullet's origins and hit point, the shooter's position and game goal enemy, the carry bots' groups' enemy lists,
// and every living carry bot's and squad player's position. A shot whose root started more than 5 m from its shooter is skipped (an
// explosion's fragments); otherwise the path runs from where this flight began to the hit point.
// For a carry bot the path passes within 2.5 m of, whoever the shooter aims at (what MCS meant to do, and never did):
// LastShotAtTime (the bot counts as shot at: its squad goes into combat, Reactive releases, a flank stops) and a little
// suppression. For each squad with such a bot, at most once per shooter every 0.5 s: the shooter is added to the group of one of
// those bots that does not count it as an enemy yet, but only when it aims at the squad and the fork may fight it (never the BTR
// gunner, Zryachiy or his guards, so no room is made for them), and MCS's call to the squad (CalcGoalEnemy: SAIN bots get a
// squadmate sighting) is made when it aims at the squad or is an enemy already. So a stray round never makes an enemy, which matters
// in Scav raids.
// The shooter is marked hostile (TeamModes.MarkHostile: the new Passive may answer it, it counts as shooting at you in the squad's
// target choice, and a mark on the player releases Reactive) only when its goal enemy is that squad's player or one of its carry
// bots: for a bot, ShotNearBot; for the player, ShotNearPlayer.
//
// Writes, only while "Diagnostics: diagnostic log" is on, at most one line per shooter every 10 s (read by
// .for-claude-to-reference/tools/mcs_cohesion_stats.py and mcs_fork_log_summary.py; append words, never reword):
//   near miss: <enemy> -> <bot|you>, <d> m from its path (aiming at <you|name|nobody>)
// naming the person the path passed closest to. Holds the one NearMissLog and the one NearMissCalls; BrainMgr.OnRaidEnded calls
// Clear(). Reads and writes no files.

using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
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
        private static readonly NearMissLog _log = new();

        /// <summary>When each squad last added or was called to each shooter (the 0.5 s limit, Core/NearMiss.cs).</summary>
        private static readonly NearMissCalls _enemyCalls = new();

        /// <summary>The squads whose carry bots the current bullet passed near; cleared for each bullet.</summary>
        private static readonly List<SquadNear> _squads = new();

        private static McsMgr McsMgr => field ??= MgrAccessor.Get<McsMgr>();

        /// <summary>The person a bullet's path passed closest to, for the log line.</summary>
        private struct Nearest
        {
            public bool Found;
            public float Metres;
            public Player Bot;
            public McsAILeadPlayer Lead;
        }

        /// <summary>One squad the current bullet passed a carry bot of, as the enemy rule reads it.</summary>
        private struct SquadNear
        {
            public McsAILeadPlayer Lead;

            /// <summary>The group of one of those bots that does not count the shooter as an enemy; null when each one counts it.</summary>
            public BotsGroup Lacking;

            /// <summary>The group of one of those bots counts the shooter as an enemy.</summary>
            public bool Counts;
        }

        /// <summary>
        /// Applies the near-miss rule to one bullet (see the file header). Side effects: marks carry bots shot at, adds the shooter
        /// to a squad's group and calls the squad to it, marks it hostile, and writes the log line.
        /// </summary>
        /// <param name="shooter">Who fired it; not a squad member.</param>
        /// <param name="shot">The bullet at its hit point.</param>
        public static void Handle(IPlayer shooter, Shot shot)
        {
            _squads.Clear();
            if (!NearMiss.TryPathStart(FollowWatch.ToV3(shot.MasterOrigin), FollowWatch.ToV3(shot.StartPosition),
                    FollowWatch.ToV3(shooter.Position), out var path))
            {
                return;
            }
            var hit = FollowWatch.ToV3(shot.HitPoint);
            var now = Time.time;
            var aimId = AimOf(shooter);
            var nearest = new Nearest { Metres = float.PositiveInfinity };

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

                var group = mcsBotPlayer.BotsGroup;
                var mcsLeadPlayer = McsMgr.GetMcsLeadPlayerByMcsBotPlayerId(mcsBotPlayer.ProfileId);
                var mcsAILeadPlayer = mcsLeadPlayer != null ? McsMgr.GetMcsAILeadPlayerByMcsLeadPlayerId(mcsLeadPlayer.ProfileId) : null;
                if (group != null && mcsAILeadPlayer != null)
                {
                    NoteSquad(mcsAILeadPlayer, group, shooter);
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

            EngageShooter(shooter, aimId, now);

            if (nearest.Found && ForkConfig.DebugLog?.Value == true && _log.Due(shooter.ProfileId, now))
            {
                var target = nearest.Bot != null ? ForkLog.BotName(nearest.Bot) : "you";
                McsLogger.LogInfo($"[{ForkLog.Tag}] near miss: {shooter.Profile?.Nickname} -> {target}, {nearest.Metres:0.0} m from its path "
                    + $"(aiming at {DescribeAim(nearest.Lead, aimId)})");
            }
        }

        /// <summary>Forgets the rate limits. Called at raid end.</summary>
        public static void Clear()
        {
            _log.Clear();
            _enemyCalls.Clear();
            _squads.Clear();
        }

        /// <summary>Records that the current bullet passed a bot of this squad, and whether that bot's group counts the shooter.</summary>
        /// <param name="lead">The bot's squad.</param>
        /// <param name="group">The bot's group; its enemy list is read (BotsGroup.IsEnemy changes nothing).</param>
        /// <param name="shooter">Who fired.</param>
        private static void NoteSquad(McsAILeadPlayer lead, BotsGroup group, IPlayer shooter)
        {
            var index = 0;
            while (index < _squads.Count && _squads[index].Lead != lead)
            {
                index++;
            }
            if (index == _squads.Count)
            {
                _squads.Add(new SquadNear { Lead = lead });
            }
            var squad = _squads[index];
            if (group.IsEnemy(shooter))
            {
                squad.Counts = true;
            }
            else if (squad.Lacking == null)
            {
                squad.Lacking = group;
            }
            _squads[index] = squad;
        }

        /// <summary>
        /// For each squad with a bot the current bullet passed (fork v20 addendum I1, I4 and I8, Core/NearMiss.cs Respond): adds
        /// the shooter to one of those bots' groups that lacks it, when the shooter aims at the squad and is not one the fork never
        /// fights (AddEnemyPatch hands it, and its group, on to every squad group), and calls the squad to it (CalcGoalEnemy) when it
        /// aims at the squad or is an enemy already; both at most once per squad and shooter every 0.5 s. Otherwise changes nothing:
        /// no enemy is added, and none is evicted to make room. Clears the squad list.
        /// </summary>
        /// <param name="shooter">Who fired.</param>
        /// <param name="aimId">The shooter's goal enemy's profile id, or null.</param>
        /// <param name="now">Game time in seconds.</param>
        private static void EngageShooter(IPlayer shooter, string aimId, float now)
        {
            foreach (var squad in _squads)
            {
                var response = NearMiss.Respond(AimsAt(squad.Lead, aimId), squad.Lacking != null, squad.Counts, Tools.IsForbiddenEnemy(shooter));
                if (!response.Any || !_enemyCalls.Due(squad.Lead.McsLeadPlayer?.ProfileId, shooter.ProfileId, now))
                {
                    continue;
                }
                if (response.Add && Tools.TryMakeRoomForEnemy(squad.Lacking))
                {
                    squad.Lacking.AddEnemy(shooter, EBotEnemyCause.callForHelp1);
                }
                if (response.Call && shooter is Player shooterPlayer)
                {
                    squad.Lead.CalcGoalEnemy(shooterPlayer);
                }
            }
            _squads.Clear();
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
