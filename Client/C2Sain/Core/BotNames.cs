// BotNames.cs -- fork v20: the names carry bots carry in the fork's log lines, unique within a raid.
//
// Owner: C2Sain/ForkLog.cs holds one BotNames for the raid, registers every carry bot (GameLoop at the raid's profile load, and
// ForkLog.BotName from McsMgr's list) and clears it at raid end (BrainMgr.OnRaidEnded). Every fork log line that names a carry bot
// asks Name. Voice lines and subtitles keep the plain nickname. Unity-free so the logic harness (.for-claude-to-reference/
// harnesses/mcs_fork_logic) can drive it. Reads and writes no files.
//
// Why (PLAN-BUILD-20.md, evidence 7): in the build 19 Labs raid two carry bots were both called Xiaowang2026 (profile ids ...5943
// and ...5945), so every per-bot figure for that name before one of them died mixed two bots.

using System.Collections.Generic;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>
    /// The raid's carry bots by profile id, and each one's log name: its nickname, with "#" and the last four characters of its
    /// profile id added only when another registered carry bot has the same nickname. Main thread only.
    /// </summary>
    public sealed class BotNames
    {
        /// <summary>Characters of the profile id appended to a shared nickname.</summary>
        public const int SUFFIX_LENGTH = 4;

        private readonly Dictionary<string, string> _nicknames = new();

        /// <summary>Records a carry bot; one with no id or no nickname is ignored, and a known id keeps its latest nickname.</summary>
        /// <param name="id">Its profile id.</param>
        /// <param name="nickname">Its nickname.</param>
        public void Register(string id, string nickname)
        {
            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(nickname))
            {
                _nicknames[id] = nickname;
            }
        }

        /// <summary>
        /// The log name for a player: for a registered carry bot whose nickname another registered carry bot shares, the
        /// nickname with the id suffix ("Xiaowang2026#5943"); otherwise the nickname as given, so enemies and players are never
        /// renamed.
        /// </summary>
        /// <param name="id">The profile id; may be null.</param>
        /// <param name="nickname">The nickname; null comes back as null.</param>
        public string Name(string id, string nickname)
        {
            if (nickname == null || id == null || !_nicknames.ContainsKey(id))
            {
                return nickname;
            }
            foreach (var pair in _nicknames)
            {
                if (pair.Key != id && pair.Value == nickname)
                {
                    return nickname + "#" + Suffix(id);
                }
            }
            return nickname;
        }

        /// <summary>Forgets every carry bot.</summary>
        public void Clear()
        {
            _nicknames.Clear();
        }

        /// <summary>The last SUFFIX_LENGTH characters of a profile id (the whole id when shorter).</summary>
        private static string Suffix(string id)
        {
            return id.Length > SUFFIX_LENGTH ? id.Substring(id.Length - SUFFIX_LENGTH) : id;
        }
    }
}
