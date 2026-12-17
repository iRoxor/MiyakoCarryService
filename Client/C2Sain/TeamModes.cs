// TeamModes.cs -- one TeamModeMachine per player squad, ticked from the bots' layers.
//
// Owner of the per-squad mode state for the whole raid. C2Gate (C2 layer gate),
// McsGuardLayer, ForkCommands and ForkDebug call Get(); the first caller after
// 0.2 s ticks the machine with the player's position and whether anyone in the
// squad is engaged. ContactReports records contact reports (which also start
// Guard at once) and the player's sightings; HeardWatch records places where a
// carry bot heard an unseen enemy, and while the squad follows, raises an alert
// that works like a short contact report (AlertHeard; fork v8). The guards look at
// the freshest of the engagement threat, the report, the sighting and the heard
// place, each guard only when its sector covers it (ShouldFaceThreat; fork v7
// turned every guard toward it). It also owns each squad's
// guard plan (GuardPlanner): McsGuardLayer asks GetGuardPost for its bot's post,
// and the plan is remade when the player has moved 4 m (PlanScheduleSettings.
// ReplanMove), a contact report arrives or expires, or the number of living bots
// changes. Since fork v12 "remade" means a GuardPlanJob (GuardPlanner.BeginPlan)
// that GameLoop.Update's call to Pump runs a few milliseconds per frame
// (Core/PlanSlicer.cs, the "Guard: planning time per frame" setting) and delivers when it is
// done; Core/PlanScheduler.cs decides, per squad, whether a request uses the plan in
// force, starts a job, carries one on or restarts it. Until a job delivers, the bots
// keep the plan in force (a bot it has no post for follows the player, as for any
// bot a plan leaves without a post). BrainMgr.OnRaidEnded calls Clear(). No
// MonoBehaviour is involved.
// Defend Me (ForkCommands.DefendMe) places the machine's Defend zone through
// StartDefend; Regroup ends it through CancelDefend, and so does the player
// leaving the zone. While the zone exists McsGuardLayer asks GetDefendPost instead:
// a squad Defend plan (GuardPlanner.PlanDefend), remade when the player has moved
// DEFEND_REPLAN_MOVE m, a report arrives or expires, or a bot dies, plus each bot's
// own shifts to new spots (Core/DefendShuffle.cs, GuardPlanner.ShiftDefend).
// Since fork v11 each squad also has a hold-fire gate (Core/Stance.cs, ReactiveGate; called PassiveGate before fork
// v18), ticked with the machine and read by DecisionPolicy through IsReactiveReleased: a Reactive squad holds fire
// until a carry bot or the player is shot at (any near miss on a bot counts; on the player, since the fork v20 addendum,
// one from a shooter aiming at the squad), or the player fires at an enemy (when the "Reactive: fight when you shoot"
// setting is on), and is released until the squad leaves combat.
// Since fork v18 each squad also has a set of hostile enemies (Core/HoldFire.cs, HostileSet): the enemies that hit a
// carry bot or the player, or (fork v20) whose bullets passed near either while they aimed at the squad. ApplyDamagePatch,
// McsAILeadPlayer.MarkLeadAttacker and NearMissWatch (PlayHitEffectPatch) call MarkHostile in every stance; the new Passive
// stance fires only at those enemies, and only within its range (IsHostile, asked by DecisionPolicy, SainShootGatePatch and
// HoldFireGate). Clear() forgets the sets at raid end.
// Since fork v19 each squad also has a SquadCombat (C2Sain/SquadCombat.cs: the shared target, when each enemy last attacked,
// the flank turn, the "spread:" lines) and a SquadDefend (C2Sain/SquadDefend.cs: Defend Me in a fight). Pump ticks both every
// 0.2 s, outside SAIN's own code because they hand SAIN sightings; SquadDefend only while the squad has a Defend zone. While the
// squad fights, with a target and no contact report of the player's newer than 20 s, the guard plan faces the target (GetGuardPost).
// In a Defend Me group contact the Defend plan faces the group's middle; a helper's post is its support spot (GetDefendPost).
// Since fork v21 each squad also has its door zones (C2Sain/DoorZoneSource.cs, SquadDoors), which every guard, Defend, shift and
// support plan gets while "Guard: keep doorways clear" is on, and which follow spots and the doorway rules read (DoorsOf).
// Since fork v21.1 each squad also keeps the ways into the player's room (Core/ApproachMap.cs) from its last plan job that traced
// routes. A Defend plan made indoors with more bots than "Defend Me: bots kept beside you indoors" uses them when they were traced near
// the player (Core/DefendOverflow.cs), sending the others to posts outside the ways in; when none fit, it keeps every bot beside
// the player and starts a trace (GuardPlanner.BeginAnalysis), which Pump runs in slices and which makes the Defend plan again once
// done.
// Since fork v22 each squad also has its held areas (Core/AreaHold.cs, AreaBook): a Go To or Hold Position makes the bots that
// receive it hold an area, planned and steered like Defend Me around the area's anchor (TeamModesAreas.cs, the area half of this
// class). A bot holding an area is left out of the guard and Defend plans, and an order that leaves no bot following ends Defend Me.
// Reads and writes no files; with "Diagnostics: diagnostic log" on it writes mode
// changes, every guard and Defend plan (each bot's post, its cover and the bot's
// path to it, from GuardPlanner.DescribePost, since fork v21 a "door zones:" line, then one line with the plan's timing: the
// indoor planner's own line, or "plan timing:"), since fork v21.1 the Defend header's count of bots beside you and the
// "defend:" lines about the ways in, and every Defend shift to the BepInEx log.

using System.Collections.Generic;
using Comfort.Common;
using EFT;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Misc;
using MiyakoCarryService.Client.Mgrs;
using MiyakoCarryService.Client.Utils;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>Registry and ticker of per-squad modes (and, since fork v22, held areas: TeamModesAreas.cs). Main-thread only.</summary>
    internal static partial class TeamModes
    {
        /// <summary>Seconds between ticks of one squad's machine.</summary>
        private const float TICK_INTERVAL = 0.2f;

        /// <summary>Seconds a recorded threat position stays useful for guards to look at.</summary>
        private const float THREAT_MEMORY = 10f;

        /// <summary>Seconds a contact report ("I see the enemy") stays the guards' focus.</summary>
        private const float REPORT_MEMORY = 30f;

        /// <summary>Seconds a sighting handed over from the player's view stays a look target.</summary>
        private const float SIGHTING_MEMORY = 10f;

        /// <summary>Seconds a place where a carry bot heard an unseen enemy stays a look target (fork v8).</summary>
        private const float HEARD_MEMORY = 8f;

        /// <summary>
        /// Seconds an alert from a heard sound (HeardWatch, while following) stays the guards' focus,
        /// shorter than a contact report's 30 s because nobody has seen the enemy.
        /// </summary>
        private const float HEARD_ALERT_MEMORY = 15f;

        /// <summary>Seconds a guard keeps its answer to "should I face the squad's threat?" (ShouldFaceThreat is not free).</summary>
        public const float FACE_CHECK_INTERVAL = 0.5f;

        /// <summary>Seconds after the player hits an identified enemy during which the player counts as engaged.</summary>
        private const float PLAYER_SHOT_WINDOW = 3f;

        /// <summary>
        /// Fork v11: seconds a hit or near miss on a bot, a hit on the player (since the fork v20 addendum a near miss on them
        /// too), or the player firing at an enemy counts as "just now" for the Reactive gate. Longer than the 0.2 s tick so no
        /// event falls between two ticks.
        /// </summary>
        private const float REACTIVE_EVENT_WINDOW = 1.5f;

        /// <summary>
        /// Metres the player may move inside a Defend Me zone before the squad's Defend spots are
        /// picked again. The spots are 3-5 m out, so a 2 m move already leaves some 1-7 m away.
        /// </summary>
        private const float DEFEND_REPLAN_MOVE = 2f;

        /// <summary>
        /// A bot this close (m) to its Defend spot counts as there when its fork state is missing.
        /// Otherwise the Guard layer's arrival verdict is used (within 1.25 m, or stalled within 3 m;
        /// Core/ArrivalWatch.cs), so a bot stopped just short of its spot may still shift.
        /// </summary>
        private const float DEFEND_AT_SPOT = 1.25f;

        private sealed class Entry
        {
            public readonly TeamModeMachine Machine = new();
            public float NextTick;
            public bool HasThreat;
            public Vector3 ThreatPosition;
            public float ThreatTime = -999f;
            public bool HasReport;
            public Vector3 ReportPosition;
            public float ReportTime = -999f;
            public float ReportMemory = REPORT_MEMORY;
            public bool ReportHeard;
            public int ReportId;
            public bool HasHeard;
            public Vector3 HeardPosition;
            public float HeardTime = -999f;
            public bool HasSighting;
            public Vector3 SightingPosition;
            public float SightingTime = -999f;
            public GuardPlanState Plan;
            public GuardPlanState DefendPlan;
            public readonly ReactiveGate Reactive = new();

            /// <summary>Fork v18: the enemies that attacked this squad first (Core/HoldFire.cs); filled in every stance.</summary>
            public readonly HostileSet Hostile = new();

            /// <summary>Fork v19: the shared target, the attack times and the flank turn (C2Sain/SquadCombat.cs).</summary>
            public readonly SquadCombat Combat = new();

            /// <summary>Fork v19: Defend Me in a fight (C2Sain/SquadDefend.cs).</summary>
            public readonly SquadDefend Defend = new();

            /// <summary>Fork v21: the squad's door zones (C2Sain/DoorZoneSource.cs).</summary>
            public readonly SquadDoors Doors = new();

            /// <summary>Fork v19: when Pump next ticks Combat and Defend.</summary>
            public float NextSquadTick;

            /// <summary>Fork v19: counts the Defend plans made, so a support spot picked for an older plan is picked again.</summary>
            public int DefendPlanSerial;

            /// <summary>Fork v12: decides when the guard plan is made, kept, carried on or dropped (Core/PlanScheduler.cs).</summary>
            public readonly PlanScheduler Schedule = new();

            /// <summary>Fork v12: the guard plan being made a few milliseconds per frame by Pump, or null. Null whenever Schedule says no job is under way.</summary>
            public GuardPlanJob Job;

            /// <summary>Fork v12: the squad's lead, kept so Pump can deliver a finished plan outside any bot's request.</summary>
            public McsAILeadPlayer Lead;

            /// <summary>
            /// Fork v21.1: the ways into the room that the squad's last plan job with traced routes found (a guard plan or Defend Me's
            /// trace); the newest replaces the last. Null until one traced. Read by MakeDefendPlan.
            /// </summary>
            public ApproachMap Ways;

            /// <summary>Fork v21.1: Defend Me's trace of the ways in, run by Pump a few milliseconds a frame, or null.</summary>
            public GuardPlanJob Trace;

            /// <summary>Fork v21.1: no new trace before this Time.time (the last one kept nothing, or threw).</summary>
            public float TracePausedUntil = float.NegativeInfinity;

            /// <summary>Fork v22: which bots hold which Go To or Hold Position area (Core/AreaHold.cs).</summary>
            public readonly AreaBook Areas = new();

            /// <summary>
            /// Fork v23.1: the squad's living carry bots, wherever they are, as counted by the last squad tick; 0 until one ran. An area
            /// bot's shuffle rolls with it (TeamModesAreas.cs: written by SyncAreas, read by GetAreaPost).
            /// </summary>
            public int LivingBots;

            /// <summary>Fork v22: each held area's plan, help state, door zones, ways in and trace, by area id (TeamModesAreas.cs).</summary>
            public readonly Dictionary<int, AreaState> AreaStates = new();
        }

        /// <summary>
        /// A squad's guard or Defend plan (since fork v22 also a held area's): where it was made, under which report, for how many
        /// bots, and each bot's post. A Defend or area plan's posts change as bots shift (GetDefendPost, GetAreaPost). Since fork v19
        /// a guard plan facing the squad's target carries the facing version as a negative ReportId; a Defend plan also remembers the
        /// group contact it was made under (GroupVersion) and its serial number; Facing, when set, is the "facing ..." phrase of the
        /// plan's log header. Since fork v21.1 a Defend plan also remembers the "bots kept beside you" it was made with (Kept), and is
        /// made again once Stale (the ways in were traced). Since fork v22 Roster is the squad's AreaBook.Roster a guard or Defend
        /// plan was made under (bots holding areas are left out of it), or the area's own Version for an area's plan.
        /// </summary>
        private sealed class GuardPlanState
        {
            public Vector3 Anchor;
            public int ReportId;
            public int BotCount;
            public int GroupVersion;
            public int Serial;
            public string Facing;
            public int Kept;
            public bool Stale;
            public int Roster;
            public readonly Dictionary<string, GuardPost> Posts = new();
        }

        private static readonly Dictionary<string, Entry> _entries = new();
        private static readonly List<BotOwner> _members = new();

        /// <summary>Fork v21: the bots handed to the door zone collection; apart from _members, since DoorsOf can run inside a loop over it.</summary>
        private static readonly List<BotOwner> _doorMembers = new();
        private static readonly List<V3> _botPoints = new();
        private static readonly List<V3> _postPoints = new();
        private static readonly List<GuardPost> _otherPosts = new();
        private static readonly List<float> _offsets = new();
        private static readonly TeamModeSettings _settings = new();
        private static readonly DefendShuffleSettings _shiftSettings = new();
        private static readonly StanceSettings _stanceSettings = new();

        /// <summary>Fork v12: when a squad's guard plan is made, kept or dropped (Core/PlanScheduler.cs); defaults, never changed.</summary>
        private static readonly PlanScheduleSettings _scheduleSettings = new();

        /// <summary>Fork v12: the time budget per frame for plan jobs; Pump refreshes BudgetMs from the "Guard: planning time per frame" setting.</summary>
        private static readonly SliceSettings _sliceSettings = new();

        /// <summary>Fork v21.1: the Defend overflow's tunables (Core/DefendOverflow.cs), the defaults; the planner holds its own copy.</summary>
        private static readonly DefendOverflowSettings _overflow = new();

        /// <summary>Fork v12: the entries Pump visits, copied first so nothing it calls can change the list it walks.</summary>
        private static readonly List<Entry> _pumpEntries = new();

        /// <summary>Fork v12: seconds between logs of an exception from a plan job (Time.time of the last one is _lastFaultLog).</summary>
        private const float FAULT_LOG_INTERVAL = 30f;

        private static float _lastFaultLog = -999f;
        private static McsMgr McsMgr => field ??= MgrAccessor.Get<McsMgr>();

        /// <summary>
        /// Returns the squad's machine, ticking it first when a tick is due.
        /// </summary>
        /// <param name="lead">The player's MCS lead object; null returns null.</param>
        public static TeamModeMachine Get(McsAILeadPlayer lead)
        {
            var entry = GetEntry(lead);
            return entry?.Machine;
        }

        /// <summary>
        /// Where guards should look: the squad's current threat (the engaged bot's goal enemy, or the
        /// player's attacker) if recent, else a contact report under 30 s old (15 s for an alert from a
        /// heard sound), else a sighting from the player's view under 10 s old, else a place where a carry
        /// bot heard an unseen enemy under 8 s old. False when none of them is recent. Since fork v22, for a bot
        /// holding an area, only a place within AreaHoldSettings.ThreatRange of the area's anchor counts
        /// (AreaRules.Counts); the next in that order is taken instead.
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="area">Fork v22: the asking bot's area, or null.</param>
        /// <param name="position">Where to look.</param>
        public static bool TryGetThreat(McsAILeadPlayer lead, HeldArea area, out Vector3 position)
        {
            var entry = GetEntry(lead);
            var now = Time.time;
            if (entry != null && entry.HasThreat && now - entry.ThreatTime <= THREAT_MEMORY && Counts(entry.ThreatPosition, area))
            {
                position = entry.ThreatPosition;
                return true;
            }
            if (entry != null && entry.HasReport && now - entry.ReportTime <= entry.ReportMemory && Counts(entry.ReportPosition, area))
            {
                position = entry.ReportPosition;
                return true;
            }
            if (entry != null && entry.HasSighting && now - entry.SightingTime <= SIGHTING_MEMORY && Counts(entry.SightingPosition, area))
            {
                position = entry.SightingPosition;
                return true;
            }
            if (entry != null && entry.HasHeard && now - entry.HeardTime <= HEARD_MEMORY && Counts(entry.HeardPosition, area))
            {
                position = entry.HeardPosition;
                return true;
            }
            position = default;
            return false;
        }

        /// <summary>
        /// The contact report guards should face, while it is under 30 s old, with its id (it changes
        /// with every report, so guards know to pick new spots). False when there is none.
        /// </summary>
        public static bool TryGetReport(McsAILeadPlayer lead, out Vector3 position, out int reportId)
        {
            var entry = GetEntry(lead);
            if (entry != null && entry.HasReport && Time.time - entry.ReportTime <= entry.ReportMemory)
            {
                position = entry.ReportPosition;
                reportId = entry.ReportId;
                return true;
            }
            position = default;
            reportId = 0;
            return false;
        }

        /// <summary>
        /// Records an "I see the enemy" report and starts Guard at the player's position at once (a
        /// Defend Me zone is left alone). Side effect: guards re-pick spots facing the mark. Since fork v19 the reported enemy also
        /// ranks second in the squad's target choice for 20 s (SquadCombat.NoteReport).
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="mark">The reported enemy's position, or where the crosshair hit.</param>
        /// <param name="playerPos">The player's position, the new Guard zone's centre.</param>
        /// <param name="enemyProfileId">The reported enemy's profile id, or null when only a spot was marked.</param>
        public static void ReportContact(McsAILeadPlayer lead, Vector3 mark, Vector3 playerPos, string enemyProfileId = null)
        {
            var entry = GetEntry(lead);
            if (entry == null)
            {
                return;
            }
            RefreshSettings();
            entry.Combat.NoteReport(enemyProfileId, Time.time);
            entry.HasReport = true;
            entry.ReportPosition = mark;
            entry.ReportTime = Time.time;
            entry.ReportMemory = REPORT_MEMORY;
            entry.ReportHeard = false;
            entry.ReportId++;
            entry.Machine.StartGuard(new V3(playerPos.x, playerPos.y, playerPos.z), _settings);
        }

        /// <summary>
        /// An alert from a heard, unseen enemy while the squad follows the player (HeardWatch): like a
        /// contact report, Guard starts at the player with posts in cover facing the sound, but the focus
        /// lasts HEARD_ALERT_MEMORY s. A live contact report from the player is never replaced. Returns
        /// true when the alert was raised.
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="mark">Where the sound was heard.</param>
        /// <param name="playerPos">The player's position, the Guard zone's centre.</param>
        public static bool AlertHeard(McsAILeadPlayer lead, Vector3 mark, Vector3 playerPos)
        {
            var entry = GetEntry(lead);
            if (entry == null || entry.Machine.Mode != TeamMode.C2)
            {
                return false;
            }
            if (entry.HasReport && !entry.ReportHeard && Time.time - entry.ReportTime <= entry.ReportMemory)
            {
                return false;
            }
            RefreshSettings();
            entry.HasReport = true;
            entry.ReportPosition = mark;
            entry.ReportTime = Time.time;
            entry.ReportMemory = HEARD_ALERT_MEMORY;
            entry.ReportHeard = true;
            entry.ReportId++;
            entry.Machine.StartGuard(new V3(playerPos.x, playerPos.y, playerPos.z), _settings);
            return true;
        }

        /// <summary>Records where a carry bot heard an unseen enemy, as a short-lived look target (HeardWatch).</summary>
        public static void RecordHeard(McsAILeadPlayer lead, Vector3 position)
        {
            var entry = GetEntry(lead);
            if (entry == null)
            {
                return;
            }
            entry.HasHeard = true;
            entry.HeardPosition = position;
            entry.HeardTime = Time.time;
        }

        /// <summary>
        /// Whether this guard should turn toward the squad's threat: only guards whose watch direction
        /// (BotForkState.GuardOutward) is within ThreatSectors.DEFAULT_HALF_WIDTH degrees of the threat,
        /// or the closest one when no guard's is (Core/Hearing.cs, ThreatSectors). Fork v7 turned every
        /// guard toward it. Callers cache the answer for FACE_CHECK_INTERVAL s. Since fork v22 the guards compared are
        /// the bot's own group: its area's bots, or the bots holding no area.
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="bot">The guard asking.</param>
        /// <param name="threat">The threat's position (TryGetThreat).</param>
        public static bool ShouldFaceThreat(McsAILeadPlayer lead, BotOwner bot, Vector3 threat)
        {
            var player = lead?.McsLeadPlayer;
            if (player == null || bot == null)
            {
                return true;
            }
            FillGroup(player, bot.GetMcsBotPlayerData()?.Fork.Area);
            _offsets.Clear();
            var me = -1;
            foreach (var member in _members)
            {
                var watch = member.GetMcsBotPlayerData()?.Fork.GuardOutward ?? Vector3.zero;
                if (watch.sqrMagnitude < 0.01f)
                {
                    watch = member.LookDirection;
                }
                var toThreat = threat - member.Position;
                if (member.ProfileId == bot.ProfileId)
                {
                    me = _offsets.Count;
                }
                _offsets.Add(GuardFormation.AngleBetween(GuardFormation.YawOf(watch.x, watch.z), GuardFormation.YawOf(toThreat.x, toThreat.z)));
            }
            _members.Clear();
            return me < 0 || ThreatSectors.ShouldFace(_offsets, me, ThreatSectors.DEFAULT_HALF_WIDTH);
        }

        /// <summary>
        /// Defend Me: places the squad's Defend zone (TeamModeSettings.DefendRadius, 5 m) at the player's
        /// position, replacing any Guard zone, and drops the old Defend plan so spots are picked afresh.
        /// Called once per bot that received the order; repeats only re-anchor the zone. A new zone also forgets
        /// any help calls (fork v19).
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="playerPos">Where the player stood when the order was given.</param>
        public static void StartDefend(McsAILeadPlayer lead, Vector3 playerPos)
        {
            var entry = GetEntry(lead);
            if (entry == null)
            {
                return;
            }
            RefreshSettings();
            var startedNow = !(entry.Machine.HasZone && entry.Machine.ZoneIsDefend);
            entry.Machine.StartDefend(new V3(playerPos.x, playerPos.y, playerPos.z), _settings);
            entry.DefendPlan = null;
            if (startedNow)
            {
                entry.Defend.Stop();
            }
            if (startedNow && ForkConfig.DebugLog?.Value == true)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] squad of {lead.McsLeadPlayer?.Profile?.Nickname}: Defend Me ordered");
            }
        }

        /// <summary>Ends Defend Me (Regroup does this); a Guard zone is left alone. Logs it when debug logging is on.</summary>
        /// <param name="lead">The player's MCS lead object.</param>
        public static void CancelDefend(McsAILeadPlayer lead)
        {
            var entry = GetEntry(lead);
            if (entry == null || !entry.Machine.ZoneIsDefend)
            {
                return;
            }
            entry.Machine.CancelDefend();
            entry.DefendPlan = null;
            entry.Defend.Stop();
            StopTrace(entry);
            if (ForkConfig.DebugLog?.Value == true)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] squad of {lead.McsLeadPlayer?.Profile?.Nickname}: Defend Me cancelled");
            }
        }

        /// <summary>
        /// Fork v11 (called IsPassiveReleased before fork v18): whether a Reactive squad may fight now (Core/Stance.cs,
        /// ReactiveGate). Ticks the squad first when a tick is due. True when the squad is unknown, so a fault never
        /// silences a bot.
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        public static bool IsReactiveReleased(McsAILeadPlayer lead)
        {
            var entry = GetEntry(lead);
            return entry == null || entry.Reactive.Released;
        }

        /// <summary>
        /// Fork v18: records that an enemy attacked the squad first (it hit a carry bot or the player, or, since fork v20, its bullet
        /// passed near either while it aimed at the squad), so the new Passive stance may fire at it from now until the raid ends. The first cause is kept. Does not tick
        /// the squad. With "Diagnostics: diagnostic log" on, the first marking of each enemy writes "passive: &lt;enemy&gt; is hostile:
        /// hit bot|hit you|shot near bot|shot near you". Called whatever the stance, so an enemy that attacked before the switch
        /// to Passive is still hostile. Since fork v19 every call also records the time of the attack (SquadCombat.Attacks), which
        /// the squad's target choice and its SAIN hook read.
        /// </summary>
        /// <param name="lead">The player's MCS lead object; null marks nothing.</param>
        /// <param name="enemyProfileId">The enemy's profile id.</param>
        /// <param name="enemyName">The enemy's name, for the log line.</param>
        /// <param name="cause">What the enemy did.</param>
        /// <param name="victimBotId">Fork v19: the carry bot it hit, for a hit on a bot; null otherwise.</param>
        public static void MarkHostile(McsAILeadPlayer lead, string enemyProfileId, string enemyName, HostileCause cause, string victimBotId = null)
        {
            try
            {
                var player = lead?.McsLeadPlayer;
                if (player == null || string.IsNullOrEmpty(enemyProfileId))
                {
                    return;
                }
                var id = player.ProfileId;
                if (!_entries.TryGetValue(id, out var entry))
                {
                    entry = new Entry();
                    _entries[id] = entry;
                }
                entry.Combat.Attacks.Record(enemyProfileId, cause, victimBotId, Time.time);
                if (entry.Hostile.Mark(enemyProfileId, cause) && ForkConfig.DebugLog?.Value == true)
                {
                    var what = cause switch
                    {
                        HostileCause.HitBot => "hit bot",
                        HostileCause.HitPlayer => "hit you",
                        HostileCause.ShotNearBot => "shot near bot",
                        _ => "shot near you",
                    };
                    McsLogger.LogInfo($"[{ForkLog.Tag}] passive: {enemyName} is hostile: {what}");
                }
            }
            catch (System.Exception e)
            {
                // Called from the game's damage and hit-effect code: noting an attacker must never break either. Logged at most once.
                if (!_loggedHostileFault)
                {
                    _loggedHostileFault = true;
                    McsLogger.LogError(e);
                }
            }
        }

        /// <summary>True once a fault in <see cref="MarkHostile"/> was logged (the first only).</summary>
        private static bool _loggedHostileFault;

        /// <summary>
        /// Fork v18: whether an enemy attacked the squad first (<see cref="MarkHostile"/>). Does not tick the squad and creates
        /// nothing. False when the squad or the enemy is unknown.
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="enemyProfileId">The enemy's profile id.</param>
        public static bool IsHostile(McsAILeadPlayer lead, string enemyProfileId)
        {
            var player = lead?.McsLeadPlayer;
            return player != null && _entries.TryGetValue(player.ProfileId, out var entry) && entry.Hostile.IsHostile(enemyProfileId);
        }

        /// <summary>
        /// Fork v21: the door zones around the squad's player (made again at most once a second), or null while "Guard: keep doorways
        /// clear" is off, the squad is unknown or reading the doors failed (the callers then keep build 20's rules). Does not tick
        /// the squad.
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        public static IReadOnlyList<PlanDoor> DoorsOf(McsAILeadPlayer lead)
        {
            var player = lead?.McsLeadPlayer;
            return player != null && _entries.TryGetValue(player.ProfileId, out var entry) ? DoorsOf(entry, player) : null;
        }

        /// <summary><see cref="DoorsOf(McsAILeadPlayer)"/> for a squad entry.</summary>
        private static IReadOnlyList<PlanDoor> DoorsOf(Entry entry, Player player)
        {
            if (!DoorwayClear.On)
            {
                return null;
            }
            try
            {
                FillDoorMembers(player);
                return entry.Doors.Around(player.Position, _doorMembers, Time.time);
            }
            catch (System.Exception e)
            {
                DoorwayClear.Fault("the door zones (DoorZones)", e);
                return null;
            }
        }

        /// <summary>Fills _doorMembers with the squad's living carry bots.</summary>
        private static void FillDoorMembers(Player player)
        {
            _doorMembers.Clear();
            foreach (var member in McsMgr.GetAllAliveMcsSquadMembersByMcsLeadId(player.ProfileId))
            {
                var owner = member?.AIData?.BotOwner;
                if (owner != null)
                {
                    _doorMembers.Add(owner);
                }
            }
        }

        /// <summary>True while the squad has a Defend Me zone, in combat or not.</summary>
        public static bool IsDefending(McsAILeadPlayer lead)
        {
            var machine = Get(lead);
            return machine != null && machine.HasZone && machine.ZoneIsDefend;
        }

        /// <summary>Fork v19: the squad's SquadCombat, creating and ticking the squad's entry as <see cref="Get"/> does; null without a lead.</summary>
        public static SquadCombat CombatOf(McsAILeadPlayer lead)
        {
            return GetEntry(lead)?.Combat;
        }

        /// <summary>
        /// Fork v19: the squad's combat and Defend state without ticking or creating anything (the SAIN target hook runs inside
        /// SAIN's decision loop). False when the squad is unknown. Since fork v22, for a bot holding an area, the area's help state,
        /// with <paramref name="defending"/> true.
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="bot">The carry bot asking.</param>
        /// <param name="combat">The squad's SquadCombat.</param>
        /// <param name="defend">The squad's SquadDefend, or the bot's area's.</param>
        /// <param name="defending">The squad has a Defend Me zone, or the bot holds an area.</param>
        public static bool TryGetSquad(McsAILeadPlayer lead, BotOwner bot, out SquadCombat combat, out SquadDefend defend, out bool defending)
        {
            var player = lead?.McsLeadPlayer;
            if (player == null || !_entries.TryGetValue(player.ProfileId, out var entry))
            {
                combat = null;
                defend = null;
                defending = false;
                return false;
            }
            combat = entry.Combat;
            if (TryGetAreaState(entry, bot, out var held))
            {
                defend = held.Help;
                defending = true;
                return true;
            }
            defend = entry.Defend;
            defending = entry.Machine.HasZone && entry.Machine.ZoneIsDefend;
            return true;
        }

        /// <summary>
        /// Fork v19: whether the Defend Me hold applies to a bot, and the spot it is held around (SquadDefend.TryGetHoldAnchor with
        /// the bot's Defend plan post). Does not tick the squad. Since fork v22 a bot holding an area is under the same hold around
        /// its area plan post (or the area's anchor).
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="bot">The carry bot.</param>
        /// <param name="anchor">The spot the hold is around.</param>
        public static bool TryGetHold(McsAILeadPlayer lead, BotOwner bot, out Vector3 anchor)
        {
            anchor = default;
            var player = lead?.McsLeadPlayer;
            if (player == null || bot == null || !_entries.TryGetValue(player.ProfileId, out var entry))
            {
                return false;
            }
            GuardPost own = null;
            if (TryGetAreaState(entry, bot, out var held))
            {
                held.Plan?.Posts.TryGetValue(bot.ProfileId, out own);
                return held.Help.TryGetHoldAnchor(bot, true, own, ToUnity(held.Area.Anchor), out anchor);
            }
            entry.DefendPlan?.Posts.TryGetValue(bot.ProfileId, out own);
            return entry.Defend.TryGetHoldAnchor(bot, entry.Machine.HasZone && entry.Machine.ZoneIsDefend, own, player.Position, out anchor);
        }

        /// <summary>
        /// The spot this bot should hold under Defend Me, from its squad's Defend plan, which is made (or
        /// made again) first when needed; see the file header. Since fork v19 a bot answering a help call gets its support spot
        /// instead (SquadDefend.SupportPost). Otherwise it also rolls the bot's shift timer: a bot
        /// standing at its spot sometimes moves to another one in its sector (Core/DefendShuffle.cs).
        /// Null when the plan has no spot for the bot; the Guard layer then falls back to a follow spot.
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="bot">The carry bot asking.</param>
        public static GuardPost GetDefendPost(McsAILeadPlayer lead, BotOwner bot)
        {
            var entry = GetEntry(lead);
            var player = lead?.McsLeadPlayer;
            if (entry == null || player == null || bot == null)
            {
                return null;
            }

            FillFollowers(entry, player);
            var plan = RefreshDefendPlan(entry, player);
            var fork = bot.GetMcsBotPlayerData()?.Fork;
            if (!entry.Defend.Help.GroupActive && entry.Defend.Help.CallerOf(bot.ProfileId) != null)
            {
                var support = entry.Defend.SupportPost(bot, player.Position, player.LookDirection, _members, plan.Posts, plan.Serial,
                    IsIndoors(player), DoorsOf(entry, player));
                if (support != null)
                {
                    _members.Clear();
                    return support;
                }
            }

            var threat = DefendThreat(entry);
            if (!plan.Posts.TryGetValue(bot.ProfileId, out var post))
            {
                _members.Clear();
                return null;
            }

            var atSpot = fork != null ? fork.Arrival.Arrived : Vector3.Distance(bot.Position, post.Spot) <= DEFEND_AT_SPOT;
            if (fork != null && fork.DefendShift.Tick(Time.time, atSpot, _members.Count, _shiftSettings))
            {
                _otherPosts.Clear();
                foreach (var pair in plan.Posts)
                {
                    if (pair.Key != bot.ProfileId)
                    {
                        _otherPosts.Add(pair.Value);
                    }
                }
                GuardPost shifted;
                var doors = DoorsOf(entry, player);
                // Fork v21.1: a ring bot's sector is sized by the bots on the ring, not the ones sent outside.
                var ringBots = _members.Count;
                foreach (var planned in plan.Posts.Values)
                {
                    if (planned.Outer != null)
                    {
                        ringBots--;
                    }
                }
                using (ForkCost.Begin(CostKind.Defend))
                {
                    shifted = GuardPlanner.ShiftDefend(player.Position, player.LookDirection, post, bot.Position, ringBots, threat, IsIndoors(player), _otherPosts, doors);
                }
                _otherPosts.Clear();
                if (shifted != null)
                {
                    plan.Posts[bot.ProfileId] = shifted;
                    post = shifted;
                    if (ForkConfig.DebugLog?.Value == true)
                    {
                        McsLogger.LogInfo($"[{ForkLog.Tag}] defend shift for {ForkLog.BotName(bot)}: "
                            + GuardPlanner.DescribePost(player.Position, player.LookDirection, bot.Position, shifted));
                    }
                }
            }
            _members.Clear();
            return post;
        }

        /// <summary>
        /// The squad's Defend plan, made again first when it is missing or out of date: the player moved DEFEND_REPLAN_MOVE m, a
        /// report arrived or expired, a group contact started or ended (fork v19), the number of living bots changed, (fork v21.1)
        /// "bots kept beside you" changed or the ways in were traced, or (fork v22) a bot joined or left a held area. A new plan
        /// restarts every bot's shift timer. Expects _members to hold the squad's living bots that hold no area.
        /// </summary>
        private static GuardPlanState RefreshDefendPlan(Entry entry, Player player)
        {
            var group = entry.Defend.Help.GroupActive;
            var reportId = !group && HasLiveReport(entry) ? entry.ReportId : 0;
            var kept = ForkConfig.DefendKeepBeside?.Value ?? 2;
            var plan = entry.DefendPlan;
            if (plan != null && !plan.Stale && plan.Kept == kept && plan.ReportId == reportId && plan.GroupVersion == entry.Defend.Help.GroupVersion
                && plan.BotCount == _members.Count && plan.Roster == entry.Areas.Roster
                && Vector3.Distance(plan.Anchor, player.Position) <= DEFEND_REPLAN_MOVE)
            {
                return plan;
            }
            var threat = DefendThreat(entry);
            plan = entry.DefendPlan = MakeDefendPlan(entry, player, threat, reportId, !group && threat.HasValue && entry.ReportHeard, group ? ", facing the group" : null,
                DoorsOf(entry, player), kept);
            plan.GroupVersion = entry.Defend.Help.GroupVersion;
            plan.Serial = ++entry.DefendPlanSerial;
            foreach (var member in _members)
            {
                member.GetMcsBotPlayerData()?.Fork.DefendShift.Reset();
            }
            return plan;
        }

        /// <summary>The place a Defend plan faces: the middle of a group contact (fork v19), else a live contact report or heard alert, else null.</summary>
        private static Vector3? DefendThreat(Entry entry)
        {
            if (entry.Defend.Help.GroupActive)
            {
                var centre = entry.Defend.Help.GroupCentre;
                return new Vector3(centre.X, centre.Y, centre.Z);
            }
            return HasLiveReport(entry) ? entry.ReportPosition : (Vector3?)null;
        }

        /// <summary>True while the squad's contact report (or heard alert) is still remembered; see <see cref="TryGetReport"/>.</summary>
        private static bool HasLiveReport(Entry entry)
        {
            return entry.HasReport && Time.time - entry.ReportTime <= entry.ReportMemory;
        }

        /// <summary>
        /// Plans Defend spots for the bots in _members and gives each the spot that keeps the squad's total
        /// walk shortest (GuardFormation.Assign). Since fork v21.1 the plan gets the kept ways in that fit here (WaysFor, which may
        /// start a trace instead). Logs the plan when debug logging is on, in the guard
        /// plan's format with the header "defend plan for", since fork v21.1 ending "; N beside you (kept K)" and, with the ways in,
        /// "; ways in near you: N, covered N, with no spot N" (DefendSplit.Text).
        /// </summary>
        /// <param name="facing">The "facing ..." phrase for the log header, or null for the usual one.</param>
        /// <param name="doors">Fork v21: the door zones around the player, or null (build 20's rules).</param>
        /// <param name="kept">Fork v21.1: "Defend Me: bots kept beside you indoors".</param>
        private static GuardPlanState MakeDefendPlan(Entry entry, Player player, Vector3? threat, int reportId, bool heard, string facing,
            IReadOnlyList<PlanDoor> doors, int kept)
        {
            var state = new GuardPlanState
            {
                Anchor = player.Position, ReportId = reportId, BotCount = _members.Count, Facing = facing, Kept = kept,
                Roster = entry.Areas.Roster,
            };
            var indoors = IsIndoors(player);
            var ways = WaysFor(entry, player, indoors, kept);
            var split = new DefendSplit { Bots = _members.Count, Kept = kept };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            List<GuardPost> posts;
            using (ForkCost.Begin(CostKind.Defend))
            {
                posts = GuardPlanner.PlanDefend(player.Position, player.LookDirection, _members.Count, threat, indoors, doors, ways, kept, split);
            }
            clock.Stop();
            AssignPosts(_members, posts, state);
            // Fork v12: a Defend Me plan is still made in one frame; its timing line says how long that frame held.
            LogPlan("defend plan", player, indoors, posts, threat, heard, state, null,
                SliceReport.Format(SliceStats.OneFrame(clock.Elapsed.TotalMilliseconds, PlanPhase.Spots)), doors, split.Text());
            return state;
        }

        /// <summary>
        /// Fork v21.1 (PLAN-BUILD-21.1.md A2 and A3): the kept ways in a Defend plan made at the player may use, or null. When none
        /// fit and a bot could be sent out, starts a trace (unless one is under way or the last one kept nothing a few seconds ago).
        /// Expects _members to hold the squad's living bots. With "Diagnostics: diagnostic log" on, writes which it did.
        /// </summary>
        private static ApproachMap WaysFor(Entry entry, Player player, bool indoors, int kept)
        {
            var at = player.Position;
            var anchor = new V3(at.x, at.y, at.z);
            switch (DefendOverflow.Step(indoors, _members.Count, kept, entry.Ways, anchor, entry.Trace != null, Time.time, entry.TracePausedUntil, _overflow))
            {
                case WaysInStep.Reuse:
                    LogDefend(DefendOverflow.KeptText(V3.Distance(entry.Ways.Anchor, anchor)));
                    return entry.Ways;
                case WaysInStep.Trace:
                    // The guard plan job's posts are of no use while Defend Me holds, and one job a frame is enough.
                    entry.Schedule.AbandonJob();
                    entry.Job = null;
                    entry.Trace = GuardPlanner.BeginAnalysis(at, player.LookDirection, _members.Count, Time.time, null, JobDoors(entry, player));
                    LogDefend(DefendOverflow.TracingText);
                    return null;
                default:
                    return null;
            }
        }

        /// <summary>Fork v21.1: writes one "defend: ..." line when the diagnostic log is on.</summary>
        private static void LogDefend(string text)
        {
            if (ForkConfig.DebugLog?.Value == true)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] {text}");
            }
        }

        /// <summary>Records where the player saw an enemy (MCS's hand-over), as a short-lived look target.</summary>
        public static void RecordSighting(McsAILeadPlayer lead, Vector3 position)
        {
            var entry = GetEntry(lead);
            if (entry == null)
            {
                return;
            }
            entry.HasSighting = true;
            entry.SightingPosition = position;
            entry.SightingTime = Time.time;
        }

        /// <summary>
        /// The post this bot should hold while guarding, from its squad's guard plan in force. A request
        /// that finds the plan missing or out of date (none yet, the player 4 m from where it was made,
        /// another contact report, a different number of living bots) starts a plan job (PlanScheduler
        /// decides); Pump runs it over the next few frames and then the new plan replaces the old. Until
        /// then this answers from the plan in force; see the file header. Null when that plan has no post
        /// for the bot (there is none yet, or the surroundings offered too few usable spots); the Guard
        /// layer then falls back to a follow spot. Before fork v12 the plan was made right here, in the
        /// bot's frame. Since fork v19, while the squad fights with a target and no contact report of the
        /// player's newer than 20 s, the plan faces the target (SquadCombat.TryGetFacing), remade when the
        /// facing place moves.
        /// </summary>
        /// <param name="lead">The player's MCS lead object.</param>
        /// <param name="bot">The carry bot asking.</param>
        public static GuardPost GetGuardPost(McsAILeadPlayer lead, BotOwner bot)
        {
            var entry = GetEntry(lead);
            var player = lead?.McsLeadPlayer;
            if (entry == null || player == null || bot == null)
            {
                return null;
            }

            FillFollowers(entry, player);
            var reportId = 0;
            var heard = false;
            Vector3? threat = null;
            if (HasLiveReport(entry))
            {
                reportId = entry.ReportId;
                threat = entry.ReportPosition;
                heard = entry.ReportHeard;
            }
            if (entry.Combat.TryGetFacing(entry.Machine.Mode == TeamMode.Combat, Time.time, out var facing, out var version))
            {
                reportId = -version;
                threat = facing;
                heard = false;
            }

            var at = player.Position;
            var wanted = new PlanKey(reportId, _members.Count, entry.Areas.Roster);
            var request = entry.Schedule.Request(wanted, new V3(at.x, at.y, at.z), Time.time, _scheduleSettings);
            if (request == PlanRequest.StartJob || request == PlanRequest.RestartJob)
            {
                entry.Job = BeginJob(entry, player, threat, wanted, heard);
            }
            if (!entry.Schedule.HasJob)
            {
                entry.Job = null;
            }
            _members.Clear();
            return entry.Plan != null && entry.Plan.Posts.TryGetValue(bot.ProfileId, out var post) ? post : null;
        }

        /// <summary>
        /// Fork v12: starts a guard plan job for the player as they stand now. Plans nothing itself; Pump runs it. Since fork v21,
        /// with "Guard: keep doorways clear" on, the job gets the door zones near the player and the bots and the squad's last
        /// traced doorways (JobDoors).
        /// </summary>
        private static GuardPlanJob BeginJob(Entry entry, Player player, Vector3? threat, PlanKey key, bool heard)
        {
            var minRange = ForkConfig.GuardPostMin?.Value ?? 3f;
            var maxRange = Mathf.Max(minRange + 1f, ForkConfig.GuardPostMax?.Value ?? 12f);
            return GuardPlanner.BeginPlan(player.Position, player.LookDirection, key, threat, IsIndoors(player), minRange, maxRange, heard, Time.time,
                null, JobDoors(entry, player));
        }

        /// <summary>
        /// Fork v21: the doorway data a plan job (or fork v21.1's trace) starts from, or null with "Guard: keep doorways clear" off;
        /// a fault reading it leaves the job on build 20's rules.
        /// </summary>
        private static DoorSet JobDoors(Entry entry, Player player)
        {
            if (!DoorwayClear.On)
            {
                return null;
            }
            try
            {
                FillDoorMembers(player);
                return entry.Doors.ForJob(player.Position, _doorMembers);
            }
            catch (System.Exception e)
            {
                DoorwayClear.Fault("the door zones (DoorZones)", e);
                return null;
            }
        }

        /// <summary>
        /// Fork v12: gives every squad's guard plan job its slice of this frame (the "Guard: planning time per frame"
        /// budget, Core/PlanSlicer.cs) and delivers the plan of a job that has finished. Called once a
        /// frame by GameLoop.Update while a raid is on. Gives up a job nobody has asked about for a couple
        /// of seconds (the squad left the guard layer). A job that throws is dropped and not retried for
        /// 5 s; the exception goes to the BepInEx log at most once per 30 s. Writes the squad's plan in
        /// force; with the diagnostic log on, logs the new plan. Since fork v19 it also ticks each squad's
        /// shared target and Defend Me help (<see cref="TickSquad"/>); since fork v21.1 it also runs Defend Me's trace of the ways
        /// in (<see cref="RunTrace"/>); since fork v22 it writes the squad's "area:" lines and, in a frame in which neither the
        /// Defend trace nor the guard job ran, gives one held area's trace its slice (<see cref="RunAreaTrace"/>).
        /// </summary>
        internal static void Pump()
        {
            if (_entries.Count == 0)
            {
                return;
            }
            var now = Time.time;
            _pumpEntries.Clear();
            _pumpEntries.AddRange(_entries.Values);
            foreach (var entry in _pumpEntries)
            {
                try
                {
                    TickSquad(entry, now);
                    FlushAreaEvents(entry);
                }
                catch (System.Exception e)
                {
                    if (now - _lastSquadFaultLog > FAULT_LOG_INTERVAL)
                    {
                        _lastSquadFaultLog = now;
                        McsLogger.LogError($"[{ForkLog.Tag}] squad tick (SquadCombat, SquadDefend, AreaHold) failed: {e}");
                    }
                }
                var traced = RunTrace(entry, now);
                var planned = RunGuardJob(entry, now);
                if (!traced && !planned)
                {
                    RunAreaTrace(entry, now);
                }
            }
            _pumpEntries.Clear();
        }

        /// <summary>
        /// Fork v12 (its own method since fork v22): gives the squad's guard plan job its slice of this frame and delivers it when
        /// done; see <see cref="Pump"/>. True when a job ran this frame.
        /// </summary>
        private static bool RunGuardJob(Entry entry, float now)
        {
            var job = entry.Job;
            if (job == null)
            {
                return false;
            }
            try
            {
                using (ForkCost.Begin(CostKind.Planner))
                {
                    if (!entry.Schedule.HasJob)
                    {
                        entry.Job = null;
                        return false;
                    }
                    if (entry.Schedule.IsIdle(now, _scheduleSettings))
                    {
                        entry.Schedule.AbandonJob();
                        entry.Job = null;
                        return false;
                    }
                    _sliceSettings.BudgetMs = ForkConfig.PlannerBudgetMs?.Value ?? 3f;
                    job.RunFrame(_sliceSettings);
                    if (job.Done)
                    {
                        Deliver(entry, job, now);
                    }
                }
            }
            catch (System.Exception e)
            {
                entry.Schedule.Faulted(now, _scheduleSettings);
                entry.Job = null;
                if (now - _lastFaultLog > FAULT_LOG_INTERVAL)
                {
                    _lastFaultLog = now;
                    McsLogger.LogError(e);
                }
            }
            return true;
        }

        /// <summary>
        /// Fork v21.1: gives Defend Me's trace of the ways in its slice of this frame (the planner's budget) while the squad has a
        /// Defend zone (it is dropped otherwise), and takes its result (DeliverTrace). A trace that throws is dropped, none starts for
        /// DefendOverflowSettings.TracePause s, and the exception goes to the BepInEx log at most once per 30 s. True when it ran.
        /// </summary>
        private static bool RunTrace(Entry entry, float now)
        {
            var trace = entry.Trace;
            if (trace == null)
            {
                return false;
            }
            try
            {
                if (!(entry.Machine.HasZone && entry.Machine.ZoneIsDefend))
                {
                    StopTrace(entry);
                    return false;
                }
                using (ForkCost.Begin(CostKind.Planner))
                {
                    _sliceSettings.BudgetMs = ForkConfig.PlannerBudgetMs?.Value ?? 3f;
                    trace.RunFrame(_sliceSettings);
                }
                if (trace.Done)
                {
                    DeliverTrace(entry, trace, now);
                }
            }
            catch (System.Exception e)
            {
                entry.Trace = null;
                entry.TracePausedUntil = now + _overflow.TracePause;
                if (now - _lastFaultLog > FAULT_LOG_INTERVAL)
                {
                    _lastFaultLog = now;
                    McsLogger.LogError($"[{ForkLog.Tag}] Defend Me's trace of the ways in (ApproachMap) failed: {e}");
                }
            }
            return true;
        }

        /// <summary>
        /// Fork v21.1: keeps a finished trace's ways in and doorways on the squad and marks its Defend plan stale, so the next squad
        /// tick or post request (within TICK_INTERVAL s) makes it again with them, in a later frame than the trace's last slice; a
        /// trace that traced no route keeps nothing and pauses new ones. With the diagnostic log on, logs which and what it cost.
        /// </summary>
        private static void DeliverTrace(Entry entry, GuardPlanJob trace, float now)
        {
            entry.Trace = null;
            var timing = SliceReport.Format(trace.Stats) + System.FormattableString.Invariant($", ready {now - trace.StartedAt:0.00} s after it began");
            if (trace.Analysis == null)
            {
                entry.TracePausedUntil = now + _overflow.TracePause;
                LogDefend(DefendOverflow.NoTraceText(timing));
                return;
            }
            entry.Ways = trace.Analysis;
            entry.Doors.SetTraced(trace.TracedDoors);
            LogDefend(DefendOverflow.TracedText(trace.Analysis.Ways.Count, timing));
            if (entry.DefendPlan != null)
            {
                entry.DefendPlan.Stale = true;
            }
        }

        /// <summary>Fork v21.1: gives up Defend Me's trace of the ways in, if one is under way.</summary>
        private static void StopTrace(Entry entry)
        {
            entry.Trace?.Abandon();
            entry.Trace = null;
        }

        /// <summary>
        /// Fork v19: every TICK_INTERVAL s, one squad's shared target and "spread:" line (SquadCombat.Tick) and, while it has a
        /// Defend zone, its Defend plan (made again when out of date, so the sectors are current) and its help rules
        /// (SquadDefend.Tick); otherwise the help state is cleared. Since fork v22 it also takes dead bots out of their areas, keeps
        /// the area bots' state and intents in step (<see cref="SyncAreas"/>) and ticks each held area's plan and help rules
        /// (<see cref="TickAreas"/>); the Defend plan covers only the bots holding no area. Does not tick the mode machine itself.
        /// </summary>
        private static void TickSquad(Entry entry, float now)
        {
            if (now < entry.NextSquadTick)
            {
                return;
            }
            entry.NextSquadTick = now + TICK_INTERVAL;
            var player = entry.Lead?.McsLeadPlayer;
            if (player == null || player.HealthController?.IsAlive != true)
            {
                return;
            }
            FillMembers(player);
            SyncAreas(entry, player);
            if (_members.Count > 0)
            {
                entry.Combat.Tick(player, _members, entry.Machine.Mode == TeamMode.Combat, now);
            }
            TickAreas(entry, player, now);
            FillFollowers(entry, player);
            if (_members.Count > 0 && entry.Machine.HasZone && entry.Machine.ZoneIsDefend)
            {
                var plan = RefreshDefendPlan(entry, player);
                entry.Defend.Tick(player, player.Position, player.LookDirection, _members, plan.Posts, plan.Serial, IsIndoors(player), now,
                    DoorsOf(entry, player));
            }
            else
            {
                entry.Defend.Stop();
            }
            _members.Clear();
        }

        /// <summary>Fork v19: Time.time of the last logged fault of a squad tick.</summary>
        private static float _lastSquadFaultLog = -999f;

        /// <summary>
        /// Fork v12: makes a finished job's posts the squad's plan in force, giving each living bot the post
        /// that keeps the squad's total walk shortest (GuardFormation.Assign, with the bots where they stand
        /// now), and logs the plan when debug logging is on, with how long it took.
        /// </summary>
        private static void Deliver(Entry entry, GuardPlanJob job, float now)
        {
            entry.Job = null;
            var player = entry.Lead?.McsLeadPlayer;
            if (player == null)
            {
                entry.Schedule.AbandonJob();
                return;
            }
            FillFollowers(entry, player);
            var state = new GuardPlanState
            {
                Anchor = job.Player,
                ReportId = job.Key.ReportId,
                BotCount = job.Key.BotCount,
                Facing = job.Key.ReportId < 0 ? ", facing the squad target" : null,
                Roster = job.Key.Roster,
            };
            AssignPosts(_members, job.Posts, state);
            entry.Plan = state;
            entry.Schedule.Delivered();
            entry.Doors.SetTraced(job.TracedDoors);
            if (job.Analysis != null)
            {
                entry.Ways = job.Analysis; // Fork v21.1: kept for Defend Me.
            }
            var timing = SliceReport.Format(job.Stats) + System.FormattableString.Invariant($", ready {now - job.StartedAt:0.00} s after it began");
            LogPlan("guard plan", player, job.Indoors, job.Posts, job.Threat, job.Heard, state, job.IndoorReport, timing,
                job.DoorSet != null ? job.Doors : null);
            _members.Clear();
        }

        /// <summary>Fills _members with the squad's living carry bots.</summary>
        private static void FillMembers(Player player)
        {
            _members.Clear();
            foreach (var member in McsMgr.GetAllAliveMcsSquadMembersByMcsLeadId(player.ProfileId))
            {
                var owner = member?.AIData?.BotOwner;
                if (owner != null)
                {
                    _members.Add(owner);
                }
            }
        }

        /// <summary>
        /// Fork v22: fills _members with the squad's living carry bots that hold no area: the ones the guard and Defend plans post
        /// and Defend Me's help counts.
        /// </summary>
        private static void FillFollowers(Entry entry, Player player)
        {
            FillMembers(player);
            _members.RemoveAll(member => entry.Areas.Of(member.ProfileId) != null);
        }

        /// <summary>Fork v22: fills _members with the living carry bots of one group: an area's holders, or (null) the bots holding none.</summary>
        private static void FillGroup(Player player, HeldArea area)
        {
            FillMembers(player);
            _members.RemoveAll(member => member.GetMcsBotPlayerData()?.Fork.Area != area);
        }

        /// <summary>Gives each of <paramref name="bots"/> the post that keeps their total walk shortest (GuardFormation.Assign).</summary>
        private static void AssignPosts(List<BotOwner> bots, List<GuardPost> posts, GuardPlanState state)
        {
            _botPoints.Clear();
            _postPoints.Clear();
            foreach (var member in bots)
            {
                var p = member.Position;
                _botPoints.Add(new V3(p.x, p.y, p.z));
            }
            foreach (var post in posts)
            {
                _postPoints.Add(new V3(post.Spot.x, post.Spot.y, post.Spot.z));
            }
            var assignment = GuardFormation.Assign(_botPoints, _postPoints);
            for (var i = 0; i < bots.Count; i++)
            {
                if (assignment[i] >= 0)
                {
                    state.Posts[bots[i].ProfileId] = posts[assignment[i]];
                }
            }
        }

        /// <summary>
        /// Logs a plan when debug logging is on: a header ("guard plan for" or "defend plan for" the
        /// player, indoors or outdoors, posts per bots, and "facing a contact report" or "facing a heard sound"
        /// when the plan faces one; since fork v19 "facing the squad target" or "facing the group" instead, from
        /// the plan's Facing) and one line per bot (GuardPlanner.DescribePost). Since fork v9 a
        /// guard plan that tried indoor approaches ends with the indoor planner's line (GuardPlanJob.
        /// IndoorReport). Since fork v10 a header with fewer posts than bots ends with OffMeshWatch.PlanNote
        /// when the player is off the navmesh ("; you are off the navmesh (nearest walkable ground: 12 m)").
        /// Since fork v12 the last line also says how long the plan took: the indoor line ends with
        /// "; 22 ms in 8 frame(s), worst frame 3.4 ms (scan 2.1, routes 17.4, posts 2.5), ready 0.15 s after
        /// it began" (it ended with "; 22 ms" before), and any other plan gets a "plan timing: ..." line
        /// in the same words (a Defend Me plan, made in one frame, has no "ready"). Since fork v21 a plan made with door zones writes
        /// "door zones: N (D doors, T traced)" after its post lines. Since fork v21.1 a Defend plan's header ends with
        /// <paramref name="split"/> (after any off-navmesh note).
        /// </summary>
        /// <param name="indoorReport">The indoor planner's line without its timing, or null.</param>
        /// <param name="timing">SliceReport.Format of the plan's cost, with the time to ready for a sliced plan.</param>
        /// <param name="doors">Fork v21: the plan's door zones, or null when it was made without them.</param>
        /// <param name="split">Fork v21.1: a Defend plan's DefendSplit.Text, or null.</param>
        private static void LogPlan(string what, Player player, bool indoors, List<GuardPost> posts, Vector3? threat, bool heard, GuardPlanState state, string indoorReport, string timing,
            IReadOnlyList<PlanDoor> doors, string split = null)
        {
            if (ForkConfig.DebugLog?.Value != true)
            {
                return;
            }
            McsLogger.LogInfo($"[{ForkLog.Tag}] {what} for {player.Profile?.Nickname}: {(indoors ? "indoors" : "outdoors")}, "
                + $"{posts.Count} post(s) for {_members.Count} bot(s){state.Facing ?? (threat.HasValue ? (heard ? ", facing a heard sound" : ", facing a contact report") : "")}"
                + (posts.Count < _members.Count ? OffMeshWatch.PlanNote(player.Position) : "")
                + split);
            LogPlanBody(_members, player.Position, player.LookDirection, state, indoorReport, timing, doors);
        }

        /// <summary>
        /// Fork v22 (the body of LogPlan before): a plan's post lines (one per bot of <paramref name="bots"/>, measured from
        /// <paramref name="centre"/> and the view <paramref name="look"/>: the player's, or a held area's anchor and facing), then
        /// "door zones:" and the timing. Called with the diagnostic log on.
        /// </summary>
        private static void LogPlanBody(List<BotOwner> bots, Vector3 centre, Vector3 look, GuardPlanState state, string indoorReport, string timing,
            IReadOnlyList<PlanDoor> doors)
        {
            foreach (var member in bots)
            {
                state.Posts.TryGetValue(member.ProfileId, out var post);
                McsLogger.LogInfo($"[{ForkLog.Tag}]   {ForkLog.BotName(member)}: "
                    + GuardPlanner.DescribePost(centre, look, member.Position, post));
            }
            // Fork v9: after the post lines, so log readers that end a plan's block at its first
            // line without two leading spaces still read every post.
            if (doors != null)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] {DoorZones.CountText(doors)}");
            }
            if (indoorReport != null)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] {indoorReport}; {timing}");
            }
            else
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] plan timing: {timing}");
            }
        }

        /// <summary>
        /// True inside the game's indoor zones (the test SAIN uses for its bots: AIData.EnvironmentId is
        /// not 0), or under a roof (solid geometry within 20 m straight above the player's head). The roof
        /// test is a backstop: indoor plans keep posts out of side rooms, outdoor plans do not.
        /// </summary>
        private static bool IsIndoors(Player player)
        {
            try
            {
                if (player.AIData != null && player.AIData.EnvironmentId != 0)
                {
                    return true;
                }
            }
            catch
            {
                // AIData can be missing on some player types; fall through to the roof test.
            }
            return Physics.Raycast(player.Position + Vector3.up * 1.8f, Vector3.up, 20f, LayersMaskController.HighPolyWithTerrainMask);
        }

        /// <summary>Forgets every squad. Called at raid end.</summary>
        public static void Clear()
        {
            _entries.Clear();
        }

        /// <summary>Finds or creates the squad entry and ticks it when due.</summary>
        private static Entry GetEntry(McsAILeadPlayer lead)
        {
            var player = lead?.McsLeadPlayer;
            if (player == null)
            {
                return null;
            }

            var id = player.ProfileId;
            if (!_entries.TryGetValue(id, out var entry))
            {
                entry = new Entry();
                _entries[id] = entry;
            }

            entry.Lead = lead;
            var now = Time.time;
            if (now >= entry.NextTick)
            {
                entry.NextTick = now + TICK_INTERVAL;
                Tick(entry, lead, player, now);
            }
            return entry;
        }

        /// <summary>
        /// One tick: refresh settings, work out whether the squad is engaged (and where the threat is),
        /// then advance the machine. Logs a mode change when debug logging is on.
        /// </summary>
        private static void Tick(Entry entry, McsAILeadPlayer lead, Player player, float now)
        {
            RefreshSettings();

            var engaged = false;
            var attacker = lead.GetLeadThreatEnemy();
            if (attacker != null)
            {
                engaged = true;
                RecordThreat(entry, attacker.Position, now);
            }
            else if (now - lead.LastLeadEngageShotTime <= PLAYER_SHOT_WINDOW)
            {
                engaged = true;
            }

            foreach (var member in McsMgr.GetAllAliveMcsSquadMembersByMcsLeadId(player.ProfileId))
            {
                var botOwner = member?.AIData?.BotOwner;
                if (botOwner == null)
                {
                    continue;
                }
                if (SainBridge.IsBotEngaged(botOwner, botOwner.GetMcsBotPlayerData(), now))
                {
                    engaged = true;
                    if (SainBridge.TryGetGoalEnemyPosition(botOwner, out var enemyPos))
                    {
                        RecordThreat(entry, enemyPos, now);
                    }
                    break;
                }
            }

            var before = entry.Machine.Mode;
            var pos = player.Position;
            var after = entry.Machine.Tick(now, new V3(pos.x, pos.y, pos.z), engaged, _settings);
            if (before != after && ForkConfig.DebugLog != null && ForkConfig.DebugLog.Value)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] squad of {player.Profile?.Nickname}: {before} -> {after}");
            }
            TickReactive(entry, lead, player, after == TeamMode.Combat, now);
        }

        /// <summary>
        /// Fork v11 (called TickPassive before fork v18): updates the squad's Reactive gate after the machine's tick, and with
        /// "Diagnostics: diagnostic log" on logs its release and its return to holding fire while any carry bot is Reactive. Tracked
        /// whatever the stance, so a switch to Reactive mid-fight keeps fighting. Since fork v18 the lines read "reactive: ...";
        /// builds before it wrote "passive: ..." for the same two events.
        /// </summary>
        private static void TickReactive(Entry entry, McsAILeadPlayer lead, Player player, bool inCombat, float now)
        {
            var botShotAt = false;
            var anyReactive = false;
            foreach (var member in McsMgr.GetAllAliveMcsSquadMembersByMcsLeadId(player.ProfileId))
            {
                var data = member?.AIData?.BotOwner?.GetMcsBotPlayerData();
                if (data == null)
                {
                    continue;
                }
                botShotAt |= SainBridge.IsUnderFire(data, now, REACTIVE_EVENT_WINDOW);
                anyReactive |= StanceRules.HoldsFireUntilReleased(EngageTactics.CurrentStance(data.Fork));
            }
            // MCS's record of the player's attacker is set by hits only; the squad's attack record also holds near misses aimed at
            // the squad (fork v20 addendum I2).
            entry.Combat.Attacks.ShotAtYouWithin(now, REACTIVE_EVENT_WINDOW, out var recordedHit, out var playerNearMissed);
            var playerShotAt = recordedHit
                || (lead.LastLeadAttackerPlayer != null && now - lead.LastLeadAttackerTime <= REACTIVE_EVENT_WINDOW);
            var playerFired = now - lead.LastLeadEngageShotTime <= REACTIVE_EVENT_WINDOW;
            _stanceSettings.ReactiveEngagesWhenPlayerShoots = ForkConfig.PassiveEngagesWhenYouShoot?.Value ?? true;

            var change = entry.Reactive.Update(inCombat, botShotAt, playerShotAt, playerFired, _stanceSettings, playerNearMissed);
            if (change == ReactiveEvent.None || !anyReactive || ForkConfig.DebugLog?.Value != true)
            {
                return;
            }
            var why = ReactiveGate.CauseText(entry.Reactive.Cause);
            McsLogger.LogInfo(change == ReactiveEvent.Released
                ? $"[{ForkLog.Tag}] reactive: squad of {player.Profile?.Nickname} released to fight ({why})"
                : $"[{ForkLog.Tag}] reactive: squad of {player.Profile?.Nickname} holding fire again (combat over)");
        }

        /// <summary>Remembers where the squad's threat is.</summary>
        private static void RecordThreat(Entry entry, Vector3 position, float now)
        {
            entry.HasThreat = true;
            entry.ThreatPosition = position;
            entry.ThreatTime = now;
        }

        /// <summary>Copies the BepInEx values into the machine's settings object.</summary>
        private static void RefreshSettings()
        {
            if (ForkConfig.IdleRadius == null)
            {
                return;
            }
            _settings.IdleRadius = ForkConfig.IdleRadius.Value;
            _settings.IdleSeconds = ForkConfig.IdleSeconds.Value;
            _settings.GuardRadius = ForkConfig.GuardRadius.Value;
            _settings.CombatEndDelay = ForkConfig.CombatEndDelay.Value;
        }
    }
}
