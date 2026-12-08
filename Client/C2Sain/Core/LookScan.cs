// LookScan.cs -- where a carry bot looks while it holds still without an enemy to watch.
//
// One instance per carry bot, owned by BotForkState. GuardWatchLogic ticks it every frame while the
// bot watches from its spot, and GuardMoveLogic does too while a walk has stalled. Unity-free so the
// logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it with scripted
// random numbers and sight lines. Reads and writes no files.
//
// Each look holds MinHoldSeconds-MaxHoldSeconds, at an offset within ArcDegrees either side of the
// bot's watch direction, or, since fork v24, within its post's scan half-width when that is wider
// (OrdinaryArc: the whole sector of a Defend Me or held-area ring post, up to the whole circle). Every
// (LooksBetweenChecksBehind + 1)th look checks behind instead: within BehindArcDegrees of the opposite
// direction, held BehindHoldSeconds. Each look tries Candidates random offsets and keeps the one with
// the longest clear sight line (capped at ViewCapMetres), so a bot posted beside a wall looks down the
// hallway, doorway or stairs rather than at the wall.
// Fork v2-v6 picked one random offset within +/-70 degrees and never looked behind. In the user's
// build-6 raid (2026-11-05) a Reshala guard walked behind a carry bot unseen; the user had been
// reporting bots whose view stayed "glued to a wall".

using System;
using System.Globalization;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>Tunables for <see cref="LookScan"/>; the plugin uses the defaults.</summary>
    public sealed class LookScanSettings
    {
        /// <summary>
        /// The default arc, in degrees either side of the watch direction: the narrowest an ordinary look takes. A post whose scan
        /// half-width is wider says so in its log line (<see cref="LookScan.ScanClause"/>).
        /// </summary>
        public const float DEFAULT_ARC_DEGREES = 70f;

        /// <summary>
        /// Degrees either side of the watch direction an ordinary look may take; since fork v24 the least it takes, when a post's
        /// scan half-width is wider (<see cref="LookScan.OrdinaryArc"/>).
        /// </summary>
        public float ArcDegrees = DEFAULT_ARC_DEGREES;

        /// <summary>Shortest and longest time an ordinary look holds, in seconds.</summary>
        public float MinHoldSeconds = 2f;
        public float MaxHoldSeconds = 4f;

        /// <summary>Ordinary looks between two checks behind; 0 never checks behind.</summary>
        public int LooksBetweenChecksBehind = 3;

        /// <summary>Degrees either side of the direction opposite the watch direction a check behind may take.</summary>
        public float BehindArcDegrees = 30f;

        /// <summary>Seconds a check behind holds.</summary>
        public float BehindHoldSeconds = 1.5f;

        /// <summary>Random offsets tried per look; the one with the longest clear sight line wins.</summary>
        public int Candidates = 5;

        /// <summary>Sight lines longer than this (m) count as equally open, so open directions still vary.</summary>
        public float ViewCapMetres = 20f;
    }

    /// <summary>Per-bot look schedule. Main thread only.</summary>
    public sealed class LookScan
    {
        private readonly Func<float> _random01;
        private float _nextLook;
        private int _looks;
        private bool _started;

        /// <summary>Creates a scan.</summary>
        /// <param name="random01">Returns a random number in [0, 1); used for offsets and hold times.</param>
        public LookScan(Func<float> random01)
        {
            _random01 = random01;
        }

        /// <summary>The current look: degrees clockwise from the watch direction, in (-180, 180].</summary>
        public float Offset { get; private set; }

        /// <summary>True when the current look is a check behind.</summary>
        public bool Behind { get; private set; }

        /// <summary>Game time when the current look ends.</summary>
        public float NextLook => _nextLook;

        /// <summary>
        /// Picks a new look when the current one has run out (or on the first call) and returns true
        /// then; otherwise returns false and keeps <see cref="Offset"/>.
        /// </summary>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="clearDistance">Metres of clear view at a given offset from the watch direction.</param>
        /// <param name="settings">Tunables; read on every call.</param>
        /// <param name="halfWidth">
        /// Fork v24: the scan half-width of the post the bot watches from (degrees; 0 for none), which widens ordinary looks past
        /// ArcDegrees (<see cref="OrdinaryArc"/>); the check behind ignores it. Read when a new look is picked.
        /// </param>
        public bool Tick(float now, Func<float, float> clearDistance, LookScanSettings settings, float halfWidth = 0f)
        {
            if (_started && now < _nextLook)
            {
                return false;
            }
            _started = true;
            _looks++;
            Behind = settings.LooksBetweenChecksBehind > 0 && _looks % (settings.LooksBetweenChecksBehind + 1) == 0;
            var centre = Behind ? 180f : 0f;
            var arc = Behind ? settings.BehindArcDegrees : OrdinaryArc(settings, halfWidth);
            var best = centre;
            var bestScore = float.MinValue;
            for (var i = 0; i < Math.Max(1, settings.Candidates); i++)
            {
                var offset = centre + (2f * _random01() - 1f) * arc;
                var score = Math.Min(clearDistance(offset), settings.ViewCapMetres);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = offset;
                }
            }
            Offset = Wrap(best);
            _nextLook = now + (Behind ? settings.BehindHoldSeconds
                : settings.MinHoldSeconds + (settings.MaxHoldSeconds - settings.MinHoldSeconds) * _random01());
            return true;
        }

        /// <summary>Ends the current look, so the next <see cref="Tick"/> picks one at once (a new watch).</summary>
        public void Restart()
        {
            _started = false;
        }

        /// <summary>
        /// Fork v24 (PLAN-BUILD-24.md B): the arc, in degrees either side of the watch direction, an ordinary look may take from a
        /// post with this scan half-width: the larger of ArcDegrees and the half-width, at most 180 (the whole circle).
        ///
        /// Why: up to fork v23.1 every post scanned ArcDegrees (70), less than the sector of a ring of one or two bots, so under
        /// Defend Me a lone bot, watching the player's back, looked toward the player's front only on its checks behind, and two
        /// bots at the player's sides never aimed a look within 20 degrees of the player's front or back. The user's rule of
        /// 2026-12-07: under Defend Me the bots must assume the player covers no angle (ForkInfo, v24).
        /// </summary>
        /// <param name="settings">Tunables.</param>
        /// <param name="halfWidth">The post's scan half-width (GuardFormation.ScanHalfWidth), or 0 for none.</param>
        public static float OrdinaryArc(LookScanSettings settings, float halfWidth)
        {
            return Math.Min(180f, Math.Max(settings.ArcDegrees, halfWidth));
        }

        /// <summary>
        /// Fork v24 (PLAN-BUILD-24.md D): the end of a post's log line when its scan half-width is wider than the default arc:
        /// ", scanning 180 deg either side" (at most 180, whole degrees), else "". The log tools read these words (append, never
        /// reword).
        /// </summary>
        /// <param name="halfWidth">The post's scan half-width, or 0 for none.</param>
        public static string ScanClause(float halfWidth)
        {
            return halfWidth > LookScanSettings.DEFAULT_ARC_DEGREES
                ? ", scanning " + Math.Min(180f, halfWidth).ToString("0", CultureInfo.InvariantCulture) + " deg either side"
                : "";
        }

        /// <summary>An angle wrapped into (-180, 180].</summary>
        public static float Wrap(float degrees)
        {
            var r = degrees % 360f;
            if (r > 180f)
            {
                r -= 360f;
            }
            else if (r <= -180f)
            {
                r += 360f;
            }
            return r;
        }
    }
}
