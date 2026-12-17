// DoorWatch.cs -- fork v20, measurement only: carry bots sharing a doorway or standing in one, build 21's baseline and measure.
//
// Called twice a second by PlayerDataMgr (RecordDoorways) while a raid is on, and by BrainMgr.OnRaidEnded (EndRaid), which ends the
// open runs. Does nothing, and forgets the open runs, while "Diagnostics: diagnostic log" is off. Changes nothing about how a bot behaves,
// and runs the same whether "Guard: keep doorways clear" is on or off, so the two can be compared.
// It takes the zone of each door near a carry bot (BotOwner.NearDoorData.CurrentDoorLinks(), the links MCS's door opener reads)
// from C2Sain/DoorZoneSource.cs, which since fork v21 makes them (by build 20's rules) for the doorway rules too.
// Archways with no door object are not covered. Zones are kept for the raid by door id. The rules are Core/DoorZones.cs.
//
// Writes to the BepInEx log (read by .for-claude-to-reference/tools/mcs_cohesion_stats.py and mcs_fork_log_summary.py), each
// when the run ends:
//   doorway: <bot> and <bot> in one doorway for <S> s (<layer>/<logic>; <layer>/<logic>)
//   doorway: <bot> stood in a doorway for <S> s (<layer>/<logic>, <post kind|no post>)
// and, for a fault, one error line "DoorWatch (door watch) failed: ..." at most every 30 s.

using System;
using System.Collections.Generic;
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
            if (DoorZoneSource.TryZone(link, out var key, out var zone) && !_zones.ContainsKey(key))
            {
                _zones[key] = zone;
            }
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
