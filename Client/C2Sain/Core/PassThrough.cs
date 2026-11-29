// PassThrough.cs -- fork v21: which pairs of carry bots pass through each other.
//
// Caller: C2Sain/BotPassThrough.cs (every half second while a raid is on, and again when a bot joins), which turns the physics
// collision off for each pair Update asks for and back on for each pair it restores. One instance for the raid, held there.
// Unity-free so the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it. Reads and writes no files.
//
// Why (PLAN-BUILD-21.md E1): MCS turns collision off only between each carry bot and the player
// (McsMgr.IngoreMcsBotPlayerCollision), so a bot standing in a doorway stops the others.

using System;
using System.Collections.Generic;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>The pairs of carry bots following the same player, each pair once, and the pairs to give back when switched off.</summary>
    public sealed class PassThroughPairs
    {
        private readonly HashSet<(string, string)> _applied = new();
        private readonly HashSet<(string, string)> _wanted = new();

        /// <summary>
        /// While <paramref name="enabled"/>, lists in <paramref name="ensure"/> every unordered pair of bots of one squad, each
        /// once (ids in ordinal order; empty and repeated ids ignored), and remembers them; a bot that joins is paired with every
        /// other of its squad on the next call. While disabled, lists in <paramref name="restore"/> every pair remembered, once, and
        /// forgets them.
        /// </summary>
        /// <param name="squads">Each squad's carry bot ids.</param>
        /// <param name="enabled">The "Movement: carry bots pass through each other" setting.</param>
        /// <param name="ensure">Cleared, then filled.</param>
        /// <param name="restore">Cleared, then filled.</param>
        public void Update(IReadOnlyList<IReadOnlyList<string>> squads, bool enabled, List<(string, string)> ensure,
            List<(string, string)> restore)
        {
            ensure.Clear();
            restore.Clear();
            if (!enabled)
            {
                restore.AddRange(_applied);
                _applied.Clear();
                return;
            }
            _wanted.Clear();
            for (var s = 0; squads != null && s < squads.Count; s++)
            {
                var bots = squads[s];
                for (var i = 0; bots != null && i < bots.Count; i++)
                {
                    for (var j = i + 1; j < bots.Count; j++)
                    {
                        var a = bots[i];
                        var b = bots[j];
                        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || a == b)
                        {
                            continue;
                        }
                        var pair = string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
                        if (_wanted.Add(pair))
                        {
                            ensure.Add(pair);
                            _applied.Add(pair);
                        }
                    }
                }
            }
        }

        /// <summary>Forgets every pair without restoring any (raid end: the bots are gone).</summary>
        public void Clear()
        {
            _applied.Clear();
            _wanted.Clear();
        }
    }
}
