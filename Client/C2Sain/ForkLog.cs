// ForkLog.cs -- the raid clock the fork's diagnostic lines carry, and (fork v20) the names they give carry bots.
//
// OnGameStartedPatch (a postfix on GameWorld.OnGameStarted) starts the clock and BrainMgr.OnRaidEnded
// stops it. Every fork line written to the BepInEx log opens with Tag, "[C2/SAIN fork v7 04:14.3]"
// inside a raid (minutes:seconds since the raid started), "[C2/SAIN fork v7]" outside one.
//
// The Raid Review mod starts its own clock (a Stopwatch) in a postfix on the same method, and its
// exports time everything in milliseconds on it, so a fork line's time and a Raid Review time can be
// compared directly (within the few milliseconds between the two postfixes). Before fork v7 the
// lines carried no time, and .for-claude-to-reference/tools/raid_review_summary.py had to estimate
// it from ORBIT's frame-stamped lines (typically 1-2 s off, worse between sparse anchors).
//
// Since fork v20 every fork line that names a carry bot uses BotName: the nickname, with "#" and the last 4 characters of the
// profile id added only when another carry bot in the raid has the same nickname (Core/BotNames.cs; two bots were both called
// Xiaowang2026 in the v19 Labs raid). Carry bots are registered when the raid's profiles load (GameLoop) and from McsMgr's list;
// BrainMgr.OnRaidEnded clears them. Voice lines and subtitles keep the plain nickname.
// Reads and writes no files.

using System.Diagnostics;
using EFT;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Mgrs;
using MiyakoCarryService.Client.Utils;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>The fork's raid clock and carry bot names for log lines. Main thread only.</summary>
    internal static class ForkLog
    {
        private static readonly Stopwatch _raid = new();

        /// <summary>
        /// Fork v20: the raid's carry bots and their log names. Filled by RegisterCarryBot and BotName, cleared by ClearNames
        /// (raid end).
        /// </summary>
        private static readonly BotNames _names = new();

        private static McsMgr McsMgr => field ??= MgrAccessor.Get<McsMgr>();

        /// <summary>Starts the clock at zero. Called when a raid starts.</summary>
        internal static void StartRaidClock()
        {
            _raid.Reset();
            _raid.Start();
        }

        /// <summary>Stops the clock. Called when a raid ends.</summary>
        internal static void StopRaidClock()
        {
            _raid.Reset();
        }

        /// <summary>Seconds since the raid started, or -1 outside a raid.</summary>
        internal static double RaidSeconds => _raid.IsRunning ? _raid.Elapsed.TotalSeconds : -1;

        /// <summary>The bracket text every fork log line opens with; see the file header.</summary>
        internal static string Tag
        {
            get
            {
                if (!_raid.IsRunning)
                {
                    return ForkInfo.Label;
                }
                var tenths = (long)(_raid.Elapsed.TotalSeconds * 10);
                return $"{ForkInfo.Label} {tenths / 600:00}:{tenths % 600 / 10:00}.{tenths % 10}";
            }
        }

        /// <summary>
        /// Fork v20: records one of the raid's carry bots, so a nickname two of them share gets its suffix from the first line on.
        /// Called by GameLoop with every carry bot profile it is about to spawn.
        /// </summary>
        /// <param name="profileId">The bot's profile id.</param>
        /// <param name="nickname">Its nickname.</param>
        internal static void RegisterCarryBot(string profileId, string nickname)
        {
            _names.Register(profileId, nickname);
        }

        /// <summary>Fork v20: a player's name for a log line (Core/BotNames.cs), or null without a player.</summary>
        internal static string BotName(Player player)
        {
            return player == null ? null : Name(player.ProfileId, player.Profile?.Nickname);
        }

        /// <summary>Fork v20: a bot's name for a log line (Core/BotNames.cs), or null without a bot.</summary>
        internal static string BotName(BotOwner bot)
        {
            return bot == null ? null : Name(bot.ProfileId, bot.Profile?.Nickname);
        }

        /// <summary>Fork v20: forgets the raid's carry bots. Called when a raid ends.</summary>
        internal static void ClearNames()
        {
            _names.Clear();
        }

        /// <summary>Registers the carry bots McsMgr lists (dead ones too), then names the player.</summary>
        private static string Name(string profileId, string nickname)
        {
            try
            {
                foreach (var carryBot in McsMgr.GetAllMcsBotPlayer())
                {
                    _names.Register(carryBot.ProfileId, carryBot.Profile?.Nickname);
                }
            }
            catch (System.Exception)
            {
                // A log line's name must never break what is being logged.
            }
            return _names.Name(profileId, nickname);
        }
    }
}
