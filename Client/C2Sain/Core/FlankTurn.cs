// FlankTurn.cs -- fork v19: at most one Aggressive bot of a squad flanks at a time, the bots take turns, and only against the
// squad's target.
//
// C2Sain/EngageTactics.cs calls FlankTurn.Update on every SAIN decision of an Aggressive bot (about ten times a second per bot),
// with the squad's Aggressive bots in profile-id order, and asks FlankRules which bot may plan a leg, why a running leg must end,
// and (fork v20) whether a wounded holder hands its turn on. One FlankTurn per squad, held in C2Sain/SquadCombat.cs. Since fork
// v21.1 C2Sain/C2Nav.cs also asks FlankRules which enemies a flank point is searched for, how long a walk to it may be and how to
// score it. Unity-free so the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it. Reads and writes no
// files.
//
// Why (PLAN-BUILD-19.md): build 17 gave the base of fire to the first Aggressive bot and made every other one a flanker, each
// planning against its own enemy. In the build 16 Factory raid of 2026-11-24 two bots walked 15 flank legs against about six
// different enemy positions while the player was alone.
//
// Why the v21.1 rules (PLAN-BUILD-21.1.md C; the user, 2026-11-30: "one of my bots took a massive detour in order to flank - the
// fight was already over by the time they achieved their goal"). In the build 20 Labs raid (Raid Review 160, 16 legs measured
// against Raid Review's positions) 2 legs walked on after the target had died (44.7 m in 9.6 s and 59.4 m in 15 s), 5 timed out at
// 15 s against enemies 35-62 m away having walked 20-59 m, and 2 arrived. Nothing ended a leg when its enemy died, and a flank point
// could need a walk of up to 2.2 times the distance to the enemy (or that plus 40 m) against enemies up to 150 m away.

using System.Collections.Generic;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>Tunables for <see cref="FlankTurn"/>; the plugin uses the defaults.</summary>
    public sealed class FlankTurnSettings
    {
        /// <summary>
        /// Seconds the bot holding the turn keeps it without starting a leg before the next bot gets it (with two or more bots). A
        /// holder that cannot flank (it sees the enemy, or SAIN has no enemy for it) would otherwise stop the others for good. Not
        /// measured in game.
        /// </summary>
        public float IdleSeconds = 5f;
    }

    /// <summary>One Aggressive bot as the turn sees it.</summary>
    public struct FlankMember
    {
        /// <summary>The bot's profile id.</summary>
        public string Id;

        /// <summary>Whether it is walking a flank leg now.</summary>
        public bool LegRunning;
    }

    /// <summary>
    /// Whose turn it is to flank in one squad. A running leg owns the turn; when it ends, or the holder has idled for
    /// <see cref="FlankTurnSettings.IdleSeconds"/>, or the holder could find no route or (fork v20) is wounded (<see cref="Pass"/>),
    /// the turn passes to the next bot in profile-id order. A holder that is gone (dead, or no longer Aggressive) hands it to the
    /// next id. Main thread only.
    /// </summary>
    public sealed class FlankTurn
    {
        private float _since;
        private bool _spent;

        /// <summary>The profile id of the bot whose turn it is, or null with no Aggressive bot.</summary>
        public string Holder { get; private set; }

        /// <summary>Ends the holder's turn at the next update (it could not plan a leg, or it is wounded).</summary>
        public void Pass()
        {
            _spent = true;
        }

        /// <summary>Forgets the turn (raid end).</summary>
        public void Reset()
        {
            Holder = null;
            _spent = false;
        }

        /// <summary>Advances the turn and returns the holder. Calling it several times at one moment changes nothing more.</summary>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="ordered">The squad's Aggressive bots, in profile-id order (ordinal).</param>
        /// <param name="settings">Tunables.</param>
        public string Update(float now, IReadOnlyList<FlankMember> ordered, FlankTurnSettings settings)
        {
            var count = ordered.Count;
            if (count == 0)
            {
                Reset();
                return null;
            }
            for (var i = 0; i < count; i++)
            {
                if (ordered[i].LegRunning)
                {
                    Holder = ordered[i].Id;
                    _since = now;
                    _spent = true;
                    return Holder;
                }
            }

            var index = IndexOf(ordered, Holder);
            if (index < 0)
            {
                Holder = NextAfter(ordered, Holder);
                _since = now;
                _spent = false;
                return Holder;
            }
            if (_spent || (count > 1 && now - _since >= settings.IdleSeconds))
            {
                Holder = ordered[(index + 1) % count].Id;
                _since = now;
                _spent = false;
            }
            return Holder;
        }

        /// <summary>The place of an id in the list, or -1.</summary>
        private static int IndexOf(IReadOnlyList<FlankMember> ordered, string id)
        {
            for (var i = 0; i < ordered.Count; i++)
            {
                if (ordered[i].Id == id)
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>The first id after <paramref name="id"/> in ordinal order, wrapping to the first.</summary>
        private static string NextAfter(IReadOnlyList<FlankMember> ordered, string id)
        {
            for (var i = 0; i < ordered.Count; i++)
            {
                if (id != null && string.CompareOrdinal(ordered[i].Id, id) > 0)
                {
                    return ordered[i].Id;
                }
            }
            return ordered[0].Id;
        }
    }

    /// <summary>Who may flank, and against whom. Pure functions.</summary>
    public static class FlankRules
    {
        /// <summary>Whether this bot is the squad's flanker: the turn holder, or the only Aggressive bot.</summary>
        /// <param name="self">The bot's profile id.</param>
        /// <param name="holder">The turn holder (<see cref="FlankTurn.Update"/>).</param>
        /// <param name="count">How many Aggressive bots the squad has.</param>
        public static bool IsFlanker(string self, string holder, int count)
        {
            return count <= 1 || self == holder;
        }

        /// <summary>
        /// Whether a bot may plan a flank leg now: it is the flanker, no other bot is walking a leg, it is not holding a Defend Me
        /// spot, it is not wounded (fork v20), and, with the shared target on, its enemy is the squad's target.
        /// </summary>
        /// <param name="isFlanker">What <see cref="IsFlanker"/> returned.</param>
        /// <param name="anyOtherFlanking">Another Aggressive bot is walking a leg.</param>
        /// <param name="defendHeld">The bot is under the Defend Me hold.</param>
        /// <param name="focusOn">The "Combat: fight as one" setting.</param>
        /// <param name="targetId">The squad's target, or null.</param>
        /// <param name="enemyId">The bot's enemy, or null.</param>
        /// <param name="wounded">Fork v20 (addendum I5): the bot is too hurt to chase (SquadDecisionRules.IsWounded).</param>
        public static bool MayPlan(bool isFlanker, bool anyOtherFlanking, bool defendHeld, bool focusOn, string targetId, string enemyId,
            bool wounded = false)
        {
            if (!isFlanker || anyOtherFlanking || defendHeld)
            {
                return false;
            }
            // Fork v20: the build 20 review found a wounded Aggressive bot still sent on a flank, which is not a SAIN chase.
            if (wounded)
            {
                return false;
            }
            return !focusOn || (targetId != null && targetId == enemyId);
        }

        /// <summary>
        /// Why a running leg must end for a reason the leg itself does not test (EngageOrder.UpdateFlank tests the rest), or None:
        /// a recall's no-flank grace is running, the Defend Me hold applies to the bot, the bot is wounded (fork v20), the leg's enemy
        /// is gone (fork v21.1), or the squad has moved to another target. The first that applies, in that order, is the logged reason.
        /// </summary>
        /// <param name="graceRunning">A recall just ended and its no-chase time runs.</param>
        /// <param name="held">The bot is under the Defend Me hold.</param>
        /// <param name="wounded">The bot is too hurt to chase (SquadDecisionRules.IsWounded).</param>
        /// <param name="enemyAlive">Fork v21.1: the enemy the leg was planned against is still a living player (true for a leg with no
        /// enemy id).</param>
        /// <param name="focusOn">The "Combat: fight as one" setting.</param>
        /// <param name="targetId">The squad's target now, or null.</param>
        /// <param name="legEnemyId">The enemy the leg was planned against, or null.</param>
        public static FlankEnd DropReason(bool graceRunning, bool held, bool wounded, bool enemyAlive, bool focusOn, string targetId,
            string legEnemyId)
        {
            return graceRunning ? FlankEnd.Recall
                : held ? FlankEnd.Hold
                : wounded ? FlankEnd.Wounded
                : !enemyAlive ? FlankEnd.EnemyGone
                : !LegStillOnTarget(focusOn, targetId, legEnemyId) ? FlankEnd.Target
                : FlankEnd.None;
        }

        /// <summary>
        /// Fork v21.1: whether a flank point is searched for at all, by the enemy's distance from the bot (seen from above): from
        /// FlankMinEnemy to FlankMaxEnemy m (C2Nav.TryPickFlankSpot).
        /// </summary>
        /// <param name="distance">Horizontal metres from the bot to the enemy's last known position.</param>
        /// <param name="settings">Tunables.</param>
        public static bool EnemyInRange(float distance, EngageSettings settings)
        {
            return distance >= settings.FlankMinEnemy && distance <= settings.FlankMaxEnemy;
        }

        /// <summary>
        /// Fork v21.1: the longest walk (m of navmesh path) a flank point may need: FlankMaxDetour times the straight distance from
        /// the bot to it, and never more than FlankMaxPath.
        /// </summary>
        /// <param name="straight">Straight-line metres from the bot to the point.</param>
        /// <param name="settings">Tunables.</param>
        public static float WalkLimit(float straight, EngageSettings settings)
        {
            return System.Math.Min(settings.FlankMaxDetour * straight, settings.FlankMaxPath);
        }

        /// <summary>Fork v21.1: whether a path of <paramref name="length"/> m is within <see cref="WalkLimit"/> (the limit included).</summary>
        public static bool WalkAllowed(float length, float straight, EngageSettings settings)
        {
            return length <= WalkLimit(straight, settings);
        }

        /// <summary>
        /// A flank point's score: its cover toward the enemy (C2Nav.ScoreCover) less FlankLengthCost per metre of walk; the higher
        /// score wins.
        /// </summary>
        /// <param name="cover">The cover score.</param>
        /// <param name="length">The walk in metres.</param>
        /// <param name="settings">Tunables.</param>
        public static float SpotScore(float cover, float length, EngageSettings settings)
        {
            return cover - length * settings.FlankLengthCost;
        }

        /// <summary>
        /// Fork v20 (addendum I5): whether a bot hands its flank turn on at once instead of idling the turn away: it holds the turn
        /// (it is the flanker) and is wounded. A wounded bot that does not hold the turn must not end the holder's.
        /// </summary>
        /// <param name="isFlanker">What <see cref="IsFlanker"/> returned.</param>
        /// <param name="wounded">The bot is too hurt to chase (SquadDecisionRules.IsWounded).</param>
        public static bool HandsOnTurn(bool isFlanker, bool wounded)
        {
            return isFlanker && wounded;
        }

        /// <summary>
        /// Whether a running leg may carry on as far as the target is concerned: always with the shared target off, and otherwise
        /// unless the squad has moved to a different target than the enemy the leg was planned against.
        /// </summary>
        /// <param name="focusOn">The "Combat: fight as one" setting.</param>
        /// <param name="targetId">The squad's target now, or null.</param>
        /// <param name="legEnemyId">The enemy the leg was planned against, or null.</param>
        public static bool LegStillOnTarget(bool focusOn, string targetId, string legEnemyId)
        {
            return !focusOn || targetId == null || legEnemyId == null || targetId == legEnemyId;
        }
    }
}
