// NearMiss.cs -- fork v20: whether a bullet's path passed near a person, whether its shooter was aiming at the squad, whether the
// shooter is then added as an enemy and the squad called to it, and the rate limits of that call and of the "near miss:" line.
//
// Callers: C2Sain/NearMissWatch.cs, which Patches/Bots/PlayHitEffectPatch.cs hands each bullet fired from outside the squads (a
// prefix on the game's hit effect, so every landed bullet reaches it). It judges the bullet's path against every living carry bot and
// every player a squad follows, asks AimsAtSquad before marking the shooter hostile and Respond what the enemy lists get, and holds
// the one NearMissCalls and the one NearMissLog. Unity-free so the logic harness
// (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it. Reads and writes no files.
//
// Why (PLAN-BUILD-20.md B; read with cecil 2026-11-28): MCS's own near-miss code never ran. It was a postfix testing
// !IsHitPointAlreadyProcessed(info.HitPoint), which the game's PlayHitEffect had just made true by adding the point, so the fork's
// v18 Streets and v19 Labs logs held 14 "hostile" lines, all hits, and no "shot near". It also compared the hit point with the
// squared "bullet feel close" setting, which MCS raises to up to 30 for carry bots (a 30 m radius); the game uses that setting in a
// bullet-line test where the vanilla value is 1. A near miss is now judged by the bullet's whole path, from where this flight began
// to where it hit, and marks its shooter hostile only when the shooter is aiming at the squad.
//
// Revised before release (PLAN-BUILD-20.md, addendum 2026-11-29; the DLLs of the earlier v20 commits, f2f97a27 and d3fc4fb3,
// were never installed): a shot whose root started more than 5 m from its shooter is not judged (I3: an explosion's fragments); a
// bullet adds its shooter as an enemy only when the shooter aims at the squad, calls the squad only when it aims at the squad or is
// an enemy already (I1), and does either at most once per shooter and squad every 0.5 s (I4). A shooter the fork never fights is not
// added at all (I8, part 2).

using System.Collections.Generic;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>What a bullet that passed near a squad's bots does to the enemy lists (<see cref="NearMiss.Respond"/>).</summary>
    public struct NearMissResponse
    {
        /// <summary>Add the shooter to the group of a bot it passed that does not count it as an enemy yet, making room first.</summary>
        public bool Add;

        /// <summary>Call the squad to the shooter (McsAILeadPlayer.CalcGoalEnemy).</summary>
        public bool Call;

        /// <summary>True when either is due.</summary>
        public bool Any => Add || Call;
    }

    /// <summary>The near-miss geometry, the aiming filter and the enemy rule. Pure functions.</summary>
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

        /// <summary>
        /// A shot whose root started farther than this (m) from its shooter's position is not judged at all (fork v20 addendum I3):
        /// an explosion's fragments are shots fired from the blast under the thrower's profile id (EFT 0.16.9, read with cecil
        /// 2026-11-29: ExplosionSharedMethods.Explosion and its SpawnRandomFragments coroutine call Shoot with the blast as the
        /// origin and FragmentIndex 0, so that index cannot mark them), and each was judged along a line from the thrower that
        /// nobody fired, dozens of them in one frame. Shot.MasterOrigin is where the root shot started (Shot.method_1,
        /// IL_0128-013e: a ricochet or a bullet fragment copies its parent's). A gun's muzzle is about 1.5 m from the shooter's
        /// feet and a shooter moves little while a bullet flies; a thrown grenade lands farther away. A judgment, not a
        /// measurement.
        /// </summary>
        public const float SHOT_ORIGIN_MAX_METRES = 5f;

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

        /// <summary>
        /// Where a bullet's path starts for the near-miss rule (fork v20 addendum I3): where this flight began, which is the muzzle,
        /// or the bounce point of a ricochet, so a ricochet's last leg is judged along the line it flew. False for a shot that is not
        /// judged at all: its root started more than <see cref="SHOT_ORIGIN_MAX_METRES"/> from its shooter (an explosion's
        /// fragments), or a position is not a number.
        /// </summary>
        /// <param name="masterOrigin">Where the root shot started (Shot.MasterOrigin).</param>
        /// <param name="startPosition">Where this flight began (Shot.StartPosition).</param>
        /// <param name="shooter">The shooter's position (at their feet).</param>
        /// <param name="from">The start of the path: <paramref name="startPosition"/>.</param>
        public static bool TryPathStart(V3 masterOrigin, V3 startPosition, V3 shooter, out V3 from)
        {
            from = startPosition;
            return V3.Distance(masterOrigin, shooter) <= SHOT_ORIGIN_MAX_METRES;
        }

        /// <summary>
        /// What a bullet that passed near one squad's carry bots does to the enemy lists (fork v20 addendum I1). A stray round never
        /// makes an enemy: the shooter is added to a bot's group only when it aims at the squad and that group does not count it as
        /// an enemy yet, and the squad is called to it only when it aims at the squad or one of those groups counts it already.
        /// Otherwise nothing happens, and no enemy is evicted to make room. Why (found in the review of the first v20 build, before
        /// release): AddEnemyPatch hands an added shooter, and its whole group, to every squad group, so in a Scav raid a friendly
        /// scav firing at a PMC past a bot turned the squad on the scav's group. It is the rule MCS applies to scav targets in Scav
        /// raids (Mgrs/PlayerDataMgr.cs, copied in C2Sain/ContactReports.cs: fight one only when the player's group counts it as an
        /// enemy), applied to every shooter.
        /// A shooter the fork never fights (<paramref name="forbidden"/>) is not added (addendum part 2, I8): AddEnemyPatch would
        /// refuse it anyway, but only after room had been made for it, which can evict an enemy; CalcGoalEnemy returns at once for it.
        /// </summary>
        /// <param name="aimsAtSquad">The shooter's goal enemy is the squad's player or one of its carry bots (AimsAtSquad).</param>
        /// <param name="someGroupLacksIt">The group of some bot the bullet passed does not count the shooter as an enemy.</param>
        /// <param name="someGroupCountsIt">The group of some bot the bullet passed counts it as an enemy.</param>
        /// <param name="forbidden">The shooter is one the fork never fights (Tools.IsForbiddenEnemy: the BTR gunner, Zryachiy and
        /// his guards).</param>
        public static NearMissResponse Respond(bool aimsAtSquad, bool someGroupLacksIt, bool someGroupCountsIt, bool forbidden)
        {
            return new NearMissResponse
            {
                Add = aimsAtSquad && someGroupLacksIt && !forbidden,
                Call = aimsAtSquad || someGroupCountsIt,
            };
        }

        /// <summary>Metres from a bullet's path to a person's chest.</summary>
        /// <param name="from">Where the path starts (<see cref="TryPathStart"/>).</param>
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
    /// The near miss's enemy calls (fork v20 addendum I4): per squad and shooter, the shooter is added and the squad called at most
    /// once every <see cref="CALL_SECONDS"/>. Before, every bullet near the squad did both again (ten calls for a ten-round burst,
    /// each add spread to every squad group). The hostility mark, LastShotAtTime and the suppression still count every bullet. One
    /// for the whole raid, held by C2Sain/NearMissWatch.cs and cleared at raid end. Main thread only.
    /// </summary>
    public sealed class NearMissCalls
    {
        /// <summary>Seconds between two calls of one squad about one shooter; the plan's figure, not measured.</summary>
        public const float CALL_SECONDS = 0.5f;

        private readonly Dictionary<string, float> _called = new();

        /// <summary>True when this squad may act on this shooter now (it has not in the last 0.5 s); records the time.</summary>
        /// <param name="squadId">The squad's player's profile id; null or empty is never due.</param>
        /// <param name="shooterId">The shooter's profile id; null or empty is never due.</param>
        /// <param name="now">Game time in seconds.</param>
        public bool Due(string squadId, string shooterId, float now)
        {
            if (string.IsNullOrEmpty(squadId) || string.IsNullOrEmpty(shooterId))
            {
                return false;
            }
            var key = squadId + "|" + shooterId;
            if (_called.TryGetValue(key, out var last) && now - last < CALL_SECONDS)
            {
                return false;
            }
            _called[key] = now;
            return true;
        }

        /// <summary>Forgets every call.</summary>
        public void Clear()
        {
            _called.Clear();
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
