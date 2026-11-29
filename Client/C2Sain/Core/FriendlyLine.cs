// FriendlyLine.cs -- fork v20: whether a carry bot's line of fire passes through the player or another carry bot, and the
// "friendly fire:" line's rate limit.
//
// Callers: C2Sain/FriendlyLineGate.cs, from the fork's two SAIN shot gates (Patches/SainShootGatePatch.cs: aimed fire and manual or
// suppressive fire) on every shooting tick of every carry bot, builds one body per living squad member other than the shooter and
// asks Blocked; it holds the one FriendlyFireLog. Unity-free so the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic)
// can drive it. Reads and writes no files.
//
// Why (PLAN-BUILD-20.md C; the build 19 Labs raid of 2026-11-28, evidence/2026-11-28-build-19-labs): at 03:15.34 carry bot ...5945
// killed 凌夏仙 with a headshot from 0.75 m (AKMN, two rounds) while firing at an enemy as she ran across its muzzle; SAIN's 0.2 m
// sphere cast from the muzzle ran and did not stop it. At 11:37.18 the last living bot shot through the player 0.2 s before the player
// died: SAIN's check returns "no check" for a squad of one. Raid Review, raids since 2026-11-09: 29 friendly hits by carry bots in 23
// raids with bots (11 on the player, 18 on bots), up to 14 in one Factory raid; the 03:15 one was the first friendly kill.

using System.Collections.Generic;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>One person's body as a segment from just above their feet to just above their head.</summary>
    public readonly struct BodySegment
    {
        /// <summary>The lower end.</summary>
        public readonly V3 Bottom;

        /// <summary>The upper end.</summary>
        public readonly V3 Top;

        /// <summary>Creates a body from its two ends.</summary>
        public BodySegment(V3 bottom, V3 top)
        {
            Bottom = bottom;
            Top = top;
        }
    }

    /// <summary>The line-of-fire geometry. Pure functions.</summary>
    public static class FriendlyLine
    {
        /// <summary>
        /// A shot is blocked when its line passes closer than this (m) to a body segment: a body is about 0.25 m in radius, and
        /// 0.2 m is left for aim scatter (PLAN-BUILD-20.md C2; chosen by the plan, not measured in game).
        /// </summary>
        public const float FRIENDLY_CLEARANCE = 0.45f;

        /// <summary>The line runs this far (m) past the aim point: a round that misses or passes through hits whoever stands right behind.</summary>
        public const float EXTEND_METRES = 2f;

        /// <summary>A body segment starts this far (m) above the feet.</summary>
        public const float FEET_LIFT = 0.2f;

        /// <summary>A body segment ends this far (m) above the head bone.</summary>
        public const float HEAD_LIFT = 0.15f;

        /// <summary>Shortest line (m) that has a direction; a shorter one is tested as the muzzle point alone.</summary>
        private const float NO_DIRECTION = 0.001f;

        /// <summary>The body segment of a person.</summary>
        /// <param name="feet">Their position (at their feet).</param>
        /// <param name="head">Their head bone.</param>
        public static BodySegment Body(V3 feet, V3 head)
        {
            return new BodySegment(new V3(feet.X, feet.Y + FEET_LIFT, feet.Z), new V3(head.X, head.Y + HEAD_LIFT, head.Z));
        }

        /// <summary>
        /// The body the line of fire is blocked by: of the bodies closer than <paramref name="clearance"/> to the line from the
        /// muzzle to the aim point carried <paramref name="extend"/> metres past it, the one the shot reaches first; -1 for none.
        /// The muzzle end of the line is round (a body within the clearance of the muzzle blocks), the far end is flat: the part
        /// of a body beyond it is ignored, so a person behind the target blocks up to <paramref name="extend"/> metres and no farther.
        /// </summary>
        /// <param name="muzzle">The weapon's fire port.</param>
        /// <param name="aim">Where the shot is aimed.</param>
        /// <param name="bodies">The people not to be shot.</param>
        /// <param name="clearance">Metres a body segment must keep from the line.</param>
        /// <param name="extend">Metres past the aim point the line runs.</param>
        public static int Blocked(V3 muzzle, V3 aim, IReadOnlyList<BodySegment> bodies, float clearance, float extend)
        {
            return Blocked(muzzle, aim, bodies, clearance, extend, out _);
        }

        /// <summary>
        /// As <see cref="Blocked(V3, V3, IReadOnlyList{BodySegment}, float, float)"/>, also saying how far along the line, from
        /// the muzzle, the shot passes closest to the blocking body (0 when nothing blocks).
        /// </summary>
        /// <param name="along">Metres along the line to the blocking body.</param>
        public static int Blocked(V3 muzzle, V3 aim, IReadOnlyList<BodySegment> bodies, float clearance, float extend, out float along)
        {
            along = 0f;
            if (bodies == null)
            {
                return -1;
            }
            var x = aim.X - muzzle.X;
            var y = aim.Y - muzzle.Y;
            var z = aim.Z - muzzle.Z;
            var aimDistance = (float)System.Math.Sqrt(x * x + y * y + z * z);
            var hasDirection = aimDistance > NO_DIRECTION;
            var reach = hasDirection ? aimDistance + extend : 0f;
            if (hasDirection)
            {
                x /= aimDistance;
                y /= aimDistance;
                z /= aimDistance;
            }
            else
            {
                x = y = z = 0f;
            }
            var end = new V3(muzzle.X + x * reach, muzzle.Y + y * reach, muzzle.Z + z * reach);

            var best = -1;
            var bestAlong = float.PositiveInfinity;
            for (var i = 0; i < bodies.Count; i++)
            {
                var bottom = bodies[i].Bottom;
                var top = bodies[i].Top;
                if (hasDirection)
                {
                    // The far end is flat: keep only the part of the body that does not lie past it.
                    var a = (bottom.X - muzzle.X) * x + (bottom.Y - muzzle.Y) * y + (bottom.Z - muzzle.Z) * z;
                    var b = (top.X - muzzle.X) * x + (top.Y - muzzle.Y) * y + (top.Z - muzzle.Z) * z;
                    if (a > reach && b > reach)
                    {
                        continue;
                    }
                    if (a > reach)
                    {
                        bottom = Lerp(bottom, top, (reach - a) / (b - a));
                    }
                    else if (b > reach)
                    {
                        top = Lerp(bottom, top, (reach - a) / (b - a));
                    }
                }
                var distance = SegmentToSegment(muzzle, end, bottom, top, out var s);
                if (distance < clearance && s * reach < bestAlong)
                {
                    best = i;
                    bestAlong = s * reach;
                }
            }
            along = best >= 0 ? bestAlong : 0f;
            return best;
        }

        /// <summary>
        /// The shortest distance (m) between the segments p1-q1 and p2-q2, and where on the first (0 at p1, 1 at q1) it is
        /// reached (Ericson, Real-Time Collision Detection, 5.1.9). Segments of no length are points.
        /// </summary>
        public static float SegmentToSegment(V3 p1, V3 q1, V3 p2, V3 q2, out float s)
        {
            const float tiny = 1e-8f;
            var d1x = q1.X - p1.X;
            var d1y = q1.Y - p1.Y;
            var d1z = q1.Z - p1.Z;
            var d2x = q2.X - p2.X;
            var d2y = q2.Y - p2.Y;
            var d2z = q2.Z - p2.Z;
            var rx = p1.X - p2.X;
            var ry = p1.Y - p2.Y;
            var rz = p1.Z - p2.Z;
            var a = d1x * d1x + d1y * d1y + d1z * d1z;
            var e = d2x * d2x + d2y * d2y + d2z * d2z;
            var f = d2x * rx + d2y * ry + d2z * rz;
            float t;
            if (a <= tiny && e <= tiny)
            {
                s = 0f;
                t = 0f;
            }
            else if (a <= tiny)
            {
                s = 0f;
                t = Clamp01(f / e);
            }
            else
            {
                var c = d1x * rx + d1y * ry + d1z * rz;
                if (e <= tiny)
                {
                    t = 0f;
                    s = Clamp01(-c / a);
                }
                else
                {
                    var b = d1x * d2x + d1y * d2y + d1z * d2z;
                    var denominator = a * e - b * b;
                    // Nearly parallel segments: any point of the first will do before the second is clamped.
                    s = denominator > 1e-6f * a * e ? Clamp01((b * f - c * e) / denominator) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Clamp01((b - c) / a);
                    }
                }
            }
            return V3.Distance(new V3(p1.X + d1x * s, p1.Y + d1y * s, p1.Z + d1z * s), new V3(p2.X + d2x * t, p2.Y + d2y * t, p2.Z + d2z * t));
        }

        /// <summary>The point a share of the way from one point to another.</summary>
        private static V3 Lerp(V3 from, V3 to, float share)
        {
            return new V3(from.X + (to.X - from.X) * share, from.Y + (to.Y - from.Y) * share, from.Z + (to.Z - from.Z) * share);
        }

        /// <summary>A value limited to 0-1.</summary>
        private static float Clamp01(float value)
        {
            return value < 0f ? 0f : value > 1f ? 1f : value;
        }
    }

    /// <summary>
    /// The "friendly fire:" line's rate limit: at most one line about each carry bot every <see cref="LOG_SECONDS"/>. One for the
    /// whole raid, held by C2Sain/FriendlyLineGate.cs and cleared at raid end. Main thread only.
    /// </summary>
    public sealed class FriendlyFireLog
    {
        /// <summary>Seconds between two "friendly fire:" lines about one bot (PLAN-BUILD-20.md, Diagnostics).</summary>
        public const float LOG_SECONDS = 2f;

        private readonly Dictionary<string, float> _last = new();

        /// <summary>True when a line about this bot is due (none was written in the last 2 s); records the time.</summary>
        /// <param name="botId">The shooting carry bot's profile id; null or empty is never due.</param>
        /// <param name="now">Game time in seconds.</param>
        public bool Due(string botId, float now)
        {
            if (string.IsNullOrEmpty(botId))
            {
                return false;
            }
            if (_last.TryGetValue(botId, out var last) && now - last < LOG_SECONDS)
            {
                return false;
            }
            _last[botId] = now;
            return true;
        }

        /// <summary>Forgets every bot.</summary>
        public void Clear()
        {
            _last.Clear();
        }
    }
}
