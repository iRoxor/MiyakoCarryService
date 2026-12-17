// GoToResolve.cs -- fork v22: where a Go To sends the squad: the floor under the point aimed at, never another storey. One point,
// chosen once at the order (PLAN-BUILD-22.md B1), from the crosshair's hit, its surface and the line it was seen along:
//   1. a floor hit (the surface's normal Y at least 0.7) uses the navmesh point within 0.5 m of it, at most 0.3 m above it;
//   2. otherwise (a wall, a door, an object, a ceiling), or a floor hit with no such point, the floor below a point stepped back
//      0.5 m along the line toward the player is cast for (up to 3 m down), and the navmesh point within 1 m of it is taken whose
//      height is at most the hit's + 0.3 m and at least the floor's - 0.5 m;
//   3. failing that, the same from 1, 2, 3, 4, 5 and 6 m back, never past the player's eye;
//   4. never a point more than 0.3 m above the aimed point, and no navmesh sample is used outside these height bands.
// A complete walkable path from the player to the point is the caller's last test (C2Sain/AreaOrders.cs); without it, or without a
// point, the order is refused.
//
// Pure: the casts and navmesh samples come through IGoToProbe, which the game side answers with Unity's physics and navmesh and
// the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) with scripted floors. Reads and writes no files.
//
// Lines these words make, written with "Diagnostics: diagnostic log" on (read by .for-claude-to-reference/tools/mcs_cohesion_stats.py,
// mcs_fork_log_summary.py and mcs_cohesion_tools_check.py; append, never reword):
//   go to: aimed at <floor|wall|ceiling> [<collider>] (x, y, z), resolved to (x, y, z) on the floor below it (<d> m down)[; stepped
//     back <s> m]
//   go to: aimed at <floor|wall|ceiling> [<collider>] (x, y, z), refused: <why>
//
// Why (the user's request of 2026-11-30): "Sometimes the bots get directed to another floor if I point the command at a wall or an
// object." Up to build 21.1 each bot sampled its own spot with a random 1-4 m offset around the hit, kept within 2 m of its height
// (which admits the floor above or below a wall hit mid-storey) and, failing that, with no height filter at all (Tools.
// GetPosNearTarget).

using System;
using System.Globalization;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>Tunables for <see cref="GoToResolve"/>; the plugin uses the defaults, the plan's (PLAN-BUILD-22.md B1 and B3).</summary>
    public sealed class GoToResolveSettings
    {
        /// <summary>A surface whose normal's Y is at least this is a floor (about 45 degrees of slope).</summary>
        public float FloorNormalY = 0.7f;

        /// <summary>A floor hit takes the navmesh point within this far (m, 3D) of it.</summary>
        public float FloorSampleRadius = 0.5f;

        /// <summary>No point more than this far (m) above the aimed point is ever taken.</summary>
        public float AboveAim = 0.3f;

        /// <summary>Metres stepped back along the line toward the player for the floor below, tried in this order.</summary>
        public float[] StepsBack = { 0.5f, 1f, 2f, 3f, 4f, 5f, 6f };

        /// <summary>How far down (m) the floor below a stepped-back point is looked for.</summary>
        public float DownCast = 3f;

        /// <summary>The navmesh point taken lies within this far (m, 3D) of the floor found.</summary>
        public float FloorRadius = 1f;

        /// <summary>...and no more than this far (m) below it.</summary>
        public float BelowFloor = 0.5f;

        /// <summary>
        /// With the held areas off, a bot's own spot near the resolved point must lie within this height (m) of it (the plan's B3:
        /// C2Nav's same-floor height for follow spots).
        /// </summary>
        public float SameFloor = 1.5f;
    }

    /// <summary>The casts and navmesh samples a resolution needs.</summary>
    public interface IGoToProbe
    {
        /// <summary>Casts straight down from <paramref name="from"/>, at most <paramref name="distance"/> m, against the solid world.</summary>
        /// <returns>True and the point hit.</returns>
        bool TryDown(V3 from, float distance, out V3 floor);

        /// <summary>The navmesh point nearest <paramref name="at"/> within <paramref name="radius"/> m.</summary>
        /// <returns>True and the point.</returns>
        bool TrySample(V3 at, float radius, out V3 point);
    }

    /// <summary>What one resolution found.</summary>
    public struct GoToSpot
    {
        /// <summary>True when a point was found.</summary>
        public bool Found;

        /// <summary>The point, on the navmesh.</summary>
        public V3 Point;

        /// <summary>Metres stepped back along the line to the floor it was found below; 0 for a floor hit used as it is.</summary>
        public float StepBack;

        /// <summary>The floor the point was found by: the aimed point for a floor hit, else the floor cast below.</summary>
        public V3 Floor;
    }

    /// <summary>The Go To's choice of floor. Pure functions.</summary>
    public static class GoToResolve
    {
        /// <summary>Slack (m) on the bands, for float rounding only.</summary>
        private const float TOLERANCE = 0.001f;

        /// <summary>The refusal when no floor with walkable ground lies under the aimed point.</summary>
        public const string NO_FLOOR = "no floor with walkable ground under the aimed point";

        /// <summary>"floor", "wall" or "ceiling", from the surface's normal Y.</summary>
        public static string Surface(V3 normal, GoToResolveSettings settings)
        {
            return normal.Y >= settings.FloorNormalY ? "floor" : normal.Y <= -settings.FloorNormalY ? "ceiling" : "wall";
        }

        /// <summary>A floor hit's point: within FloorSampleRadius of it and at most AboveAim above it.</summary>
        public static bool InFloorBand(V3 point, V3 hit, GoToResolveSettings settings)
        {
            return V3.Distance(point, hit) <= settings.FloorSampleRadius + TOLERANCE && point.Y <= hit.Y + settings.AboveAim + TOLERANCE;
        }

        /// <summary>
        /// A point taken from the floor below: within FloorRadius of that floor, no more than BelowFloor below it and at most AboveAim
        /// above the aimed point.
        /// </summary>
        public static bool InBelowBand(V3 point, V3 floor, V3 hit, GoToResolveSettings settings)
        {
            return V3.Distance(point, floor) <= settings.FloorRadius + TOLERANCE && point.Y >= floor.Y - settings.BelowFloor - TOLERANCE
                && point.Y <= hit.Y + settings.AboveAim + TOLERANCE;
        }

        /// <summary>With the held areas off, whether a bot's own spot is on the resolved point's floor (the plan's B3).</summary>
        public static bool SameFloor(V3 spot, V3 resolved, GoToResolveSettings settings)
        {
            return Math.Abs(spot.Y - resolved.Y) <= settings.SameFloor + TOLERANCE;
        }

        /// <summary>
        /// Chooses the point for an aim (the header's rules). The step back follows the line from <paramref name="origin"/> to the
        /// hit; no step goes past the origin, and an aim with no length is only judged as a floor hit.
        /// </summary>
        /// <param name="hit">Where the crosshair's ray hit.</param>
        /// <param name="normal">The surface's normal there (zero when unknown: judged as not a floor).</param>
        /// <param name="origin">Where the ray came from: the player's eye.</param>
        /// <param name="probe">The casts and samples.</param>
        /// <param name="settings">Tunables.</param>
        public static GoToSpot Resolve(V3 hit, V3 normal, V3 origin, IGoToProbe probe, GoToResolveSettings settings)
        {
            if (normal.Y >= settings.FloorNormalY && probe.TrySample(hit, settings.FloorSampleRadius, out var onFloor)
                && InFloorBand(onFloor, hit, settings))
            {
                return new GoToSpot { Found = true, Point = onFloor, StepBack = 0f, Floor = hit };
            }
            var length = V3.Distance(origin, hit);
            if (length > 0.001f)
            {
                var backX = (origin.X - hit.X) / length;
                var backY = (origin.Y - hit.Y) / length;
                var backZ = (origin.Z - hit.Z) / length;
                foreach (var step in settings.StepsBack)
                {
                    if (step > length + TOLERANCE)
                    {
                        break;
                    }
                    var from = new V3(hit.X + backX * step, hit.Y + backY * step, hit.Z + backZ * step);
                    if (probe.TryDown(from, settings.DownCast, out var floor)
                        && probe.TrySample(floor, settings.FloorRadius, out var point) && InBelowBand(point, floor, hit, settings))
                    {
                        return new GoToSpot { Found = true, Point = point, StepBack = step, Floor = floor };
                    }
                }
            }
            return new GoToSpot { Found = false };
        }

        /// <summary>"go to: aimed at &lt;what&gt; (hit), resolved to (point) on the floor below it (&lt;d&gt; m down)[; stepped back &lt;s&gt; m]".</summary>
        /// <param name="surface">"floor", "wall" or "ceiling" (<see cref="Surface"/>).</param>
        /// <param name="collider">The name of what was hit, or null.</param>
        /// <param name="hit">The aimed point.</param>
        /// <param name="spot">The resolution.</param>
        public static string ResolvedText(string surface, string collider, V3 hit, GoToSpot spot)
        {
            return Aimed(surface, collider, hit) + ", resolved to " + AreaRules.Place(spot.Point) + " on the floor below it ("
                + (hit.Y - spot.Point.Y).ToString("0.0", CultureInfo.InvariantCulture) + " m down)"
                + (spot.StepBack > 0f ? "; stepped back " + spot.StepBack.ToString("0.0", CultureInfo.InvariantCulture) + " m" : "");
        }

        /// <summary>"go to: aimed at &lt;what&gt; (hit), refused: &lt;why&gt;".</summary>
        public static string RefusedText(string surface, string collider, V3 hit, string why)
        {
            return Aimed(surface, collider, hit) + ", refused: " + why;
        }

        /// <summary>The line's start, with the collider's name in brackets (cut to 32 characters, brackets and line breaks removed).</summary>
        private static string Aimed(string surface, string collider, V3 hit)
        {
            var name = "";
            if (!string.IsNullOrEmpty(collider))
            {
                var clean = collider.Replace("[", "").Replace("]", "").Replace("\r", " ").Replace("\n", " ");
                name = " [" + (clean.Length > 32 ? clean.Substring(0, 32) : clean) + "]";
            }
            return "go to: aimed at " + surface + name + " " + AreaRules.Place(hit);
        }
    }
}
