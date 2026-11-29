// DoorClear.cs -- fork v21: no carry bot stops in a doorway: the 2 s stand in a threshold, what a stood bot does next, and the
// "moved out of a doorway" and "refused cover" lines with the latter's rate limit.
//
// Callers: C2Sain/DoorwayClear.cs, twice a second, hands each carry bot's DoorStandTracker (held in C2Sain/BotForkState.cs) its
// position and whether it stands in a threshold; McsGuardLayer and McsBrainLayer take the stand and ask DoorClearRules.Choose;
// DecisionPolicy writes the refusal line through DoorRefusalLog. The zones and the in-fight cover test are Core/DoorZones.cs.
// Unity-free so the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it. Reads and writes no files.
//
// Why (PLAN-BUILD-21.md E and F, the user's report of 2026-11-28): bots standing in doorways block the others and give an enemy
// several targets in a line. Words the log tools read (append, never reword):
//   doorway: <bot> moved out of a doorway (follow spot|post)
//   cover: <bot> refused cover in a doorway <other> holds

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>What a bot that has stood in a doorway does.</summary>
    public enum DoorMove
    {
        /// <summary>Walk to its post (it stands short of it).</summary>
        WalkToPost,
        /// <summary>Take a follow spot near the player, outside every door zone.</summary>
        FollowSpot,
    }

    /// <summary>
    /// One bot's stand in a doorway: it is due once the bot has been still in a threshold for StandSeconds, and again only after
    /// that long still again. One per carry bot (C2Sain/BotForkState.cs). Main thread only.
    /// </summary>
    public sealed class DoorStandTracker
    {
        /// <summary>Float tolerance (s), so samples 0.5 s apart reach a 2 s stand on the fifth.</summary>
        private const float TOLERANCE = 0.001f;

        private bool _hasLast;
        private float _lastTime;
        private V3 _lastPosition;
        private bool _wasIn;
        private bool _standing;
        private float _since;

        /// <summary>True from a due stand until a layer takes it, or the bot leaves the threshold or moves on.</summary>
        public bool Due { get; private set; }

        /// <summary>
        /// Takes one sample. A stand runs while the bot is in a threshold at a sample and at the one before and moved slower than
        /// StillSpeed between them; a gap longer than MaxGap, a move, leaving the threshold or being exempt ends it. It is due once
        /// it has run StandSeconds, and again after every further StandSeconds.
        /// </summary>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="position">The bot's position.</param>
        /// <param name="inThreshold">It stands in some door zone's threshold.</param>
        /// <param name="exempt">It may stand there (its long angle, a command of its own, a layer the rule does not cover).</param>
        /// <param name="settings">Tunables; read on every call.</param>
        public void Update(float now, V3 position, bool inThreshold, bool exempt, DoorPlanSettings settings)
        {
            var previousTime = _lastTime;
            var still = _hasLast && now > previousTime && now - previousTime <= settings.MaxGap
                && V3.Distance(position, _lastPosition) < settings.StillSpeed * (now - previousTime);
            var wasIn = _wasIn;
            _hasLast = true;
            _lastTime = now;
            _lastPosition = position;
            _wasIn = inThreshold && !exempt;
            if (!_wasIn || !wasIn || !still)
            {
                _standing = false;
                Due = false;
                return;
            }
            if (!_standing)
            {
                _standing = true;
                _since = previousTime;
            }
            if (now - _since >= settings.StandSeconds - TOLERANCE)
            {
                Due = true;
                _since = now;
            }
        }

        /// <summary>True once per due stand; clears it.</summary>
        public bool Take()
        {
            var due = Due;
            Due = false;
            return due;
        }

        /// <summary>Forgets everything (a new raid, or the rule switched off).</summary>
        public void Reset()
        {
            _hasLast = false;
            _standing = false;
            _wasIn = false;
            Due = false;
        }
    }

    /// <summary>The rules for a stood bot and the lines' words. Pure functions.</summary>
    public static class DoorClearRules
    {
        /// <summary>
        /// What a stood Guard-layer bot does: walk to its post when the post still passes the doorway test, the bot is farther than
        /// <paramref name="atSpot"/> from it and has not been sent back to it for this post before; otherwise take a follow spot.
        /// </summary>
        /// <param name="hasPost">The bot's plan gives it a post.</param>
        /// <param name="postAllowed">That post passes DoorZones.Allows now.</param>
        /// <param name="toPost">Metres from the bot to the post.</param>
        /// <param name="atSpot">A bot nearer than this (m) is at its post.</param>
        /// <param name="sentBack">The bot has already been sent back to this post after a stand.</param>
        public static DoorMove Choose(bool hasPost, bool postAllowed, float toPost, float atSpot, bool sentBack)
        {
            return hasPost && postAllowed && toPost > atSpot && !sentBack ? DoorMove.WalkToPost : DoorMove.FollowSpot;
        }

        /// <summary>The "doorway: X moved out of a doorway (follow spot|post)" line's text.</summary>
        public static string MovedOutText(string bot, DoorMove how)
        {
            return "doorway: " + bot + " moved out of a doorway (" + (how == DoorMove.WalkToPost ? "post" : "follow spot") + ")";
        }

        /// <summary>The "cover: X refused cover in a doorway Y holds" line's text.</summary>
        public static string RefusedText(string bot, string holder)
        {
            return "cover: " + bot + " refused cover in a doorway " + holder + " holds";
        }
    }

    /// <summary>
    /// The refusal line's rate limit: at most one about each carry bot every <see cref="LOG_SECONDS"/>. One per carry bot, in
    /// C2Sain/BotForkState.cs. Main thread only.
    /// </summary>
    public sealed class DoorRefusalLog
    {
        /// <summary>Seconds between two refusal lines about one bot (PLAN-BUILD-21.md, Diagnostics).</summary>
        public const float LOG_SECONDS = 10f;

        private float _last = float.NegativeInfinity;

        /// <summary>True when a line about this bot is due; records the time.</summary>
        /// <param name="now">Game time in seconds.</param>
        public bool Due(float now)
        {
            if (now - _last < LOG_SECONDS)
            {
                return false;
            }
            _last = now;
            return true;
        }
    }
}
