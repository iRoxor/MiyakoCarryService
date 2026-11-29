// DoorZones.cs -- fork v20, measurement only: the area of a doorway, and the runs of carry bots sharing one or standing in it.
//
// Callers: C2Sain/DoorWatch.cs, twice a second while the diagnostic log is on, builds one DoorZone per door near a carry bot (from the
// game's door links) and hands DoorwayRuns every living carry bot's position; it writes a "doorway:" line for each run that ends
// (DoorwayRun.Text) and flushes the open runs at raid end. Nothing here changes how a bot behaves. Unity-free so the logic harness
// (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it. Reads and writes no files.
//
// Why (PLAN-BUILD-20.md H): the baseline for build 21 (PLAN-BUILD-21.md, doorway placement), which is judged against these runs.
// Archways with no door object are not covered. Read by .for-claude-to-reference/tools/mcs_cohesion_stats.py and
// mcs_fork_log_summary.py.

using System.Collections.Generic;
using System.Globalization;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>Where a point lies relative to a doorway.</summary>
    public enum DoorPart
    {
        /// <summary>Neither.</summary>
        Outside,
        /// <summary>In the opening: within THRESHOLD_DEPTH of it along the axis and within the opening (plus a margin) across.</summary>
        Threshold,
        /// <summary>Before or behind the opening: 1-3 m from it along the axis, a little wider across.</summary>
        Funnel,
    }

    /// <summary>One doorway: the middle of its opening at floor height, the horizontal axis through it and half its width.</summary>
    public readonly struct DoorZone
    {
        /// <summary>The middle of the opening, at the height of its two side points.</summary>
        public readonly V3 Centre;

        /// <summary>The X part of the horizontal unit vector through the opening, toward the room.</summary>
        public readonly float AxisX;

        /// <summary>The Z part of that vector.</summary>
        public readonly float AxisZ;

        /// <summary>Half the opening's width (m).</summary>
        public readonly float HalfWidth;

        /// <summary>Creates a zone; see <see cref="DoorZones.TryMake"/>.</summary>
        public DoorZone(V3 centre, float axisX, float axisZ, float halfWidth)
        {
            Centre = centre;
            AxisX = axisX;
            AxisZ = axisZ;
            HalfWidth = halfWidth;
        }
    }

    /// <summary>Builds door zones and says where a point lies in one. Pure functions; the sizes are PLAN-BUILD-20.md H1's.</summary>
    public static class DoorZones
    {
        /// <summary>The threshold reaches this far (m) from the opening on either side.</summary>
        public const float THRESHOLD_DEPTH = 1f;

        /// <summary>The threshold is this much (m) wider than the opening on each side.</summary>
        public const float THRESHOLD_MARGIN = 0.3f;

        /// <summary>The funnels reach from the threshold to this far (m) from the opening.</summary>
        public const float FUNNEL_DEPTH = 3f;

        /// <summary>The funnels are this much (m) wider than the opening on each side.</summary>
        public const float FUNNEL_MARGIN = 0.6f;

        /// <summary>
        /// A point counts only within this many metres above or below the opening's floor. Not in the plan: without it, a door's
        /// zone would take in bots on the floor above or below (storeys are about 3 m apart).
        /// </summary>
        public const float HEIGHT = 1.5f;

        /// <summary>A frame narrower than this (m) is no doorway (a degenerate pair of side points).</summary>
        public const float MIN_WIDTH = 0.3f;

        /// <summary>
        /// The zone of an opening from its two side points (its frame) and a direction into the room. The axis is the horizontal
        /// perpendicular of the frame, turned toward <paramref name="into"/> when that says anything. False for a frame
        /// narrower than MIN_WIDTH.
        /// </summary>
        /// <param name="sideA">One side of the frame.</param>
        /// <param name="sideB">The other side.</param>
        /// <param name="into">A direction into the room; only its horizontal part is used, and only to choose the side.</param>
        /// <param name="zone">The zone.</param>
        public static bool TryMake(V3 sideA, V3 sideB, V3 into, out DoorZone zone)
        {
            zone = default;
            var x = sideB.X - sideA.X;
            var z = sideB.Z - sideA.Z;
            var width = (float)System.Math.Sqrt(x * x + z * z);
            if (!(width >= MIN_WIDTH))
            {
                return false;
            }
            var axisX = -z / width;
            var axisZ = x / width;
            if (axisX * into.X + axisZ * into.Z < 0f)
            {
                axisX = -axisX;
                axisZ = -axisZ;
            }
            var centre = new V3((sideA.X + sideB.X) / 2f, (sideA.Y + sideB.Y) / 2f, (sideA.Z + sideB.Z) / 2f);
            zone = new DoorZone(centre, axisX, axisZ, width / 2f);
            return true;
        }

        /// <summary>
        /// Where a point (a bot's position, at its feet) lies: Threshold within THRESHOLD_DEPTH of the opening along the axis and
        /// HalfWidth + THRESHOLD_MARGIN across; Funnel beyond that to FUNNEL_DEPTH on either side and HalfWidth + FUNNEL_MARGIN
        /// across; otherwise, or more than HEIGHT above or below the floor, Outside. Every limit counts as inside.
        /// </summary>
        public static DoorPart Contains(DoorZone zone, V3 point)
        {
            if (!(System.Math.Abs(point.Y - zone.Centre.Y) <= HEIGHT))
            {
                return DoorPart.Outside;
            }
            var x = point.X - zone.Centre.X;
            var z = point.Z - zone.Centre.Z;
            var along = System.Math.Abs(x * zone.AxisX + z * zone.AxisZ);
            var across = System.Math.Abs(x * -zone.AxisZ + z * zone.AxisX);
            if (along <= THRESHOLD_DEPTH)
            {
                return across <= zone.HalfWidth + THRESHOLD_MARGIN ? DoorPart.Threshold : DoorPart.Outside;
            }
            return along <= FUNNEL_DEPTH && across <= zone.HalfWidth + FUNNEL_MARGIN ? DoorPart.Funnel : DoorPart.Outside;
        }
    }

    /// <summary>Tunables for <see cref="DoorwayRuns"/>; the plugin uses the defaults (PLAN-BUILD-20.md H3).</summary>
    public sealed class DoorwaySettings
    {
        /// <summary>Two or more bots in one zone for at least this long (s) make a shared-doorway run.</summary>
        public float SharedSeconds = 2f;

        /// <summary>One bot still in a threshold for at least this long (s) makes a stand.</summary>
        public float StandSeconds = 3f;

        /// <summary>A bot is still while it moves slower than this (m/s).</summary>
        public float StillSpeed = 0.3f;

        /// <summary>Samples farther apart than this (s) end every run (a pause, or the watch not running).</summary>
        public float MaxGap = 2f;
    }

    /// <summary>One living carry bot at one sample.</summary>
    public struct DoorwayBot
    {
        /// <summary>Its profile id.</summary>
        public string Id;

        /// <summary>Its log name.</summary>
        public string Name;

        /// <summary>Its position (at its feet).</summary>
        public V3 Position;

        /// <summary>What drives it now, "layer/logic".</summary>
        public string State;

        /// <summary>The kind of its guard or Defend post when the Guard layer drives it, or "no post".</summary>
        public string Post;
    }

    /// <summary>What kind of run ended.</summary>
    public enum DoorwayRunKind
    {
        /// <summary>Two or more bots in one zone.</summary>
        Shared,
        /// <summary>One bot standing still in a threshold.</summary>
        Stand,
    }

    /// <summary>A run that ended, long enough to log.</summary>
    public sealed class DoorwayRun
    {
        /// <summary>The kind.</summary>
        public DoorwayRunKind Kind;

        /// <summary>The bots' log names: every bot that was in the zone during a shared run, one for a stand.</summary>
        public readonly List<string> Names = new();

        /// <summary>Each bot's layer and logic as last seen in the zone, in the order of the names.</summary>
        public readonly List<string> States = new();

        /// <summary>For a stand, the bot's post kind as last seen, or "no post".</summary>
        public string Post;

        /// <summary>From the first sample of the run to the last (s).</summary>
        public float Seconds;

        /// <summary>
        /// The "doorway:" line's text (the words the log tools read; append, never reword):
        /// "doorway: A and B in one doorway for 4.5 s (layer/logic; layer/logic)" or
        /// "doorway: A stood in a doorway for 3.5 s (layer/logic, post kind|no post)".
        /// </summary>
        public string Text()
        {
            var seconds = Seconds.ToString("0.0", CultureInfo.InvariantCulture);
            return Kind == DoorwayRunKind.Shared
                ? "doorway: " + string.Join(" and ", Names) + " in one doorway for " + seconds + " s (" + string.Join("; ", States) + ")"
                : "doorway: " + string.Join(" and ", Names) + " stood in a doorway for " + seconds + " s (" + string.Join("; ", States) + ", " + Post + ")";
        }
    }

    /// <summary>
    /// Follows shared doorways and long stands across samples and reports each run when it ends: a shared run per zone while two or
    /// more bots are in it (threshold or funnel), a stand per bot while it is still in a threshold. One for the raid, held by
    /// C2Sain/DoorWatch.cs. Main thread only.
    /// </summary>
    public sealed class DoorwayRuns
    {
        /// <summary>Float tolerance (s) on the run lengths, so a run of samples 0.5 s apart reaches its threshold.</summary>
        private const float TOLERANCE = 0.001f;

        private sealed class Open
        {
            public float Start;
            public float Last;
            public readonly List<string> Ids = new();
            public readonly List<string> Names = new();
            public readonly List<string> States = new();
            public string Post;
        }

        private struct Seen
        {
            public float Time;
            public V3 Position;
            public bool InThreshold;
        }

        private readonly Dictionary<string, Open> _shared = new();
        private readonly Dictionary<string, Open> _stands = new();
        private readonly Dictionary<string, Seen> _last = new();
        private readonly List<string> _keys = new();
        private readonly List<DoorwayBot> _inside = new();
        private float _lastSample = float.NegativeInfinity;

        /// <summary>Takes one sample and adds every run that ended with it to <paramref name="ended"/>.</summary>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="bots">Every living carry bot.</param>
        /// <param name="zones">Every known doorway, by a stable key (the door's id).</param>
        /// <param name="settings">Tunables; read on every call.</param>
        /// <param name="ended">Receives the finished runs that are long enough.</param>
        public void Update(float now, IReadOnlyList<DoorwayBot> bots, IReadOnlyDictionary<string, DoorZone> zones, DoorwaySettings settings,
            List<DoorwayRun> ended)
        {
            if (now - _lastSample > settings.MaxGap)
            {
                Flush(settings, ended);
                _last.Clear();
            }
            _lastSample = now;

            foreach (var pair in zones)
            {
                _inside.Clear();
                for (var i = 0; i < bots.Count; i++)
                {
                    if (DoorZones.Contains(pair.Value, bots[i].Position) != DoorPart.Outside)
                    {
                        _inside.Add(bots[i]);
                    }
                }
                var open = _shared.TryGetValue(pair.Key, out var run);
                if (_inside.Count >= 2)
                {
                    if (!open)
                    {
                        run = new Open { Start = now };
                        _shared[pair.Key] = run;
                    }
                    run.Last = now;
                    foreach (var bot in _inside)
                    {
                        Note(run, bot);
                    }
                }
                else if (open)
                {
                    _shared.Remove(pair.Key);
                    Report(run, DoorwayRunKind.Shared, settings.SharedSeconds, ended);
                }
            }

            _keys.Clear();
            _keys.AddRange(_stands.Keys);
            for (var i = 0; i < bots.Count; i++)
            {
                var bot = bots[i];
                _keys.Remove(bot.Id);
                var inThreshold = InAnyThreshold(zones, bot.Position);
                var had = _last.TryGetValue(bot.Id, out var before);
                var still = had && before.InThreshold && inThreshold && now > before.Time
                    && V3.Distance(before.Position, bot.Position) < settings.StillSpeed * (now - before.Time);
                _last[bot.Id] = new Seen { Time = now, Position = bot.Position, InThreshold = inThreshold };
                if (still)
                {
                    if (!_stands.TryGetValue(bot.Id, out var stand))
                    {
                        stand = new Open { Start = before.Time };
                        _stands[bot.Id] = stand;
                    }
                    stand.Last = now;
                    Note(stand, bot);
                }
                else if (_stands.TryGetValue(bot.Id, out var stand))
                {
                    _stands.Remove(bot.Id);
                    Report(stand, DoorwayRunKind.Stand, settings.StandSeconds, ended);
                }
            }
            // A bot no longer sampled (dead, or gone) ends its stand.
            foreach (var id in _keys)
            {
                Report(_stands[id], DoorwayRunKind.Stand, settings.StandSeconds, ended);
                _stands.Remove(id);
                _last.Remove(id);
            }
        }

        /// <summary>Ends every open run (raid end), adding the long enough ones to <paramref name="ended"/>.</summary>
        public void Flush(DoorwaySettings settings, List<DoorwayRun> ended)
        {
            foreach (var run in _shared.Values)
            {
                Report(run, DoorwayRunKind.Shared, settings.SharedSeconds, ended);
            }
            foreach (var run in _stands.Values)
            {
                Report(run, DoorwayRunKind.Stand, settings.StandSeconds, ended);
            }
            _shared.Clear();
            _stands.Clear();
        }

        /// <summary>Forgets everything without reporting.</summary>
        public void Clear()
        {
            _shared.Clear();
            _stands.Clear();
            _last.Clear();
            _lastSample = float.NegativeInfinity;
        }

        /// <summary>True when the point is in the threshold of any zone.</summary>
        private static bool InAnyThreshold(IReadOnlyDictionary<string, DoorZone> zones, V3 point)
        {
            foreach (var pair in zones)
            {
                if (DoorZones.Contains(pair.Value, point) == DoorPart.Threshold)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Adds a bot to a run, or updates what it is doing and its post.</summary>
        private static void Note(Open run, DoorwayBot bot)
        {
            var index = run.Ids.IndexOf(bot.Id);
            if (index < 0)
            {
                run.Ids.Add(bot.Id);
                run.Names.Add(bot.Name);
                run.States.Add(bot.State);
            }
            else
            {
                run.Names[index] = bot.Name;
                run.States[index] = bot.State;
            }
            run.Post = bot.Post;
        }

        /// <summary>Adds a finished run to the list when it lasted at least <paramref name="minimum"/> seconds.</summary>
        private static void Report(Open run, DoorwayRunKind kind, float minimum, List<DoorwayRun> ended)
        {
            var seconds = run.Last - run.Start;
            if (seconds < minimum - TOLERANCE)
            {
                return;
            }
            var done = new DoorwayRun { Kind = kind, Seconds = seconds, Post = run.Post };
            done.Names.AddRange(run.Names);
            done.States.AddRange(run.States);
            ended.Add(done);
        }
    }
}
