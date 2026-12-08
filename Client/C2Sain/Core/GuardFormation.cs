// GuardFormation.cs -- the geometry of a guard detail that needs no Unity: where the posts point,
// how wide a sector a post may move within to find cover (ChooseWindow), which bot takes which post,
// and how navmesh routes leaving the player's surroundings group into approaches (doorways,
// hallways, stairwells). Since fork v23.1 also the sectors of a front-facing area, which cover only
// the half in front of the area's facing (FrontYaws, FillFrontGaps), and since fork v24 how wide a
// ring post's sector is for its look scan (ScanHalfWidth).
//
// Used by GuardPlanner (C2Sain/GuardPlanner.cs), which TeamModes calls when a squad's guard plan is
// (re)made. Unity-free so the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) can
// check it with scripted points. Reads and writes no files.
//
// Yaws are degrees clockwise from +Z seen from above, in [0, 360), the same convention as Unity's
// Quaternion.Euler(0, yaw, 0) * Vector3.forward.

using System;
using System.Collections.Generic;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>Tunables for <see cref="GuardFormation"/>; the plugin uses the defaults.</summary>
    public sealed class GuardFormationSettings
    {
        /// <summary>Metres within which route exits count as one approach.</summary>
        public float ExitClusterRadius = 2.5f;

        /// <summary>
        /// Half-widths (degrees) of the sectors a detail post is searched in, narrowest first. Fork v3-v4
        /// tried the same three, but only moved on when a sector had no spot at all.
        /// </summary>
        public float[] DetailWindows = { 25f, 50f, 80f };

        /// <summary>Half-widths (degrees) of the sectors a post facing a contact report is searched in, narrowest first.</summary>
        public float[] FanWindows = { 50f, 80f };

        /// <summary>
        /// True (fork v5): a wider sector is tried when the narrower one's best spot has no cover, and the
        /// narrowest covered spot wins. False is fork v3-v4: the narrowest sector with any spot wins.
        /// In the build-4 raids (2026-11-04) the v4 rule left a quarter of detail posts (106 of 430)
        /// without cover, and bots standing at such posts made up 212 of the 305 s they stood still in
        /// the open for 5 s or more.
        /// </summary>
        public bool WidenForCover = true;

        /// <summary>
        /// Degrees either side of where the player looks (or of the reported enemy, for a post facing a
        /// contact report) that no outdoor post or Defend Me spot may take, so no bot stands in the
        /// player's line of fire (fork v6). The even detail already offsets its sectors half a spacing
        /// from the view, but v5's wider sectors (up to 80 degrees) reach straight ahead again.
        /// </summary>
        public float LineOfFireClearance = 20f;
    }

    /// <summary>One way into the player's surroundings: where routes leave, and how many do.</summary>
    public sealed class Approach
    {
        /// <summary>Centre of the exits grouped into this approach.</summary>
        public V3 Exit;

        /// <summary>Number of sampled routes that leave through it; higher means a busier way in.</summary>
        public int Weight;

        /// <summary>Yaw from the player to <see cref="Exit"/>.</summary>
        public float Yaw;

        /// <summary>Indices (into the exits passed to ClusterExits) of the routes that leave through it.</summary>
        public readonly List<int> Members = new();
    }

    /// <summary>Guard-detail geometry; see the file header.</summary>
    public static class GuardFormation
    {
        /// <summary>
        /// Post offsets (degrees) around the direction of a contact report, by the bot's place in the
        /// squad: the squad fans out across the front facing the mark (unchanged from fork v2).
        /// </summary>
        public static readonly float[] FanOffsets = { -35f, 35f, -70f, 70f, 0f, -105f, 105f };

        /// <summary>
        /// Yaws of <paramref name="count"/> evenly spaced posts around the player, offset half a spacing
        /// from where the player looks so no post stands in the player's line of fire: two bots take the
        /// flanks, three a triangle with one behind, four the diagonals.
        /// </summary>
        public static float[] EvenYaws(int count, float lookYaw)
        {
            if (count <= 0)
            {
                return Array.Empty<float>();
            }
            var yaws = new float[count];
            var step = 360f / count;
            for (var i = 0; i < count; i++)
            {
                yaws[i] = Normalize(lookYaw + step * 0.5f + step * i);
            }
            return yaws;
        }

        /// <summary>Half the width (degrees) of the front arc of a front-facing area: its facing +/- this.</summary>
        public const float FRONT_ARC = 90f;

        /// <summary>Degrees by which one gap must exceed another to count as wider, so equal gaps tie despite float rounding.</summary>
        private const float GAP_TIE = 0.01f;

        /// <summary>
        /// Fork v23.1 (PLAN-BUILD-23.1.md A2): yaws of <paramref name="count"/> ring posts of a front-facing area, spread evenly over
        /// the front half of <paramref name="facingYaw"/> (F - 90 + 180 (i + 0.5) / N): one bot watches F, two F +/- 45, three F and
        /// F +/- 60, four F +/- 22.5 and F +/- 67.5.
        ///
        /// Why: an area's plan is a Defend Me plan at its anchor, so up to fork v23 its ring was <see cref="EvenYaws"/>', built around
        /// the player's own view, which leaves the front to the player. A Go To's facing runs from the player to the anchor, so a lone
        /// bot watched back at the player. In the five v23 raids of 2026-12-07 a bot sent alone with Go To faced its area's back
        /// quarter 55% and its front quarter 8% of 2,918 s at its post, and bots sent together 29% and 25% of 2,149 s.
        /// </summary>
        /// <param name="count">Bots on the ring.</param>
        /// <param name="facingYaw">The area's facing.</param>
        public static float[] FrontYaws(int count, float facingYaw)
        {
            if (count <= 0)
            {
                return Array.Empty<float>();
            }
            var yaws = new float[count];
            var step = 2f * FRONT_ARC / count;
            for (var i = 0; i < count; i++)
            {
                yaws[i] = Normalize(facingYaw - FRONT_ARC + step * (i + 0.5f));
            }
            return yaws;
        }

        /// <summary>
        /// Fork v24 (PLAN-BUILD-24.md A): the scan half-width, in degrees, of a ring post of a Defend plan: the width of its sector,
        /// which its look scan then sweeps (LookScan.OrdinaryArc). A ring of N all the way round (<see cref="EvenYaws"/>: Defend Me
        /// and a team Hold Position) has 180/N (180 for one bot, 90 for two, 60 for three, 45 for four); a front-facing area's ring
        /// (<see cref="FrontYaws"/>) has 90/N. 0, the look scan's default arc, for a post that watches a threat instead of its sector.
        /// </summary>
        /// <param name="ringBots">Bots on the ring.</param>
        /// <param name="frontOnly">True for a front-facing area's ring.</param>
        /// <param name="watchesThreat">True when the plan faces a threat, so the post watches it.</param>
        public static float ScanHalfWidth(int ringBots, bool frontOnly, bool watchesThreat)
        {
            return watchesThreat ? 0f : (frontOnly ? FRONT_ARC : 180f) / Math.Max(1, ringBots);
        }

        /// <summary>Yaw a lone guard watches: the player's back.</summary>
        public static float SoloYaw(float lookYaw)
        {
            return Normalize(lookYaw + 180f);
        }

        /// <summary>Yaws of <paramref name="count"/> posts fanned out facing a contact report.</summary>
        public static float[] FanYaws(int count, float threatYaw)
        {
            var yaws = new float[Math.Max(0, count)];
            for (var i = 0; i < yaws.Length; i++)
            {
                yaws[i] = Normalize(threatYaw + FanOffsets[i % FanOffsets.Length]);
            }
            return yaws;
        }

        /// <summary>
        /// Which sector's spot a post uses, given what each sector offered, narrowest first: null for no
        /// spot, true for a spot with cover, false for a bare one. With WidenForCover, the narrowest
        /// covered spot, else the narrowest bare one; without it, the narrowest spot of either kind.
        /// Returns -1 when no sector had a spot. The list may stop at the first covered sector, as
        /// GuardPlanner's does, since no later sector can win then.
        /// </summary>
        public static int ChooseWindow(IReadOnlyList<bool?> results, GuardFormationSettings settings)
        {
            var firstFound = -1;
            for (var i = 0; i < results.Count; i++)
            {
                if (!results[i].HasValue)
                {
                    continue;
                }
                if (firstFound < 0)
                {
                    firstFound = i;
                    if (!settings.WidenForCover)
                    {
                        return i;
                    }
                }
                if (results[i].Value)
                {
                    return i;
                }
            }
            return firstFound;
        }

        /// <summary>
        /// True when a spot whose bearing from the player is <paramref name="bearingYaw"/> stays clear of
        /// the line of fire along <paramref name="lineYaw"/> (more than LineOfFireClearance degrees off it).
        /// </summary>
        public static bool ClearOfLineOfFire(float bearingYaw, float lineYaw, GuardFormationSettings settings)
        {
            return AngleBetween(bearingYaw, lineYaw) > settings.LineOfFireClearance;
        }

        /// <summary>Yaw of the horizontal direction (dx, dz).</summary>
        public static float YawOf(float dx, float dz)
        {
            return Normalize((float)(Math.Atan2(dx, dz) * 180.0 / Math.PI));
        }

        /// <summary>Unsigned angle between two yaws, 0-180 degrees.</summary>
        public static float AngleBetween(float a, float b)
        {
            var d = Math.Abs(Normalize(a) - Normalize(b));
            return d > 180f ? 360f - d : d;
        }

        /// <summary>The turn from one yaw to another, in (-180, 180] degrees: positive is clockwise seen from above (to the right).</summary>
        public static float SignedAngle(float from, float to)
        {
            var d = Normalize(to - from);
            return d > 180f ? d - 360f : d;
        }

        /// <summary>A yaw wrapped into [0, 360).</summary>
        public static float Normalize(float yaw)
        {
            var r = yaw % 360f;
            return r < 0f ? r + 360f : r;
        }

        /// <summary>
        /// Groups route exits into approaches: each exit joins the first group whose first exit lies
        /// within the cluster radius (horizontally), or starts a new group. Returns the groups busiest
        /// first (ties keep input order), each with its centre, weight, yaw from the player and members.
        /// </summary>
        /// <param name="exits">Where each sampled route leaves the player's surroundings.</param>
        /// <param name="player">The player's position, for the yaws.</param>
        /// <param name="settings">Supplies ExitClusterRadius.</param>
        public static List<Approach> ClusterExits(IReadOnlyList<V3> exits, V3 player, GuardFormationSettings settings)
        {
            var seeds = new List<V3>();
            var groups = new List<Approach>();
            var radiusSq = settings.ExitClusterRadius * settings.ExitClusterRadius;
            for (var i = 0; i < exits.Count; i++)
            {
                var e = exits[i];
                var joined = false;
                for (var g = 0; g < groups.Count; g++)
                {
                    var dx = e.X - seeds[g].X;
                    var dz = e.Z - seeds[g].Z;
                    if (dx * dx + dz * dz <= radiusSq)
                    {
                        groups[g].Members.Add(i);
                        joined = true;
                        break;
                    }
                }
                if (!joined)
                {
                    seeds.Add(e);
                    var approach = new Approach();
                    approach.Members.Add(i);
                    groups.Add(approach);
                }
            }

            foreach (var group in groups)
            {
                float x = 0f, y = 0f, z = 0f;
                foreach (var m in group.Members)
                {
                    x += exits[m].X;
                    y += exits[m].Y;
                    z += exits[m].Z;
                }
                var n = group.Members.Count;
                group.Exit = new V3(x / n, y / n, z / n);
                group.Weight = n;
                group.Yaw = YawOf(group.Exit.X - player.X, group.Exit.Z - player.Z);
            }

            // Stable sort: busiest first, input order among equals.
            var order = new List<int>();
            for (var i = 0; i < groups.Count; i++)
            {
                order.Add(i);
            }
            order.Sort((a, b) => groups[a].Weight != groups[b].Weight ? groups[b].Weight.CompareTo(groups[a].Weight) : a.CompareTo(b));
            var sorted = new List<Approach>(groups.Count);
            foreach (var i in order)
            {
                sorted.Add(groups[i]);
            }
            return sorted;
        }

        /// <summary>
        /// Adds yaws in the middle of the widest angular gaps between the given yaws until there are
        /// <paramref name="count"/>, for posts left over once every approach has a guard. With no yaws
        /// to start from, the first new one is the player's back.
        /// </summary>
        public static List<float> FillGaps(IReadOnlyList<float> taken, int count, float lookYaw)
        {
            var yaws = new List<float>();
            foreach (var y in taken)
            {
                yaws.Add(Normalize(y));
            }
            if (yaws.Count == 0 && count > 0)
            {
                yaws.Add(SoloYaw(lookYaw));
            }
            while (yaws.Count < count)
            {
                var sorted = new List<float>(yaws);
                sorted.Sort();
                var bestGap = -1f;
                var bestMid = 0f;
                for (var i = 0; i < sorted.Count; i++)
                {
                    var from = sorted[i];
                    var to = i + 1 < sorted.Count ? sorted[i + 1] : sorted[0] + 360f;
                    var gap = to - from;
                    if (gap > bestGap)
                    {
                        bestGap = gap;
                        bestMid = Normalize(from + gap * 0.5f);
                    }
                }
                yaws.Add(bestMid);
            }
            return yaws;
        }

        /// <summary>
        /// Fork v23.1 (PLAN-BUILD-23.1.md A3): <see cref="FillGaps"/> for a front-facing area. The front arc F - 90 ... F + 90 is a
        /// line, not a circle: the gaps are those between neighbouring yaws and from each end of the arc to the yaw nearest it, and
        /// each new yaw goes in the middle of the widest, the one nearer F - 90 when two are as wide. With no yaws to start from, the
        /// first is the facing itself. A given yaw outside the arc counts as lying at its nearer end.
        /// </summary>
        /// <param name="taken">The ring's yaws so far.</param>
        /// <param name="count">How many yaws there should be.</param>
        /// <param name="facingYaw">The area's facing.</param>
        public static List<float> FillFrontGaps(IReadOnlyList<float> taken, int count, float facingYaw)
        {
            var yaws = new List<float>();
            foreach (var y in taken)
            {
                yaws.Add(Normalize(y));
            }
            if (yaws.Count == 0 && count > 0)
            {
                yaws.Add(Normalize(facingYaw));
            }
            while (yaws.Count < count)
            {
                // Offsets from the facing, the arc's two ends among them, ascending.
                var offsets = new List<float> { -FRONT_ARC, FRONT_ARC };
                foreach (var y in yaws)
                {
                    offsets.Add(Math.Max(-FRONT_ARC, Math.Min(FRONT_ARC, SignedAngle(facingYaw, y))));
                }
                offsets.Sort();
                var bestGap = -1f;
                var bestMid = 0f;
                for (var i = 0; i + 1 < offsets.Count; i++)
                {
                    var gap = offsets[i + 1] - offsets[i];
                    if (gap > bestGap + GAP_TIE)
                    {
                        bestGap = gap;
                        bestMid = offsets[i] + gap * 0.5f;
                    }
                }
                yaws.Add(Normalize(facingYaw + bestMid));
            }
            return yaws;
        }

        /// <summary>
        /// Assigns bots to posts so the total straight-line walk is smallest: exact for up to seven bots,
        /// greedy (nearest pair first) beyond. Returns each bot's post index, or -1 for bots left over
        /// when there are fewer posts than bots.
        /// </summary>
        public static int[] Assign(IReadOnlyList<V3> bots, IReadOnlyList<V3> posts)
        {
            var result = new int[bots.Count];
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = -1;
            }
            if (bots.Count == 0 || posts.Count == 0)
            {
                return result;
            }
            if (bots.Count <= 7 && posts.Count <= 7)
            {
                var best = float.MaxValue;
                var current = new int[bots.Count];
                var used = new bool[posts.Count];
                Search(0, 0f, posts.Count);
                return result;

                // Every bot takes a free post, except that a bot may go without one while more bots
                // remain than free posts, so the bots left over are the ones it costs least to leave out.
                void Search(int bot, float cost, int freePosts)
                {
                    if (cost >= best)
                    {
                        return;
                    }
                    if (bot == bots.Count)
                    {
                        best = cost;
                        Array.Copy(current, result, current.Length);
                        return;
                    }
                    for (var p = 0; p < posts.Count; p++)
                    {
                        if (used[p])
                        {
                            continue;
                        }
                        used[p] = true;
                        current[bot] = p;
                        Search(bot + 1, cost + V3.Distance(bots[bot], posts[p]), freePosts - 1);
                        used[p] = false;
                    }
                    if (bots.Count - bot > freePosts)
                    {
                        current[bot] = -1;
                        Search(bot + 1, cost, freePosts);
                    }
                }
            }

            var takenPost = new bool[posts.Count];
            var placed = new bool[bots.Count];
            for (var round = 0; round < Math.Min(bots.Count, posts.Count); round++)
            {
                var bestDistance = float.MaxValue;
                int bestBot = -1, bestPost = -1;
                for (var b = 0; b < bots.Count; b++)
                {
                    if (placed[b])
                    {
                        continue;
                    }
                    for (var p = 0; p < posts.Count; p++)
                    {
                        if (takenPost[p])
                        {
                            continue;
                        }
                        var d = V3.Distance(bots[b], posts[p]);
                        if (d < bestDistance)
                        {
                            bestDistance = d;
                            bestBot = b;
                            bestPost = p;
                        }
                    }
                }
                placed[bestBot] = true;
                takenPost[bestPost] = true;
                result[bestBot] = bestPost;
            }
            return result;
        }
    }
}
