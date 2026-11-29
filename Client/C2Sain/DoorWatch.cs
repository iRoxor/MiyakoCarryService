// DoorWatch.cs -- fork v20, measurement only: carry bots sharing a doorway or standing in one, the baseline for build 21.
//
// Called twice a second by PlayerDataMgr (RecordDoorways) while a raid is on, and by BrainMgr.OnRaidEnded (EndRaid), which ends the
// open runs. Does nothing, and forgets the open runs, while "Debug: diagnostic log" is off. Changes nothing about how a bot behaves.
// It builds a zone for each door near a carry bot (BotOwner.NearDoorData.CurrentDoorLinks(), the links MCS's door opener reads),
// from the link's closed-door side points (NavMeshDoorLink.Close1 and Close2_Normal), or, when those make no frame, from the door's
// collider bounds and transform; the swing direction (MidOpen - MidClose) names the room side, which the measurement does not use.
// Archways with no door object are not covered. Zones are kept for the raid by door id. The rules are Core/DoorZones.cs.
//
// Writes to the BepInEx log (read by .for-claude-to-reference/tools/mcs_cohesion_stats.py and mcs_fork_log_summary.py), each
// when the run ends:
//   doorway: <bot> and <bot> in one doorway for <S> s (<layer>/<logic>; <layer>/<logic>)
//   doorway: <bot> stood in a doorway for <S> s (<layer>/<logic>, <post kind|no post>)
// and, for a fault, one error line "DoorWatch (door watch) failed: ..." at most every 30 s.

using System;
using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.C2Sain.Layers;
using MiyakoCarryService.Client.Datas;
using MiyakoCarryService.Client.Utils;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>The Unity side of the doorway measurement; see the file header. Main thread only.</summary>
    internal static class DoorWatch
    {
        /// <summary>Seconds between samples (PLAN-BUILD-20.md H2: twice a second).</summary>
        public const float SAMPLE_INTERVAL = 0.5f;

        /// <summary>Seconds between two error lines from this watch, so a fault cannot flood the log.</summary>
        private const float ERROR_LOG_INTERVAL = 30f;

        private static readonly Dictionary<string, DoorZone> _zones = new();
        private static readonly HashSet<string> _unusable = new();
        private static readonly DoorwayRuns _runs = new();
        private static readonly DoorwaySettings _settings = new();
        private static readonly List<DoorwayBot> _bots = new();
        private static readonly List<DoorwayRun> _ended = new();
        private static float _nextErrorLog;

        /// <summary>Takes one sample of the living carry bots and writes the runs that ended. Never throws.</summary>
        /// <param name="datas">Every carry bot's MCS data.</param>
        public static void Tick(List<McsBotPlayerData> datas)
        {
            try
            {
                if (ForkConfig.DebugLog?.Value != true)
                {
                    _runs.Clear();
                    return;
                }
                _bots.Clear();
                foreach (var data in datas)
                {
                    var bot = data?.BotOwner;
                    var player = data?.Player;
                    if (bot == null || player?.HealthController?.IsAlive != true)
                    {
                        continue;
                    }
                    var links = bot.NearDoorData?.CurrentDoorLinks();
                    if (links != null)
                    {
                        foreach (var link in links)
                        {
                            AddZone(link);
                        }
                    }
                    var hasBrain = bot.Brain?.BaseBrain != null;
                    var layer = hasBrain ? bot.Brain.ActiveLayerName() : "-";
                    var logic = hasBrain ? bot.Brain.GetActiveNodeReason() : "-";
                    var fork = data.Fork;
                    var post = layer == nameof(McsGuardLayer) && fork.HasGuardSpot && !string.IsNullOrEmpty(fork.GuardPostKind) ? fork.GuardPostKind : "no post";
                    _bots.Add(new DoorwayBot
                    {
                        Id = bot.ProfileId,
                        Name = ForkLog.BotName(player),
                        Position = FollowWatch.ToV3(bot.Position),
                        State = layer + "/" + logic,
                        Post = post,
                    });
                }
                _ended.Clear();
                _runs.Update(Time.time, _bots, _zones, _settings, _ended);
                Write();
            }
            catch (Exception e)
            {
                LogFault(e);
            }
        }

        /// <summary>Ends the open runs, writing the long enough ones, and forgets the doors. Called at raid end, before the raid clock stops.</summary>
        public static void EndRaid()
        {
            try
            {
                if (ForkConfig.DebugLog?.Value == true)
                {
                    _ended.Clear();
                    _runs.Flush(_settings, _ended);
                    Write();
                }
            }
            catch (Exception e)
            {
                LogFault(e);
            }
            finally
            {
                _runs.Clear();
                _zones.Clear();
                _unusable.Clear();
                _bots.Clear();
                _ended.Clear();
            }
        }

        /// <summary>Writes the "doorway:" line of each run in _ended.</summary>
        private static void Write()
        {
            foreach (var run in _ended)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] {run.Text()}");
            }
            _ended.Clear();
        }

        /// <summary>Adds the zone of a door link's door once; a link without a door object is not covered.</summary>
        private static void AddZone(NavMeshDoorLink link)
        {
            if (link == null)
            {
                return;
            }
            var door = link.Door;
            if (door == null)
            {
                return;
            }
            var key = string.IsNullOrEmpty(door.Id) ? "link " + link.Id : door.Id;
            if (_zones.ContainsKey(key) || _unusable.Contains(key))
            {
                return;
            }
            var into = FollowWatch.ToV3(link.MidOpen - link.MidClose);
            if (DoorZones.TryMake(FollowWatch.ToV3(link.Close1), FollowWatch.ToV3(link.Close2_Normal), into, out var zone)
                || TryFromCollider(door, into, out zone))
            {
                _zones[key] = zone;
                return;
            }
            _unusable.Add(key);
        }

        /// <summary>
        /// A zone from the door's collider bounds and transform: the frame runs along the door's own horizontal axis that lies along
        /// the longer horizontal side of the collider's box, as wide as that side, at the bottom of the box.
        /// </summary>
        private static bool TryFromCollider(Door door, V3 into, out DoorZone zone)
        {
            zone = default;
            var collider = door.Collider;
            if (collider == null)
            {
                return false;
            }
            var bounds = collider.bounds;
            var longer = bounds.size.x >= bounds.size.z ? Vector3.right : Vector3.forward;
            var right = Flat(door.transform.right);
            var forward = Flat(door.transform.forward);
            var frame = Mathf.Abs(Vector3.Dot(right, longer)) >= Mathf.Abs(Vector3.Dot(forward, longer)) ? right : forward;
            if (frame == Vector3.zero)
            {
                frame = longer;
            }
            var half = Mathf.Max(bounds.size.x, bounds.size.z) / 2f;
            var centre = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            return DoorZones.TryMake(FollowWatch.ToV3(centre - frame * half), FollowWatch.ToV3(centre + frame * half), into, out zone);
        }

        /// <summary>A direction's horizontal unit vector, or zero.</summary>
        private static Vector3 Flat(Vector3 direction)
        {
            direction.y = 0f;
            return direction.normalized;
        }

        /// <summary>Logs a fault, at most once every 30 s.</summary>
        private static void LogFault(Exception e)
        {
            if (Time.time >= _nextErrorLog)
            {
                _nextErrorLog = Time.time + ERROR_LOG_INTERVAL;
                McsLogger.LogError($"[{ForkLog.Tag}] DoorWatch (door watch) failed: {e}");
            }
        }
    }
}
