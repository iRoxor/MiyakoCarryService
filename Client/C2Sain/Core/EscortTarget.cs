// EscortTarget.cs -- fork v23: where an escort walks to. The escort menus hand the order the raw position of a game object (an
// exfil, a transit, a switch, a stationary weapon, a quest zone, an airdrop): often in the air, inside a wall, or beyond the navmesh.
// Up to build 22 the walk paths to that point and gives up after five failed paths in a row (about 1.25 s) with "Can't get there."
// This file holds the rules (PLAN-BUILD-23.md) that make the destination walkable once, at the order, and the fallbacks the walk
// tries before it gives up:
//   Resolve (A1, A2, A4): the destination, one point, from a start (the player's walkable ground, or the bot's when the player is off
//     the navmesh: PickStart). The rules, in the order they are tried, spend at most ESCORT_QUERY_CAP path queries together per order
//     and bot:
//       1. as given: a complete navmesh path from the start to the raw point ends within 2 m of it: the path's end is the destination;
//       2. the floor below: the floor cast down from 0.5 m above the raw point (4 m), then the navmesh point within 1 m of the floor
//          hit and no more than 0.5 m below it, taken when a complete path leads to it;
//       3. nearby ground: navmesh samples within 1.5 m at the raw point, then at 8 points on rings of 2, 4, 8 and 12 m around it, each
//          sampled at the raw point's height and, when a floor was found in 2 and lies elsewhere, again at that floor's height (a raw
//          point in the air, or high in a wall, has ground only at the floor's height). Only a candidate with a complete path counts, and none more than
//          12 m from the raw point seen from above. A candidate within 1.5 m of that floor's height beats any on another floor, then the
//          nearest to the raw point (seen from above) wins, so a ring is tested best first and its first complete path is its winner.
//          The first ring that yields a same-floor candidate ends the search. A ring that yields only another floor's candidate does
//          not: the nearest of those is kept and used only when no same-floor ground is found within 12 m (the plan's "same floor beats
//          another floor even when nearer" read as holding across rings; the plan's "first ring that yields a qualifying candidate"
//          taken literally would stop at the other floor);
//       4. nothing within 12 m, or the cap reached with no candidate: refused. With the cap reached the best candidate so far is used.
//   FallbackStarts and EscortOrderState.BeginReResolve (B1, B2): the starts the walk tries after the player's position 2 s ahead
//     fails, in order (the player's own position, then the bot's), and the one retry of Resolve from where the bot stands before the
//     walk gives up; BtrGround (B3): ground within 2 m, then 4 m, of a BTR door point with a complete path from the bot.
//
// Pure: the casts, navmesh samples and path queries come through IEscortProbe, which the game side answers with Unity's physics and
// navmesh (C2Sain/EscortOrders.cs) and the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) with scripted ground.
// Reads and writes no files. Every number here is a judgment, not a measurement: no raid had been captured when the plan was written.
//
// Lines these words make, written with "Diagnostics: diagnostic log" on (read by .for-claude-to-reference/tools/mcs_cohesion_stats.py,
// mcs_fork_log_summary.py and mcs_cohesion_tools_check.py; append, never reword):
//   escort: <bot> to <name> at <raw>: walkable as given, <n> path queries, <ms> ms
//   escort: <bot> to <name> at <raw>: <d> m away at <point> (floor below|nearby ground, same floor|nearby ground, other floor),
//     <n> path queries, <ms> ms
//   escort: <bot> to <name> at <raw>: refused, <why> (<n> path queries), <ms> ms
//   escort: <bot> re-resolved from where it stands, <d> m from the destination at <point> (<kind>), <n> path queries, <ms> ms
//   escort: <bot> gave up after <n> failed paths (target <point>)
//   escort: <bot> arrived at <point>[ (the BTR)]
//   escort: <bot> to the BTR: no complete path to the door point <door>, walking to ground <d> m from it at <point>
//
// Why (the user's request of 2026-12-05): "when you send the command and the bot cannot find a path to the destination, it simply
// gives up. I would rather have it try to locate the nearest valid point on the mesh that is reasonably close to the intended
// destination. Or, we fix the current destination points so that they are valid, but I think having this fallback is still
// necessary."

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>
    /// Tunables for <see cref="EscortTarget"/>; the plugin uses the defaults, the plan's (PLAN-BUILD-23.md A1 to A3, B3). Every one is a
    /// judgment, not a measurement.
    /// </summary>
    public sealed class EscortTargetSettings
    {
        /// <summary>A complete path from the start whose end lies within this far (m, 3D) of the raw point takes the raw point as given.</summary>
        public float AsGivenRadius = 2f;

        /// <summary>The floor under the raw point is cast for from this far (m) above the raw point...</summary>
        public float FloorLift = 0.5f;

        /// <summary>...and this far (m) down from there.</summary>
        public float FloorCast = 4f;

        /// <summary>The navmesh point taken from the floor hit lies within this far (m, 3D) of it (GoToResolveSettings.FloorRadius's number).</summary>
        public float FloorRadius = 1f;

        /// <summary>...and no more than this far (m) below it (GoToResolveSettings.BelowFloor's number).</summary>
        public float BelowFloor = 0.5f;

        /// <summary>Each navmesh sample of the widening search looks this far (m, 3D) around its point.</summary>
        public float SampleRadius = 1.5f;

        /// <summary>The radii (m) of the rings the widening search samples around the raw point, nearest first.</summary>
        public float[] Rings = { 2f, 4f, 8f, 12f };

        /// <summary>The sample points on each ring, evenly spaced starting toward +Z.</summary>
        public int Directions = 8;

        /// <summary>No destination is taken farther than this (m) from the raw point, seen from above (ESCORT_MAX_FALLBACK).</summary>
        public float MaxFallback = EscortTarget.ESCORT_MAX_FALLBACK;

        /// <summary>The most path queries one order may spend for one bot (ESCORT_QUERY_CAP).</summary>
        public int QueryCap = EscortTarget.ESCORT_QUERY_CAP;

        /// <summary>A candidate within this height (m) of the floor found under the raw point is on the same floor.</summary>
        public float SameFloor = 1.5f;

        /// <summary>The radii (m) around a BTR door point that get a navmesh sample, smallest first (B3).</summary>
        public float[] BtrRadii = { 2f, 4f };
    }

    /// <summary>The casts, navmesh samples and path queries an escort's destination needs.</summary>
    public interface IEscortProbe
    {
        /// <summary>Casts straight down from <paramref name="from"/>, at most <paramref name="distance"/> m, against the solid world.</summary>
        /// <returns>True and the point hit.</returns>
        bool TryDown(V3 from, float distance, out V3 floor);

        /// <summary>The navmesh point nearest <paramref name="at"/> within <paramref name="radius"/> m.</summary>
        /// <returns>True and the point.</returns>
        bool TrySample(V3 at, float radius, out V3 point);

        /// <summary>A complete navmesh path from <paramref name="start"/> to <paramref name="to"/>.</summary>
        /// <returns>True and the path's last corner; false for an incomplete or missing path.</returns>
        bool TryPath(V3 start, V3 to, out V3 end);
    }

    /// <summary>How an escort's destination was found; the words the log gives are <see cref="EscortTarget.KindText"/>.</summary>
    public enum EscortKind
    {
        /// <summary>A complete path ends within 2 m of the raw point.</summary>
        AsGiven,

        /// <summary>The navmesh point at the floor under the raw point.</summary>
        FloorBelow,

        /// <summary>The nearest ground around the raw point, on the floor under it.</summary>
        NearbySameFloor,

        /// <summary>The nearest ground around the raw point, on another floor (no same-floor ground within the limit).</summary>
        NearbyOtherFloor,
    }

    /// <summary>What one resolution found.</summary>
    public struct EscortSpot
    {
        /// <summary>True when a destination was found.</summary>
        public bool Found;

        /// <summary>The destination, on the navmesh (the path's last corner for <see cref="EscortKind.AsGiven"/>).</summary>
        public V3 Point;

        /// <summary>How it was found.</summary>
        public EscortKind Kind;

        /// <summary>Metres between the destination and the raw point, seen from above.</summary>
        public float Away;

        /// <summary>The path queries spent, found or not.</summary>
        public int Queries;
    }

    /// <summary>Which position a path is started from.</summary>
    public enum EscortStart
    {
        /// <summary>No walkable start exists.</summary>
        None,

        /// <summary>The player's: their own position (the order) or the walkable ground nearest it (the walk's fallback).</summary>
        Player,

        /// <summary>The bot's own position.</summary>
        Bot,
    }

    /// <summary>
    /// One bot's escort order as the fork keeps it: the raw point, the destination chosen, the name for the lines, whether the one retry
    /// has run, and the ground a BTR escort is walking to. Owned by BotForkState.Escort; written by C2Sain/EscortOrders.cs (the order
    /// handler, the walk's fallbacks) and read by McsBaseLayer's arrival test. Main thread only.
    /// </summary>
    public sealed class EscortOrderState
    {
        /// <summary>How long (s) a BTR fallback point stays the one the bot is sent to after the last refresh set it.</summary>
        public const float BTR_REACH_FRESH = 2f;

        /// <summary>
        /// Seconds between two "arrived" lines of one BTR escort. MCS keeps the escort's intents for 3 s after an arrival and its arrival
        /// test runs again on every tick of them, so the line needs a limit; a world escort writes one line per order instead.
        /// </summary>
        public const float ARRIVAL_LINE_SECONDS = 10f;

        /// <summary>True once an order has begun.</summary>
        public bool HasOrder { get; private set; }

        /// <summary>The raw position the menu gave.</summary>
        public V3 Raw { get; private set; }

        /// <summary>The destination the walk uses (the order's, or the re-resolved one).</summary>
        public V3 Target { get; private set; }

        /// <summary>The name the log lines give the target.</summary>
        public string Name { get; private set; }

        /// <summary>True once the order's one retry (B2) has run, found or not.</summary>
        public bool ReResolved { get; private set; }

        /// <summary>
        /// When (Time.time) the next "to the BTR" ground line may be written for this bot: the line is rate limited while a door point
        /// stays without a path. Written and read by C2Sain/EscortOrders.cs; a new order allows the line at once.
        /// </summary>
        public float NextBtrLine = float.NegativeInfinity;

        private V3 _btrReach;
        private float _btrReachAt = float.NegativeInfinity;
        private bool _arrivalNoted;
        private float _nextBtrArrivalLine = float.NegativeInfinity;

        /// <summary>Starts a new order: the retry and the "arrived" line are available again.</summary>
        /// <param name="raw">The raw position the menu gave.</param>
        /// <param name="target">The destination chosen.</param>
        /// <param name="name">The target's name for the log lines.</param>
        public void Begin(V3 raw, V3 target, string name)
        {
            HasOrder = true;
            Raw = raw;
            Target = target;
            Name = name;
            ReResolved = false;
            NextBtrLine = float.NegativeInfinity;
            _btrReachAt = float.NegativeInfinity;
            _arrivalNoted = false;
        }

        /// <summary>
        /// Whether the escort's "arrived" line may be written now (the arrival test runs on every tick after an arrival, see
        /// <see cref="ARRIVAL_LINE_SECONDS"/>): a world escort once per order, a BTR escort once per ARRIVAL_LINE_SECONDS.
        /// </summary>
        /// <param name="btr">True for a BTR escort.</param>
        /// <param name="now">Time.time.</param>
        public bool TryNoteArrival(bool btr, float now)
        {
            if (btr)
            {
                if (now < _nextBtrArrivalLine)
                {
                    return false;
                }
                _nextBtrArrivalLine = now + ARRIVAL_LINE_SECONDS;
                return true;
            }
            if (_arrivalNoted)
            {
                return false;
            }
            _arrivalNoted = true;
            return true;
        }

        /// <summary>The destination changed (the retry found another).</summary>
        public void Retarget(V3 target)
        {
            Target = target;
        }

        /// <summary>
        /// The walk gave up its fifth failed path (the plan's B2): true when the one retry may run now, and then it is spent. False
        /// when there is no order or the retry already ran for this order.
        /// </summary>
        public bool BeginReResolve()
        {
            if (!HasOrder || ReResolved)
            {
                return false;
            }
            ReResolved = true;
            return true;
        }

        /// <summary>A BTR escort is walking to this ground, <paramref name="now"/> (Time.time), because its door point had no path.</summary>
        public void NoteBtrReach(V3 point, float now)
        {
            _btrReach = point;
            _btrReachAt = now;
        }

        /// <summary>The ground a BTR escort was last sent to in place of its door point, while that is fresh (BTR_REACH_FRESH).</summary>
        /// <param name="now">Time.time.</param>
        /// <param name="point">The ground.</param>
        public bool TryBtrReach(float now, out V3 point)
        {
            point = _btrReach;
            return now - _btrReachAt <= BTR_REACH_FRESH;
        }
    }

    /// <summary>The escort destination's rules and words. Pure functions.</summary>
    public static class EscortTarget
    {
        /// <summary>
        /// No destination is taken farther than this (m) from the raw point, seen from above. A judgment, not measured: far enough to
        /// reach the ground beside a wall-mounted switch or a trigger in the air, near enough that the spot still serves the target.
        /// </summary>
        public const float ESCORT_MAX_FALLBACK = 12f;

        /// <summary>
        /// The most path queries one order may spend for one bot. A judgment, not measured: the plan's cost cap so that an order's one-time
        /// resolution stays well under the 10 ms falsifier even when no ground is found.
        /// </summary>
        public const int ESCORT_QUERY_CAP = 24;

        /// <summary>
        /// B1: the starts a walk tries, in this order, after the path from the player's position 2 s ahead fails and before it counts a
        /// failure: the player's own position, then the bot's. A player on a crate or a stair edge must not fail the escort.
        /// </summary>
        public static readonly EscortStart[] FallbackStarts = { EscortStart.Player, EscortStart.Bot };

        /// <summary>Slack (m) on the distance limits, for float rounding only.</summary>
        private const float TOLERANCE = 0.001f;

        /// <summary>Two candidates closer than this (m, 3D) are the same point: it is queried once.</summary>
        private const float SAME_POINT = 0.1f;

        /// <summary>The refusal when the order has no walkable start: neither the player nor the bot stands near the navmesh.</summary>
        public const string NO_START = "neither you nor the bot stands near walkable ground";

        /// <summary>
        /// Which position the order's paths start from (the plan's A1): the player's walkable ground when the player stands on the
        /// navmesh, else the bot's, else none.
        /// </summary>
        /// <param name="playerOnMesh">True when the player stands within the on-mesh radius of the navmesh.</param>
        /// <param name="botHasGround">True when the bot has walkable ground to start from.</param>
        public static EscortStart PickStart(bool playerOnMesh, bool botHasGround)
        {
            return playerOnMesh ? EscortStart.Player : botHasGround ? EscortStart.Bot : EscortStart.None;
        }

        /// <summary>Horizontal distance (m) between two positions: the distance "seen from above" the limit and the ranking use.</summary>
        public static float Horizontal(V3 a, V3 b)
        {
            var dx = a.X - b.X;
            var dz = a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>A floor hit's navmesh point: within FloorRadius of the floor and no more than BelowFloor below it.</summary>
        public static bool InFloorBand(V3 point, V3 floor, EscortTargetSettings settings)
        {
            return V3.Distance(point, floor) <= settings.FloorRadius + TOLERANCE && point.Y >= floor.Y - settings.BelowFloor - TOLERANCE;
        }

        /// <summary>Whether a candidate is on the floor under the raw point: within SameFloor of that floor's height.</summary>
        public static bool IsSameFloor(V3 point, float floorHeight, EscortTargetSettings settings)
        {
            return Math.Abs(point.Y - floorHeight) <= settings.SameFloor + TOLERANCE;
        }

        /// <summary>One navmesh point the widening search may test.</summary>
        private struct Candidate
        {
            public V3 Point;
            public float Away;
            public bool Same;
            public int Order;
        }

        /// <summary>
        /// Finds the destination for a raw point (the header's rules 1 to 4). Spends at most settings.QueryCap path queries and says how
        /// many it spent. Calls the probe's cast and samples freely: they are not counted.
        /// </summary>
        /// <param name="raw">The raw position the menu gave.</param>
        /// <param name="start">Where the paths start (<see cref="PickStart"/>), on the navmesh.</param>
        /// <param name="probe">The casts, samples and path queries.</param>
        /// <param name="settings">Tunables.</param>
        public static EscortSpot Resolve(V3 raw, V3 start, IEscortProbe probe, EscortTargetSettings settings)
        {
            var queries = 0;
            var tested = new List<V3>();

            // One counted path query from the order's start; refused (false, uncounted) once the cap is spent.
            bool Path(V3 to, out V3 end)
            {
                end = default;
                if (queries >= settings.QueryCap)
                {
                    return false;
                }
                queries++;
                return probe.TryPath(start, to, out end);
            }

            // The resolution for a point found, with its distance from the raw point and the queries spent so far.
            EscortSpot Found(V3 point, EscortKind kind)
            {
                return new EscortSpot { Found = true, Point = point, Kind = kind, Away = Horizontal(point, raw), Queries = queries };
            }

            if (Path(raw, out var given) && V3.Distance(given, raw) <= settings.AsGivenRadius + TOLERANCE)
            {
                return Found(given, EscortKind.AsGiven);
            }

            var hasFloor = probe.TryDown(new V3(raw.X, raw.Y + settings.FloorLift, raw.Z), settings.FloorCast, out var floor);
            if (hasFloor && probe.TrySample(floor, settings.FloorRadius, out var below) && InFloorBand(below, floor, settings))
            {
                tested.Add(below);
                if (Path(below, out _))
                {
                    return Found(below, EscortKind.FloorBelow);
                }
            }

            var floorHeight = hasFloor ? floor.Y : raw.Y;
            var heights = hasFloor && Math.Abs(floorHeight - raw.Y) > SAME_POINT ? new[] { raw.Y, floorHeight } : new[] { raw.Y };
            var other = default(V3);
            var otherAway = float.PositiveInfinity;
            for (var ring = 0; ring <= settings.Rings.Length && queries < settings.QueryCap; ring++)
            {
                var candidates = new List<Candidate>();

                // Samples the navmesh around a point and keeps the result when it is within the limit and not a point already tested.
                void Add(V3 around)
                {
                    if (!probe.TrySample(around, settings.SampleRadius, out var point))
                    {
                        return;
                    }
                    var away = Horizontal(point, raw);
                    if (away > settings.MaxFallback + TOLERANCE || tested.Any(t => V3.Distance(t, point) < SAME_POINT))
                    {
                        return;
                    }
                    tested.Add(point);
                    candidates.Add(new Candidate { Point = point, Away = away, Same = IsSameFloor(point, floorHeight, settings), Order = candidates.Count });
                }

                if (ring == 0)
                {
                    foreach (var height in heights)
                    {
                        Add(new V3(raw.X, height, raw.Z));
                    }
                }
                else
                {
                    var radius = settings.Rings[ring - 1];
                    for (var k = 0; k < settings.Directions; k++)
                    {
                        var turn = 2.0 * Math.PI * k / settings.Directions;
                        foreach (var height in heights)
                        {
                            Add(new V3(raw.X + (float)Math.Sin(turn) * radius, height, raw.Z + (float)Math.Cos(turn) * radius));
                        }
                    }
                }

                foreach (var candidate in candidates.OrderBy(c => c.Same ? 0 : 1).ThenBy(c => c.Away).ThenBy(c => c.Order))
                {
                    if (queries >= settings.QueryCap)
                    {
                        break;
                    }
                    if (!Path(candidate.Point, out _))
                    {
                        continue;
                    }
                    if (candidate.Same)
                    {
                        return Found(candidate.Point, EscortKind.NearbySameFloor);
                    }
                    if (candidate.Away < otherAway)
                    {
                        other = candidate.Point;
                        otherAway = candidate.Away;
                    }
                    break;
                }
            }

            if (!float.IsPositiveInfinity(otherAway))
            {
                return Found(other, EscortKind.NearbyOtherFloor);
            }
            return new EscortSpot { Found = false, Queries = queries };
        }

        /// <summary>
        /// B3: ground for a BTR escort whose door point has no complete path. Samples the navmesh within each of settings.BtrRadii of the
        /// door point, smallest first, and takes the first such point with a complete path from the bot. Nothing is kept between calls: the
        /// BTR moves.
        /// </summary>
        /// <param name="door">The BTR's door point.</param>
        /// <param name="bot">Where the bot's path starts.</param>
        /// <param name="probe">The samples and path queries.</param>
        /// <param name="settings">Tunables.</param>
        /// <param name="point">The ground found.</param>
        /// <param name="queries">The path queries spent.</param>
        /// <returns>True when ground with a path was found.</returns>
        public static bool BtrGround(V3 door, V3 bot, IEscortProbe probe, EscortTargetSettings settings, out V3 point, out int queries)
        {
            queries = 0;
            point = default;
            var hasTried = false;
            var tried = default(V3);
            foreach (var radius in settings.BtrRadii)
            {
                if (!probe.TrySample(door, radius, out var sample))
                {
                    continue;
                }
                if (hasTried && V3.Distance(sample, tried) < SAME_POINT)
                {
                    continue;
                }
                hasTried = true;
                tried = sample;
                queries++;
                if (probe.TryPath(bot, sample, out _))
                {
                    point = sample;
                    return true;
                }
            }
            return false;
        }

        /// <summary>The refusal text when no walkable ground was found within the limit: "no walkable ground within 12 m".</summary>
        public static string NoGround(EscortTargetSettings settings)
        {
            return "no walkable ground within " + settings.MaxFallback.ToString("0.#", CultureInfo.InvariantCulture) + " m";
        }

        /// <summary>The words the log gives how a destination was found: "floor below", "nearby ground, same floor" and so on.</summary>
        public static string KindText(EscortKind kind)
        {
            switch (kind)
            {
                case EscortKind.FloorBelow:
                    return "floor below";
                case EscortKind.NearbySameFloor:
                    return "nearby ground, same floor";
                case EscortKind.NearbyOtherFloor:
                    return "nearby ground, other floor";
                default:
                    return "as given";
            }
        }

        /// <summary>
        /// "escort: &lt;bot&gt; to &lt;name&gt; at &lt;raw&gt;: walkable as given, ..." or "...: &lt;d&gt; m away at &lt;point&gt; (&lt;kind&gt;), ...",
        /// both ending ", &lt;n&gt; path queries, &lt;ms&gt; ms".
        /// </summary>
        /// <param name="bot">The bot's log name.</param>
        /// <param name="name">The target's name.</param>
        /// <param name="raw">The raw position the menu gave.</param>
        /// <param name="spot">The resolution (Found).</param>
        /// <param name="ms">The milliseconds the order's resolution took.</param>
        public static string OrderedText(string bot, string name, V3 raw, EscortSpot spot, double ms)
        {
            var found = spot.Kind == EscortKind.AsGiven
                ? "walkable as given"
                : One(spot.Away) + " m away at " + AreaRules.Place(spot.Point) + " (" + KindText(spot.Kind) + ")";
            return Head(bot, name, raw) + found + Cost(spot.Queries, ms);
        }

        /// <summary>"escort: &lt;bot&gt; to &lt;name&gt; at &lt;raw&gt;: refused, &lt;why&gt; (&lt;n&gt; path queries), &lt;ms&gt; ms".</summary>
        /// <param name="bot">The bot's log name.</param>
        /// <param name="name">The target's name.</param>
        /// <param name="raw">The raw position the menu gave.</param>
        /// <param name="why">The reason: <see cref="NoGround"/> or <see cref="NO_START"/>.</param>
        /// <param name="queries">The path queries spent.</param>
        /// <param name="ms">The milliseconds the order's resolution took.</param>
        public static string RefusedText(string bot, string name, V3 raw, string why, int queries, double ms)
        {
            return Head(bot, name, raw) + "refused, " + why + " (" + queries.ToString(CultureInfo.InvariantCulture) + " path queries), " + One(ms) + " ms";
        }

        /// <summary>"escort: &lt;bot&gt; re-resolved from where it stands, &lt;d&gt; m from the destination at &lt;point&gt; (&lt;kind&gt;), ...".</summary>
        /// <param name="bot">The bot's log name.</param>
        /// <param name="spot">The retry's resolution (Found); Away is measured from the order's raw point.</param>
        /// <param name="ms">The milliseconds the retry took.</param>
        public static string ReResolvedText(string bot, EscortSpot spot, double ms)
        {
            return "escort: " + bot + " re-resolved from where it stands, " + One(spot.Away) + " m from the destination at "
                + AreaRules.Place(spot.Point) + " (" + KindText(spot.Kind) + ")" + Cost(spot.Queries, ms);
        }

        /// <summary>"escort: &lt;bot&gt; gave up after &lt;n&gt; failed paths (target &lt;point&gt;)".</summary>
        /// <param name="bot">The bot's log name.</param>
        /// <param name="failures">The failed paths in a row that ended the walk.</param>
        /// <param name="target">The destination the walk could not reach.</param>
        public static string GaveUpText(string bot, int failures, V3 target)
        {
            return "escort: " + bot + " gave up after " + failures.ToString(CultureInfo.InvariantCulture) + " failed paths (target "
                + AreaRules.Place(target) + ")";
        }

        /// <summary>"escort: &lt;bot&gt; arrived at &lt;point&gt;", with " (the BTR)" for a BTR escort.</summary>
        /// <param name="bot">The bot's log name.</param>
        /// <param name="at">The destination it arrived at.</param>
        /// <param name="btr">True for a BTR escort.</param>
        public static string ArrivedText(string bot, V3 at, bool btr)
        {
            return "escort: " + bot + " arrived at " + AreaRules.Place(at) + (btr ? " (the BTR)" : "");
        }

        /// <summary>"escort: &lt;bot&gt; to the BTR: no complete path to the door point &lt;door&gt;, walking to ground &lt;d&gt; m from it at &lt;point&gt;".</summary>
        /// <param name="bot">The bot's log name.</param>
        /// <param name="door">The BTR's door point.</param>
        /// <param name="point">The ground the bot is sent to.</param>
        public static string BtrGroundText(string bot, V3 door, V3 point)
        {
            return "escort: " + bot + " to the BTR: no complete path to the door point " + AreaRules.Place(door) + ", walking to ground "
                + One(V3.Distance(door, point)) + " m from it at " + AreaRules.Place(point);
        }

        /// <summary>The name a line gives a target: line breaks become one space, cut to 40 characters, "the target" when empty.</summary>
        public static string NameText(string name)
        {
            var clean = string.IsNullOrWhiteSpace(name) ? "" : string.Join(" ", name.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
            return clean.Length == 0 ? "the target" : clean.Length > 40 ? clean.Substring(0, 40) : clean;
        }

        /// <summary>The start every order line shares: "escort: &lt;bot&gt; to &lt;name&gt; at &lt;raw&gt;: ".</summary>
        private static string Head(string bot, string name, V3 raw)
        {
            return "escort: " + bot + " to " + NameText(name) + " at " + AreaRules.Place(raw) + ": ";
        }

        /// <summary>The end the order and retry lines share: ", &lt;n&gt; path queries, &lt;ms&gt; ms".</summary>
        private static string Cost(int queries, double ms)
        {
            return ", " + queries.ToString(CultureInfo.InvariantCulture) + " path queries, " + One(ms) + " ms";
        }

        /// <summary>A number with one decimal in the invariant culture, as the lines write distances and times.</summary>
        private static string One(double value)
        {
            return value.ToString("0.0", CultureInfo.InvariantCulture);
        }
    }
}
