// VersionStamp.cs -- fork v21.1: the wording of the fork's version stamp: the label, the tag every log line opens with and the
// startup banner.
//
// Callers: C2Sain/ForkInfo.cs (Label), C2Sain/ForkLog.cs (the tag, with the raid clock) and MiyakoCarryServiceClient.cs (the
// banner). Unity-free so the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it. Reads and writes no
// files.
//
// Why: fork v21.1 gave the version a minor part (ForkInfo.ForkMinor). The log tools read it with "v(\d+)(?:\.(\d+))?" and compare
// versions as (major, minor); a build whose minor is 0 prints none ("v22"), so builds before 21.1 wrote what they always did.

using System.Globalization;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>The fork's version stamp as text. Pure functions.</summary>
    public static class VersionStamp
    {
        /// <summary>The label: "C2/SAIN fork v21.1", or "C2/SAIN fork v22" when the minor is 0.</summary>
        /// <param name="major">ForkInfo.ForkVersion.</param>
        /// <param name="minor">ForkInfo.ForkMinor.</param>
        public static string Label(int major, int minor)
        {
            var version = major.ToString(CultureInfo.InvariantCulture);
            return "C2/SAIN fork v" + (minor == 0 ? version : version + "." + minor.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// The text between a fork line's square brackets: the label alone outside a raid, and inside one the label with the raid clock,
        /// "C2/SAIN fork v21.1 04:14.3" (minutes:seconds since the raid started, the tenth truncated).
        /// </summary>
        /// <param name="label">The label.</param>
        /// <param name="raidSeconds">Seconds since the raid started, or below 0 outside a raid.</param>
        public static string Tag(string label, double raidSeconds)
        {
            if (raidSeconds < 0)
            {
                return label;
            }
            var tenths = (long)(raidSeconds * 10);
            return label + " " + (tenths / 600).ToString("00", CultureInfo.InvariantCulture) + ":"
                + (tenths % 600 / 10).ToString("00", CultureInfo.InvariantCulture) + "." + (tenths % 10).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>The startup line: "[C2/SAIN fork v21.1] loaded: SAIN fights, MCS commands (assembly 1.1.4.100+abcd1234)".</summary>
        /// <param name="label">The label.</param>
        /// <param name="assembly">The assembly's stamp (ForkInfo.BuildStamp).</param>
        public static string Banner(string label, string assembly)
        {
            return "[" + label + "] loaded: SAIN fights, MCS commands (assembly " + assembly + ")";
        }
    }
}
