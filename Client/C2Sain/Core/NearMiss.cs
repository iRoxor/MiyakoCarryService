// NearMiss.cs -- fork v20: whether a bullet's path passed near a person, whether its shooter was aiming at the squad, and the
// "near miss:" line's rate limit.
//
// Callers: Patches/Bots/PlayHitEffectPatch.cs, from the prefix on the game's hit effect (every landed bullet reaches it), judges the
// path of each bullet fired from outside the squads against every living carry bot and every player a squad follows, and asks
// AimsAtSquad before marking the shooter hostile; C2Sain/NearMissWatch.cs holds the one NearMissLog and writes the line.
// Unity-free so the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it. Reads and writes no files.
//
// Why (PLAN-BUILD-20.md B; read with cecil 2026-11-28): MCS's own near-miss code never ran. It was a postfix testing
// !IsHitPointAlreadyProcessed(info.HitPoint), which the game's PlayHitEffect had just made true by adding the point, so the fork's
// v18 Streets and v19 Labs logs held 14 "hostile" lines, all hits, and no "shot near". It also compared the hit point with the
// squared "bullet feel close" setting, which MCS raises to up to 30 for carry bots (a 30 m radius); the game uses that setting in a
// bullet-line test where the vanilla value is 1. A near miss is now judged by the bullet's whole path, from where it was fired to
// where it hit, and marks its shooter hostile only when the shooter is aiming at the squad.

using System.Collections.Generic;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>The near-miss geometry and the aiming filter. Pure functions.</summary>
    public static class NearMiss
    {
        /// <summary>
        /// A bullet is near a person when its path passes within this many metres of the person's chest (the exact distance
        /// counts). Fork v20, PLAN-BUILD-20.md B2; chosen by the plan, not measured in game. It replaces both of v19's tests: the
        /// upstream 30 m radius around the hit point for carry bots, and v18's equally wide test around the player.
        /// </summary>
        public const float NEAR_MISS_METRES = 2.5f;

        /// <summary>A person's chest is their position (at their feet) plus this (m).</summary>
        public const float CHEST_HEIGHT = 1.2f;

        /// <summary>Where a bullet is taken to start when the shooter's weapon has no readable fire port: their position plus this (m).</summary>
        public const float SHOOTER_HEIGHT = 1.4f;

        /// <summary>The shortest distance (m) from a point to the segment from <paramref name="from"/> to <paramref name="to"/>.</summary>
        /// <param name="from">One end of the segment.</param>
        /// <param name="to">The other end; may equal <paramref name="from"/> (then the distance to that point).</param>
        /// <param name="point">The point.</param>
        public static float SegmentDistance(V3 from, V3 to, V3 point)
        {
            var x = to.X - from.X;
            var y = to.Y - from.Y;
            var z = to.Z - from.Z;
            var lengthSquared = x * x + y * y + z * z;
            var t = 0f;
            if (lengthSquared > 0f)
            {
                t = ((point.X - from.X) * x + (point.Y - from.Y) * y + (point.Z - from.Z) * z) / lengthSquared;
                t = t < 0f ? 0f : t > 1f ? 1f : t;
            }
            return V3.Distance(point, new V3(from.X + x * t, from.Y + y * t, from.Z + z * t));
        }

        /// <summary>A person's chest, from their position at their feet.</summary>
        public static V3 Chest(V3 feet) => new(feet.X, feet.Y + CHEST_HEIGHT, feet.Z);

        /// <summary>Metres from a bullet's path to a person's chest.</summary>
        /// <param name="from">Where the bullet was fired from.</param>
        /// <param name="hit">Where it hit.</param>
        /// <param name="feet">The person's position (at their feet).</param>
        public static float PathDistance(V3 from, V3 hit, V3 feet) => SegmentDistance(from, hit, Chest(feet));

        /// <summary>True when a path distance counts as near: within <see cref="NEAR_MISS_METRES"/>. False for NaN.</summary>
        public static bool IsNear(float metres) => metres <= NEAR_MISS_METRES;

        /// <summary>
        /// Whether a shooter whose game goal enemy is <paramref name="aimId"/> is aiming at a squad: at its player, or at one of its
        /// carry bots. False when the shooter has no goal enemy.
        /// </summary>
        /// <param name="aimId">The profile id of the shooter's goal enemy (BotOwner.Memory.GoalEnemy.Person), or null.</param>
        /// <param name="playerId">The squad's player.</param>
        /// <param name="squadBotIds">The squad's carry bots; null counts as none.</param>
        public static bool AimsAtSquad(string aimId, string playerId, ICollection<string> squadBotIds)
        {
            if (string.IsNullOrEmpty(aimId))
            {
                return false;
            }
            return aimId == playerId || (squadBotIds != null && squadBotIds.Contains(aimId));
        }
    }

    /// <summary>
    /// The "near miss:" line's rate limit: at most one line about each shooter every <see cref="LOG_SECONDS"/>. One for the whole
    /// raid, held by C2Sain/NearMissWatch.cs and cleared at raid end. Main thread only.
    /// </summary>
    public sealed class NearMissLog
    {
        /// <summary>Seconds between two "near miss:" lines about one shooter (PLAN-BUILD-20.md, Diagnostics).</summary>
        public const float LOG_SECONDS = 10f;

        private readonly Dictionary<string, float> _last = new();

        /// <summary>True when a line about this shooter is due (none was written in the last 10 s); records the time.</summary>
        /// <param name="shooterId">The shooter's profile id; null or empty is never due.</param>
        /// <param name="now">Game time in seconds.</param>
        public bool Due(string shooterId, float now)
        {
            if (string.IsNullOrEmpty(shooterId))
            {
                return false;
            }
            if (_last.TryGetValue(shooterId, out var last) && now - last < LOG_SECONDS)
            {
                return false;
            }
            _last[shooterId] = now;
            return true;
        }

        /// <summary>Forgets every shooter.</summary>
        public void Clear()
        {
            _last.Clear();
        }
    }
}
