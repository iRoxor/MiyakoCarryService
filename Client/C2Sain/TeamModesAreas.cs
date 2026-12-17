// TeamModesAreas.cs -- fork v22: the area half of TeamModes: the held Go To and Hold Position areas in the game. A held area is a
// Defend Me that stays where it was ordered: a plan made at its anchor (GuardPlanner.PlanArea: PlanDefend with 21.1's ring and outer
// posts, measured from the anchor), shifts and help calls among its own bots (Core/DefendShuffle.cs, a SquadDefend per area), its
// own door zones, kept ways in and trace of them, and no end but an order or its last bot (Core/AreaHold.cs AreaBook holds the rules;
// PLAN-BUILD-22.md).
//
// State: each squad's AreaBook and, per held area, an AreaState (the squad's entry in TeamModes.cs); each bot's area in its fork
// state (BotForkState.Area), written here only. Callers: AreaOrders (JoinArea, BeforeCommand, AfterCommand), McsGuardLayer
// (GetAreaPost, DoorsAround, GiveUpArea), TeamModes.Pump (FlushAreaEvents, RunAreaTrace) and TickSquad (SyncAreas, TickAreas),
// TeamModes.TryGetHold and TryGetSquad (TryGetAreaState). Writes the bots' MCS intents (ShouldHoldPosition is kept on an area bot;
// a bot that gives up is sent back to following) and fork state, and says "Can't get there." Main thread only.
//
// With "Diagnostics: diagnostic log" on it writes, to the BepInEx log, the "area:" lines (words in Core/AreaHold.cs), one plan per area
// change ("area plan for <player>'s area <id>: ...", in the Defend plan's format, its distances and views from the area's anchor,
// with a "plan timing:" line) and "area shift for <bot>: ..." (read by .for-claude-to-reference/tools/mcs_cohesion_stats.py,
// mcs_fork_log_summary.py and mcs_area_facing.py; since fork v23.1 the plan header ends with its ring and each area post line with
// where the post watches). Reads and writes no files.

using System.Collections.Generic;
using System.Diagnostics;
using EFT;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Datas;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Misc;
using MiyakoCarryService.Client.Models;
using MiyakoCarryService.Client.Utils;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>The held areas of the squads; see the file header. Main thread only.</summary>
    internal static partial class TeamModes
    {
        /// <summary>
        /// Fork v22: one held area's state in the game: its plan, its help state (a SquadDefend of its own), the door zones around
        /// its anchor, the ways into its room and the trace of them. Held by the squad's entry while the area is held.
        /// </summary>
        private sealed class AreaState
        {
            /// <summary>Starts the state of a newly held area, with no plan, trace or help yet. No side effects.</summary>
            /// <param name="area">The area from the book this state belongs to.</param>
            public AreaState(HeldArea area)
            {
                Area = area;
            }

            public readonly HeldArea Area;
            public readonly SquadDefend Help = new(true);
            public readonly SquadDoors Doors = new();

            /// <summary>The area's plan, or null before the first.</summary>
            public GuardPlanState Plan;

            /// <summary>Counts the plans made, so a support spot picked for an older plan is picked again.</summary>
            public int Serial;

            /// <summary>Whether the last plan was made indoors (IsIndoorsAt).</summary>
            public bool Indoors;

            /// <summary>The ways into the anchor's room that the area's own trace found, or null.</summary>
            public ApproachMap Ways;

            /// <summary>The trace of those ways, run by Pump a few milliseconds a frame, or null.</summary>
            public GuardPlanJob Trace;

            /// <summary>No new trace before this Time.time (the last one kept nothing, or threw).</summary>
            public float TracePausedUntil = float.NegativeInfinity;
        }

        /// <summary>The held areas' tunables (Core/AreaHold.cs), the defaults; also read by AreaOrders and McsGuardLayer.</summary>
        public static readonly AreaHoldSettings AreaSettings = new();

        /// <summary>
        /// A bot or the player within this far (m) of an anchor, on its floor, tells whether the anchor is indoors by their indoor
        /// zone (IsIndoorsAt).
        /// </summary>
        private const float INDOORS_NEAR = 4f;

        /// <summary>The note a plan's header carries after its split: its "from you" and "your view" words mean the anchor and facing.</summary>
        private const string AREA_PLAN_NOTE = "; distances and views from the area's anchor";

        private static readonly List<BotOwner> _areaMembers = new();
        private static readonly List<AreaEvent> _areaEvents = new();
        private static readonly HashSet<string> _aliveIds = new();
        private static readonly List<AreaState> _tickStates = new();

        private static Vector3 ToUnity(V3 v) => new(v.X, v.Y, v.Z);

        private static V3 ToCore(Vector3 v) => new(v.x, v.y, v.z);

        /// <summary>Whether a place concerns a bot of <paramref name="area"/> (AreaRules.Counts).</summary>
        private static bool Counts(Vector3 place, HeldArea area) => AreaRules.Counts(ToCore(place), area, AreaSettings);

        /// <summary>
        /// Puts a carry bot into the area of an order (AreaBook.Join: a team order's bots share one area, anything else makes one of
        /// its own, and a bot leaves any area it held). The bot leaves the squad's guard and Defend plans and forgets its spot; an
        /// order that leaves no living bot following ends Defend Me. Writes the bot's fork state.
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="bot">The carry bot.</param>
        /// <param name="data">Its MCS data.</param>
        /// <param name="order">The order.</param>
        /// <returns>The area the bot holds, or null.</returns>
        public static HeldArea JoinArea(McsAILeadPlayer lead, BotOwner bot, McsBotPlayerData data, AreaOrder order)
        {
            var entry = GetEntry(lead);
            if (entry == null || bot == null || data == null)
            {
                return null;
            }
            var area = entry.Areas.Join(bot.ProfileId, order, Time.time, AreaSettings);
            if (area == null)
            {
                return null;
            }
            entry.Plan?.Posts.Remove(bot.ProfileId);
            entry.DefendPlan?.Posts.Remove(bot.ProfileId);
            data.Fork.Area = area;
            data.Fork.ForgetSpot();
            SyncAreaStates(entry);
            EndDefendWhenEveryoneHolds(lead, entry);
            return area;
        }

        /// <summary>What a bot holds before a command's handler runs (AreaBook.Before); nothing for an unknown squad.</summary>
        public static AreaBefore BeforeCommand(McsAILeadPlayer lead, string botId)
        {
            var player = lead?.McsLeadPlayer;
            return player != null && _entries.TryGetValue(player.ProfileId, out var entry) ? entry.Areas.Before(botId) : default;
        }

        /// <summary>
        /// After a command's handler: a bot whose intents it cleared leaves the area it held, with the command as the reason, unless
        /// the command put it into an area (AreaBook.After). Writes the bot's fork state.
        /// </summary>
        public static void AfterCommand(McsAILeadPlayer lead, BotOwner bot, McsBotPlayerData data, AreaBefore before, bool intentsCleared,
            string commandType)
        {
            var player = lead?.McsLeadPlayer;
            if (before.Area == null || player == null || bot == null || data == null || !_entries.TryGetValue(player.ProfileId, out var entry))
            {
                return;
            }
            if (entry.Areas.After(bot.ProfileId, before, intentsCleared, commandType))
            {
                ReleaseBot(entry, data);
            }
        }

        /// <summary>
        /// A bot that cannot reach its area gives it up (the plan's A8): it says "Can't get there.", leaves the area and follows the
        /// player again, as MCS drops a Go To whose path fails five times. Writes the bot's intents and fork state.
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="bot">The carry bot.</param>
        /// <param name="data">Its MCS data.</param>
        public static void GiveUpArea(McsAILeadPlayer lead, BotOwner bot, McsBotPlayerData data)
        {
            var entry = GetEntry(lead);
            if (entry == null || bot == null || data == null || !entry.Areas.Leave(bot.ProfileId, AreaRules.CANT_GET_THERE))
            {
                return;
            }
            bot.TalkMsg(new McsMsg { PhraseTrigger = EPhraseTrigger.Negative, Keys = ["McsFork/CantGetThere"] });
            data.SetIntent([Intents.ShouldFollowMe, Intents.ShouldKeepFormation]);
            data.TargetPos = null;
            data.ProxyTargetId = null;
            data.MoveResetRequested = true;
            ReleaseBot(entry, data);
        }

        /// <summary>
        /// The door zones a bot's spots avoid: around its area's anchor when it holds one, otherwise around the player (DoorsOf); null
        /// with "Guard: keep doorways clear" off.
        /// </summary>
        public static IReadOnlyList<PlanDoor> DoorsAround(McsAILeadPlayer lead, BotOwner bot)
        {
            var player = lead?.McsLeadPlayer;
            if (player != null && _entries.TryGetValue(player.ProfileId, out var entry) && TryGetAreaState(entry, bot, out var state))
            {
                FillAreaMembers(player, state.Area);
                var doors = AreaDoors(state, ToUnity(state.Area.Anchor), _areaMembers);
                _areaMembers.Clear();
                return doors;
            }
            return DoorsOf(lead);
        }

        /// <summary>
        /// The spot a bot holding an area should stand at: from the area's plan, made (or made again) first when needed; a helper's
        /// support spot while it answers a help call; and, as under Defend Me, now and then a shift to another spot of its sector.
        /// Null when the plan has no spot for it; the Guard layer then takes a spot near the anchor.
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="bot">The carry bot asking.</param>
        public static GuardPost GetAreaPost(McsAILeadPlayer lead, BotOwner bot)
        {
            var entry = GetEntry(lead);
            var player = lead?.McsLeadPlayer;
            if (entry == null || player == null || bot == null || !TryGetAreaState(entry, bot, out var state))
            {
                return null;
            }
            FillAreaMembers(player, state.Area);
            var plan = RefreshAreaPlan(entry, state, player);
            var area = state.Area;
            var anchor = ToUnity(area.Anchor);
            var look = GuardPlanner.Facing(area.FacingYaw);
            var fork = bot.GetMcsBotPlayerData()?.Fork;
            if (!state.Help.Help.GroupActive && state.Help.Help.CallerOf(bot.ProfileId) != null)
            {
                var support = state.Help.SupportPost(bot, anchor, look, _areaMembers, plan.Posts, plan.Serial, state.Indoors,
                    AreaDoors(state, anchor, _areaMembers));
                if (support != null)
                {
                    _areaMembers.Clear();
                    return support;
                }
            }

            if (!plan.Posts.TryGetValue(bot.ProfileId, out var post))
            {
                _areaMembers.Clear();
                return null;
            }

            var atSpot = fork != null ? fork.Arrival.Arrived : Vector3.Distance(bot.Position, post.Spot) <= DEFEND_AT_SPOT;
            // Fork v23.1: the squad's living bots, not the area's: a bot alone in its area is the last bot alive only when it is.
            if (fork != null && fork.DefendShift.Tick(Time.time, atSpot, AreaRules.ShuffleCount(entry.LivingBots, _areaMembers.Count),
                _shiftSettings))
            {
                _otherPosts.Clear();
                var ringBots = _areaMembers.Count;
                foreach (var pair in plan.Posts)
                {
                    if (pair.Key != bot.ProfileId)
                    {
                        _otherPosts.Add(pair.Value);
                    }
                    // A ring bot's sector is sized by the bots on the ring, not the ones sent outside (as under Defend Me).
                    if (pair.Value.Outer != null)
                    {
                        ringBots--;
                    }
                }
                GuardPost shifted;
                var doors = AreaDoors(state, anchor, _areaMembers);
                var threat = AreaThreat(entry, state);
                using (ForkCost.Begin(CostKind.Defend))
                {
                    shifted = GuardPlanner.ShiftArea(anchor, area.FacingYaw, post, bot.Position, ringBots, threat, state.Indoors, _otherPosts, doors);
                }
                _otherPosts.Clear();
                if (shifted != null)
                {
                    plan.Posts[bot.ProfileId] = shifted;
                    post = shifted;
                    if (ForkConfig.DebugLog?.Value == true)
                    {
                        McsLogger.LogInfo($"[{ForkLog.Tag}] area shift for {ForkLog.BotName(bot)}: "
                            + GuardPlanner.DescribePost(anchor, look, bot.Position, shifted));
                    }
                }
            }
            _areaMembers.Clear();
            return post;
        }

        /// <summary>
        /// Every squad tick: dead bots leave their areas, each living bot's fork state names the area it holds (a bot whose area
        /// changed forgets its spot), an area bot keeps MCS's ShouldHoldPosition intent (so every "on a command of its own" test holds
        /// for it, whatever non-command code removed it), and ended areas' states go. Since fork v23.1 it also keeps the squad's
        /// living count (Entry.LivingBots). Expects _members to hold the squad's living bots.
        /// </summary>
        private static void SyncAreas(Entry entry, Player player)
        {
            entry.LivingBots = _members.Count;
            _aliveIds.Clear();
            foreach (var member in _members)
            {
                _aliveIds.Add(member.ProfileId);
            }
            entry.Areas.Tick(_aliveIds, ToCore(player.Position));
            foreach (var member in _members)
            {
                var data = member.GetMcsBotPlayerData();
                if (data == null)
                {
                    continue;
                }
                var area = entry.Areas.Of(member.ProfileId);
                if (data.Fork.Area != area)
                {
                    data.Fork.Area = area;
                    data.Fork.ForgetSpot();
                }
                if (area != null && !data.HasIntent(Intents.ShouldHoldPosition))
                {
                    data.AddIntent(Intents.ShouldHoldPosition);
                }
            }
            SyncAreaStates(entry);
        }

        /// <summary>Makes a state for each new area and drops each ended area's (its trace given up).</summary>
        private static void SyncAreaStates(Entry entry)
        {
            foreach (var area in entry.Areas.Areas)
            {
                if (!entry.AreaStates.ContainsKey(area.Id))
                {
                    entry.AreaStates[area.Id] = new AreaState(area);
                }
            }
            if (entry.AreaStates.Count == entry.Areas.Areas.Count)
            {
                return;
            }
            var held = new HashSet<int>();
            foreach (var area in entry.Areas.Areas)
            {
                held.Add(area.Id);
            }
            var ended = new List<int>();
            foreach (var pair in entry.AreaStates)
            {
                if (!held.Contains(pair.Key))
                {
                    ended.Add(pair.Key);
                }
            }
            foreach (var id in ended)
            {
                entry.AreaStates[id].Trace?.Abandon();
                entry.AreaStates.Remove(id);
            }
        }

        /// <summary>A bot that left its area: its fork state names none and it forgets its spot.</summary>
        private static void ReleaseBot(Entry entry, McsBotPlayerData data)
        {
            data.Fork.Area = null;
            data.Fork.ForgetSpot();
            SyncAreaStates(entry);
        }

        /// <summary>An order that left no living bot following ends Defend Me (the plan's A2: "and, for those bots, any Defend Me").</summary>
        private static void EndDefendWhenEveryoneHolds(McsAILeadPlayer lead, Entry entry)
        {
            var player = lead.McsLeadPlayer;
            if (player == null || !(entry.Machine.HasZone && entry.Machine.ZoneIsDefend))
            {
                return;
            }
            FillMembers(player);
            _aliveIds.Clear();
            foreach (var member in _members)
            {
                _aliveIds.Add(member.ProfileId);
            }
            _members.Clear();
            if (entry.Areas.EveryoneHolds(_aliveIds))
            {
                CancelDefend(lead);
            }
        }

        /// <summary>The state of the area a bot holds.</summary>
        private static bool TryGetAreaState(Entry entry, BotOwner bot, out AreaState state)
        {
            state = null;
            var area = bot != null ? entry.Areas.Of(bot.ProfileId) : null;
            return area != null && entry.AreaStates.TryGetValue(area.Id, out state);
        }

        /// <summary>Fills _areaMembers with the area's living bots, in the squad's order.</summary>
        private static void FillAreaMembers(Player player, HeldArea area)
        {
            _areaMembers.Clear();
            foreach (var member in McsMgr.GetAllAliveMcsSquadMembersByMcsLeadId(player.ProfileId))
            {
                var owner = member?.AIData?.BotOwner;
                if (owner != null && Holds(area, owner.ProfileId))
                {
                    _areaMembers.Add(owner);
                }
            }
        }

        /// <summary>Whether a bot is one of an area's members.</summary>
        private static bool Holds(HeldArea area, string botId)
        {
            for (var i = 0; i < area.Members.Count; i++)
            {
                if (area.Members[i] == botId)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Each held area's plan (made again when out of date, so the sectors are current) and help rules, once a squad tick.</summary>
        private static void TickAreas(Entry entry, Player player, float now)
        {
            if (entry.AreaStates.Count == 0)
            {
                return;
            }
            _tickStates.Clear();
            _tickStates.AddRange(entry.AreaStates.Values);
            foreach (var state in _tickStates)
            {
                FillAreaMembers(player, state.Area);
                if (_areaMembers.Count == 0)
                {
                    continue;
                }
                var plan = RefreshAreaPlan(entry, state, player);
                var anchor = ToUnity(state.Area.Anchor);
                state.Help.Tick(player, anchor, GuardPlanner.Facing(state.Area.FacingYaw), _areaMembers, plan.Posts, plan.Serial,
                    state.Indoors, now, AreaDoors(state, anchor, _areaMembers));
            }
            _areaMembers.Clear();
            _tickStates.Clear();
        }

        /// <summary>
        /// The area's plan, made again first when it is missing or out of date: a bot joined or left the area, a contact report within
        /// range of its anchor arrived or expired, a group contact of its bots started or ended, "bots kept beside you" changed, or
        /// its ways in were traced. Never because the player moved. A new plan restarts every bot's shift timer. Expects _areaMembers
        /// to hold the area's living bots.
        /// </summary>
        private static GuardPlanState RefreshAreaPlan(Entry entry, AreaState state, Player player)
        {
            var area = state.Area;
            var group = state.Help.Help.GroupActive;
            var report = !group && HasLiveReport(entry) && Counts(entry.ReportPosition, area);
            var reportId = report ? entry.ReportId : 0;
            var kept = ForkConfig.DefendKeepBeside?.Value ?? 2;
            var plan = state.Plan;
            if (plan != null && !plan.Stale && plan.Kept == kept && plan.ReportId == reportId
                && plan.GroupVersion == state.Help.Help.GroupVersion && plan.Roster == area.Version && plan.BotCount == _areaMembers.Count)
            {
                return plan;
            }
            plan = state.Plan = MakeAreaPlan(entry, state, player, AreaThreat(entry, state), reportId, report && entry.ReportHeard,
                group ? ", facing the group" : null, kept);
            plan.GroupVersion = state.Help.Help.GroupVersion;
            plan.Serial = ++state.Serial;
            foreach (var member in _areaMembers)
            {
                member.GetMcsBotPlayerData()?.Fork.DefendShift.Reset();
            }
            return plan;
        }

        /// <summary>
        /// What an area's plan faces: the middle of its bots' group contact, else a live contact report or heard alert within range of
        /// its anchor, else null.
        /// </summary>
        private static Vector3? AreaThreat(Entry entry, AreaState state)
        {
            if (state.Help.Help.GroupActive)
            {
                return ToUnity(state.Help.Help.GroupCentre);
            }
            return HasLiveReport(entry) && Counts(entry.ReportPosition, state.Area) ? entry.ReportPosition : (Vector3?)null;
        }

        /// <summary>
        /// Plans an area's spots for the bots in _areaMembers (GuardPlanner.PlanArea, in one frame as a Defend plan) and gives each the
        /// spot that keeps their total walk shortest; the ways in come from the area's trace or the squad's kept analysis when one fits
        /// the anchor (AreaWaysFor, which may start a trace instead). Since fork v23.1 a Go To's and a member Hold Position's plan
        /// faces front (AreaRules.FacesFront). With the diagnostic log on, writes the plan in the Defend plan's format under "area plan
        /// for &lt;player&gt;'s area &lt;id&gt;", its header ending with the ring it used.
        /// </summary>
        private static GuardPlanState MakeAreaPlan(Entry entry, AreaState state, Player player, Vector3? threat, int reportId, bool heard,
            string facing, int kept)
        {
            var area = state.Area;
            var anchor = ToUnity(area.Anchor);
            var look = GuardPlanner.Facing(area.FacingYaw);
            var plan = new GuardPlanState
            {
                Anchor = anchor, ReportId = reportId, BotCount = _areaMembers.Count, Facing = facing, Kept = kept, Roster = area.Version,
            };
            state.Indoors = IsIndoorsAt(anchor, player, _areaMembers);
            var doors = AreaDoors(state, anchor, _areaMembers);
            var ways = AreaWaysFor(entry, state, anchor, look, kept);
            var split = new DefendSplit { Bots = _areaMembers.Count, Kept = kept };
            var front = AreaRules.FacesFront(area.Origin, area.Team);
            var clock = Stopwatch.StartNew();
            List<GuardPost> posts;
            using (ForkCost.Begin(CostKind.Defend))
            {
                posts = GuardPlanner.PlanArea(anchor, area.FacingYaw, _areaMembers.Count, threat, state.Indoors, doors, ways, kept, split, front);
            }
            clock.Stop();
            AssignPosts(_areaMembers, posts, plan);
            if (ForkConfig.DebugLog?.Value == true)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] area plan for {AreaRules.PlanSubject(player.Profile?.Nickname, area)}: {(state.Indoors ? "indoors" : "outdoors")}, "
                    + $"{posts.Count} post(s) for {_areaMembers.Count} bot(s){facing ?? (threat.HasValue ? (heard ? ", facing a heard sound" : ", facing a contact report") : "")}"
                    + split.Text() + AREA_PLAN_NOTE + AreaRules.RingText(front));
                LogPlanBody(_areaMembers, anchor, look, plan, null,
                    SliceReport.Format(SliceStats.OneFrame(clock.Elapsed.TotalMilliseconds, PlanPhase.Spots)), doors);
            }
            return plan;
        }

        /// <summary>
        /// Fork v21.1's A2 and A3 at an area's anchor: the area's own traced ways when they fit it, else the squad's kept analysis when
        /// it does; when neither fits and a bot could be sent out, starts a trace at the anchor (unless one is under way or the last one
        /// kept nothing a few seconds ago). With the diagnostic log on, writes which it did.
        /// </summary>
        private static ApproachMap AreaWaysFor(Entry entry, AreaState state, Vector3 anchor, Vector3 look, int kept)
        {
            var at = ToCore(anchor);
            var map = DefendOverflow.Fits(state.Ways, at, _overflow) ? state.Ways : DefendOverflow.Fits(entry.Ways, at, _overflow) ? entry.Ways : null;
            switch (DefendOverflow.Step(state.Indoors, _areaMembers.Count, kept, map, at, state.Trace != null, Time.time, state.TracePausedUntil,
                _overflow))
            {
                case WaysInStep.Reuse:
                    LogDefend(AreaRules.KeptWaysText(state.Area, V3.Distance(map.Anchor, at)));
                    return map;
                case WaysInStep.Trace:
                    state.Trace = GuardPlanner.BeginAnalysis(anchor, look, _areaMembers.Count, Time.time, null, AreaJobDoors(state, anchor));
                    LogDefend(AreaRules.TracingText(state.Area));
                    return null;
                default:
                    return null;
            }
        }

        /// <summary>The door zones around an area's anchor (its own SquadDoors), or null with the doorway rules off or after a fault.</summary>
        private static IReadOnlyList<PlanDoor> AreaDoors(AreaState state, Vector3 anchor, List<BotOwner> members)
        {
            if (!DoorwayClear.On)
            {
                return null;
            }
            try
            {
                return state.Doors.Around(anchor, members, Time.time);
            }
            catch (System.Exception e)
            {
                DoorwayClear.Fault("the door zones (DoorZones)", e);
                return null;
            }
        }

        /// <summary>The doorway data an area's trace starts from (JobDoors at the anchor), or null.</summary>
        private static DoorSet AreaJobDoors(AreaState state, Vector3 anchor)
        {
            if (!DoorwayClear.On)
            {
                return null;
            }
            try
            {
                return state.Doors.ForJob(anchor, _areaMembers);
            }
            catch (System.Exception e)
            {
                DoorwayClear.Fault("the door zones (DoorZones)", e);
                return null;
            }
        }

        /// <summary>
        /// Gives one area's trace of the ways in its slice of this frame (the planner's budget) and takes its result. A trace that
        /// throws is dropped, none starts for that area for DefendOverflowSettings.TracePause s, and the exception goes to the BepInEx
        /// log at most once per 30 s.
        /// </summary>
        private static void RunAreaTrace(Entry entry, float now)
        {
            AreaState state = null;
            foreach (var candidate in entry.AreaStates.Values)
            {
                if (candidate.Trace != null)
                {
                    state = candidate;
                    break;
                }
            }
            if (state == null)
            {
                return;
            }
            try
            {
                var trace = state.Trace;
                using (ForkCost.Begin(CostKind.Planner))
                {
                    _sliceSettings.BudgetMs = ForkConfig.PlannerBudgetMs?.Value ?? 3f;
                    trace.RunFrame(_sliceSettings);
                }
                if (trace.Done)
                {
                    DeliverAreaTrace(state, trace, now);
                }
            }
            catch (System.Exception e)
            {
                state.Trace = null;
                state.TracePausedUntil = now + _overflow.TracePause;
                if (now - _lastFaultLog > FAULT_LOG_INTERVAL)
                {
                    _lastFaultLog = now;
                    McsLogger.LogError($"[{ForkLog.Tag}] an area's trace of the ways in (AreaHold, ApproachMap) failed: {e}");
                }
            }
        }

        /// <summary>
        /// Keeps a finished trace's ways in and doorways on the area and marks its plan stale, so it is made again with them within a
        /// squad tick; a trace that traced no route keeps nothing and pauses new ones.
        /// </summary>
        private static void DeliverAreaTrace(AreaState state, GuardPlanJob trace, float now)
        {
            state.Trace = null;
            var timing = SliceReport.Format(trace.Stats) + System.FormattableString.Invariant($", ready {now - trace.StartedAt:0.00} s after it began");
            if (trace.Analysis == null)
            {
                state.TracePausedUntil = now + _overflow.TracePause;
                LogDefend(AreaRules.NoTraceText(state.Area, timing));
                return;
            }
            state.Ways = trace.Analysis;
            state.Doors.SetTraced(trace.TracedDoors);
            LogDefend(AreaRules.TracedText(state.Area, trace.Analysis.Ways.Count, timing));
            if (state.Plan != null)
            {
                state.Plan.Stale = true;
            }
        }

        /// <summary>
        /// Whether an anchor lies indoors: the player or one of the area's bots standing near it on its floor is in an indoor zone, or
        /// solid geometry lies within 20 m straight above it (IsIndoors' roof test).
        /// </summary>
        private static bool IsIndoorsAt(Vector3 anchor, Player player, List<BotOwner> members)
        {
            if (Near(player.Position, anchor) && IsIndoors(player))
            {
                return true;
            }
            foreach (var member in members)
            {
                var body = member.GetPlayer;
                if (body != null && Near(body.Position, anchor) && body.AIData != null && body.AIData.EnvironmentId != 0)
                {
                    return true;
                }
            }
            return Physics.Raycast(anchor + Vector3.up * 1.8f, Vector3.up, 20f, LayersMaskController.HighPolyWithTerrainMask);

            static bool Near(Vector3 position, Vector3 at) =>
                Vector3.Distance(position, at) <= INDOORS_NEAR && Mathf.Abs(position.y - at.y) <= 1.5f;
        }

        /// <summary>Writes the "area: ... hold an area", "left the area" and "ended" lines for the changes since the last frame.</summary>
        private static void FlushAreaEvents(Entry entry)
        {
            entry.Areas.TakeEvents(_areaEvents);
            if (_areaEvents.Count == 0)
            {
                return;
            }
            if (ForkConfig.DebugLog?.Value == true)
            {
                foreach (var change in _areaEvents)
                {
                    switch (change.Kind)
                    {
                        case AreaEventKind.Made:
                            var player = entry.Lead?.McsLeadPlayer;
                            var metres = player != null ? Vector3.Distance(player.Position, ToUnity(change.Area.Anchor)) : 0f;
                            LogDefend(AreaRules.MadeText(AreaRules.Names(change.Area, AreaBotName), change.Area, metres));
                            break;
                        case AreaEventKind.Left:
                            LogDefend(AreaRules.LeftText(AreaBotName(change.BotId), change.Reason, change.Area));
                            break;
                        default:
                            LogDefend(AreaRules.EndedText(change.Reason, change.Area));
                            break;
                    }
                }
            }
            _areaEvents.Clear();
        }

        /// <summary>A carry bot's log name by profile id, dead bots too.</summary>
        private static string AreaBotName(string botId)
        {
            foreach (var bot in McsMgr.GetAllMcsBotPlayer())
            {
                if (bot.ProfileId == botId)
                {
                    return ForkLog.BotName(bot);
                }
            }
            return botId;
        }
    }
}
