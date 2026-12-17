// DefendOverflow.cs -- fork v21.1: Defend Me keeps some carry bots beside the player and sends the others to posts just outside the
// ways into the room, watching them. The rules only: when a plan may use the kept ways in or traces them, which ways in get a bot,
// where its post may stand (past the way, outside the player's space and out of the sight of everyone inside), and the words of
// the log lines.
//
// Callers: C2Sain/GuardPlanner.cs (PlanDefend and ShiftDefend: the ways in, the outer spots and the post line's end) and
// C2Sain/TeamModes.cs (whether a Defend plan reuses the squad's kept ApproachMap (Core/ApproachMap.cs), traces the ways in, or
// neither; the plan header's end and the "defend:" lines). The logs it words are read by .for-claude-to-reference/tools/
// mcs_cohesion_stats.py and mcs_fork_log_summary.py. Unity-free so the logic harness (.for-claude-to-reference/harnesses/
// mcs_fork_logic) can drive it. Reads and writes no files.
//
// Why (PLAN-BUILD-21.1.md A and B, the user's request of 2026-11-30): "the bots have a tendency to crowd a room when "Defend Me" is
// invoked. For a two-bot service, this is fine, but with three or four Carry bots, it would be advisable to have the excess be in
// another room (if the doorway is nearby) and cover the necessary ingress points." Up to build 21 every Defend spot lay 3-5 m from
// the player, indoors on a straight navmesh line, so three or four bots shared one room. The numbers below are the plan's; none is
// measured in game. Falsifiers (ForkInfo v21.1): more bots kept inside than the setting while a way in with a spot went uncovered;
// a squad member hitting, or holding fire for, an outer bot; outer bots dying at more than twice the ring bots' rate; a Defend plan
// taking 3 ms or more in its frame; the user seeing an outer bot that cannot see its way in, or the room crowded as before.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>Tunables for <see cref="DefendOverflow"/>; the plugin uses the defaults.</summary>
    public sealed class DefendOverflowSettings
    {
        /// <summary>
        /// The highest value of "Defend Me: bots kept beside you indoors", which keeps every bot beside the player however many there are
        /// (build 21's behaviour).
        /// </summary>
        public int KeepAll = 4;

        /// <summary>
        /// A kept analysis fits a Defend plan made within this far (m, 3D) of where its routes were traced: the guard plan's own
        /// remake distance (PlanScheduleSettings.ReplanMove).
        /// </summary>
        public float ReuseDistance = 4f;

        /// <summary>...and on the same floor: this height difference (m) at most.</summary>
        public float ReuseHeight = 1.5f;

        /// <summary>
        /// Seconds after a trace that kept nothing (the player off the navmesh, or the job failed) before another may start, so a
        /// player standing where no routes can be traced does not start one on every Defend plan. The planner's own pause after a
        /// failed job is the same 5 s.
        /// </summary>
        public float TracePause = 5f;

        /// <summary>A way in counts only when its point lies within this far (m, seen from above) of the player ("if the doorway is nearby").</summary>
        public float Reach = 8f;

        /// <summary>...and within this height (m) of the player's floor.</summary>
        public float HeightFromPlayer = 1f;

        /// <summary>
        /// An outer post stands at least this far (m, seen from above) past the way's point: outside build 21's door zone, whose
        /// funnel reaches 3 m.
        /// </summary>
        public float SpotMin = 3f;

        /// <summary>...and at most this far.</summary>
        public float SpotMax = 7f;

        /// <summary>An outer post lies within this height (m) of the way's point.</summary>
        public float SpotHeight = 1.5f;

        /// <summary>The longest complete navmesh path (m) from the player to an outer post.</summary>
        public float MaxPath = 15f;

        /// <summary>Distances (m) from the way's point at which a plan tries outer spots; the first of equally good spots wins.</summary>
        public float[] Rings = { 4.5f, 3.5f, 6f };

        /// <summary>
        /// Angles (degrees off the watch direction) at which it tries them, nearest the way in first. 21 spots a way keeps a
        /// Defend plan inside its one frame (PLAN-BUILD-21.1.md A4); the planner harness's cost model times it.
        /// </summary>
        public float[] Angles = { 0f, 25f, -25f, 50f, -50f, 75f, -75f };

        /// <summary>The most path queries one way in gets in one plan, so a way whose spots are cut off from the player cannot spend the frame.</summary>
        public int PathTries = 4;

        /// <summary>Random spots an outer bot's shift tries (a ring shift tries 16 too).</summary>
        public int ShiftTries = 16;

        /// <summary>An outer shift's random spots lie up to this far (degrees) either side of the watch direction.</summary>
        public float ShiftAngle = 85f;
    }

    /// <summary>What a Defend plan does about the ways in (<see cref="DefendOverflow.Step"/>).</summary>
    public enum WaysInStep
    {
        /// <summary>No bot could be sent out (outdoors, no more bots than the setting, or the setting at its highest).</summary>
        NotWanted,
        /// <summary>The squad's kept analysis fits: use it.</summary>
        Reuse,
        /// <summary>No analysis fits: start tracing one.</summary>
        Trace,
        /// <summary>No analysis fits, but a trace is under way or a recent one kept nothing: wait.</summary>
        Wait,
    }

    /// <summary>
    /// Fork v21.1: whether a spot lies in the player's space by the indoor planner's own test: a straight navmesh line from the
    /// player, or a line of sight from the player's eyes to chest height above it. The game side casts them
    /// (C2Sain/GuardPlanner.cs, YourSpace); the logic harness scripts it.
    /// </summary>
    /// <param name="spot">The spot, at floor height.</param>
    public delegate bool PlayerSpaceProbe(V3 spot);

    /// <summary>One way in as an outer bot covers it: the way, where it watches and the opening nobody inside may see it through.</summary>
    public sealed class OuterWay
    {
        /// <summary>The way in.</summary>
        public readonly WayIn Way;

        /// <summary>The horizontal unit direction the bot watches: from the way's point toward where its routes lead.</summary>
        public readonly V3 Outward;

        /// <summary>One end of the opening (<see cref="DefendOverflow.Opening"/>).</summary>
        public readonly V3 OpeningA;

        /// <summary>The other end.</summary>
        public readonly V3 OpeningB;

        /// <summary>Works out a way's watch direction and opening from the plan's door zones and the trace's.</summary>
        public OuterWay(WayIn way, IReadOnlyList<PlanDoor> doors, IReadOnlyList<DoorZone> traced)
        {
            Way = way;
            Outward = DefendOverflow.Outward(way);
            DefendOverflow.Opening(way, doors, traced, out OpeningA, out OpeningB);
        }
    }

    /// <summary>How one Defend plan split the squad, for the plan header's end and the falsifier.</summary>
    public sealed class DefendSplit
    {
        /// <summary>Living carry bots the plan was made for.</summary>
        public int Bots;

        /// <summary>The "bots kept beside you" setting.</summary>
        public int Kept;

        /// <summary>Bots given an outer post.</summary>
        public int Outer;

        /// <summary>True when the plan used the kept ways in.</summary>
        public bool UsedWays;

        /// <summary>Ways in near the player (<see cref="DefendOverflow.Candidates"/>), when the plan used them.</summary>
        public int WaysNear;

        /// <summary>Ways in that offered no spot to a bot that wanted one.</summary>
        public int NoSpot;

        /// <summary>Bots that stay beside the player: every bot without an outer post.</summary>
        public int RingBots => Bots - Outer;

        /// <summary>
        /// The end of a Defend plan's header (append, never reword): "; 2 beside you (kept 2)", and when the plan used the ways in,
        /// "; ways in near you: 3, covered 2, with no spot 0". More beside you than kept, while ways near exceed covered plus no spot,
        /// is the plan's falsifier.
        /// </summary>
        public string Text()
        {
            var text = "; " + Number(RingBots) + " beside you (kept " + Number(Kept) + ")";
            return UsedWays
                ? text + "; ways in near you: " + Number(WaysNear) + ", covered " + Number(Outer) + ", with no spot " + Number(NoSpot)
                : text;
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The spot work of one Defend plan that <see cref="DefendOverflow.Assign{TSearch}"/> drives (the game side is
    /// C2Sain/GuardPlanner.cs; the logic harness scripts one). <typeparamref name="TSearch"/> is what a search of one way found.
    /// </summary>
    public interface IDefendSpots<TSearch>
    {
        /// <summary>Searches outside a way in; false when it offers no spot to a bot (outside the player's space and sight).</summary>
        bool Search(WayIn way, out TSearch search);

        /// <summary>Plans the ring for this many bots, spread as the squad's Defend spots always were.</summary>
        void PlanRing(int bots);

        /// <summary>Gives one searched way's best spot an outer post, out of the ring posts' sight too; false when none qualifies.</summary>
        bool Place(TSearch search);

        /// <summary>
        /// Adds ring spots for bots left without a way: the ring grows from <paramref name="planned"/> bots to
        /// <paramref name="total"/>, the new spots out of the outer posts' sight.
        /// </summary>
        void FillRing(int planned, int total);
    }

    /// <summary>The Defend Me overflow's rules (PLAN-BUILD-21.1.md A and B). Pure functions.</summary>
    public static class DefendOverflow
    {
        /// <summary>Slack (m) on the outer spot's limits, for float rounding only.</summary>
        private const float TOLERANCE = 0.001f;

        /// <summary>Slack on the cross products of the opening test (square metres).</summary>
        private const float CROSS_TOLERANCE = 0.00001f;

        /// <summary>The "defend:" line (after the fork tag) when a plan traces the ways in.</summary>
        public const string TracingText = "defend: no ways in known here, tracing";

        /// <summary>
        /// How many bots may take outer posts: indoors, the bots beyond "kept beside you" (at least 1 is always kept); none outdoors,
        /// with no more living bots than the setting, or with the setting at <see cref="DefendOverflowSettings.KeepAll"/>.
        /// </summary>
        /// <param name="indoors">True inside the game's indoor zones.</param>
        /// <param name="bots">Living carry bots in the squad.</param>
        /// <param name="kept">The "bots kept beside you" setting.</param>
        /// <param name="settings">Tunables.</param>
        public static int Slots(bool indoors, int bots, int kept, DefendOverflowSettings settings)
        {
            if (!indoors || kept >= settings.KeepAll)
            {
                return 0;
            }
            return Math.Max(0, bots - Math.Max(1, kept));
        }

        /// <summary>
        /// Whether a kept analysis fits a Defend plan made at <paramref name="anchor"/>: its routes were traced within
        /// ReuseDistance m (3D) of it and within ReuseHeight m of its height.
        /// </summary>
        public static bool Fits(ApproachMap map, V3 anchor, DefendOverflowSettings settings)
        {
            return map != null && V3.Distance(map.Anchor, anchor) <= settings.ReuseDistance
                && Math.Abs(map.Anchor.Y - anchor.Y) <= settings.ReuseHeight;
        }

        /// <summary>
        /// What a Defend plan made at <paramref name="anchor"/> does about the ways in: nothing when no bot could be sent out
        /// (<see cref="Slots"/>), use the kept map when it <see cref="Fits"/>, else start a trace unless one is under way or a recent
        /// one kept nothing.
        /// </summary>
        /// <param name="indoors">True inside the game's indoor zones.</param>
        /// <param name="bots">Living carry bots.</param>
        /// <param name="kept">The "bots kept beside you" setting.</param>
        /// <param name="map">The squad's kept analysis, or null.</param>
        /// <param name="anchor">Where the plan is made (the player).</param>
        /// <param name="tracing">A trace for the squad is under way.</param>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="pausedUntil">No new trace before this time.</param>
        /// <param name="settings">Tunables.</param>
        public static WaysInStep Step(bool indoors, int bots, int kept, ApproachMap map, V3 anchor, bool tracing, float now,
            float pausedUntil, DefendOverflowSettings settings)
        {
            if (Slots(indoors, bots, kept, settings) == 0)
            {
                return WaysInStep.NotWanted;
            }
            if (Fits(map, anchor, settings))
            {
                return WaysInStep.Reuse;
            }
            return tracing || now < pausedUntil ? WaysInStep.Wait : WaysInStep.Trace;
        }

        /// <summary>
        /// The ways in an outer bot may cover, busiest first (the map's order among equals): doorways, hallways and openings (stairs
        /// lead to another floor) whose point lies within Reach m (seen from above) of the player and within HeightFromPlayer m of
        /// their floor. Since fork v23.1 (PLAN-BUILD-23.1.md A4) a front-facing area's plan, made with its anchor as the player, also
        /// leaves out the ways whose point lies more than 90 degrees off its facing seen from the anchor, so no outer bot covers a
        /// way behind it; Defend Me and a team Hold Position pass no facing.
        /// </summary>
        /// <param name="map">The ways in traced around the spot.</param>
        /// <param name="player">Where the plan is made: the player, or an area's anchor.</param>
        /// <param name="settings">Tunables.</param>
        /// <param name="frontYaw">A front-facing area's facing, or null to keep every way (the default).</param>
        public static List<WayIn> Candidates(ApproachMap map, V3 player, DefendOverflowSettings settings, float? frontYaw = null)
        {
            var list = new List<WayIn>();
            foreach (var way in map.Ways)
            {
                if (way.Kind == ApproachKind.Stairs || !(Flat(way.Point, player) <= settings.Reach)
                    || !(Math.Abs(way.Point.Y - player.Y) <= settings.HeightFromPlayer)
                    || (frontYaw.HasValue && Behind(way.Point, player, frontYaw.Value)))
                {
                    continue;
                }
                // Insertion by weight, after every way at least as busy: a stable ranking.
                var at = list.Count;
                while (at > 0 && list[at - 1].Weight < way.Weight)
                {
                    at--;
                }
                list.Insert(at, way);
            }
            return list;
        }

        /// <summary>
        /// B6 and B7, one bot a way: the ways are searched in order until <paramref name="slots"/> of them offer a spot, the ring is
        /// planned for every other bot, then each chosen way gets its post; a way whose spots do not qualify beside the ring passes
        /// its bot to the next way not yet searched, and a bot left without a way joins the ring.
        /// </summary>
        /// <param name="bots">Living carry bots.</param>
        /// <param name="slots">Bots that may take outer posts (<see cref="Slots"/>).</param>
        /// <param name="near">The ways in near the player, in order (<see cref="Candidates"/>); may be null or empty.</param>
        /// <param name="spots">The plan's spot work.</param>
        /// <param name="noSpot">Ways in searched that gave no bot a post.</param>
        /// <returns>The bots given outer posts.</returns>
        public static int Assign<TSearch>(int bots, int slots, IReadOnlyList<WayIn> near, IDefendSpots<TSearch> spots, out int noSpot)
        {
            var count = near?.Count ?? 0;
            var chosen = new Queue<TSearch>();
            var next = 0;
            noSpot = 0;
            while (chosen.Count < slots && next < count)
            {
                if (spots.Search(near[next++], out var search))
                {
                    chosen.Enqueue(search);
                }
                else
                {
                    noSpot++;
                }
            }
            var wanted = chosen.Count;
            spots.PlanRing(bots - wanted);
            var outer = 0;
            while (outer < wanted && (chosen.Count > 0 || next < count))
            {
                TSearch search;
                if (chosen.Count > 0)
                {
                    search = chosen.Dequeue();
                }
                else if (!spots.Search(near[next++], out search))
                {
                    noSpot++;
                    continue;
                }
                if (spots.Place(search))
                {
                    outer++;
                }
                else
                {
                    noSpot++;
                }
            }
            if (outer < wanted)
            {
                spots.FillRing(bots - wanted, bots - outer);
            }
            return outer;
        }

        /// <summary>
        /// The direction an outer bot watches: the horizontal unit vector from the way's point toward the mean of its beyond points,
        /// outward along the way an enemy would come in. Without a beyond point, or with their mean on the point, against the way into
        /// the room (+Z when that says nothing either).
        /// </summary>
        public static V3 Outward(WayIn way)
        {
            float x = 0f, z = 0f;
            var count = way.Beyond?.Count ?? 0;
            for (var i = 0; i < count; i++)
            {
                x += way.Beyond[i].X - way.Point.X;
                z += way.Beyond[i].Z - way.Point.Z;
            }
            var length = (float)Math.Sqrt(x * x + z * z);
            if (count == 0 || !(length / count > 0.1f))
            {
                x = -way.Inward.X;
                z = -way.Inward.Z;
                length = (float)Math.Sqrt(x * x + z * z);
            }
            return length > 0.0001f ? new V3(x / length, 0f, z / length) : new V3(0f, 0f, 1f);
        }

        /// <summary>
        /// The opening nobody inside may see an outer bot through, as a horizontal segment: for a doorway, the frame of the door zone
        /// its point lies in (the plan's zones first, then the trace's); for a hallway or an opening, and a doorway in no zone, the
        /// way's width across its direction, centred on its point.
        /// </summary>
        /// <param name="way">The way in.</param>
        /// <param name="doors">The plan's door zones, or null ("Guard: keep doorways clear" off).</param>
        /// <param name="traced">The doorway zones the trace found; may be null.</param>
        /// <param name="a">One end.</param>
        /// <param name="b">The other.</param>
        public static void Opening(WayIn way, IReadOnlyList<PlanDoor> doors, IReadOnlyList<DoorZone> traced, out V3 a, out V3 b)
        {
            if (way.Kind == ApproachKind.Doorway)
            {
                var index = DoorZones.IndexAt(doors, way.Point);
                if (index >= 0)
                {
                    DoorZones.FrameSides(doors[index].Zone, out a, out b);
                    return;
                }
                var best = float.PositiveInfinity;
                var found = default(DoorZone);
                for (var i = 0; traced != null && i < traced.Count; i++)
                {
                    var distance = V3.Distance(traced[i].Centre, way.Point);
                    if (distance < best && DoorZones.Contains(traced[i], way.Point) != DoorPart.Outside)
                    {
                        best = distance;
                        found = traced[i];
                    }
                }
                if (!float.IsPositiveInfinity(best))
                {
                    DoorZones.FrameSides(found, out a, out b);
                    return;
                }
            }
            var x = way.Inward.X;
            var z = way.Inward.Z;
            var length = (float)Math.Sqrt(x * x + z * z);
            if (!(length > 0.0001f))
            {
                x = 0f;
                z = 1f;
                length = 1f;
            }
            var half = way.Width / 2f;
            var acrossX = -z / length * half;
            var acrossZ = x / length * half;
            a = new V3(way.Point.X - acrossX, way.Point.Y, way.Point.Z - acrossZ);
            b = new V3(way.Point.X + acrossX, way.Point.Y, way.Point.Z + acrossZ);
        }

        /// <summary>
        /// True when, seen from above, the straight segment from a viewer to a spot meets the opening's segment a-b (touching it
        /// counts): the viewer could see the spot, and fire at it, through the opening.
        /// </summary>
        public static bool SeenThrough(V3 viewer, V3 spot, V3 a, V3 b)
        {
            float px = viewer.X, pz = viewer.Z, qx = spot.X, qz = spot.Z;
            // The side of line a-b each end of the sight line lies on, and the side of the sight line each end of the opening lies on.
            var p = Cross(b.X - a.X, b.Z - a.Z, px - a.X, pz - a.Z);
            var q = Cross(b.X - a.X, b.Z - a.Z, qx - a.X, qz - a.Z);
            var s = Cross(qx - px, qz - pz, a.X - px, a.Z - pz);
            var t = Cross(qx - px, qz - pz, b.X - px, b.Z - pz);
            if (Opposite(p, q) && Opposite(s, t))
            {
                return true;
            }
            return (Math.Abs(p) <= CROSS_TOLERANCE && Within(px, pz, a.X, a.Z, b.X, b.Z))
                || (Math.Abs(q) <= CROSS_TOLERANCE && Within(qx, qz, a.X, a.Z, b.X, b.Z))
                || (Math.Abs(s) <= CROSS_TOLERANCE && Within(a.X, a.Z, px, pz, qx, qz))
                || (Math.Abs(t) <= CROSS_TOLERANCE && Within(b.X, b.Z, px, pz, qx, qz));
        }

        /// <summary>
        /// Whether neither the player nor any ring post (<paramref name="ring"/>, null for none) sees a spot through the way's
        /// opening.
        /// </summary>
        public static bool Hidden(OuterWay way, V3 spot, V3 player, IReadOnlyList<V3> ring)
        {
            if (SeenThrough(player, spot, way.OpeningA, way.OpeningB))
            {
                return false;
            }
            for (var i = 0; ring != null && i < ring.Count; i++)
            {
                if (SeenThrough(ring[i], spot, way.OpeningA, way.OpeningB))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Whether a spot lies where an outer post for a way may: SpotMin-SpotMax m (seen from above) from its point, on the far side
        /// (some of the offset along the watch direction), within SpotHeight m of its height.
        /// </summary>
        /// <param name="way">The way in.</param>
        /// <param name="outward">Its watch direction (<see cref="Outward"/>).</param>
        /// <param name="spot">The spot.</param>
        /// <param name="settings">Tunables.</param>
        public static bool IsOuterSpot(WayIn way, V3 outward, V3 spot, DefendOverflowSettings settings)
        {
            var distance = Flat(way.Point, spot);
            return distance >= settings.SpotMin - TOLERANCE && distance <= settings.SpotMax + TOLERANCE
                && (spot.X - way.Point.X) * outward.X + (spot.Z - way.Point.Z) * outward.Z > 0f
                && Math.Abs(spot.Y - way.Point.Y) <= settings.SpotHeight + TOLERANCE;
        }

        /// <summary>
        /// Whether a spot on the navmesh may be an outer post for a way, ring posts apart: where an outer post may lie
        /// (<see cref="IsOuterSpot"/>), out of the player's view through the opening, allowed by the door zones (DoorZones.Allows,
        /// so a long angle is tagged), and outside the player's space (<paramref name="yourSpace"/>, asked last, as it casts).
        /// The ring posts' view is <see cref="Hidden"/>'s.
        ///
        /// Why the space test (PLAN-BUILD-21.1.md B4, added 2026-11-30): a way's direction is the mean of the points 3 m past its
        /// routes, often well off the doorway's axis (about 30 degrees in the planner harness's two-door room), so "past the way"
        /// took in part of the player's own room, and the opening test refuses only what is seen through the opening. In 200 plans
        /// there, the plan as first written put 396 of 400 outer posts inside the room, a rule asking for the far side of the
        /// opening's line still 200 of 400, and this test 0 of 400 with the outer post counts unchanged. It takes no account of
        /// height (the indoor planner's own space does, within 1.5 m): a spot a floor up that the player sees is refused too.
        /// </summary>
        /// <param name="way">The way as the bot covers it.</param>
        /// <param name="player">The player's position.</param>
        /// <param name="spot">The spot.</param>
        /// <param name="doors">The plan's door zones, or null.</param>
        /// <param name="others">The squad's other posts' spots, for the long-angle rule.</param>
        /// <param name="view">The long angle's view test.</param>
        /// <param name="yourSpace">The player-space test, or null when the spot has passed it already (from the same plan's search).</param>
        /// <param name="doorSettings">The doorway rules' tunables.</param>
        /// <param name="settings">The overflow's tunables.</param>
        /// <param name="tag">The post's doorway part: LongAngle, or None.</param>
        /// <param name="doorway">For a long angle, its zone's number from 1; otherwise 0.</param>
        public static bool MayStand(OuterWay way, V3 player, V3 spot, IReadOnlyList<PlanDoor> doors, IReadOnlyList<V3> others,
            DoorViewProbe view, PlayerSpaceProbe yourSpace, DoorPlanSettings doorSettings, DefendOverflowSettings settings, out PostTag tag, out int doorway)
        {
            tag = PostTag.None;
            doorway = 0;
            if (!IsOuterSpot(way.Way, way.Outward, spot, settings) || SeenThrough(player, spot, way.OpeningA, way.OpeningB))
            {
                return false;
            }
            var verdict = DoorZones.Allows(doors, player, spot, way.Outward.X, way.Outward.Z, others, null, view, doorSettings, out var zone);
            if (verdict == DoorSpot.Refused || (yourSpace != null && yourSpace(spot)))
            {
                return false;
            }
            if (verdict == DoorSpot.LongAngle)
            {
                tag = PostTag.LongAngle;
                doorway = zone + 1;
            }
            return true;
        }

        /// <summary>
        /// The spots a plan tries outside a way, in order: each angle off the watch direction (Angles), at each distance (Rings), at
        /// the way's height; the planner snaps them to the navmesh.
        /// </summary>
        /// <param name="way">The way as the bot covers it.</param>
        /// <param name="settings">Tunables.</param>
        /// <param name="into">Cleared, then filled.</param>
        public static void Spots(OuterWay way, DefendOverflowSettings settings, List<V3> into)
        {
            into.Clear();
            foreach (var angle in settings.Angles)
            {
                foreach (var distance in settings.Rings)
                {
                    into.Add(SpotAt(way, distance, angle));
                }
            }
        }

        /// <summary>
        /// One random spot for an outer bot's shift: between SpotMin and SpotMax m out and up to ShiftAngle degrees either side of
        /// the watch direction.
        /// </summary>
        /// <param name="way">The way the bot covers.</param>
        /// <param name="distance01">A random number in [0, 1) for the distance.</param>
        /// <param name="angle01">One for the angle.</param>
        /// <param name="settings">Tunables.</param>
        public static V3 ShiftSpot(OuterWay way, float distance01, float angle01, DefendOverflowSettings settings)
        {
            return SpotAt(way, settings.SpotMin + (settings.SpotMax - settings.SpotMin) * distance01,
                settings.ShiftAngle * (angle01 * 2f - 1f));
        }

        /// <summary>An outer post line's end (append, never reword): " (outside, doorway, 12 routes)".</summary>
        public static string PostText(OuterWay way)
        {
            return " (outside, " + way.Way.Kind.ToString().ToLowerInvariant() + ", " + way.Way.Weight.ToString(CultureInfo.InvariantCulture)
                + " routes)";
        }

        /// <summary>The "defend:" line (after the fork tag) when a plan reuses the kept analysis, traced this far (m) from the plan.</summary>
        public static string KeptText(float metres)
        {
            return "defend: kept the guard plan's ways in (" + metres.ToString("0", CultureInfo.InvariantCulture) + " m away)";
        }

        /// <summary>The "defend:" line when a trace is done: how many ways in it kept and what it cost (SliceReport.Format, and the time to ready).</summary>
        public static string TracedText(int ways, string timing)
        {
            return "defend: traced the ways in: " + ways.ToString(CultureInfo.InvariantCulture) + " way(s) in; " + timing;
        }

        /// <summary>The "defend:" line when a trace kept nothing, with what it cost.</summary>
        public static string NoTraceText(string timing)
        {
            return "defend: could not trace the ways in; " + timing;
        }

        /// <summary>A point <paramref name="distance"/> m from a way's point, turned <paramref name="degrees"/> from its watch direction.</summary>
        private static V3 SpotAt(OuterWay way, float distance, float degrees)
        {
            var turn = degrees * Math.PI / 180.0;
            var cos = (float)Math.Cos(turn);
            var sin = (float)Math.Sin(turn);
            // Unity's turn about +Y (Quaternion.Euler(0, degrees, 0)): +Z toward +X.
            var x = way.Outward.X * cos + way.Outward.Z * sin;
            var z = -way.Outward.X * sin + way.Outward.Z * cos;
            return new V3(way.Way.Point.X + x * distance, way.Way.Point.Y, way.Way.Point.Z + z * distance);
        }

        /// <summary>Fork v23.1: whether a point lies more than 90 degrees off a facing, seen from above from <paramref name="from"/>.</summary>
        private static bool Behind(V3 point, V3 from, float frontYaw)
        {
            return GuardFormation.AngleBetween(GuardFormation.YawOf(point.X - from.X, point.Z - from.Z), frontYaw) > GuardFormation.FRONT_ARC;
        }

        /// <summary>The horizontal distance between two points.</summary>
        private static float Flat(V3 a, V3 b)
        {
            var x = a.X - b.X;
            var z = a.Z - b.Z;
            return (float)Math.Sqrt(x * x + z * z);
        }

        private static float Cross(float ax, float az, float bx, float bz) => ax * bz - az * bx;

        private static bool Opposite(float a, float b) => (a > CROSS_TOLERANCE && b < -CROSS_TOLERANCE) || (a < -CROSS_TOLERANCE && b > CROSS_TOLERANCE);

        /// <summary>Whether a point on a segment's line lies within its horizontal bounds.</summary>
        private static bool Within(float x, float z, float ax, float az, float bx, float bz)
        {
            return x >= Math.Min(ax, bx) - TOLERANCE && x <= Math.Max(ax, bx) + TOLERANCE
                && z >= Math.Min(az, bz) - TOLERANCE && z <= Math.Max(az, bz) + TOLERANCE;
        }
    }
}
