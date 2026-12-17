// FriendlyLineGate.cs -- fork v20: no carry bot fires through the player or another carry bot (the geometry is Core/FriendlyLine.cs).
//
// Callers: Patches/SainShootGatePatch.cs, on both of SAIN's firing methods, after the new Passive's hold-fire test, for every carry
// bot in every stance, each time SAIN tries to fire. Reads the bot's fire port from SAIN, the aim point (the enemy's ribcage bone, or
// its position + 1.2 m; a manual shot's own target) and the feet and head bone of every other living squad member: the player and each
// carry bot following the same player. When one of them is within 0.45 m of the line from the fire port to the aim point carried 2 m
// past it, the shot is refused and any burst in progress stopped (BotOwner.ShootData.EndShoot). A fault lets SAIN's shot happen (a
// bot that can never fire would be worse) and is logged once.
//
// Writes, only while "Diagnostics: diagnostic log" is on, at most one line per bot every 2 s (read by
// .for-claude-to-reference/tools/mcs_cohesion_stats.py and mcs_fork_log_summary.py; append words, never reword):
//   friendly fire: <bot> held fire, <name|you> in the line <d> m out (<layer>, <decision>)
// Holds the one FriendlyFireLog; BrainMgr.OnRaidEnded calls Clear(). MCS's own fight logic for bots without SAIN keeps the game's
// own friendly-fire check (McsBotBaseLogic), unchanged. Reads and writes no files.

using System;
using System.Collections.Generic;
using EFT;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Mgrs;
using MiyakoCarryService.Client.Utils;
using SAIN.Components;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>The fork's line-of-fire check; see the file header. Main thread only.</summary>
    internal static class FriendlyLineGate
    {
        /// <summary>The aim point's height above an enemy's position when it has no readable ribcage bone (m).</summary>
        private const float CHEST_HEIGHT = 1.2f;

        /// <summary>A head's height above the feet when the head bone cannot be read (m): standing.</summary>
        private const float HEAD_HEIGHT = 1.6f;

        private static readonly FriendlyFireLog _log = new();

        /// <summary>Scratch lists for one check: the squad members' bodies and, at the same index, the members.</summary>
        private static readonly List<BodySegment> _bodies = new();
        private static readonly List<Player> _owners = new();

        private static bool _loggedError;

        private static McsMgr McsMgr => field ??= MgrAccessor.Get<McsMgr>();

        /// <summary>
        /// Whether a carry bot's aimed shot at an enemy must be refused; see the file header. Side effects when it must: releases the
        /// trigger and writes the log line.
        /// </summary>
        /// <param name="bot">SAIN's component for the shooting bot.</param>
        /// <param name="botOwner">The shooting carry bot.</param>
        /// <param name="enemy">The enemy SAIN aims at.</param>
        public static bool BlocksAimedShot(BotComponent bot, BotOwner botOwner, Enemy enemy)
        {
            try
            {
                var player = enemy?.EnemyPlayer;
                Vector3 aim;
                if (!(player != null && TryBone(player.PlayerBones?.Ribcage, out aim)))
                {
                    aim = (player != null ? player.Position : enemy.EnemyPosition) + Vector3.up * CHEST_HEIGHT;
                }
                return Check(bot, botOwner, aim);
            }
            catch (Exception e)
            {
                LogOnce(e);
                return false;
            }
        }

        /// <summary>As <see cref="BlocksAimedShot"/>, for a manual or suppressive shot at a point.</summary>
        /// <param name="bot">SAIN's component for the shooting bot.</param>
        /// <param name="botOwner">The shooting carry bot.</param>
        /// <param name="target">The point SAIN shoots at.</param>
        public static bool BlocksManualShot(BotComponent bot, BotOwner botOwner, Vector3 target)
        {
            try
            {
                return Check(bot, botOwner, target);
            }
            catch (Exception e)
            {
                LogOnce(e);
                return false;
            }
        }

        /// <summary>Forgets the log's rate limit. Called at raid end.</summary>
        public static void Clear()
        {
            _log.Clear();
            _bodies.Clear();
            _owners.Clear();
        }

        /// <summary>The check for one shot toward an aim point.</summary>
        private static bool Check(BotComponent bot, BotOwner botOwner, Vector3 aim)
        {
            var data = botOwner.GetMcsBotPlayerData();
            var lead = data?.LeadPlayer;
            if (lead == null)
            {
                return false;
            }
            _bodies.Clear();
            _owners.Clear();
            AddBody(lead);
            foreach (var member in McsMgr.GetAllAliveMcsSquadMembersByMcsLeadId(lead.ProfileId))
            {
                if (member.ProfileId != botOwner.ProfileId)
                {
                    AddBody(member);
                }
            }
            if (_bodies.Count == 0)
            {
                return false;
            }
            var muzzle = bot.Transform.WeaponData.FirePort;
            var index = FriendlyLine.Blocked(FollowWatch.ToV3(muzzle), FollowWatch.ToV3(aim), _bodies, FriendlyLine.FRIENDLY_CLEARANCE,
                FriendlyLine.EXTEND_METRES, out var along);
            if (index < 0)
            {
                return false;
            }
            var blocking = _owners[index];
            _bodies.Clear();
            _owners.Clear();
            botOwner.ShootData?.EndShoot();
            if (ForkConfig.DebugLog?.Value == true && _log.Due(botOwner.ProfileId, Time.time))
            {
                var layer = botOwner.Brain?.BaseBrain != null ? botOwner.Brain.ActiveLayerName() : "-";
                var name = blocking == lead ? "you" : ForkLog.BotName(blocking);
                McsLogger.LogInfo($"[{ForkLog.Tag}] friendly fire: {ForkLog.BotName(botOwner)} held fire, {name} in the line {along:0.0} m out "
                    + $"({layer}, {data.Fork.FinalDecision})");
            }
            return true;
        }

        /// <summary>Adds a living squad member's body to the scratch lists.</summary>
        private static void AddBody(Player member)
        {
            if (member == null || member.HealthController?.IsAlive != true)
            {
                return;
            }
            var feet = member.Position;
            if (!TryBone(member.PlayerBones?.Head, out var head))
            {
                head = feet + Vector3.up * HEAD_HEIGHT;
            }
            _bodies.Add(FriendlyLine.Body(FollowWatch.ToV3(feet), FollowWatch.ToV3(head)));
            _owners.Add(member);
        }

        /// <summary>A bone's position, when its transform is there.</summary>
        private static bool TryBone(BifacialTransform bone, out Vector3 position)
        {
            if (bone != null && bone.Original != null)
            {
                position = bone.position;
                return true;
            }
            position = default;
            return false;
        }

        /// <summary>Logs the first exception of the check.</summary>
        private static void LogOnce(Exception e)
        {
            if (!_loggedError)
            {
                _loggedError = true;
                McsLogger.LogError($"[{ForkLog.Tag}] FriendlyLineGate (FriendlyLine) failed: {e}");
            }
        }
    }
}
