// DoorStack.cs -- fork v21: two carry bots on one doorway stack on one side of it, one behind the other: where the second one may
// stand, the pose each takes, and how many bots one doorway gets.
//
// Callers: Core/IndoorApproaches.cs ScorePost refuses a second guard's spot that fails Fits or LineClears and prefers one that
// ClearsStanding; C2Sain/GuardPlanner.cs (ApproachPostSteps) tries the spots Candidates gives, keeps the count per doorway
// (DoorGuards) and tags the two posts (PostTag, PoseFor) and writes their line's end (PostText); C2Sain/Logics/GuardLogics.cs
// takes a post's pose. Unity-free so the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it. Reads
// and writes no files.
//
// Why (PLAN-BUILD-21.md D, the user's request of 2026-11-28): "for two or more personnel covering an entryway, the frontliners
// crouch down so the backliners can shoot over them", and one guard on each side of a doorway puts each in the other's line of
// fire. Up to build 20 a second guard scored +1.5 on the side opposite the first.
//
// The back spot's box is measured from the front bot's sight line (the opening's centre through the front post). The plan's first
// box, "0.6-0.9 m farther from the door's axis", put the back bot almost straight behind a front post 30-40 degrees off the axis:
// its line passes about 0.31 m above a crouched front, short of FriendlyLine's 0.45 m, so only 29% of that box's spots cleared a
// crouched front and 18% a standing one (a replica of FriendlyLine.Blocked, front posts 2.5-5.5 m out at 30-60 degrees,
// 2026-11-29). Two boxes from the sight line replaced it: 0.6-0.9 m out (100% / 88%, the bot behavior session's choice) and
// 0.5-0.7 m out (97% / 47%). The user chose 0.5-0.7 m on 2026-11-29. Of 30 front spots (2.5-6 m, 25-75 degrees), with the
// standing preference, 29 get a back spot clearing even a standing front under either box; the margin over the 0.45 m clearance is
// about 7 cm (median) at 0.5-0.7 m against 23 cm at 0.6-0.9 m, so a bot standing a little off its post blocks more often here
// (bots count as at a post within 1.25 m). SAIN sets every bot's pose itself in a fight (PoseClass.ManualUpdate, every frame),
// so the front bot may stand exactly when the back one must fire; the crouch holds while the Guard layer runs. Falsifier:
// "friendly fire: held fire" lines naming a stack partner more than 5 times in one fight.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>A post's part in a doorway plan, for its pose and the plan lines.</summary>
    public enum PostTag
    {
        /// <summary>An ordinary post.</summary>
        None,
        /// <summary>The front bot of a stack: crouched low.</summary>
        StackFront,
        /// <summary>The back bot of a stack: standing, firing over the front one's shoulder.</summary>
        StackBack,
        /// <summary>The one bot that may stand in a doorway, watching a long sightline out through it.</summary>
        LongAngle,
    }

    /// <summary>The stack's geometry and numbers. Pure functions.</summary>
    public static class DoorStack
    {
        /// <summary>Most bots one doorway gets: every further body in the same arc stands in someone's line of fire (PLAN-BUILD-21.md D2).</summary>
        public const int MAX_PER_DOORWAY = 2;

        /// <summary>
        /// Pose level at an ordinary post (0 = full crouch, 1 = standing), every build's since fork v5. Fork v3-v4 crouched only at
        /// posts planned with cover and stood upright at the others. In the build-4 raids (2026-11-04), bots standing upright at bare
        /// posts made up 212 of the 305 s that bots stood still in the open for 5 s or more. Until fork v21 this value was
        /// GuardWatchLogic's WATCH_POSE.
        /// </summary>
        public const float WATCH_POSE = 0.3f;

        /// <summary>Pose level of a stack's front bot (PLAN-BUILD-21.md D3; the plan's value, not measured in game).</summary>
        public const float FRONT_POSE = 0.1f;

        /// <summary>Pose level of a stack's back bot: standing.</summary>
        public const float BACK_POSE = 1f;

        /// <summary>Height (m) above its feet of a standing bot's fire port, where the back bot's line starts (PLAN-BUILD-21.md D1).</summary>
        public const float FIRE_PORT = 1.45f;

        /// <summary>Height (m) above the opening's floor the back bot's line aims at: chest height in the doorway.</summary>
        public const float TARGET_HEIGHT = 1.3f;

        /// <summary>Height (m) above its feet of the top of a crouched front bot's body segment (PLAN-BUILD-21.md D1: "head top about 1.1 m").</summary>
        public const float FRONT_BODY_TOP = 1.1f;

        /// <summary>
        /// Height (m) above its feet of the top of a standing front bot's body segment: a standing head bone at about 1.55 m plus
        /// FriendlyLine.HEAD_LIFT (the build 20 harness's standing body).
        /// </summary>
        public const float STANDING_BODY_TOP = 1.7f;

        /// <summary>The back bot stands at least this much (m) farther along the front bot's sight line than the front one.</summary>
        public const float BEHIND_MIN = 1f;

        /// <summary>...and at most this much farther (m).</summary>
        public const float BEHIND_MAX = 1.6f;

        /// <summary>
        /// The back bot stands at least this far (m) from the front bot's sight line, on the side away from the doorway's axis
        /// (see the file header: the user's choice of 2026-11-29).
        /// </summary>
        public const float OUT_MIN = 0.5f;

        /// <summary>...and at most this far (m).</summary>
        public const float OUT_MAX = 0.7f;

        /// <summary>Slack (m) on the two ranges for float rounding only; Candidates' margins absorb a navmesh snap.</summary>
        public const float TOLERANCE = 0.001f;

        /// <summary>
        /// Score added to a back spot whose line also clears the front bot standing, so any such spot beats any that only clears it
        /// crouched (PLAN-BUILD-21.md D1, "preferred"). Far above anything a spot's cover, wall, angle and distance can differ by.
        /// </summary>
        public const float STANDING_BONUS = 100f;

        /// <summary>
        /// The extra distances (m) Candidates tries, 0.05 m inside the ranges so a candidate the navmesh moves a few centimetres
        /// still fits.
        /// </summary>
        private static readonly float[] _behind = { 1.05f, 1.3f, 1.55f };

        private static readonly float[] _out = { 0.55f, 0.6f, 0.65f };

        /// <summary>
        /// Whether a spot is too close to another post: nearer than <paramref name="spacing"/> m (3D), which the two bots of one
        /// stack do not count against each other (PLAN-BUILD-21.md D1).
        /// </summary>
        /// <param name="spot">The candidate.</param>
        /// <param name="other">Another post.</param>
        /// <param name="partner">That post is the stack's front bot the candidate stacks behind.</param>
        /// <param name="spacing">The planner's closest spacing between posts (m).</param>
        public static bool TooClose(V3 spot, V3 other, bool partner, float spacing)
        {
            var x = other.X - spot.X;
            var y = other.Y - spot.Y;
            var z = other.Z - spot.Z;
            return !partner && x * x + y * y + z * z < spacing * spacing;
        }

        /// <summary>The pose a post's bot takes.</summary>
        public static float PoseFor(PostTag tag)
        {
            return tag == PostTag.StackFront ? FRONT_POSE : tag == PostTag.StackBack ? BACK_POSE : WATCH_POSE;
        }

        /// <summary>
        /// The end a post line gains for a doorway, "" for any other post: "; watches the doorway at 4.2 m, 41 deg off its axis"
        /// when <paramref name="watches"/>, then " (stack front)", " (stack back)" or " (long angle)", with ", doorway N" inside the
        /// brackets when the post belongs to the plan's Nth door zone. The log tools read these words (append, never reword).
        /// </summary>
        /// <param name="tag">The post's part.</param>
        /// <param name="doorway">The door zone's number in the plan, from 1; 0 for none.</param>
        /// <param name="watches">An approach post watching a doorway.</param>
        /// <param name="distance">Metres from the post to the doorway's point.</param>
        /// <param name="offAxis">Degrees between the way from the doorway to the post and the way into the room.</param>
        public static string PostText(PostTag tag, int doorway, bool watches, float distance, float offAxis)
        {
            var text = watches
                ? "; watches the doorway at " + distance.ToString("0.0", CultureInfo.InvariantCulture) + " m, "
                    + offAxis.ToString("0", CultureInfo.InvariantCulture) + " deg off its axis"
                : "";
            var part = tag == PostTag.StackFront ? "stack front" : tag == PostTag.StackBack ? "stack back"
                : tag == PostTag.LongAngle ? "long angle" : null;
            if (part == null)
            {
                return text;
            }
            return text + " (" + part + (doorway > 0 ? ", doorway " + doorway.ToString(CultureInfo.InvariantCulture) : "") + ")";
        }

        /// <summary>
        /// The spots to try for a stack's back bot behind <paramref name="front"/>, nine of them: each extra distance along the
        /// front bot's sight line with each distance out from it, on the side away from the axis.
        /// </summary>
        /// <param name="front">The front bot's post.</param>
        /// <param name="opening">The approach point (the doorway).</param>
        /// <param name="inward">Horizontal unit direction from the opening into the player's room.</param>
        /// <param name="side">The stack's side of the axis (IndoorApproaches.SideOf the front post, +1 for one on the axis).</param>
        /// <param name="into">Cleared, then filled with points at the front bot's height (the planner snaps them to the navmesh);
        /// empty when the front post is at the opening.</param>
        public static void Candidates(V3 front, V3 opening, V3 inward, int side, List<V3> into)
        {
            into.Clear();
            if (!SightLine(front, opening, inward, side, out var ux, out var uz, out var wx, out var wz))
            {
                return;
            }
            foreach (var behind in _behind)
            {
                foreach (var outward in _out)
                {
                    into.Add(new V3(front.X + ux * behind + wx * outward, front.Y, front.Z + uz * behind + wz * outward));
                }
            }
        }

        /// <summary>
        /// True when a spot is a back spot behind <paramref name="front"/>: on side <paramref name="side"/> of the axis,
        /// BEHIND_MIN-BEHIND_MAX m farther along the front bot's sight line and OUT_MIN-OUT_MAX m from it on the side away from the
        /// axis (with TOLERANCE).
        /// </summary>
        public static bool Fits(V3 back, V3 front, V3 opening, V3 inward, int side)
        {
            if (IndoorApproaches.SideOf(back, opening, inward) != side
                || !SightLine(front, opening, inward, side, out var ux, out var uz, out var wx, out var wz))
            {
                return false;
            }
            var x = back.X - front.X;
            var z = back.Z - front.Z;
            var behind = x * ux + z * uz;
            var outward = x * wx + z * wz;
            return behind >= BEHIND_MIN - TOLERANCE && behind <= BEHIND_MAX + TOLERANCE
                && outward >= OUT_MIN - TOLERANCE && outward <= OUT_MAX + TOLERANCE;
        }

        /// <summary>
        /// True when the back bot's line, from its standing fire port to chest height in the middle of the opening, passes the
        /// crouched front bot by build 20's friendly-fire rule (FriendlyLine.Blocked with FRIENDLY_CLEARANCE). Required.
        /// </summary>
        public static bool LineClears(V3 back, V3 front, V3 opening)
        {
            return Passes(back, front, opening, FRONT_BODY_TOP);
        }

        /// <summary>True when that line passes the front bot even standing. Preferred (STANDING_BONUS).</summary>
        public static bool ClearsStanding(V3 back, V3 front, V3 opening)
        {
            return Passes(back, front, opening, STANDING_BODY_TOP);
        }

        /// <summary>The back bot's line: its fire port and the point it aims at in the opening.</summary>
        public static void Line(V3 back, V3 opening, out V3 muzzle, out V3 aim)
        {
            muzzle = new V3(back.X, back.Y + FIRE_PORT, back.Z);
            aim = new V3(opening.X, opening.Y + TARGET_HEIGHT, opening.Z);
        }

        /// <summary>FriendlyLine.Blocked of the back bot's line against the front bot's body reaching <paramref name="top"/> m up.</summary>
        private static bool Passes(V3 back, V3 front, V3 opening, float top)
        {
            Line(back, opening, out var muzzle, out var aim);
            var body = new BodySegment(new V3(front.X, front.Y + FriendlyLine.FEET_LIFT, front.Z), new V3(front.X, front.Y + top, front.Z));
            return FriendlyLine.Blocked(muzzle, aim, new[] { body }, FriendlyLine.FRIENDLY_CLEARANCE, FriendlyLine.EXTEND_METRES) < 0;
        }

        /// <summary>
        /// The front bot's sight line: the horizontal unit direction (ux, uz) from the opening through the front post, and the unit
        /// direction (wx, wz) square to it toward the side <paramref name="side"/> of the axis, away from it. False when the front
        /// post is at the opening.
        /// </summary>
        private static bool SightLine(V3 front, V3 opening, V3 inward, int side, out float ux, out float uz, out float wx, out float wz)
        {
            ux = uz = wx = wz = 0f;
            var x = front.X - opening.X;
            var z = front.Z - opening.Z;
            var length = (float)Math.Sqrt(x * x + z * z);
            if (!(length > 0.001f))
            {
                return false;
            }
            ux = x / length;
            uz = z / length;
            // (uz, -ux) is square to the line; its SideOf sign is that of the line's part along the way into the room.
            var turn = side * (inward.X * ux + inward.Z * uz < 0f ? -1f : 1f);
            wx = uz * turn;
            wz = -ux * turn;
            return true;
        }
    }

    /// <summary>
    /// The guards one indoor plan has put on each doorway, so none gets more than MAX_PER_DOORWAY. Keys: a door zone's index, or
    /// (<see cref="Key"/>) a negative number for an approach in no zone, so approaches through one door share its count. One per plan;
    /// main thread only.
    /// </summary>
    public sealed class DoorGuards
    {
        private readonly Dictionary<int, int> _count = new();

        /// <summary>The key of an approach: its door zone's index, or one of its own when it lies in no zone.</summary>
        /// <param name="approach">The approach's index.</param>
        /// <param name="door">The index of the zone its point lies in, or -1.</param>
        public static int Key(int approach, int door)
        {
            return door >= 0 ? door : -1 - approach;
        }

        /// <summary>Guards placed on the doorway.</summary>
        public int Count(int key)
        {
            return _count.TryGetValue(key, out var count) ? count : 0;
        }

        /// <summary>True while the doorway may take another guard.</summary>
        public bool MayAdd(int key)
        {
            return Count(key) < DoorStack.MAX_PER_DOORWAY;
        }

        /// <summary>Records a guard placed on the doorway.</summary>
        public void Add(int key)
        {
            _count[key] = Count(key) + 1;
        }
    }
}
