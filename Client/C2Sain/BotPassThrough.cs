// BotPassThrough.cs -- fork v21: the carry bots of one player pass through each other ("Movement: carry bots pass through each
// other", on by default).
//
// Callers: McsMgr.AddMcsSquadMember (a bot joins a squad: Join), PlayerDataMgr.RecordDoorways (twice a second: Tick) and
// BrainMgr.OnRaidEnded (Clear). Turns the physics collision off between the character colliders of every pair of living carry bots
// following one player, on every pass, and while the setting is off turns back on the pairs it turned off itself. The pairs are
// Core/PassThrough.cs.
//
// Why: MCS turns collision off only between each carry bot and the player (McsMgr.IngoreMcsBotPlayerCollision). The game turns it
// off between bots only as each spawns, against the bots already listed (EFT.BotOwner.ExcludeCollisions from PreActivate; a spawn
// is listed some time after its PreActivate, so bots spawned together can miss each other), and Unity forgets an ignored pair when a
// collider is switched off and on again. The pass re-applies it, so either gap closes within half a second. A pair the game's own
// record already ignores (PhysicsExtensions.GetIgnoreCollision) is never turned back on. Reads and writes no files; a fault is
// logged at most every 30 s as "... the collision ignore (BotPassThrough) failed: ...".

using System;
using System.Collections.Generic;
using EFT;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Datas;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>Carry bots passing through each other; see the file header. Main thread only.</summary>
    internal static class BotPassThrough
    {
        /// <summary>The pairs, for the whole raid.</summary>
        private static readonly PassThroughPairs _pairs = new();

        /// <summary>The pairs whose collision this class turned off while the game's record did not already have it off.</summary>
        private static readonly HashSet<(string, string)> _turnedOff = new();

        /// <summary>The living carry bots seen this raid, by profile id, to find a pair's players again.</summary>
        private static readonly Dictionary<string, Player> _players = new();

        private static readonly Dictionary<string, List<string>> _byLead = new();
        private static readonly List<IReadOnlyList<string>> _squads = new();
        private static readonly List<(string, string)> _ensure = new();
        private static readonly List<(string, string)> _restore = new();

        /// <summary>True while "Movement: carry bots pass through each other" is on (the default).</summary>
        private static bool On => ForkConfig.BotPassThrough?.Value != false;

        /// <summary>One pass over every carry bot, grouped by the player it follows. Never throws.</summary>
        /// <param name="datas">Every carry bot's MCS data.</param>
        public static void Tick(List<McsBotPlayerData> datas)
        {
            try
            {
                _byLead.Clear();
                foreach (var data in datas)
                {
                    var player = data?.Player;
                    var lead = data?.LeadPlayer?.ProfileId;
                    if (lead == null || player?.HealthController?.IsAlive != true)
                    {
                        continue;
                    }
                    Add(lead, player);
                }
                Apply();
            }
            catch (Exception e)
            {
                DoorwayClear.Fault("the collision ignore (BotPassThrough)", e);
            }
        }

        /// <summary>A bot has joined a squad: pairs the squad's living bots at once, without waiting for the next pass. Never throws.</summary>
        /// <param name="leadId">The player's profile id.</param>
        /// <param name="squad">The squad's carry bots.</param>
        public static void Join(string leadId, IEnumerable<Player> squad)
        {
            try
            {
                if (!On)
                {
                    return;
                }
                _byLead.Clear();
                foreach (var player in squad)
                {
                    if (player?.HealthController?.IsAlive == true)
                    {
                        Add(leadId, player);
                    }
                }
                Apply();
            }
            catch (Exception e)
            {
                DoorwayClear.Fault("the collision ignore (BotPassThrough)", e);
            }
        }

        /// <summary>Forgets every pair and bot. Called at raid end.</summary>
        public static void Clear()
        {
            _pairs.Clear();
            _turnedOff.Clear();
            _players.Clear();
            _byLead.Clear();
        }

        /// <summary>Notes a living bot under its lead.</summary>
        private static void Add(string leadId, Player player)
        {
            _players[player.ProfileId] = player;
            if (!_byLead.TryGetValue(leadId, out var ids))
            {
                ids = new List<string>();
                _byLead[leadId] = ids;
            }
            ids.Add(player.ProfileId);
        }

        /// <summary>Applies the pairs of the squads in _byLead (or restores them while the setting is off).</summary>
        private static void Apply()
        {
            _squads.Clear();
            foreach (var ids in _byLead.Values)
            {
                _squads.Add(ids);
            }
            _pairs.Update(_squads, On, _ensure, _restore);
            foreach (var pair in _ensure)
            {
                if (TryColliders(pair, out var a, out var b))
                {
                    if (!PhysicsExtensions.GetIgnoreCollision(a, b))
                    {
                        _turnedOff.Add(pair);
                    }
                    PhysicsExtensions.IgnoreCollision(a, b, true);
                }
            }
            foreach (var pair in _restore)
            {
                if (_turnedOff.Remove(pair) && TryColliders(pair, out var a, out var b))
                {
                    PhysicsExtensions.IgnoreCollision(a, b, false);
                }
            }
        }

        /// <summary>The character colliders of a pair of bots; false when either bot or collider is gone.</summary>
        private static bool TryColliders((string, string) pair, out Collider a, out Collider b)
        {
            a = null;
            b = null;
            if (!_players.TryGetValue(pair.Item1, out var first) || !_players.TryGetValue(pair.Item2, out var second)
                || first == null || second == null)
            {
                return false;
            }
            a = first.CharacterController?.GetCollider();
            b = second.CharacterController?.GetCollider();
            return a != null && b != null;
        }
    }
}
