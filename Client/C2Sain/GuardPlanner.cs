// GuardPlanner.cs -- where each carry bot stands while the squad guards the player.
//
// Since fork v12 a guard plan is made as a GuardPlanJob: the plan's work is written as a sequence of
// small steps (PlanSteps, an iterator that yields after each batch of candidate spots, each route trace
// and so on) and TeamModes.Pump, once a frame, runs as many of them as fit in a time budget
// (Core/PlanSlicer.cs). Until the job is done the bots keep their current posts. Before v12 the whole
// plan ran inside the frame that asked for it: indoors a median of 20-23 ms, max 33 (the build 11 Reserve
// raids, evidence/2026-11-09-build-11-reserve). The decisions are fork v9-v11's, unchanged: only the
// order of the work in time moved. A job keeps its own cover objects and route lists (GuardPlanJob), so
// a Defend Me plan or shift made between two of its steps cannot disturb it.
//
// Called by TeamModes: BeginPlan when a squad's guard plan is made or remade (no plan yet, the player
// moved, a contact report arrived or expired, or a bot died), PlanDefend and ShiftDefend (Defend Me,
// still made in one frame), PlanArea and ShiftArea (fork v22: a held Go To or Hold Position area, which
// is a Defend plan made at the area's anchor; since fork v23.1 a Go To's and a member Hold Position's ring
// covers only the front half of the area's facing and no outer bot covers a way behind the anchor),
// BeginAnalysis (fork v21.1: Defend Me's trace of the ways in,
// and since v22 an area's) and DescribePost for the diagnostic log's line per post; since fork v19
// SquadDefend calls PlanSupport for a Defend Me helper's support spot, and the contact the guard plan
// faces may be the squad's target. Uses Unity's navmesh
// and physics queries and MCS's cached navmesh triangulation (CommandUtils.GetNavMeshVertices). Reads
// and writes no files.
//
// Plans, in order:
//   contact report -- posts fanned out facing the mark (GuardFormation.FanYaws), as in fork v2;
//   indoors        -- posts on the approaches (doorways, hallways, stairwells) where navmesh routes
//                     leave the player's space (fork v9: IndoorApproaches), beside each opening with
//                     a view of it; a second guard on the busiest approaches before the minor ones;
//                     spare bots fill the widest gaps. Since fork v9 a lone bot tries this too.
//                     Falls back to the plans below when the room is open or no approach got a post;
//   one bot        -- one post watching the player's back;
//   otherwise      -- the detail: posts evenly spaced around the player (GuardFormation.EvenYaws).
// The indoor plan's diagnostic line is GuardPlanJob.IndoorReport, logged by TeamModes.LogPlan.
// Defend Me has its own plan (PlanDefend): one spot per bot DEFEND_MIN-DEFEND_MAX m from the player,
// each in its own sector, and a bot shifting position takes another spot in the same sector
// (ShiftDefend). TeamModes calls both. Since fork v24 each ring post of a Defend or area plan that faces
// no threat records its sector's width (GuardPost.ScanHalfWidth, GuardFormation.ScanHalfWidth), which its
// look scan then sweeps (Core/LookScan.cs). Since fork v21.1, indoors, with the squad's kept analysis of the
// ways into the room (Core/ApproachMap.cs, taken from every plan job that traced routes) and more bots
// than "Defend Me: bots kept beside you indoors", PlanDefend gives the others a post just outside a way in
// (Core/DefendOverflow.cs: 3-7 m past it, watching out, hidden from you and the ring posts through its
// opening), one bot a way, busiest first; an outer bot's shift stays outside the same way, and a ring
// bot's shift never takes a spot that sees an outer bot through its opening.
//
// A post is placed by BestSpot, within a sector either side of the post's direction. Candidates
// come from two sources: points just behind solid objects in the sector, found the way SAIN's combat
// cover finder finds them (any collider at least 0.75 m tall and 0.25 m wide: tree trunks, rocks,
// walls' ends, vehicles, bushes), and random points in the sector. Each is scored by
// C2Nav.ScoreCover. Fork v2 only fired one ray from random points, so a tree trunk counted only when
// that ray happened to hit it.
//
// Detail and contact-report posts try wider sectors (SectorPost, GuardFormationSettings) when the
// narrower one's best spot has no cover, and take the narrowest covered spot. Until fork v4 a wider
// sector was tried only when the narrower one had no spot at all, so in open ground a bare spot
// beat cover just outside the first sector. Since fork v6 every outdoor post and Defend Me spot also
// keeps out of the player's line of fire: no spot within LineOfFireClearance degrees of where the
// player looks, or of the reported enemy for a post facing a contact report.
//
// Since fork v21 ("Guard: keep doorways clear", on by default; PLAN-BUILD-21.md) every plan gets the door zones around the
// player (Core/DoorZones.cs Gather: the door links C2Sain/DoorZoneSource.cs reads and the doorway points the indoor trace finds)
// and no post stands in one, except one long angle per doorway watching out through it. Indoors a second guard on a doorway
// stacks behind the first on its side, the front one crouched and the back one standing (Core/DoorStack.cs), and a doorway gets at
// most two guards. A caller that passes no doors (the setting off) gets build 20's placement.

using System.Collections.Generic;
using System.Text;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Utils;
using UnityEngine;
using UnityEngine.AI;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>One bot's guard post.</summary>
    internal sealed class GuardPost
    {
        /// <summary>Where the bot stands (on the navmesh).</summary>
        public Vector3 Spot;

        /// <summary>Horizontal unit direction the bot watches from the spot.</summary>
        public Vector3 Watch;

        /// <summary>
        /// True when the spot has cover or a bush toward <see cref="Watch"/>; the bot then reports
        /// C2Sain:WatchFromCover there, otherwise C2Sain:Watch. Since fork v5 bots crouch at every post.
        /// </summary>
        public bool Covered;

        /// <summary>Which plan made it, for the overlay: detail, approach, gap, solo, fan, defend, (fork v19) support or (fork v22) area.</summary>
        public string Kind;

        /// <summary>Yaw of the sector the spot was searched in; a Defend Me shift searches the same sector again.</summary>
        public float SectorYaw;

        /// <summary>Fork v21: the pose a bot watching from here takes (McsGuardLayer, GuardWatchLogic).</summary>
        public float Pose = DoorStack.WATCH_POSE;

        /// <summary>Fork v21: its part on a doorway: a stack's front or back, a long angle, or none.</summary>
        public PostTag Tag;

        /// <summary>Fork v21: the number, from 1, of the plan's door zone it belongs to (its doorway's or its long angle's); 0 for none.</summary>
        public int Doorway;

        /// <summary>Fork v21: true for an approach post watching a doorway, for the plan line.</summary>
        public bool WatchesDoorway;

        /// <summary>Fork v21: that doorway's approach point and the direction from it into the player's room, for the plan line.</summary>
        public Vector3 DoorwayPoint;
        public Vector3 DoorwayInward;

        /// <summary>Fork v21.1: the way in a Defend Me outer post covers from outside it, or null for every other post.</summary>
        public OuterWay Outer;

        /// <summary>
        /// Fork v24: degrees either side of <see cref="Watch"/> the look scan sweeps from here when that is wider than its default
        /// (LookScan.OrdinaryArc). Set on the ring posts of a Defend or area plan that face no threat, to their sector's width
        /// (GuardFormation.ScanHalfWidth), and kept by their shifts; 0 (the default arc) on every other post: those watching a
        /// threat, outer posts, support spots and guard posts.
        /// </summary>
        public float ScanHalfWidth;
    }

    /// <summary>
    /// One guard plan being made a few milliseconds per frame (fork v12). Created by
    /// <see cref="GuardPlanner.BeginPlan"/>; TeamModes.Pump calls <see cref="RunFrame"/> once a frame until
    /// <see cref="Done"/>, then reads <see cref="Posts"/> and <see cref="IndoorReport"/>. Everything the
    /// plan's steps share from one step to the next lives here, not in static fields, so two jobs (or a
    /// job and a Defend Me plan) never disturb each other. Main thread only.
    /// </summary>
    internal sealed class GuardPlanJob
    {
        /// <summary>The player's position when the job began; the plan is made for it, and is the plan's anchor.</summary>
        public readonly Vector3 Player;

        /// <summary>The player's view direction when the job began.</summary>
        public readonly Vector3 Look;

        /// <summary>The contact report and bot count the plan is made for.</summary>
        public readonly PlanKey Key;

        /// <summary>The contact report to face, or null.</summary>
        public readonly Vector3? Threat;

        /// <summary>True when the plan is made for the player indoors.</summary>
        public readonly bool Indoors;

        /// <summary>Nearest a post may be to the player (m), from the settings.</summary>
        public readonly float MinRange;

        /// <summary>Farthest a post may be from the player (m), from the settings.</summary>
        public readonly float MaxRange;

        /// <summary>True when <see cref="Threat"/> is a heard sound, not a contact report (the plan's log header says so).</summary>
        public readonly bool Heard;

        /// <summary>Game time (Time.time) when the job began; TeamModes reports how long the plan took to be ready.</summary>
        public readonly float StartedAt;

        /// <summary>The posts found. Complete once the job is done.</summary>
        public readonly List<GuardPost> Posts = new();

        /// <summary>
        /// The indoor planner's log line without its timing ("indoor approaches: 40 route(s) traced, ...
        /// guarded"), or null when the job did not try indoor approaches. Written by the plan's steps;
        /// TeamModes.LogPlan adds the timing.
        /// </summary>
        public string IndoorReport;

        /// <summary>Fork v21: the doorway data the plan began with, or null with "Guard: keep doorways clear" off (build 20's rules).</summary>
        public readonly DoorSet DoorSet;

        /// <summary>Fork v21: the plan's door zones, nearest the player first; made in the first step, and again after an indoor trace.</summary>
        public readonly List<PlanDoor> Doors = new();

        /// <summary>
        /// Fork v21: the doorway zones this plan's trace found, for the squad's next plans; null when the plan traced no routes or the
        /// rules are off.
        /// </summary>
        public List<DoorZone> TracedDoors;

        /// <summary>
        /// Fork v21.1: the ways into the player's room this job's routes found (TraceApproachSteps), for the squad's kept analysis;
        /// null until the routes are traced, and when the job traced none (a contact report's fan, an outdoor plan, the player off the
        /// navmesh).
        /// </summary>
        public ApproachMap Analysis;

        /// <summary>Fork v21.1: true for Defend Me's trace of the ways in (<see cref="GuardPlanner.BeginAnalysis"/>): it plans no posts.</summary>
        public readonly bool AnalysisOnly;

        // Cross-step state of the plan's steps (GuardPlanner.PlanSteps and its helpers).
        internal readonly List<Collider> Objects = new();
        internal readonly HashSet<(int, int, int)> Cells = new();
        internal readonly List<Vector3> Destinations = new();
        internal readonly List<V3> Exits = new();
        internal readonly List<Vector3> Beyond = new();
        internal readonly List<float> ExitWidths = new();

        private readonly PlanSlicer _slicer;

        internal GuardPlanJob(Vector3 player, Vector3 look, PlanKey key, Vector3? threat, bool indoors, float minRange, float maxRange, bool heard, float now, System.Func<double> clockMs, DoorSet doors, bool analysisOnly = false)
        {
            AnalysisOnly = analysisOnly;
            DoorSet = doors;
            Player = player;
            Look = look;
            Key = key;
            Threat = threat;
            Indoors = indoors;
            MinRange = minRange;
            MaxRange = maxRange;
            Heard = heard;
            StartedAt = now;
            _slicer = new PlanSlicer(GuardPlanner.PlanSteps(this), clockMs ?? PlanSlicer.SystemClockMs);
        }

        /// <summary>How many bots the plan posts.</summary>
        public int BotCount => Key.BotCount;

        /// <summary>True once the plan is complete (or the job was abandoned).</summary>
        public bool Done => _slicer.Done;

        /// <summary>What the job has cost so far: total work, frames, worst frame, time per phase.</summary>
        public SliceStats Stats => _slicer.Stats;

        /// <summary>Runs steps for one frame within the settings' budget (see PlanSlicer.RunFrame). Exceptions from a step propagate.</summary>
        public double RunFrame(SliceSettings settings)
        {
            return _slicer.RunFrame(settings);
        }

        /// <summary>Gives the job up; its remaining steps never run.</summary>
        public void Abandon()
        {
            _slicer.Abandon();
        }
    }

    /// <summary>Guard plans; see the file header. Main thread only.</summary>
    internal static class GuardPlanner
    {
        /// <summary>Smallest object height (m) that counts as cover; SAIN's default CoverMinHeight.</summary>
        private const float OBJECT_MIN_HEIGHT = 0.75f;

        /// <summary>Smallest object width (m) that counts as cover; SAIN's cover finder uses the same.</summary>
        private const float OBJECT_MIN_WIDTH = 0.25f;

        /// <summary>Largest object footprint (m) treated as one object; buildings and terrain are left to the sampling.</summary>
        private const float OBJECT_MAX_WIDTH = 8f;

        /// <summary>
        /// Metres of route walked looking for where it leaves the player's space (plus OutRun); a route
        /// still in view after that counts as staying in view. Until fork v8 every route "left" at a fixed
        /// 6 m (EXIT_DISTANCE), and its direction came from the point 10 m along (BEYOND_DISTANCE).
        /// </summary>
        private const float EXIT_SCAN_MAX = 15f;

        /// <summary>Metres past the approach point used to tell which way the approach leads and whether it climbs.</summary>
        private const float BEYOND_PAST_APPROACH = 3f;

        /// <summary>The player's eye height (m) for the line of sight that keeps a route in the player's space.</summary>
        private const float EYE_HEIGHT = 1.4f;

        /// <summary>Height (m) above a route point that the player's line of sight aims at: above most tables and counters.</summary>
        private const float CHEST_HEIGHT = 1.2f;

        /// <summary>Eye height (m) of a crouched bot, for a post's view of its approach (bots crouch at every post since fork v5).</summary>
        private const float CROUCHED_EYE = 1.0f;

        /// <summary>Largest height difference (m) from the player within the player's space; C2Nav.IsInPlayersSpace uses the same.</summary>
        private const float MAX_HEIGHT_FOR_SPACE = 1.5f;

        /// <summary>Farthest (m) each side a route's width is probed.</summary>
        private const float WIDTH_PROBE = 3f;

        /// <summary>Route destinations: this far away horizontally (m), and at most this far up or down.</summary>
        private const float DESTINATION_MIN = 12f;
        private const float DESTINATION_MAX = 35f;
        private const float DESTINATION_MAX_HEIGHT = 8f;

        /// <summary>Most routes traced per indoor plan (each is one navmesh path query).</summary>
        private const int MAX_ROUTES = 40;

        /// <summary>Fewest routes needed before approaches are trusted.</summary>
        private const int MIN_ROUTES = 3;

        /// <summary>Most cover objects tried per post, so a plan in dense woods stays within a frame.</summary>
        private const int MAX_OBJECTS_PER_POST = 30;

        /// <summary>Closest two posts may be (m).</summary>
        private const float MIN_POST_SPACING = 2.5f;

        /// <summary>Indoor posts stay within this many metres of the player.</summary>
        private const float INDOOR_MAX_RANGE = 8f;

        /// <summary>Defend Me spots are this many metres from the player (the user's design: 3-5 m).</summary>
        private const float DEFEND_MIN = 3f;
        private const float DEFEND_MAX = 5f;

        /// <summary>A Defend Me shift moves the bot at least this far (m), so it visibly changes angle.</summary>
        private const float SHIFT_MIN_MOVE = 1.5f;

        /// <summary>
        /// Longest walk (m of navmesh path) a Defend Me shift may take. The design asks for moves of
        /// 3 s or less; 6 m is about 3 s at the pace GuardMoveLogic walks, not measured in game.
        /// </summary>
        private const float SHIFT_MAX_PATH = 6f;

        /// <summary>
        /// Fork v12: navmesh vertices looked at per step of the indoor planner's destination scan (a power
        /// of two). Each is a few float operations, so a step of this many is a fraction of a millisecond;
        /// a map's whole triangulation takes dozens of steps.
        /// </summary>
        private const int SCAN_CHUNK = 8192;

        /// <summary>
        /// Fork v12: candidate spots tried per step of a spot search. One: a candidate costs a navmesh
        /// sample, a reach test and the cover rays (about 0.1-0.3 ms by the planner harness's cost model),
        /// but the reach test can need a path query, which the recorder timed at up to 2 ms in the game, and
        /// a step is the part of a frame the budget cannot split. Steps this small cost almost nothing to run.
        /// </summary>
        private const int SPOT_BATCH = 1;

        private static readonly Collider[] _colliders = new Collider[512];
        private static readonly List<Collider> _syncObjects = new();
        private static readonly GuardFormationSettings _formation = new();
        private static readonly IndoorPlanSettings _indoor = new();

        /// <summary>Fork v21: the doorway rules' tunables, the defaults.</summary>
        private static readonly DoorPlanSettings _doorSettings = new();

        /// <summary>Fork v21: the long-angle view test (a delegate made once, so a spot search allocates none).</summary>
        private static readonly DoorViewProbe _viewProbe = ClearView;

        /// <summary>Fork v21.1: the Defend overflow's tunables (Core/DefendOverflow.cs), the defaults.</summary>
        private static readonly DefendOverflowSettings _overflow = new();

        /// <summary>Fork v21.1: the spots tried outside one way in, reused by each search of a Defend plan.</summary>
        private static readonly List<V3> _outerSpots = new();

        /// <summary>Fork v21.1: metres an outer spot may be moved onto the navmesh (approach posts allow the same).</summary>
        private const float OUTER_SNAP = 0.6f;

        private static readonly List<Vector3> _samples = new();
        private static readonly List<bool> _inSpace = new();
        private static readonly List<float> _widths = new();

        /// <summary>
        /// Starts a guard plan for a squad of <paramref name="key"/>.BotCount bots. Nothing runs until
        /// TeamModes.Pump gives the job a frame; the result is up to that many posts (fewer when the
        /// surroundings offer no usable spot for some).
        /// </summary>
        /// <param name="player">The player's position.</param>
        /// <param name="look">The player's view direction.</param>
        /// <param name="key">The contact report (0 for none) and bot count the plan is for.</param>
        /// <param name="threat">A contact report to face, or null.</param>
        /// <param name="indoors">True inside the game's indoor zones (the player's AIData.EnvironmentId is not 0).</param>
        /// <param name="minRange">Nearest a post may be to the player (m), from the settings.</param>
        /// <param name="maxRange">Farthest a post may be from the player (m), from the settings.</param>
        /// <param name="heard">True when <paramref name="threat"/> is a heard sound, for the log header.</param>
        /// <param name="now">Game time (Time.time).</param>
        /// <param name="clockMs">The clock that times the job's steps; null (the plugin's choice) is the real one. The planner harness passes a scripted one.</param>
        /// <param name="doors">Fork v21: the doorway data (see <see cref="GuardPlanJob.DoorSet"/>); null plans by build 20's rules.</param>
        public static GuardPlanJob BeginPlan(Vector3 player, Vector3 look, PlanKey key, Vector3? threat, bool indoors, float minRange, float maxRange, bool heard, float now, System.Func<double> clockMs = null, DoorSet doors = null)
        {
            return new GuardPlanJob(player, look, key, threat, indoors, minRange, maxRange, heard, now, clockMs, doors);
        }

        /// <summary>
        /// Fork v21.1: starts Defend Me's trace of the ways into the player's room: the indoor planner's route scan, tracing and
        /// clustering, sliced as every plan job is, with no cover search and no posts; its <see cref="GuardPlanJob.Analysis"/> is
        /// what it is for. Nothing runs until TeamModes.Pump gives the job a frame.
        /// </summary>
        /// <param name="player">The player's position.</param>
        /// <param name="look">The player's view direction.</param>
        /// <param name="botCount">Living carry bots.</param>
        /// <param name="now">Game time (Time.time).</param>
        /// <param name="clockMs">The clock that times the steps; null is the real one.</param>
        /// <param name="doors">The doorway data, or null with "Guard: keep doorways clear" off.</param>
        public static GuardPlanJob BeginAnalysis(Vector3 player, Vector3 look, int botCount, float now, System.Func<double> clockMs = null, DoorSet doors = null)
        {
            // The ranges only bound posts, which this job does not make.
            return new GuardPlanJob(player, look, new PlanKey(0, botCount), null, true, DEFEND_MIN, INDOOR_MAX_RANGE, false, now, clockMs, doors, analysisOnly: true);
        }

        /// <summary>
        /// The guard plan's work as steps (see <see cref="PlanSlicer"/>): each yield ends a step and names
        /// what it spent its time on. Writes the job's posts and indoor report. The decisions are those of
        /// fork v9-v11's Plan; only where the work pauses is new.
        /// </summary>
        internal static IEnumerable<PlanPhase> PlanSteps(GuardPlanJob job)
        {
            var player = job.Player;
            var botCount = job.BotCount;
            var threat = job.Threat;
            var indoors = job.Indoors;
            var minRange = job.MinRange;
            var maxRange = job.MaxRange;
            var posts = job.Posts;
            if (botCount <= 0)
            {
                yield break;
            }
            var lookYaw = GuardFormation.YawOf(job.Look.x, job.Look.z);
            if (job.AnalysisOnly)
            {
                // Fork v21.1: Defend Me's trace needs only the routes and what they leave through: no cover search, no posts.
                foreach (var step in ApproachSteps(job, new ApproachResult(), player, lookYaw, botCount, minRange, maxRange))
                {
                    yield return step;
                }
                yield break;
            }
            if (indoors)
            {
                maxRange = Mathf.Min(maxRange, INDOOR_MAX_RANGE);
                minRange = Mathf.Min(minRange, maxRange - 1f);
            }
            CollectObjects(player, maxRange + 2f, job.Objects);
            // Fork v21: the zones no post may stand in; an indoor trace makes them again with the doorways it finds.
            var doors = job.DoorSet != null ? job.Doors : null;
            if (doors != null)
            {
                DoorZones.Gather(job.DoorSet.Links, job.DoorSet.Traced, ToV3(player), _doorSettings, job.Doors);
            }
            yield return PlanPhase.Setup;

            if (threat.HasValue)
            {
                var toThreat = threat.Value - player;
                var threatYaw = GuardFormation.YawOf(toThreat.x, toThreat.z);
                var yaws = botCount == 1 ? new[] { threatYaw } : GuardFormation.FanYaws(botCount, threatYaw);
                foreach (var yaw in yaws)
                {
                    var fan = new SpotSearch();
                    foreach (var step in SectorPostSteps(fan, job.Objects, player, yaw, _formation.FanWindows, minRange, maxRange, threat, indoors, posts, "fan", threatYaw, doors))
                    {
                        yield return step;
                    }
                    AddIfFound(posts, fan.Best);
                }
                yield break;
            }

            if (indoors)
            {
                var approaches = new ApproachResult();
                foreach (var step in ApproachSteps(job, approaches, player, lookYaw, botCount, minRange, maxRange))
                {
                    yield return step;
                }
                if (approaches.Succeeded)
                {
                    yield break;
                }
            }
            posts.Clear();

            if (botCount == 1)
            {
                var solo = new SpotSearch();
                foreach (var step in BestSpotSteps(solo, job.Objects, player, GuardFormation.SoloYaw(lookYaw), 90f, minRange, maxRange, null, indoors, posts, "solo", lineYaw: lookYaw, doors: doors))
                {
                    yield return step;
                }
                AddIfFound(posts, solo.Best);
                yield break;
            }

            foreach (var yaw in GuardFormation.EvenYaws(botCount, lookYaw))
            {
                var detail = new SpotSearch();
                foreach (var step in SectorPostSteps(detail, job.Objects, player, yaw, _formation.DetailWindows, minRange, maxRange, null, indoors, posts, "detail", lookYaw, doors))
                {
                    yield return step;
                }
                AddIfFound(posts, detail.Best);
            }
        }

        /// <summary>
        /// Defend Me: one spot per bot DEFEND_MIN-DEFEND_MAX m from the player, each bot in its own
        /// sector (GuardFormation.EvenYaws: two bots take the flanks, a lone bot the player's back),
        /// behind cover where the sector has any, and facing a contact report when there is one.
        /// Since fork v21.1, indoors with the squad's kept ways in, the bots beyond "kept beside you" take
        /// posts outside the ways in instead (DefendOverflow): the busiest ways that offer a spot outside the
        /// player's space and sight are chosen first, the others' ring is planned for their number, then each
        /// chosen way gets its best spot that no ring post sees through its opening either (a way without one
        /// passes its bot to the next), and a bot left without a way joins the ring in the widest gap, out of
        /// the outer bots' view. Returns up to <paramref name="botCount"/> spots; fewer when a sector offers
        /// none. Made in one frame (not sliced as of fork v12).
        /// </summary>
        /// <param name="player">The player's position.</param>
        /// <param name="look">The player's view direction.</param>
        /// <param name="botCount">Living carry bots in the squad.</param>
        /// <param name="threat">A contact report to face, or null.</param>
        /// <param name="indoors">True inside the game's indoor zones; spots then need a straight navmesh line to the player.</param>
        /// <param name="doors">Fork v21: the door zones around the player; null keeps build 20's rules.</param>
        /// <param name="ways">Fork v21.1: the squad's kept ways in that fit here, or null to put every bot on the ring.</param>
        /// <param name="keptBeside">Fork v21.1: "Defend Me: bots kept beside you indoors"; at DefendOverflowSettings.KeepAll or above every bot stays on the ring.</param>
        /// <param name="split">Fork v21.1: filled with how the plan split the squad, for the plan header; may be null.</param>
        /// <param name="facesFront">
        /// Fork v23.1 (PlanArea's, never Defend Me's): the ring covers only the front half of <paramref name="look"/>
        /// (GuardFormation.FrontYaws and FillFrontGaps) and no outer post covers a way behind it (DefendOverflow.Candidates).
        /// </param>
        public static List<GuardPost> PlanDefend(Vector3 player, Vector3 look, int botCount, Vector3? threat, bool indoors,
            IReadOnlyList<PlanDoor> doors = null, ApproachMap ways = null, int keptBeside = int.MaxValue, DefendSplit split = null,
            bool facesFront = false)
        {
            var posts = new List<GuardPost>();
            if (botCount <= 0)
            {
                return posts;
            }
            CollectObjects(player, DEFEND_MAX + 2f, _syncObjects);
            // Fork v21.1: the ways in near you, and how many bots may cover them from outside; none without the kept analysis.
            var slots = ways != null ? DefendOverflow.Slots(indoors, botCount, keptBeside, _overflow) : 0;
            var lookYaw = GuardFormation.YawOf(look.x, look.z);
            var near = slots > 0 ? DefendOverflow.Candidates(ways, ToV3(player), _overflow, facesFront ? lookYaw : (float?)null) : null;
            Vector3 start = default;
            var onNavMesh = near != null && near.Count > 0 && TryStartPoint(player, out start);
            var spots = new DefendSpots
            {
                Player = player, LookYaw = lookYaw, FrontOnly = facesFront, Threat = threat, Indoors = indoors, Doors = doors,
                Ways = ways, Posts = posts, OnNavMesh = onNavMesh, Start = start,
            };
            var outer = DefendOverflow.Assign(botCount, slots, near, spots, out var noSpot);
            if (split != null)
            {
                split.Bots = botCount;
                split.Kept = keptBeside;
                split.Outer = outer;
                split.UsedWays = slots > 0;
                split.WaysNear = near?.Count ?? 0;
                split.NoSpot = noSpot;
            }
            return posts;
        }

        /// <summary>
        /// Fork v22 (PLAN-BUILD-22.md A4): a held Go To or Hold Position area's plan: a Defend plan made at the area's anchor
        /// instead of at the player: <see cref="PlanDefend"/> with the anchor, the area's facing as the view, its members, 21.1's
        /// ring and outer posts ("bots kept beside you" beside the anchor) and the ways in that fit the anchor. So every rule
        /// PlanDefend measures from the player (the ring's straight navmesh line, DEFEND_MIN and DEFEND_MAX, the line-of-fire
        /// keep-out, the outer posts' space and sight tests) measures from the anchor and the facing. The posts are of kind "area"
        /// for the log. Arguments as PlanDefend's otherwise.
        /// </summary>
        /// <param name="anchor">The area's anchor.</param>
        /// <param name="facingYaw">The area's facing (HeldArea.FacingYaw).</param>
        /// <param name="facesFront">Fork v23.1: the area's ring covers only the front half of its facing (AreaRules.FacesFront).</param>
        public static List<GuardPost> PlanArea(Vector3 anchor, float facingYaw, int botCount, Vector3? threat, bool indoors,
            IReadOnlyList<PlanDoor> doors = null, ApproachMap ways = null, int keptBeside = int.MaxValue, DefendSplit split = null,
            bool facesFront = false)
        {
            var posts = PlanDefend(anchor, Facing(facingYaw), botCount, threat, indoors, doors, ways, keptBeside, split, facesFront);
            foreach (var post in posts)
            {
                post.Kind = AREA_KIND;
            }
            return posts;
        }

        /// <summary>
        /// Fork v22: an area bot's shift: <see cref="ShiftDefend"/> around the area's anchor with its facing, the new spot of kind
        /// "area".
        /// </summary>
        public static GuardPost ShiftArea(Vector3 anchor, float facingYaw, GuardPost current, Vector3 botPos, int botCount, Vector3? threat,
            bool indoors, List<GuardPost> others, IReadOnlyList<PlanDoor> doors = null)
        {
            var shifted = ShiftDefend(anchor, Facing(facingYaw), current, botPos, botCount, threat, indoors, others, doors);
            if (shifted != null)
            {
                shifted.Kind = AREA_KIND;
            }
            return shifted;
        }

        /// <summary>Fork v22: a held area's facing as a view direction (AreaRules.Direction).</summary>
        public static Vector3 Facing(float facingYaw)
        {
            var direction = AreaRules.Direction(facingYaw);
            return new Vector3(direction.X, direction.Y, direction.Z);
        }

        /// <summary>Fork v22: the kind of a held area's posts (the "area post ..." words in its plan and shift lines).</summary>
        private const string AREA_KIND = "area";

        /// <summary>
        /// Fork v21.1: the spot work of one Defend plan that DefendOverflow.Assign drives: the ring (build 21's Defend spots), the
        /// searches outside the ways in, the outer posts and the ring spots added for bots no way took. One per plan.
        /// </summary>
        private sealed class DefendSpots : IDefendSpots<OuterSearch>
        {
            public Vector3 Player;
            public float LookYaw;
            /// <summary>Fork v23.1: a front-facing area's plan: the ring covers the front half of LookYaw only.</summary>
            public bool FrontOnly;
            public Vector3? Threat;
            public bool Indoors;
            public IReadOnlyList<PlanDoor> Doors;
            public ApproachMap Ways;
            /// <summary>The plan's posts; written.</summary>
            public List<GuardPost> Posts;
            /// <summary>False when the player is off the navmesh: no way in then offers a spot.</summary>
            public bool OnNavMesh;
            /// <summary>The navmesh point at the player that outer posts' paths start from.</summary>
            public Vector3 Start;
            /// <summary>The yaws the ring was planned with, for the gaps.</summary>
            private float[] _ringYaws = System.Array.Empty<float>();

            /// <summary>See <see cref="IDefendSpots{TSearch}.Search"/>.</summary>
            public bool Search(WayIn way, out OuterSearch search)
            {
                search = OnNavMesh ? SearchOutside(Player, Start, new OuterWay(way, Doors, Ways.Doors), Doors) : null;
                return search != null && search.Spots.Count > 0;
            }

            /// <summary>
            /// The ring: every bot without a way in to cover, spread as build 21 spreads the squad; since fork v23.1 over the front
            /// half of the facing only for a front-facing area (GuardFormation.FrontYaws).
            /// </summary>
            public void PlanRing(int bots)
            {
                var window = DefendWindow(bots);
                var scan = GuardFormation.ScanHalfWidth(bots, FrontOnly, Threat.HasValue);
                _ringYaws = FrontOnly ? GuardFormation.FrontYaws(bots, LookYaw) : GuardFormation.EvenYaws(bots, LookYaw);
                foreach (var yaw in _ringYaws)
                {
                    AddRingPost(Posts, BestSpot(_syncObjects, Player, yaw, window, DEFEND_MIN, DEFEND_MAX, Threat, Indoors, Posts, "defend", lineYaw: LookYaw, doors: Doors), scan);
                }
            }

            /// <summary>See <see cref="IDefendSpots{TSearch}.Place"/>.</summary>
            public bool Place(OuterSearch search)
            {
                var post = PlaceOutside(Player, Start, search, Doors, Posts);
                AddIfFound(Posts, post);
                return post != null;
            }

            /// <summary>
            /// A bot no way in could take joins the ring, in the widest gap, where it sees no outer bot through a way in; since fork
            /// v23.1 in a front-facing area the widest gap of the front half (GuardFormation.FillFrontGaps).
            /// </summary>
            public void FillRing(int planned, int total)
            {
                var scan = GuardFormation.ScanHalfWidth(total, FrontOnly, Threat.HasValue);
                var gaps = FrontOnly ? GuardFormation.FillFrontGaps(_ringYaws, total, LookYaw) : GuardFormation.FillGaps(_ringYaws, total, LookYaw);
                for (var i = planned; i < gaps.Count; i++)
                {
                    AddRingPost(Posts, BestSpot(_syncObjects, Player, gaps[i], DefendWindow(total), DEFEND_MIN, DEFEND_MAX, Threat, Indoors, Posts, "defend",
                        p => !SeesOutsiders(p, Posts), lineYaw: LookYaw, doors: Doors), scan);
                }
            }
        }

        /// <summary>
        /// Defend Me: a new spot for a bot shifting position. It is in the same sector as the current
        /// spot, at least SHIFT_MIN_MOVE m from it, at most SHIFT_MAX_PATH m of walking from the bot,
        /// and clear of the other bots' spots. Since fork v21.1 an outer bot shifts to another spot outside
        /// its own way in instead (ShiftOutside), and a ring bot takes no spot that sees an outer bot
        /// through that bot's way in. Since fork v24 the new spot keeps the old one's scan half-width.
        /// Null when there is no such spot; the bot then stays where it is. Runs
        /// a navmesh path query per candidate that passes the cheaper tests, all in one frame (not sliced as
        /// of fork v12).
        /// </summary>
        /// <param name="look">The player's view direction now, kept clear (GuardFormationSettings.LineOfFireClearance).</param>
        /// <param name="current">The bot's current Defend Me spot.</param>
        /// <param name="botPos">The bot's position.</param>
        /// <param name="botCount">The bots on the ring (fork v21.1: living bots without an outer post), which set a ring sector's width.</param>
        /// <param name="others">The other bots' spots.</param>
        /// <param name="doors">Fork v21: the door zones around the player; null keeps build 20's rules.</param>
        public static GuardPost ShiftDefend(Vector3 player, Vector3 look, GuardPost current, Vector3 botPos, int botCount, Vector3? threat, bool indoors, List<GuardPost> others,
            IReadOnlyList<PlanDoor> doors = null)
        {
            if (current.Outer != null)
            {
                return ShiftOutside(player, current, botPos, others, doors);
            }
            CollectObjects(player, DEFEND_MAX + 2f, _syncObjects);
            var shifted = BestSpot(_syncObjects, player, current.SectorYaw, DefendWindow(botCount), DEFEND_MIN, DEFEND_MAX, threat, indoors, others, "defend",
                p => (p - current.Spot).sqrMagnitude >= SHIFT_MIN_MOVE * SHIFT_MIN_MOVE
                    && !SeesOutsiders(p, others)
                    && C2Nav.TryCompletePath(botPos, p, out var corners)
                    && C2Nav.PathLength(botPos, corners) <= SHIFT_MAX_PATH,
                GuardFormation.YawOf(look.x, look.z), doors);
            if (shifted != null)
            {
                shifted.ScanHalfWidth = current.ScanHalfWidth;
            }
            return shifted;
        }

        /// <summary>
        /// Fork v21.1 (PLAN-BUILD-21.1.md B4 and B5): the spots outside one way in that could take an outer bot, before the ring posts'
        /// view is known: each of DefendOverflow.Spots snapped to the navmesh (at most OUTER_SNAP m) where DefendOverflow.MayStand
        /// allows it (outside the player's space: YourSpace), scored by its cover toward the way out; best first, the earlier of
        /// equals first. A navmesh sample, the space test for the spots past the cheaper tests and C2Nav.ScoreCover's casts for
        /// those that pass, per spot.
        /// </summary>
        /// <param name="start">The navmesh point at the player.</param>
        private static OuterSearch SearchOutside(Vector3 player, Vector3 start, OuterWay way, IReadOnlyList<PlanDoor> doors)
        {
            var search = new OuterSearch { Way = way };
            var playerV3 = ToV3(player);
            var yourSpace = YourSpace(player, start);
            var watch = new Vector3(way.Outward.X, 0f, way.Outward.Z);
            DefendOverflow.Spots(way, _overflow, _outerSpots);
            foreach (var raw in _outerSpots)
            {
                if (!NavMesh.SamplePosition(new Vector3(raw.X, raw.Y, raw.Z), out var hit, OUTER_SNAP, NavMesh.AllAreas))
                {
                    continue;
                }
                var p = hit.position;
                if (!DefendOverflow.MayStand(way, playerV3, ToV3(p), doors, null, _viewProbe, yourSpace, _doorSettings, _overflow, out _, out _))
                {
                    continue;
                }
                var score = C2Nav.ScoreCover(p, watch, out var covered);
                var at = search.Spots.Count;
                while (at > 0 && search.Spots[at - 1].Score < score)
                {
                    at--;
                }
                search.Spots.Insert(at, (p, score, covered));
            }
            return search;
        }

        /// <summary>
        /// Fork v21.1: the best of a way's spots for an outer bot: no ring post sees it through the opening, MIN_POST_SPACING m from
        /// every post taken, still allowed by the door zones beside them, and with a complete path from the player of at most
        /// DefendOverflowSettings.MaxPath m. At most PathTries path queries; null when none qualifies.
        /// </summary>
        /// <param name="player">The player's position.</param>
        /// <param name="start">The navmesh point at the player the path starts from.</param>
        /// <param name="search">The way and its spots, best first.</param>
        /// <param name="doors">The plan's door zones, or null.</param>
        /// <param name="taken">The posts planned so far, ring and outer.</param>
        private static GuardPost PlaceOutside(Vector3 player, Vector3 start, OuterSearch search, IReadOnlyList<PlanDoor> doors, List<GuardPost> taken)
        {
            var playerV3 = ToV3(player);
            var ring = RingSpots(taken);
            var others = doors != null ? SpotsOf(taken, null) : null;
            var tries = 0;
            foreach (var spot in search.Spots)
            {
                var p = spot.Spot;
                // The search already found it outside your space (the same player, in the same frame), so MayStand is not asked again.
                if (Crowded(p, taken) || !DefendOverflow.Hidden(search.Way, ToV3(p), playerV3, ring)
                    || !DefendOverflow.MayStand(search.Way, playerV3, ToV3(p), doors, others, _viewProbe, null, _doorSettings, _overflow, out var tag, out var doorway))
                {
                    continue;
                }
                if (tries++ >= _overflow.PathTries)
                {
                    break;
                }
                if (!C2Nav.TryCompletePath(start, p, out var corners) || C2Nav.PathLength(start, corners) > _overflow.MaxPath)
                {
                    continue;
                }
                return OutsidePost(player, search.Way, p, spot.Covered, tag, doorway);
            }
            return null;
        }

        /// <summary>
        /// Fork v21.1 (B8): an outer bot's shift: another spot outside its own way in, never a ring spot. Of ShiftTries random spots
        /// (DefendOverflow.ShiftSpot), those at least SHIFT_MIN_MOVE m from its own, MIN_POST_SPACING m from the others, where
        /// DefendOverflow.MayStand allows (outside the player's space) and no ring post sees them through the opening, within
        /// SHIFT_MAX_PATH m of walking from the bot and DefendOverflowSettings.MaxPath m from the player; the best cover wins.
        /// Null when none qualifies.
        /// </summary>
        private static GuardPost ShiftOutside(Vector3 player, GuardPost current, Vector3 botPos, List<GuardPost> others, IReadOnlyList<PlanDoor> doors)
        {
            if (!TryStartPoint(player, out var start))
            {
                return null;
            }
            var way = current.Outer;
            var playerV3 = ToV3(player);
            var yourSpace = YourSpace(player, start);
            var ring = RingSpots(others);
            var spots = doors != null ? SpotsOf(others, null) : null;
            var watch = new Vector3(way.Outward.X, 0f, way.Outward.Z);
            GuardPost best = null;
            var bestScore = float.MinValue;
            for (var i = 0; i < _overflow.ShiftTries; i++)
            {
                var raw = DefendOverflow.ShiftSpot(way, Random.value, Random.value, _overflow);
                if (!NavMesh.SamplePosition(new Vector3(raw.X, raw.Y, raw.Z), out var hit, OUTER_SNAP, NavMesh.AllAreas))
                {
                    continue;
                }
                var p = hit.position;
                if ((p - current.Spot).sqrMagnitude < SHIFT_MIN_MOVE * SHIFT_MIN_MOVE || Crowded(p, others)
                    || !DefendOverflow.Hidden(way, ToV3(p), playerV3, ring)
                    || !DefendOverflow.MayStand(way, playerV3, ToV3(p), doors, spots, _viewProbe, yourSpace, _doorSettings, _overflow, out var tag, out var doorway))
                {
                    continue;
                }
                var score = C2Nav.ScoreCover(p, watch, out var covered) - Random.value * 0.05f;
                if (score <= bestScore
                    || !C2Nav.TryCompletePath(botPos, p, out var walk) || C2Nav.PathLength(botPos, walk) > SHIFT_MAX_PATH
                    || !C2Nav.TryCompletePath(start, p, out var route) || C2Nav.PathLength(start, route) > _overflow.MaxPath)
                {
                    continue;
                }
                bestScore = score;
                best = OutsidePost(player, way, p, covered, tag, doorway);
            }
            return best;
        }

        /// <summary>
        /// Fork v21.1: an outer post: watching out along the way in, its Defend sector the bearing from the player to the way (so an
        /// enemy coming from there counts as this bot's, DefendHelp).
        /// </summary>
        private static GuardPost OutsidePost(Vector3 player, OuterWay way, Vector3 p, bool covered, PostTag tag, int doorway)
        {
            return new GuardPost
            {
                Spot = p, Watch = new Vector3(way.Outward.X, 0f, way.Outward.Z), Covered = covered, Kind = "defend",
                SectorYaw = GuardFormation.YawOf(way.Way.Point.X - player.x, way.Way.Point.Z - player.z), Tag = tag, Doorway = doorway, Outer = way,
            };
        }

        /// <summary>
        /// Fork v21.1: the player-space test for outer spots (PlayerSpaceProbe): StraightOrSeen from the navmesh point at the
        /// player and their eyes. One per search or shift.
        /// </summary>
        /// <param name="player">The player's position.</param>
        /// <param name="start">The navmesh point at the player.</param>
        private static PlayerSpaceProbe YourSpace(Vector3 player, Vector3 start)
        {
            var eye = player + Vector3.up * EYE_HEIGHT;
            return spot => StraightOrSeen(start, eye, new Vector3(spot.X, spot.Y, spot.Z));
        }

        /// <summary>Fork v21.1: the navmesh point at the player that outer posts' paths start from; false when the player is off the navmesh.</summary>
        private static bool TryStartPoint(Vector3 player, out Vector3 start)
        {
            var found = NavMesh.SamplePosition(player, out var hit, 1.5f, NavMesh.AllAreas);
            start = hit.position;
            return found;
        }

        /// <summary>Fork v21.1: whether a spot would see any outer post through that post's way in (DefendOverflow.SeenThrough).</summary>
        private static bool SeesOutsiders(Vector3 spot, List<GuardPost> posts)
        {
            foreach (var post in posts)
            {
                if (post.Outer != null && DefendOverflow.SeenThrough(ToV3(spot), ToV3(post.Spot), post.Outer.OpeningA, post.Outer.OpeningB))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Fork v21.1: the spots of the ring posts (those without a way in) among <paramref name="posts"/>.</summary>
        private static List<V3> RingSpots(List<GuardPost> posts)
        {
            var spots = new List<V3>(posts.Count);
            foreach (var post in posts)
            {
                if (post.Outer == null)
                {
                    spots.Add(ToV3(post.Spot));
                }
            }
            return spots;
        }

        /// <summary>Fork v21.1: whether a spot is within MIN_POST_SPACING m of a post taken.</summary>
        private static bool Crowded(Vector3 spot, List<GuardPost> taken)
        {
            foreach (var other in taken)
            {
                if ((other.Spot - spot).sqrMagnitude < MIN_POST_SPACING * MIN_POST_SPACING)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Fork v19, the plan's G3: a support spot for a bot answering a Defend Me help call, in the caller's sector, between
        /// <paramref name="minFromCaller"/> and <paramref name="maxFromCaller"/> m from the caller, with a complete path from the
        /// helper, clear of the other bots' spots and of the player's line of fire, behind cover where there is any. When that
        /// search finds nothing, a follow spot near the caller (C2Nav.TryPickFollowSpot, 1.5-4 m from it). Null when neither does.
        /// Made in one frame (one help call, or a Defend plan made again).
        /// </summary>
        /// <param name="player">The player's position.</param>
        /// <param name="look">The player's view direction now, kept clear.</param>
        /// <param name="callerPost">The caller's Defend plan post, or null.</param>
        /// <param name="callerPos">The caller's position.</param>
        /// <param name="helperPos">The helper's position.</param>
        /// <param name="botCount">Living carry bots in the squad.</param>
        /// <param name="indoors">True inside the game's indoor zones.</param>
        /// <param name="others">The other bots' spots (the helper's own excluded).</param>
        /// <param name="doors">Fork v21: the door zones around the player; null keeps build 20's rules.</param>
        public static GuardPost PlanSupport(Vector3 player, Vector3 look, GuardPost callerPost, Vector3 callerPos, Vector3 helperPos, int botCount,
            bool indoors, List<GuardPost> others, float minFromCaller, float maxFromCaller, IReadOnlyList<PlanDoor> doors = null)
        {
            var toCaller = callerPos - player;
            var yaw = callerPost != null ? callerPost.SectorYaw : GuardFormation.YawOf(toCaller.x, toCaller.z);
            var reach = Mathf.Max(DEFEND_MAX, new Vector2(toCaller.x, toCaller.z).magnitude + maxFromCaller);
            CollectObjects(player, reach + 2f, _syncObjects);
            var spot = BestSpot(_syncObjects, player, yaw, Mathf.Max(DefendWindow(botCount), 90f), DEFEND_MIN, reach, null, indoors, others, "support",
                p =>
                {
                    var fromCaller = Vector3.Distance(p, callerPos);
                    return fromCaller >= minFromCaller && fromCaller <= maxFromCaller && C2Nav.TryCompletePath(helperPos, p, out _);
                },
                GuardFormation.YawOf(look.x, look.z), doors);
            if (spot != null)
            {
                return spot;
            }
            if (!C2Nav.TryPickFollowSpot(callerPos, helperPos, out var near, out _, doors, player))
            {
                return null;
            }
            var watch = near - player;
            watch.y = 0f;
            return new GuardPost { Spot = near, Watch = watch.sqrMagnitude > 0.01f ? watch.normalized : look, Covered = false, Kind = "support", SectorYaw = yaw };
        }

        /// <summary>Half-width (degrees) of each Defend Me sector: the whole circle for one bot, an even share otherwise.</summary>
        private static float DefendWindow(int botCount)
        {
            return botCount <= 1 ? 180f : 180f / botCount;
        }

        /// <summary>Fork v21.1: the spots found outside one way in, best first. One per way searched.</summary>
        private sealed class OuterSearch
        {
            public OuterWay Way;
            public readonly List<(Vector3 Spot, float Score, bool Covered)> Spots = new();
        }

        /// <summary>What a spot search found: the best candidate and its score. One per search.</summary>
        private sealed class SpotSearch
        {
            public GuardPost Best;
            public float BestScore = float.MinValue;
        }

        /// <summary>What the indoor approach plan decided: true when it posted guards and the caller is done.</summary>
        private sealed class ApproachResult
        {
            public bool Succeeded;
        }

        /// <summary>What a search beside one approach found: the best post, or why there is none.</summary>
        private sealed class PostSearch
        {
            public GuardPost Best;
            public string Why;
        }

        /// <summary>
        /// Fork v21: what a search beside one approach looks for: where to try (around the point, or behind a front bot), the
        /// profile that scores it, the opening's frame (the doorway profile's wall rule) and what the post records about its doorway.
        /// </summary>
        private sealed class PostRequest
        {
            /// <summary>The approach point (the doorway, or where the routes leave).</summary>
            public Vector3 Point;
            /// <summary>Horizontal unit direction from it into the player's room.</summary>
            public Vector3 Inward;
            /// <summary>The numbers the candidates are tried and scored with.</summary>
            public PostProfile Profile;
            /// <summary>The two sides of the opening's frame.</summary>
            public V3 FrameA;
            public V3 FrameB;
            /// <summary>Build 20's side bonus (the first guard's side, or 0), or a stack's side.</summary>
            public int PartnerSide;
            /// <summary>The stack's front bot, for a back bot; null otherwise.</summary>
            public GuardPost Front;
            /// <summary>The index of the door zone the approach point lies in, or -1.</summary>
            public int Door = -1;
            /// <summary>The post watches a doorway (for the plan line).</summary>
            public bool WatchesDoorway;

            /// <summary>The request for the second guard of this doorway: behind <paramref name="front"/>, on its side.</summary>
            public PostRequest StackBehind(GuardPost front)
            {
                var side = IndoorApproaches.SideOf(ToV3(front.Spot), ToV3(Point), ToV3(Inward));
                return new PostRequest
                {
                    Point = Point, Inward = Inward, Profile = Profile, FrameA = FrameA, FrameB = FrameB, PartnerSide = side != 0 ? side : 1,
                    Front = front, Door = Door, WatchesDoorway = WatchesDoorway,
                };
            }
        }

        /// <summary>
        /// The post for one direction, as steps. Runs BestSpot in each sector of <paramref name="windows"/>
        /// (degrees either side of <paramref name="yaw"/>), narrowest first, and stops at the first sector
        /// whose best spot has cover. GuardFormation.ChooseWindow then picks that spot, or the narrowest bare
        /// one when no sector had cover. With GuardFormationSettings.WidenForCover off it stops at the
        /// first spot of either kind, fork v3-v4's rule for detail posts (v3-v4 searched contact-report
        /// posts in the 50-degree sector only). The result's Best is null when no sector had a spot.
        /// </summary>
        /// <param name="windows">Sector half-widths to try, narrowest first.</param>
        /// <param name="kind">The post kind for the overlay and the log ("detail", "fan").</param>
        /// <param name="lineYaw">The line of fire to keep clear: where the player looks, or toward the reported enemy.</param>
        /// <param name="doors">Fork v21: the plan's door zones, or null (build 20's rules).</param>
        private static IEnumerable<PlanPhase> SectorPostSteps(SpotSearch result, List<Collider> objects, Vector3 player, float yaw, float[] windows,
            float minRange, float maxRange, Vector3? threat, bool indoors, List<GuardPost> taken, string kind, float lineYaw, IReadOnlyList<PlanDoor> doors)
        {
            var sectorPosts = new List<GuardPost>();
            var sectorResults = new List<bool?>();
            foreach (var window in windows)
            {
                var search = new SpotSearch();
                foreach (var step in BestSpotSteps(search, objects, player, yaw, window, minRange, maxRange, threat, indoors, taken, kind, lineYaw: lineYaw, doors: doors))
                {
                    yield return step;
                }
                var post = search.Best;
                sectorPosts.Add(post);
                sectorResults.Add(post?.Covered);
                if (post != null && (post.Covered || !_formation.WidenForCover))
                {
                    break;
                }
            }
            var index = GuardFormation.ChooseWindow(sectorResults, _formation);
            result.Best = index >= 0 ? sectorPosts[index] : null;
        }

        /// <summary>
        /// BestSpotSteps run to the end in one go, for the Defend Me plans (made in one frame). Null when
        /// no candidate qualifies.
        /// </summary>
        private static GuardPost BestSpot(List<Collider> objects, Vector3 player, float yaw, float window, float minRange, float maxRange,
            Vector3? threat, bool indoors, List<GuardPost> taken, string kind, System.Func<Vector3, bool> accept = null, float? lineYaw = null,
            IReadOnlyList<PlanDoor> doors = null)
        {
            var search = new SpotSearch();
            foreach (var _ in BestSpotSteps(search, objects, player, yaw, window, minRange, maxRange, threat, indoors, taken, kind, accept, lineYaw, doors))
            {
            }
            return search.Best;
        }

        /// <summary>
        /// The best post in a sector, as steps (one per SPOT_BATCH candidates): centred on
        /// <paramref name="yaw"/>, <paramref name="window"/> degrees either side, between the two ranges
        /// from the player, at least MIN_POST_SPACING m from posts already taken, and reachable from the
        /// player (indoors on a straight navmesh line, outdoors by a short path). With
        /// <paramref name="lineYaw"/>, a spot within LineOfFireClearance degrees of that bearing is refused.
        /// Since fork v21, with <paramref name="doors"/>, a spot in a door zone is refused unless it can be that zone's long angle
        /// (DoorZones.Allows). The result's Best is null when no candidate qualifies.
        /// </summary>
        /// <param name="result">Receives the best spot and its score.</param>
        /// <param name="objects">The cover objects near the player (CollectObjects).</param>
        /// <param name="accept">An extra test a candidate must pass, run after the others; null accepts all.</param>
        /// <param name="lineYaw">The player's line of fire to keep clear, or null (indoor approach and gap posts).</param>
        /// <param name="doors">The plan's door zones, or null (build 20's rules).</param>
        /// <param name="guardedZones">Per zone, whether an approach guard watches it (no long angle there); null for none.</param>
        private static IEnumerable<PlanPhase> BestSpotSteps(SpotSearch result, List<Collider> objects, Vector3 player, float yaw, float window, float minRange, float maxRange,
            Vector3? threat, bool indoors, List<GuardPost> taken, string kind, System.Func<Vector3, bool> accept = null, float? lineYaw = null,
            IReadOnlyList<PlanDoor> doors = null, IReadOnlyList<bool> guardedZones = null)
        {
            var sector = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var guarded = threat ?? player + sector * 40f;
            var objectsTried = 0;
            var candidates = 0;
            var others = doors != null ? SpotsOf(taken, null) : null;

            foreach (var collider in objects)
            {
                if (collider == null || objectsTried >= MAX_OBJECTS_PER_POST)
                {
                    continue;
                }
                var bounds = collider.bounds;
                var center = bounds.center;
                var fromPlayer = center - player;
                fromPlayer.y = 0f;
                var distance = fromPlayer.magnitude;
                if (distance < minRange - 1f || distance > maxRange + 1f
                    || GuardFormation.AngleBetween(GuardFormation.YawOf(fromPlayer.x, fromPlayer.z), yaw) > window)
                {
                    continue;
                }
                var away = center - guarded;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f)
                {
                    continue;
                }
                objectsTried++;
                var halfWidth = Mathf.Sqrt(bounds.size.x * bounds.size.x + bounds.size.z * bounds.size.z) * 0.5f;
                var baseY = Mathf.Clamp(bounds.min.y, player.y - 3f, player.y + 1f);
                Consider(new Vector3(center.x, baseY, center.z) + away.normalized * Mathf.Min(halfWidth + 0.6f, 3f));
                if (++candidates % SPOT_BATCH == 0)
                {
                    yield return PlanPhase.Spots;
                }
            }

            for (var i = 0; i < 16; i++)
            {
                var direction = Quaternion.Euler(0f, yaw + Random.Range(-window, window), 0f) * Vector3.forward;
                Consider(player + direction * Random.Range(minRange, maxRange));
                if (++candidates % SPOT_BATCH == 0)
                {
                    yield return PlanPhase.Spots;
                }
            }
            yield return PlanPhase.Spots;

            void Consider(Vector3 raw)
            {
                if (!NavMesh.SamplePosition(raw, out var hit, 2f, NavMesh.AllAreas))
                {
                    return;
                }
                var p = hit.position;
                var fromPlayer = p - player;
                fromPlayer.y = 0f;
                var distance = fromPlayer.magnitude;
                if (distance < Mathf.Max(1.5f, minRange - 1f) || distance > maxRange + 1.5f)
                {
                    return;
                }
                if (lineYaw.HasValue && !GuardFormation.ClearOfLineOfFire(GuardFormation.YawOf(fromPlayer.x, fromPlayer.z), lineYaw.Value, _formation))
                {
                    return;
                }
                foreach (var other in taken)
                {
                    if ((other.Spot - p).sqrMagnitude < MIN_POST_SPACING * MIN_POST_SPACING)
                    {
                        return;
                    }
                }
                if (!(indoors ? C2Nav.IsInPlayersSpace(player, p) : C2Nav.IsNearPlayerOnFoot(player, p)))
                {
                    return;
                }
                if (accept != null && !accept(p))
                {
                    return;
                }
                var watch = sector;
                if (threat.HasValue)
                {
                    watch = threat.Value - p;
                    watch.y = 0f;
                    watch = watch.sqrMagnitude > 0.01f ? watch.normalized : sector;
                }
                var tag = PostTag.None;
                var number = 0;
                if (doors != null)
                {
                    var verdict = DoorZones.Allows(doors, ToV3(player), ToV3(p), watch.x, watch.z, others, guardedZones, _viewProbe, _doorSettings, out var zone);
                    if (verdict == DoorSpot.Refused)
                    {
                        return;
                    }
                    if (verdict == DoorSpot.LongAngle)
                    {
                        tag = PostTag.LongAngle;
                        number = zone + 1;
                    }
                }
                var score = C2Nav.ScoreCover(p, watch, out var covered);
                score -= GuardFormation.AngleBetween(GuardFormation.YawOf(fromPlayer.x, fromPlayer.z), yaw) / Mathf.Max(window, 1f) * 0.75f;
                score -= Mathf.Abs(distance - (minRange + maxRange) * 0.5f) / Mathf.Max(maxRange, 1f) * 0.5f;
                score -= Random.value * 0.05f;
                if (score > result.BestScore)
                {
                    result.BestScore = score;
                    result.Best = new GuardPost { Spot = p, Watch = watch, Covered = covered, Kind = kind, SectorYaw = yaw, Tag = tag, Doorway = number };
                }
            }
        }

        /// <summary>Fork v21: the spots of the posts already taken (without <paramref name="except"/>), for the long-angle test.</summary>
        private static List<V3> SpotsOf(List<GuardPost> taken, GuardPost except)
        {
            var spots = new List<V3>(taken.Count);
            foreach (var post in taken)
            {
                if (post != except)
                {
                    spots.Add(ToV3(post.Spot));
                }
            }
            return spots;
        }

        /// <summary>
        /// Fork v21: the clear distance (m), at crouched eye height, from a spot along a horizontal direction, up to
        /// DoorZones.LONG_ANGLE_METRES: the long-angle view test.
        /// </summary>
        private static float ClearView(V3 spot, float directionX, float directionZ)
        {
            var direction = new Vector3(directionX, 0f, directionZ).normalized;
            var origin = new Vector3(spot.X, spot.Y + CROUCHED_EYE, spot.Z);
            return Physics.Raycast(origin, direction, out var hit, DoorZones.LONG_ANGLE_METRES, LayersMaskController.HighPolyWithTerrainMask)
                ? hit.distance
                : DoorZones.LONG_ANGLE_METRES;
        }

        /// <summary>A UnityEngine.Vector3 as the core's V3.</summary>
        private static V3 ToV3(Vector3 v)
        {
            return new V3(v.x, v.y, v.z);
        }

        /// <summary>
        /// Indoors (fork v9), as steps: traces navmesh routes from the player to points 12-35 m away
        /// (other floors included) and walks each one (WalkRoute) to where it leaves the player's space,
        /// moved back to the narrowest point just before it (IndoorApproaches.ApproachPoint: the doorway).
        /// Those points group into approaches (GuardFormation.ClusterExits), IndoorApproaches.GuardOrder
        /// decides which approaches get guards (a second guard on the busiest ones before the minor ones),
        /// and ApproachPostSteps finds each guard a spot beside the opening with a view of it. Spare bots
        /// take the widest gaps. The result's Succeeded is false (posts untouched) when there are too few
        /// routes, the room is open (most routes stay in view), or no approach got a post; the caller then
        /// uses the even detail or the solo post. Sets the job's IndoorReport either way. Runs up to
        /// MAX_ROUTES path queries plus navmesh and physics casts along each route, a few per step.
        /// </summary>
        private static IEnumerable<PlanPhase> ApproachSteps(GuardPlanJob job, ApproachResult result, Vector3 player, float lookYaw, int botCount, float minRange, float maxRange)
        {
            var report = new StringBuilder("indoor approaches: ");
            foreach (var step in TraceApproachSteps(job, result, player, lookYaw, botCount, minRange, maxRange, report))
            {
                yield return step;
            }
            job.IndoorReport = report.ToString();
        }

        /// <summary>ApproachSteps' work; writes what it found and decided to <paramref name="report"/>.</summary>
        private static IEnumerable<PlanPhase> TraceApproachSteps(GuardPlanJob job, ApproachResult result, Vector3 player, float lookYaw, int botCount, float minRange, float maxRange, StringBuilder report)
        {
            var posts = job.Posts;
            if (!NavMesh.SamplePosition(player, out var start, 1.5f, NavMesh.AllAreas))
            {
                report.Append("you are off the navmesh, using the even detail");
                yield break;
            }
            var vertices = CommandUtils.GetNavMeshVertices();
            if (vertices == null || vertices.Length == 0)
            {
                report.Append("no navmesh triangulation, using the even detail");
                yield break;
            }

            var cells = job.Cells;
            var destinations = job.Destinations;
            var exits = job.Exits;
            var beyond = job.Beyond;
            var exitWidths = job.ExitWidths;
            cells.Clear();
            destinations.Clear();
            for (var vi = 0; vi < vertices.Length; vi++)
            {
                if (vi > 0 && (vi & (SCAN_CHUNK - 1)) == 0)
                {
                    yield return PlanPhase.Scan;
                }
                var v = vertices[vi];
                var dx = v.x - player.x;
                var dz = v.z - player.z;
                var flatSq = dx * dx + dz * dz;
                if (flatSq < DESTINATION_MIN * DESTINATION_MIN || flatSq > DESTINATION_MAX * DESTINATION_MAX
                    || Mathf.Abs(v.y - player.y) > DESTINATION_MAX_HEIGHT)
                {
                    continue;
                }
                if (cells.Add((Mathf.FloorToInt(v.x / 5f), Mathf.FloorToInt(v.y / 3f), Mathf.FloorToInt(v.z / 5f))))
                {
                    destinations.Add(v);
                }
            }
            yield return PlanPhase.Scan;

            exits.Clear();
            beyond.Clear();
            exitWidths.Clear();
            var path = new NavMeshPath();
            var eye = player + Vector3.up * EYE_HEIGHT;
            var stride = Mathf.Max(1, destinations.Count / MAX_ROUTES);
            int traced = 0, stayed = 0;
            for (var i = 0; i < destinations.Count && traced < MAX_ROUTES; i += stride)
            {
                if (NavMesh.CalculatePath(start.position, destinations[i], NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
                {
                    traced++;
                    var corners = path.corners;
                    WalkRoute(start.position, eye, player.y, corners);
                    var exit = IndoorApproaches.FindExit(_inSpace, _indoor);
                    if (exit < 0)
                    {
                        stayed++;
                    }
                    else
                    {
                        _widths.Clear();
                        var lookBack = Mathf.FloorToInt(_indoor.DoorLookBack / _indoor.SampleStep + 1e-4f);
                        for (var s = 0; s < _samples.Count; s++)
                        {
                            _widths.Add(s >= 1 && s <= exit && s >= exit - lookBack ? WidthAt(s) : float.NaN);
                        }
                        var point = IndoorApproaches.ApproachPoint(_widths, exit, _indoor);
                        var at = _samples[point];
                        if (!PointAlong(start.position, corners, point * _indoor.SampleStep + BEYOND_PAST_APPROACH, out var beyondPoint))
                        {
                            beyondPoint = corners[corners.Length - 1];
                        }
                        exits.Add(new V3(at.x, at.y, at.z));
                        beyond.Add(beyondPoint);
                        exitWidths.Add(float.IsNaN(_widths[point]) ? WidthAt(point) : _widths[point]);
                    }
                }
                yield return PlanPhase.Routes;
            }
            var left = exits.Count;
            report.Append($"{traced} route(s) traced, {left} left your space, {stayed} stayed in view");
            var playerV3 = new V3(player.x, player.y, player.z);
            var approaches = GuardFormation.ClusterExits(exits, playerV3, _formation);
            if (job.DoorSet != null && left > 0)
            {
                // Fork v21: the doorways this trace found join the plan's zones, and the squad's later plans'.
                var found = new List<DoorZone>();
                foreach (var approach in approaches)
                {
                    Describe(approach, out var at, out var into, out var look, out var wide);
                    if (look == ApproachKind.Doorway && DoorZones.TryTraced(ToV3(at), ToV3(into), wide, out var zone))
                    {
                        found.Add(zone);
                    }
                }
                job.TracedDoors = found;
                DoorZones.Gather(job.DoorSet.Links, found, playerV3, _doorSettings, job.Doors);
            }
            if (traced > 0)
            {
                // Fork v21.1: what the routes found, kept for Defend Me, whatever this plan goes on to do with it.
                job.Analysis = new ApproachMap(playerV3);
                foreach (var approach in approaches)
                {
                    Describe(approach, out var at, out var into, out var look, out var wide);
                    var past = new List<V3>(approach.Members.Count);
                    foreach (var member in approach.Members)
                    {
                        past.Add(ToV3(beyond[member]));
                    }
                    job.Analysis.Ways.Add(new WayIn(ToV3(at), ToV3(into), look, wide, approach.Weight, past));
                }
                if (job.TracedDoors != null)
                {
                    job.Analysis.Doors.AddRange(job.TracedDoors);
                }
            }
            if (job.AnalysisOnly)
            {
                report.Append("; kept the ways in");
                yield break;
            }
            if (traced < MIN_ROUTES || left == 0)
            {
                report.Append(left == 0 && traced >= MIN_ROUTES ? "; no way out found" : "; too few routes").Append(", using the even detail");
                yield break;
            }
            if (IndoorApproaches.IsOpenRoom(traced, stayed, _indoor))
            {
                report.Append("; an open room, using the even detail");
                yield break;
            }

            // The whole ranked list, not just botCount entries, so a bot whose approach offers no spot
            // tries the next one in rank instead of going straight to a gap.
            var order = IndoorApproaches.GuardOrder(approaches, lookYaw, approaches.Count * 2, _indoor);
            var guards = new int[approaches.Count];
            var outcome = new string[approaches.Count];
            var partnerSides = new int[approaches.Count];
            var coveredYaws = new List<float>();
            // Fork v21: guards per doorway (a door zone, or an approach in none), and each doorway's first guard for the stack.
            var doors = job.DoorSet != null ? job.Doors : null;
            var doorGuards = new DoorGuards();
            var fronts = new Dictionary<int, (GuardPost Post, PostRequest Request)>();
            foreach (var index in order)
            {
                if (posts.Count >= botCount)
                {
                    break;
                }
                var approach = approaches[index];
                Describe(approach, out var point, out var inward, out var kind, out var width);
                var door = doors != null ? DoorZones.IndexAt(doors, ToV3(point)) : -1;
                var key = DoorGuards.Key(index, door);
                PostRequest request;
                if (doors != null && fronts.TryGetValue(key, out var first))
                {
                    // The doorway's second guard stacks behind the first, or goes elsewhere; no doorway gets a third, and no one
                    // stacks behind a long angle.
                    if (!doorGuards.MayAdd(key) || first.Post.Tag == PostTag.LongAngle)
                    {
                        continue;
                    }
                    request = first.Request.StackBehind(first.Post);
                }
                else
                {
                    request = new PostRequest { Point = point, Inward = inward, Door = door, PartnerSide = doors != null ? 0 : partnerSides[index] };
                    if (doors == null)
                    {
                        request.Profile = IndoorApproaches.OpenProfile(_indoor);
                    }
                    else
                    {
                        request.Profile = IndoorApproaches.ProfileFor(kind, door >= 0, _indoor);
                        request.WatchesDoorway = door >= 0 || kind == ApproachKind.Doorway;
                        if (door >= 0)
                        {
                            DoorZones.FrameSides(doors[door].Zone, out request.FrameA, out request.FrameB);
                        }
                        else
                        {
                            var across = Vector3.Cross(Vector3.up, inward) * (width * 0.5f);
                            request.FrameA = ToV3(point - across);
                            request.FrameB = ToV3(point + across);
                        }
                    }
                }
                var search = new PostSearch();
                foreach (var step in ApproachPostSteps(search, player, request, maxRange, posts, doors))
                {
                    yield return step;
                }
                var post = search.Best;
                if (post == null)
                {
                    outcome[index] ??= search.Why;
                    continue;
                }
                posts.Add(post);
                coveredYaws.Add(approach.Yaw);
                guards[index]++;
                if (doors != null)
                {
                    doorGuards.Add(key);
                    if (request.Front == null)
                    {
                        fronts[key] = (post, request);
                    }
                    else
                    {
                        request.Front.Tag = PostTag.StackFront;
                        request.Front.Pose = DoorStack.PoseFor(PostTag.StackFront);
                        post.Tag = PostTag.StackBack;
                        post.Pose = DoorStack.PoseFor(PostTag.StackBack);
                    }
                }
                else if (partnerSides[index] == 0)
                {
                    partnerSides[index] = IndoorApproaches.SideOf(new V3(post.Spot.x, post.Spot.y, post.Spot.z),
                        new V3(point.x, point.y, point.z), new V3(inward.x, 0f, inward.z));
                    if (partnerSides[index] == 0)
                    {
                        partnerSides[index] = 1;
                    }
                }
            }

            report.Append($"; {approaches.Count} approach(es): ");
            for (var a = 0; a < approaches.Count; a++)
            {
                var approach = approaches[a];
                Describe(approach, out var point, out _, out var kind, out _);
                var flat = point - player;
                flat.y = 0f;
                var turn = GuardFormation.Normalize(approach.Yaw - lookYaw);
                var bearing = turn > 180f ? $"{360f - turn:0} deg left" : $"{turn:0} deg right";
                var door = doors != null ? DoorZones.IndexAt(doors, ToV3(point)) : -1;
                var status = guards[a] >= 2 ? "guarded twice" : guards[a] == 1 ? "guarded"
                    : door >= 0 && doorGuards.Count(door) > 0 ? "guarded with its doorway"
                    : outcome[a] != null ? $"unguarded ({outcome[a]})" : "unguarded (no bot left)";
                report.Append(a == 0 ? "" : ", ").Append($"{kind.ToString().ToLowerInvariant()} {approach.Weight} route(s) {flat.magnitude:0} m {bearing} {status}");
            }
            if (posts.Count == 0)
            {
                report.Append("; no post found, using the even detail");
                yield break;
            }

            // Fork v21: a doorway the approach guards watch gets no long angle (it would be a third bot in their line).
            bool[] guardedZones = null;
            if (doors != null)
            {
                guardedZones = new bool[doors.Count];
                for (var i = 0; i < guardedZones.Length; i++)
                {
                    guardedZones[i] = doorGuards.Count(i) > 0;
                }
            }
            var yaws = GuardFormation.FillGaps(coveredYaws, botCount, lookYaw);
            for (var i = coveredYaws.Count; i < yaws.Count && posts.Count < botCount; i++)
            {
                var gap = new SpotSearch();
                foreach (var step in BestSpotSteps(gap, job.Objects, player, yaws[i], 45f, Mathf.Min(minRange, 2f), maxRange, null, true, posts, "gap",
                    doors: doors, guardedZones: guardedZones))
                {
                    yield return step;
                }
                AddIfFound(posts, gap.Best);
            }
            result.Succeeded = true;

            // An approach's averaged point, the direction from it into the player's room (against the way
            // its routes leave), what it looks like (IndoorApproaches.Classify) and its average width.
            void Describe(Approach approach, out Vector3 point, out Vector3 inward, out ApproachKind kind, out float width)
            {
                point = new Vector3(approach.Exit.X, approach.Exit.Y, approach.Exit.Z);
                var beyondSum = Vector3.zero;
                var widthSum = 0f;
                foreach (var member in approach.Members)
                {
                    beyondSum += beyond[member];
                    widthSum += exitWidths[member];
                }
                var beyondAvg = beyondSum / approach.Members.Count;
                inward = point - beyondAvg;
                inward.y = 0f;
                if (inward.sqrMagnitude < 0.01f)
                {
                    inward = player - point;
                    inward.y = 0f;
                }
                inward = inward.sqrMagnitude > 0.0001f ? inward.normalized : Vector3.forward;
                width = widthSum / approach.Members.Count;
                kind = IndoorApproaches.Classify(width, beyondAvg.y - point.y, _indoor);
            }
        }

        /// <summary>
        /// Samples a route every IndoorPlanSettings.SampleStep m from <paramref name="start"/> into
        /// _samples, with whether each point is in the player's space into _inSpace: within
        /// MAX_HEIGHT_FOR_SPACE m of the player's height, and either a straight navmesh line from the
        /// player or an unobstructed line of sight from the player's eyes at chest height (StraightOrSeen,
        /// so a table or a pillar does not end the room). Stops once the route has stayed out for OutRun m,
        /// or after EXIT_SCAN_MAX m plus OutRun. Runs inside one step, so _samples, _inSpace and _widths are
        /// free for the next route.
        /// </summary>
        private static void WalkRoute(Vector3 start, Vector3 eye, float playerY, Vector3[] corners)
        {
            _samples.Clear();
            _inSpace.Clear();
            var step = _indoor.SampleStep;
            var needed = Mathf.Max(1, Mathf.CeilToInt(_indoor.OutRun / step - 1e-4f));
            var limit = EXIT_SCAN_MAX + _indoor.OutRun;
            var outCount = 0;
            var previous = start;
            var travelled = 0f;
            var nextAt = 0f;
            _samples.Add(start);
            _inSpace.Add(true);
            nextAt += step;
            foreach (var corner in corners)
            {
                var segment = Vector3.Distance(previous, corner);
                while (segment > 0.001f && nextAt <= travelled + segment && nextAt <= limit)
                {
                    var p = Vector3.Lerp(previous, corner, (nextAt - travelled) / segment);
                    var inside = Mathf.Abs(p.y - playerY) <= MAX_HEIGHT_FOR_SPACE && StraightOrSeen(start, eye, p);
                    _samples.Add(p);
                    _inSpace.Add(inside);
                    outCount = inside ? 0 : outCount + 1;
                    if (outCount >= needed)
                    {
                        return;
                    }
                    nextAt += step;
                }
                travelled += segment;
                previous = corner;
                if (nextAt > limit)
                {
                    return;
                }
            }
        }

        /// <summary>
        /// The indoor planner's two lines from the player to a point: a straight navmesh line from <paramref name="start"/>, or an
        /// unobstructed line of sight from <paramref name="eye"/> to chest height above the point. A route point within
        /// MAX_HEIGHT_FOR_SPACE m of the player's height with either is in the player's space (WalkRoute); since fork v21.1 an
        /// outer post may have neither (YourSpace). One navmesh raycast, and a linecast when that is blocked.
        /// </summary>
        private static bool StraightOrSeen(Vector3 start, Vector3 eye, Vector3 p)
        {
            return !NavMesh.Raycast(start, p, out _, NavMesh.AllAreas)
                || !Physics.Linecast(eye, p + Vector3.up * CHEST_HEIGHT, LayersMaskController.HighPolyWithTerrainMask);
        }

        /// <summary>
        /// Free width (m) across the route at sample <paramref name="index"/> of _samples: hard geometry
        /// to the left plus to the right at 1 m height, each capped at WIDTH_PROBE m (so open floor
        /// measures 2 x WIDTH_PROBE). Two raycasts.
        /// </summary>
        private static float WidthAt(int index)
        {
            var before = _samples[Mathf.Max(0, index - 1)];
            var after = _samples[Mathf.Min(_samples.Count - 1, index + 1)];
            var along = after - before;
            along.y = 0f;
            if (along.sqrMagnitude < 0.0001f)
            {
                return WIDTH_PROBE * 2f;
            }
            var side = Vector3.Cross(Vector3.up, along.normalized);
            var origin = _samples[index] + Vector3.up;
            var hard = LayersMaskController.HighPolyWithTerrainMask;
            var right = Physics.Raycast(origin, side, out var r, WIDTH_PROBE, hard) ? r.distance : WIDTH_PROBE;
            var leftSide = Physics.Raycast(origin, -side, out var l, WIDTH_PROBE, hard) ? l.distance : WIDTH_PROBE;
            return right + leftSide;
        }

        /// <summary>
        /// A post watching one approach (fork v9), as steps (one per candidate): candidates on the profile's rings and angles
        /// around the approach point, or (fork v21, a doorway's second guard) the spots behind the first one (DoorStack.Candidates),
        /// each needing to be on the navmesh on the player's floor, within <paramref name="maxRange"/> m of the player, clear of the
        /// other posts (a stack's front bot excepted), in the player's space, not in a door zone (fork v21, DoorZones.Allows; the
        /// back bot of a stack never) and with a view of the approach at crouched eye height, or for a back bot along its standing
        /// line (DoorStack.Line). IndoorApproaches.ScorePost ranks the survivors (cover, a wall beside, an angle off the axis; up to
        /// build 20, the other side from a first guard) and refuses a back spot that does not fit the stack. The post watches the
        /// approach point. The result's Best is null when nothing qualifies; its Why then says where the candidates fell out.
        /// </summary>
        /// <param name="request">The approach, its profile and (a stack) the front bot.</param>
        /// <param name="doors">The plan's door zones, or null (build 20's rules).</param>
        private static IEnumerable<PlanPhase> ApproachPostSteps(PostSearch search, Vector3 player, PostRequest request, float maxRange,
            List<GuardPost> taken, IReadOnlyList<PlanDoor> doors)
        {
            var hard = LayersMaskController.HighPolyWithTerrainMask;
            var point = request.Point;
            var inward = request.Inward;
            var profile = request.Profile;
            var front = request.Front;
            var pointV3 = new V3(point.x, point.y, point.z);
            var inwardV3 = new V3(inward.x, 0f, inward.z);
            var playerV3 = new V3(player.x, player.y, player.z);
            var others = doors != null ? SpotsOf(taken, front) : null;
            var bestScore = float.NegativeInfinity;
            GuardPost best = null;
            int tries = 0, offMesh = 0, tooFar = 0, crowded = 0, outside = 0, noView = 0, badAngle = 0, inDoorway = 0;

            foreach (var raw in PostSpots(request))
            {
                // One step per candidate (the previous candidate's work ends here); see SPOT_BATCH.
                if (tries > 0)
                {
                    yield return PlanPhase.Posts;
                }
                tries++;
                if (!NavMesh.SamplePosition(raw, out var hit, 0.6f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - player.y) > MAX_HEIGHT_FOR_SPACE)
                {
                    offMesh++;
                    continue;
                }
                var p = hit.position;
                var fromPlayer = p - player;
                fromPlayer.y = 0f;
                if (fromPlayer.magnitude > maxRange)
                {
                    tooFar++;
                    continue;
                }
                var tooClose = false;
                foreach (var other in taken)
                {
                    tooClose |= DoorStack.TooClose(ToV3(p), ToV3(other.Spot), other == front, MIN_POST_SPACING);
                }
                if (tooClose)
                {
                    crowded++;
                    continue;
                }
                if (!C2Nav.IsInPlayersSpace(player, p))
                {
                    outside++;
                    continue;
                }
                var watch = point - p;
                watch.y = 0f;
                watch = watch.sqrMagnitude > 0.01f ? watch.normalized : -inward;
                var tag = PostTag.None;
                var number = request.Door + 1;
                if (doors != null)
                {
                    var verdict = DoorZones.Allows(doors, playerV3, new V3(p.x, p.y, p.z), watch.x, watch.z, others, null, _viewProbe, _doorSettings, out var zone);
                    if (verdict == DoorSpot.Refused || (front != null && verdict != DoorSpot.Clear))
                    {
                        inDoorway++;
                        continue;
                    }
                    if (verdict == DoorSpot.LongAngle)
                    {
                        tag = PostTag.LongAngle;
                        number = zone + 1;
                    }
                }
                var blocked = front == null
                    ? Physics.Linecast(p + Vector3.up * CROUCHED_EYE, point + Vector3.up * CROUCHED_EYE, hard)
                    : Physics.Linecast(p + Vector3.up * DoorStack.FIRE_PORT, point + Vector3.up * DoorStack.TARGET_HEIGHT, hard);
                if (blocked)
                {
                    noView++;
                    continue;
                }
                var cover = C2Nav.ScoreCover(p, watch, out var covered);
                var side = Vector3.Cross(Vector3.up, watch);
                var wall = profile.FrameClearance > 0f
                    ? WallScores(p, side, request, hard) || WallScores(p, -side, request, hard)
                    : Physics.Raycast(p + Vector3.up, side, 1f, hard) || Physics.Raycast(p + Vector3.up, -side, 1f, hard);
                var candidate = new PostCandidate { Spot = new V3(p.x, p.y, p.z), Cover = cover, WallBeside = wall, SightClear = true };
                var score = IndoorApproaches.ScorePost(candidate, pointV3, inwardV3, playerV3, request.PartnerSide, profile,
                    front != null ? ToV3(front.Spot) : (V3?)null, _indoor) - Random.value * 0.05f;
                if (float.IsNegativeInfinity(score))
                {
                    badAngle++;
                    continue;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = new GuardPost
                    {
                        Spot = p, Watch = watch, Covered = covered, Kind = "approach", SectorYaw = GuardFormation.YawOf(fromPlayer.x, fromPlayer.z),
                        Tag = tag, Doorway = number, WatchesDoorway = request.WatchesDoorway, DoorwayPoint = point, DoorwayInward = inward,
                    };
                }
            }
            yield return PlanPhase.Posts;
            search.Best = best;
            search.Why = best != null ? null
                : $"no {(front != null ? "stack " : "")}spot: {tries} tries, {offMesh} off the navmesh or on another floor, {tooFar} too far from you, {crowded} beside another post, "
                    + $"{outside} outside your space, {(doors != null ? $"{inDoorway} in a doorway, " : "")}{noView} with no view of it, {badAngle} too close, too far or in your way";
        }

        /// <summary>
        /// The spots ApproachPostSteps tries for one request, in order: the profile's rings (nearest first) and angles around the
        /// approach point, or, behind a stack's front bot, DoorStack.Candidates.
        /// </summary>
        private static List<Vector3> PostSpots(PostRequest request)
        {
            var spots = new List<Vector3>();
            if (request.Front == null)
            {
                foreach (var distance in request.Profile.Rings)
                {
                    foreach (var angle in request.Profile.Angles)
                    {
                        spots.Add(request.Point + Quaternion.Euler(0f, angle, 0f) * request.Inward * distance);
                    }
                }
                return spots;
            }
            var behind = new List<V3>();
            DoorStack.Candidates(ToV3(request.Front.Spot), ToV3(request.Point), ToV3(request.Inward), request.PartnerSide, behind);
            foreach (var spot in behind)
            {
                spots.Add(new Vector3(spot.X, spot.Y, spot.Z));
            }
            return spots;
        }

        /// <summary>
        /// Fork v21, the doorway profile: a wall within 1 m beside a post in one direction, farther than the profile's frame
        /// clearance from the opening's frame (IndoorApproaches.WallCounts).
        /// </summary>
        private static bool WallScores(Vector3 spot, Vector3 direction, PostRequest request, int hard)
        {
            return Physics.Raycast(spot + Vector3.up, direction, out var hit, 1f, hard)
                && IndoorApproaches.WallCounts(ToV3(hit.point), request.FrameA, request.FrameB, request.Profile.FrameClearance);
        }

        /// <summary>
        /// Collects colliders near the player that can serve as cover into <paramref name="into"/>, using
        /// SAIN's cover-finder rules (layers Terrain, HighPolyCollider and Foliage; at least 0.75 m tall and
        /// 0.25 m wide), minus anything wider than OBJECT_MAX_WIDTH and anything floating above the player's
        /// head (tree canopies) or well below their feet. Runs in one go, so the shared collider buffer is
        /// free again when it returns.
        /// </summary>
        /// <param name="into">Cleared, then filled; each plan job and the Defend Me plans keep their own list.</param>
        private static void CollectObjects(Vector3 player, float radius, List<Collider> into)
        {
            into.Clear();
            var count = Physics.OverlapSphereNonAlloc(player + Vector3.up, radius, _colliders,
                LayersMaskController.HighPolyWithTerrainNoGrassMask, QueryTriggerInteraction.Collide);
            for (var i = 0; i < count; i++)
            {
                var collider = _colliders[i];
                _colliders[i] = null;
                if (collider == null)
                {
                    continue;
                }
                var bounds = collider.bounds;
                var size = bounds.size;
                if (size.y < OBJECT_MIN_HEIGHT || (size.x < OBJECT_MIN_WIDTH && size.z < OBJECT_MIN_WIDTH)
                    || size.x > OBJECT_MAX_WIDTH || size.z > OBJECT_MAX_WIDTH)
                {
                    continue;
                }
                if (bounds.min.y > player.y + 1f || bounds.max.y < player.y - 1f)
                {
                    continue;
                }
                into.Add(collider);
            }
        }

        /// <summary>The point <paramref name="distance"/> m along a path (start, then corners); false when the path is shorter.</summary>
        private static bool PointAlong(Vector3 start, Vector3[] corners, float distance, out Vector3 point)
        {
            var previous = start;
            var travelled = 0f;
            foreach (var corner in corners)
            {
                var segment = Vector3.Distance(previous, corner);
                if (travelled + segment >= distance && segment > 0.001f)
                {
                    point = Vector3.Lerp(previous, corner, (distance - travelled) / segment);
                    return true;
                }
                travelled += segment;
                previous = corner;
            }
            point = default;
            return false;
        }

        /// <summary>
        /// For the diagnostic log only: one bot's post as planned, e.g. "detail post 9 m from you, 45 deg
        /// right of your view, with cover (bush); walk 11 m". Flags a post the bot has no complete navmesh
        /// path to, since the bot then stops short of it. Since fork v21 a doorway post's line ends with the doorway it watches and
        /// its tag (DoorStack.PostText); since fork v21.1 a Defend Me outer post's walk is followed by "(outside, doorway, 5 routes)"
        /// (DefendOverflow.PostText), before any doorway words; since fork v23.1 a held area's post line says where it watches
        /// against the area's facing (AreaRules.WatchClause), and since fork v24 a line whose scan half-width is wider than the look
        /// scan's default ends with it (LookScan.ScanClause). Runs one path query.
        /// </summary>
        /// <param name="player">The player's position when the plan was made.</param>
        /// <param name="look">The player's view direction then; for a held area's post, the area's facing.</param>
        /// <param name="botPos">The bot's position.</param>
        /// <param name="post">The bot's post, or null when the plan left it without one.</param>
        internal static string DescribePost(Vector3 player, Vector3 look, Vector3 botPos, GuardPost post)
        {
            if (post == null)
            {
                return "no post (follows you instead)";
            }
            var toPost = post.Spot - player;
            toPost.y = 0f;
            look.y = 0f;
            var angle = look.sqrMagnitude > 0.0001f && toPost.sqrMagnitude > 0.0001f ? Vector3.SignedAngle(look, toPost, Vector3.up) : 0f;
            var path = new NavMeshPath();
            string walk;
            if (!NavMesh.CalculatePath(botPos, post.Spot, NavMesh.AllAreas, path))
            {
                walk = "NO PATH from the bot";
            }
            else if (path.status != NavMeshPathStatus.PathComplete)
            {
                walk = "NO COMPLETE PATH from the bot (it will stop short)";
            }
            else
            {
                walk = $"walk {C2Nav.PathLength(botPos, path.corners):0} m";
            }
            var fromDoor = post.Spot - post.DoorwayPoint;
            fromDoor.y = 0f;
            var offAxis = post.WatchesDoorway && fromDoor.sqrMagnitude > 0.0001f ? Mathf.Abs(Vector3.SignedAngle(post.DoorwayInward, fromDoor, Vector3.up)) : 0f;
            return $"{post.Kind} post {toPost.magnitude:0} m from you, {Mathf.Abs(angle):0} deg {(angle >= 0f ? "right" : "left")} of your view, "
                + $"{(post.Covered ? "with" : "without")} cover ({C2Nav.DescribeCover(post.Spot, post.Watch)}); {walk}"
                + (post.Outer != null ? DefendOverflow.PostText(post.Outer) : "")
                + DoorStack.PostText(post.Tag, post.Doorway, post.WatchesDoorway, fromDoor.magnitude, offAxis)
                + (post.Kind == AREA_KIND
                    ? AreaRules.WatchClause(GuardFormation.YawOf(post.Watch.x, post.Watch.z), GuardFormation.YawOf(look.x, look.z))
                    : "")
                + LookScan.ScanClause(post.ScanHalfWidth);
        }

        /// <summary>Fork v24: adds a Defend or area ring post, when one was found, with its sector's scan half-width.</summary>
        private static void AddRingPost(List<GuardPost> posts, GuardPost post, float scanHalfWidth)
        {
            if (post != null)
            {
                post.ScanHalfWidth = scanHalfWidth;
                posts.Add(post);
            }
        }

        /// <summary>Adds a post when one was found.</summary>
        private static void AddIfFound(List<GuardPost> posts, GuardPost post)
        {
            if (post != null)
            {
                posts.Add(post);
            }
        }
    }
}
