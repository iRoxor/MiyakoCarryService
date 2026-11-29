// DoorZones.cs -- the area of a doorway: the zones carry bots are kept out of (fork v21) and, since fork v20, the runs of carry
// bots sharing a doorway or standing in one (the measurement).
//
// Measurement (fork v20): C2Sain/DoorWatch.cs, twice a second while the diagnostic log is on, builds one DoorZone per door near a
// carry bot (from the game's door links, through C2Sain/DoorZoneSource.cs since fork v21) and hands DoorwayRuns every living carry
// bot's position; it writes a "doorway:" line for each run that ends (DoorwayRun.Text) and flushes the open runs at raid end. The
// measurement changes nothing about how a bot behaves.
//
// Rules (fork v21, "Guard: keep doorways clear"): Gather makes a plan's list of zones from the door links near the player and the
// carry bots and the indoor tracer's doorway points (TryTraced). Allows decides whether a post may stand at a spot (the long-angle
// exception included) and AllowsFollowSpot whether a follow spot may: C2Sain/GuardPlanner.cs, C2Sain/C2Nav.cs and, through
// C2Sain/DoorwayClear.cs, McsGuardLayer and McsBrainLayer. Holder is the in-fight cover rule's test (C2Sain/DoorwayClear.cs,
// called by DecisionPolicy). The two-bot stack on a doorway is Core/DoorStack.cs, the stand-in-a-doorway rules Core/DoorClear.cs.
//
// Unity-free so the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it. Reads and writes no files.
//
// Why: PLAN-BUILD-20.md H (the measurement, build 21's baseline) and PLAN-BUILD-21.md (the user's report of 2026-11-28: carry bots
// clog doorways, guard both sides of one and block each other). Archways with no door object are covered only where the indoor
// tracer finds them. The measurement's lines are read by .for-claude-to-reference/tools/mcs_cohesion_stats.py and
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
        /// Fork v21: a spot may stand in a zone as its long angle only with this much clear view (m) out through the opening, at
        /// crouched eye height (PLAN-BUILD-21.md C; the plan's value, not measured in game).
        /// </summary>
        public const float LONG_ANGLE_METRES = 12f;

        /// <summary>
        /// Fork v21: a player nearer than this (m) to the opening's plane is not on either side of it; the zone's own "into"
        /// direction (the swing side of a door, the room side of a traced point) then names the player's room.
        /// </summary>
        private const float ON_PLANE = 0.01f;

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

        /// <summary>
        /// Fork v21: the zone of one of the indoor tracer's doorway points: the opening <paramref name="width"/> m wide across the
        /// way into the player's room, with its axis that way. False for a width below MIN_WIDTH or no direction.
        /// </summary>
        /// <param name="point">The narrow point (at floor height).</param>
        /// <param name="inward">Horizontal direction from it into the player's room.</param>
        /// <param name="width">The opening's width (m).</param>
        /// <param name="zone">The zone.</param>
        public static bool TryTraced(V3 point, V3 inward, float width, out DoorZone zone)
        {
            zone = default;
            var length = (float)System.Math.Sqrt(inward.X * inward.X + inward.Z * inward.Z);
            if (!(length > 0.001f) || !(width >= MIN_WIDTH))
            {
                return false;
            }
            var half = width / 2f;
            var acrossX = -inward.Z / length * half;
            var acrossZ = inward.X / length * half;
            return TryMake(new V3(point.X - acrossX, point.Y, point.Z - acrossZ), new V3(point.X + acrossX, point.Y, point.Z + acrossZ),
                inward, out zone);
        }

        /// <summary>Fork v21: the two sides of a zone's frame: the opening's ends, at its floor height.</summary>
        public static void FrameSides(DoorZone zone, out V3 a, out V3 b)
        {
            var x = -zone.AxisZ * zone.HalfWidth;
            var z = zone.AxisX * zone.HalfWidth;
            a = new V3(zone.Centre.X - x, zone.Centre.Y, zone.Centre.Z - z);
            b = new V3(zone.Centre.X + x, zone.Centre.Y, zone.Centre.Z + z);
        }

        /// <summary>
        /// Fork v21: which direction along a zone's axis is the player's room, the side the player stands on: +1 the axis, -1 against
        /// it. A player on the opening's plane (within ON_PLANE) counts as on the axis side.
        /// </summary>
        /// <param name="zone">The zone.</param>
        /// <param name="player">The player's position.</param>
        public static float RoomSign(DoorZone zone, V3 player)
        {
            return Along(zone, player) < -ON_PLANE ? -1f : 1f;
        }

        /// <summary>
        /// Fork v21: a plan's list of zones: the door zones (<paramref name="links"/>) and the tracer's doorway zones
        /// (<paramref name="traced"/>) whose centres lie within Range of the player, nearest first, zones whose centres are within
        /// MergeMetres of each other counted as one (a door zone wins over a traced one), at most MaxZones of them.
        /// </summary>
        /// <param name="links">Zones from the game's door links; may be null.</param>
        /// <param name="traced">Zones from the indoor tracer; may be null.</param>
        /// <param name="player">The player's position.</param>
        /// <param name="settings">Tunables.</param>
        /// <param name="into">Cleared, then filled.</param>
        public static void Gather(IReadOnlyList<DoorZone> links, IReadOnlyList<DoorZone> traced, V3 player, DoorPlanSettings settings,
            List<PlanDoor> into)
        {
            into.Clear();
            AddMerged(links, false, player, settings, into);
            AddMerged(traced, true, player, settings, into);
            SortByDistance(into, player);
            if (into.Count > settings.MaxZones)
            {
                into.RemoveRange(settings.MaxZones, into.Count - settings.MaxZones);
            }
        }

        /// <summary>
        /// Fork v21: the zone a point lies in (threshold or funnel) whose centre is nearest to it, or -1 when it lies in none.
        /// </summary>
        /// <param name="doors">The plan's zones; null for none.</param>
        /// <param name="point">The point.</param>
        public static int IndexAt(IReadOnlyList<PlanDoor> doors, V3 point)
        {
            var best = -1;
            var bestDistance = float.PositiveInfinity;
            for (var i = 0; doors != null && i < doors.Count; i++)
            {
                if (Contains(doors[i].Zone, point) == DoorPart.Outside)
                {
                    continue;
                }
                var distance = V3.Distance(doors[i].Zone.Centre, point);
                if (distance < bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }
            return best;
        }

        /// <summary>Fork v21: the plan line's "door zones: N (D doors, T traced)" text.</summary>
        public static string CountText(IReadOnlyList<PlanDoor> doors)
        {
            var count = doors?.Count ?? 0;
            var traced = 0;
            for (var i = 0; i < count; i++)
            {
                traced += doors[i].Traced ? 1 : 0;
            }
            return "door zones: " + count.ToString(CultureInfo.InvariantCulture) + " ("
                + (count - traced).ToString(CultureInfo.InvariantCulture) + " doors, " + traced.ToString(CultureInfo.InvariantCulture) + " traced)";
        }

        /// <summary>
        /// Fork v21: whether a post may stand at a spot, watching along (<paramref name="watchX"/>, <paramref name="watchZ"/>).
        /// Clear: it lies in no zone. LongAngle: every zone it lies in lets it be that zone's long angle: it stands in the threshold,
        /// or in the funnel on the side away from the player's room; its watch points out through the opening, within LongAngleDegrees
        /// of the axis away from the player's room; no other post or follow spot (<paramref name="others"/>) is in the zone, and no
        /// approach guard watches it (<paramref name="guarded"/>); and its view along the watch is clear for LongAngleMetres.
        /// Refused otherwise.
        /// </summary>
        /// <param name="doors">The plan's zones; null (the rules are off) allows every spot.</param>
        /// <param name="player">The player's position.</param>
        /// <param name="spot">The spot.</param>
        /// <param name="watchX">The X part of the post's horizontal watch direction.</param>
        /// <param name="watchZ">The Z part.</param>
        /// <param name="others">The squad's other posts and follow spots; null for none.</param>
        /// <param name="guarded">Per zone, whether an approach guard already watches it; null for none. A long angle in a guarded
        /// doorway would be its third bot and stand in the stack's line of fire.</param>
        /// <param name="view">Measures the clear view; asked at most once, only when the other tests pass.</param>
        /// <param name="settings">Tunables.</param>
        /// <param name="door">For a long angle, the first such zone's index; otherwise -1.</param>
        public static DoorSpot Allows(IReadOnlyList<PlanDoor> doors, V3 player, V3 spot, float watchX, float watchZ,
            IReadOnlyList<V3> others, IReadOnlyList<bool> guarded, DoorViewProbe view, DoorPlanSettings settings, out int door)
        {
            door = -1;
            var viewed = false;
            for (var i = 0; doors != null && i < doors.Count; i++)
            {
                var zone = doors[i].Zone;
                var part = Contains(zone, spot);
                if (part == DoorPart.Outside)
                {
                    continue;
                }
                var room = RoomSign(zone, player);
                if (part != DoorPart.Threshold && !(Along(zone, spot) * room < 0f))
                {
                    return Refuse(out door);
                }
                if (!PointsOut(zone, room, watchX, watchZ, settings.LongAngleDegrees)
                    || (guarded != null && i < guarded.Count && guarded[i]) || Occupied(zone, others))
                {
                    return Refuse(out door);
                }
                if (!viewed)
                {
                    if (view == null || !(view(spot, watchX, watchZ) >= settings.LongAngleMetres))
                    {
                        return Refuse(out door);
                    }
                    viewed = true;
                }
                if (door < 0)
                {
                    door = i;
                }
            }
            return door >= 0 ? DoorSpot.LongAngle : DoorSpot.Clear;
        }

        /// <summary>
        /// Fork v21: whether a follow spot may be at a spot: in no zone, and, for each zone the player stands in, on the player's
        /// side of it. A follow spot is never a long angle.
        /// </summary>
        /// <param name="doors">The zones; null (the rules are off) allows every spot.</param>
        /// <param name="player">The player's position.</param>
        /// <param name="spot">The spot.</param>
        public static bool AllowsFollowSpot(IReadOnlyList<PlanDoor> doors, V3 player, V3 spot)
        {
            for (var i = 0; doors != null && i < doors.Count; i++)
            {
                var zone = doors[i].Zone;
                if (Contains(zone, spot) != DoorPart.Outside)
                {
                    return false;
                }
                if (Contains(zone, player) != DoorPart.Outside && !(Along(zone, spot) * RoomSign(zone, player) > 0f))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Fork v21, the in-fight cover rule: of the points held by other carry bots (where each stands, or where it is moving
        /// to), the first lying in a zone that also holds the cover point (threshold or funnel); -1 when none does.
        /// </summary>
        /// <param name="zones">The zones around the cover point; null for none.</param>
        /// <param name="cover">The cover point.</param>
        /// <param name="held">The other bots' points.</param>
        public static int Holder(IReadOnlyList<DoorZone> zones, V3 cover, IReadOnlyList<V3> held)
        {
            for (var z = 0; zones != null && z < zones.Count; z++)
            {
                if (Contains(zones[z], cover) == DoorPart.Outside)
                {
                    continue;
                }
                for (var i = 0; held != null && i < held.Count; i++)
                {
                    if (Contains(zones[z], held[i]) != DoorPart.Outside)
                    {
                        return i;
                    }
                }
            }
            return -1;
        }

        /// <summary>A point's horizontal distance along a zone's axis from the opening's middle (m).</summary>
        private static float Along(DoorZone zone, V3 point)
        {
            return (point.X - zone.Centre.X) * zone.AxisX + (point.Z - zone.Centre.Z) * zone.AxisZ;
        }

        /// <summary>True when a horizontal watch direction lies within <paramref name="degrees"/> of the axis away from the room.</summary>
        private static bool PointsOut(DoorZone zone, float room, float watchX, float watchZ, float degrees)
        {
            var length = (float)System.Math.Sqrt(watchX * watchX + watchZ * watchZ);
            if (!(length > 0.001f))
            {
                return false;
            }
            var cos = -room * (zone.AxisX * watchX + zone.AxisZ * watchZ) / length;
            var angle = System.Math.Acos(System.Math.Max(-1.0, System.Math.Min(1.0, cos))) * 180.0 / System.Math.PI;
            return angle <= degrees + 0.001;
        }

        /// <summary>True when any of the points lies in the zone.</summary>
        private static bool Occupied(DoorZone zone, IReadOnlyList<V3> points)
        {
            for (var i = 0; points != null && i < points.Count; i++)
            {
                if (Contains(zone, points[i]) != DoorPart.Outside)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Allows' refusal: no long-angle zone.</summary>
        private static DoorSpot Refuse(out int door)
        {
            door = -1;
            return DoorSpot.Refused;
        }

        /// <summary>Adds the zones within range that are not within MergeMetres of one already there, nearest first.</summary>
        private static void AddMerged(IReadOnlyList<DoorZone> zones, bool traced, V3 player, DoorPlanSettings settings, List<PlanDoor> into)
        {
            if (zones == null)
            {
                return;
            }
            var near = new List<PlanDoor>();
            for (var i = 0; i < zones.Count; i++)
            {
                if (V3.Distance(player, zones[i].Centre) <= settings.Range)
                {
                    near.Add(new PlanDoor(zones[i], traced));
                }
            }
            SortByDistance(near, player);
            foreach (var door in near)
            {
                var merged = false;
                foreach (var other in into)
                {
                    merged |= V3.Distance(door.Zone.Centre, other.Zone.Centre) <= settings.MergeMetres;
                }
                if (!merged)
                {
                    into.Add(door);
                }
            }
        }

        /// <summary>Sorts zones nearest the player first; equally near ones keep their order (insertion sort: a dozen or two zones).</summary>
        private static void SortByDistance(List<PlanDoor> doors, V3 player)
        {
            for (var i = 1; i < doors.Count; i++)
            {
                var door = doors[i];
                var distance = V3.Distance(player, door.Zone.Centre);
                var at = i;
                while (at > 0 && V3.Distance(player, doors[at - 1].Zone.Centre) > distance)
                {
                    doors[at] = doors[at - 1];
                    at--;
                }
                doors[at] = door;
            }
        }
    }

    /// <summary>
    /// Fork v21: what a guard plan job needs to make its zones: the door zones near the player and the carry bots, and the doorway
    /// zones the last indoor plan traced (the job replaces the latter with its own when it traces routes).
    /// </summary>
    public sealed class DoorSet
    {
        /// <summary>Zones from the game's door links.</summary>
        public readonly List<DoorZone> Links = new();

        /// <summary>Zones the squad's last indoor trace found.</summary>
        public readonly List<DoorZone> Traced = new();
    }

    /// <summary>Fork v21: one door zone as a plan sees it: its geometry and where it came from.</summary>
    public readonly struct PlanDoor
    {
        /// <summary>The zone.</summary>
        public readonly DoorZone Zone;

        /// <summary>True for a zone the indoor tracer found (a narrow point with no door link nearby); false for a door.</summary>
        public readonly bool Traced;

        /// <summary>Creates a zone entry.</summary>
        public PlanDoor(DoorZone zone, bool traced)
        {
            Zone = zone;
            Traced = traced;
        }
    }

    /// <summary>Fork v21: whether a post may stand at a spot (<see cref="DoorZones.Allows"/>).</summary>
    public enum DoorSpot
    {
        /// <summary>In no door zone.</summary>
        Clear,
        /// <summary>In a zone, as its long angle: the one bot watching a long sightline out through it.</summary>
        LongAngle,
        /// <summary>In a zone otherwise: no bot may stand there.</summary>
        Refused,
    }

    /// <summary>Fork v21: the clear distance (m) from a spot at crouched eye height along a horizontal direction.</summary>
    /// <param name="spot">The spot (at floor height).</param>
    /// <param name="directionX">The X part of the direction.</param>
    /// <param name="directionZ">The Z part.</param>
    public delegate float DoorViewProbe(V3 spot, float directionX, float directionZ);

    /// <summary>Fork v21: tunables for the doorway rules; the plugin uses the defaults, which are PLAN-BUILD-21.md's.</summary>
    public sealed class DoorPlanSettings
    {
        /// <summary>A plan's zones are those whose centres lie within this far (m) of the player.</summary>
        public float Range = 20f;

        /// <summary>Zones whose centres are within this (m) of each other are one zone.</summary>
        public float MergeMetres = 1f;

        /// <summary>At most this many zones per plan, the nearest first.</summary>
        public int MaxZones = 12;

        /// <summary>A long angle watches within this many degrees of the axis, away from the player's room.</summary>
        public float LongAngleDegrees = 25f;

        /// <summary>The clear view (m) a long angle needs.</summary>
        public float LongAngleMetres = DoorZones.LONG_ANGLE_METRES;

        /// <summary>A bot still in a threshold this long (s) is given a new place (Core/DoorClear.cs).</summary>
        public float StandSeconds = 2f;

        /// <summary>A bot is still while it moves slower than this (m/s); the doorway measurement's value.</summary>
        public float StillSpeed = 0.3f;

        /// <summary>Samples farther apart than this (s) start the stand over.</summary>
        public float MaxGap = 2f;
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
