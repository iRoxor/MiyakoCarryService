// ApproachMap.cs -- fork v21.1: the indoor guard planner's analysis of the ways into the player's room, kept after the plan that
// made it.
//
// Made by C2Sain/GuardPlanner.cs (TraceApproachSteps, whenever a plan job traced at least one navmesh route: an indoor guard plan, or
// Defend Me's own trace) from the approaches it clustered the routes into. Held by C2Sain/TeamModes.cs on the squad's entry (one map
// per squad, the newest replaces the last) and read by Defend Me (Core/DefendOverflow.cs and GuardPlanner.PlanDefend/ShiftDefend).
// Only data: the rules that read it are in DefendOverflow.cs. Unity-free so the logic harness
// (.for-claude-to-reference/harnesses/mcs_fork_logic) can build one by hand. Reads and writes no files.
//
// Why (PLAN-BUILD-21.1.md A): up to build 21 a guard plan threw all of this away once it was done, and tracing it again costs about
// 26 ms of work per plan, spread over frames (a median over 281 indoor guard plans in build 20's three raids, 58 minutes of play;
// route tracing was 6.2 s of the 7.7 s total, about 0.2% of raid time). Reusing it costs nothing, which the user asked for on
// 2026-11-30: "I am already running into performance issues, I wouldn't want it such that it has to calculate a lot every time I
// stop in place."

using System.Collections.Generic;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>One way into the player's room, as a guard plan's routes found it (GuardPlanner.TraceApproachSteps' Describe).</summary>
    public sealed class WayIn
    {
        /// <summary>The approach point (the routes' narrow point, or where they leave), at floor height.</summary>
        public readonly V3 Point;

        /// <summary>Horizontal unit direction from the point into the player's room (against the way the routes leave).</summary>
        public readonly V3 Inward;

        /// <summary>What it looks like: a doorway, a hallway, stairs or an opening.</summary>
        public readonly ApproachKind Kind;

        /// <summary>Its average width (m).</summary>
        public readonly float Width;

        /// <summary>How many traced routes leave through it; higher means a busier way in.</summary>
        public readonly int Weight;

        /// <summary>The points a few metres past the approach, one per route through it: where an enemy would come from.</summary>
        public readonly IReadOnlyList<V3> Beyond;

        /// <summary>Records one way in; <paramref name="beyond"/> may be empty but not null.</summary>
        public WayIn(V3 point, V3 inward, ApproachKind kind, float width, int weight, IReadOnlyList<V3> beyond)
        {
            Point = point;
            Inward = inward;
            Kind = kind;
            Width = width;
            Weight = weight;
            Beyond = beyond;
        }
    }

    /// <summary>The ways into the room around one position, from one plan job's routes. Filled once, then only read.</summary>
    public sealed class ApproachMap
    {
        /// <summary>Where the player stood when the routes were traced (the job's anchor); its height is the floor the map is for.</summary>
        public readonly V3 Anchor;

        /// <summary>The ways in, busiest first (GuardFormation.ClusterExits' order). Empty when no route left the room.</summary>
        public readonly List<WayIn> Ways = new();

        /// <summary>The doorway zones the same trace found (empty with "Guard: keep doorways clear" off), for a doorway's opening.</summary>
        public readonly List<DoorZone> Doors = new();

        /// <summary>An empty map for the trace made at <paramref name="anchor"/>.</summary>
        public ApproachMap(V3 anchor)
        {
            Anchor = anchor;
        }
    }
}
