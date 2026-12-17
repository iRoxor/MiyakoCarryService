// AreaHold.cs -- fork v22: Go To and Hold Position hold an area the way Defend Me does. The rules only: which bots hold which area
// and when an area ends, where its anchor is and which way it faces, what the fight rules measure from, when a bot that cannot
// reach its post gives up, and the words of the log lines.
//
// Callers (all in C2Sain): TeamModes (TeamModesAreas.cs) holds one AreaBook per player squad, joins and leaves bots, ticks it for
// dead bots, drains its events into the "area:" lines and drops each ended area's plan; AreaOrders asks it for an order's anchor
// source and facing; McsGuardLayer (through TeamModes) counts a bot's walk failures (AreaWalk) and its first arrival
// (HeldArea.NoteArrived). The distance rules ask AreaRules.Centre for what they measure from: C2Gate, DecisionPolicy,
// EngageTactics, SquadCombat, McsGuardLayer, McsBaseLayer's cover and teleport rules and BotOwnerExtensions.GetMcsLeadPlayerPos.
// Each bot's fork state (BotForkState.Area) names the area it holds. Unity-free so the logic harness
// (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it. Reads and writes no files.
//
// Lines these words make, written with "Diagnostics: diagnostic log" on (read by .for-claude-to-reference/tools/mcs_cohesion_stats.py,
// mcs_fork_log_summary.py and mcs_cohesion_tools_check.py; append, never reword):
//   area: <bot>, <bot> hold an area at (x, y, z), <d> m from you (go to|hold position); area <id>
//   area: <bot> left the area (<reason>); area <id>
//   area: ended (<reason>); area <id>
//   area: hold position refused: <why>
//   area: kept the ways in near area <id> (<d> m from its anchor)
//   area: no ways in known at area <id>, tracing
//   area: traced the ways in at area <id>: <n> way(s) in; <timing>
//   area: could not trace the ways in at area <id>; <timing>
// The area's plan lines are TeamModes' ("area plan for <player>'s area <id>: ...", "area shift for <bot>: ..."). Since fork v23.1
// a plan header ends with "; front-facing ring" or "; full ring" (RingText) and an area post line with where the post watches,
// ", watching 30 deg left of the area's front" or ", watching the area's front" (WatchClause).
//
// Since fork v23.1 (PLAN-BUILD-23.1.md) a Go To area and a member Hold Position watch the way the order faced (FacesFront), and a
// bot's shuffle in an area is rolled for the whole squad's living bots, not the area's (ShuffleCount).
//
// Why (PLAN-BUILD-22.md, the user's request of 2026-11-30): "update the "Go to" and "Hold position" commands to act as if a
// "Defend Me" area was placed, except it does not get removed when the player leaves its proximity. Normal operation will resume
// when the player sends a "Regroup", "Break off", "Defend Me", or a fresh "Go to" command." In the build 20 Labs raid of
// 2026-11-29 (Raid Review 159) a Go To and a Hold Position left the four bots standing in two pairs about 1 m apart for 6.7
// minutes, each walking 0-3.2 m, their views frozen for 152-409 s (Mcs:HoldPositionCommand never looks around).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>Tunables for the held areas; the plugin uses the defaults.</summary>
    public sealed class AreaHoldSettings
    {
        /// <summary>
        /// A contact report, a threat, a sighting or a heard place counts for an area only within this far (m, 3D) of its anchor:
        /// the range DefendHelpSettings.Range counts an enemy for a Defend Me bot's spot (40 m; build 19's value, not measured for
        /// areas). Without it an area 200 m away would turn to, and replan for, whatever the player reports.
        /// </summary>
        public float ThreatRange = 40f;

        /// <summary>
        /// Seconds after a team order made an area within which another bot of the same order (same origin and, for Go To, the same
        /// aimed point) joins that area. The game runs one order's bots within one frame; a Fika host may get them a frame apart.
        /// </summary>
        public float OrderWindow = 0.5f;

        /// <summary>Seconds between two checks of an area bot's walk (MCS's Go To refreshes its path once a second).</summary>
        public float PathCheckSeconds = 1f;

        /// <summary>Failed walk checks in a row after which a bot gives up its area: MCS's own limit for a Go To's failed paths.</summary>
        public int PathFailures = 5;
    }

    /// <summary>Which order made an area.</summary>
    public enum AreaOrigin
    {
        /// <summary>Go To: the anchor is the floor under the point aimed at.</summary>
        GoTo,
        /// <summary>Hold Position: the anchor is where the player (a team order) or the bot (a member order) stood.</summary>
        HoldPosition,
    }

    /// <summary>One order that puts one bot into an area, as AreaBook.Join takes it.</summary>
    public struct AreaOrder
    {
        /// <summary>Go To or Hold Position.</summary>
        public AreaOrigin Origin;

        /// <summary>A team order (one area for every bot that receives it); a member order makes an area for its bot alone.</summary>
        public bool Team;

        /// <summary>The area's anchor, on the navmesh.</summary>
        public V3 Anchor;

        /// <summary>The way the area faces (degrees, GuardFormation's yaw).</summary>
        public float FacingYaw;

        /// <summary>
        /// For a team Go To, the aimed point every bot of the order carries, which tells two orders within the window apart. Ignored
        /// unless <see cref="HasAimedAt"/>.
        /// </summary>
        public V3 AimedAt;

        /// <summary>The order carries an aimed point (a Go To).</summary>
        public bool HasAimedAt;
    }

    /// <summary>
    /// One held area. Made by AreaBook.Join; its anchor, facing, origin and time never change, its members do. Main thread only.
    /// </summary>
    public sealed class HeldArea
    {
        private readonly List<string> _members = new();
        private readonly HashSet<string> _arrived = new();

        /// <summary>Makes an area from the order that created it, with no members yet. No side effects.</summary>
        /// <param name="id">The area's number in its squad's raid.</param>
        /// <param name="order">The order whose origin, anchor, facing and aimed point the area keeps for good.</param>
        /// <param name="now">The raid clock (seconds) when it was made.</param>
        internal HeldArea(int id, AreaOrder order, float now)
        {
            Id = id;
            Origin = order.Origin;
            Team = order.Team;
            Anchor = order.Anchor;
            FacingYaw = order.FacingYaw;
            AimedAt = order.AimedAt;
            HasAimedAt = order.HasAimedAt;
            MadeAt = now;
        }

        /// <summary>The area's number, from 1, unique in its squad's raid.</summary>
        public int Id { get; }

        /// <summary>The order that made it.</summary>
        public AreaOrigin Origin { get; }

        /// <summary>Made by a team order.</summary>
        public bool Team { get; }

        /// <summary>The area's centre, on the navmesh: what the area's plan is made around and its distance rules measure from.</summary>
        public V3 Anchor { get; }

        /// <summary>The way it faces (degrees, GuardFormation's yaw): the view its plan spreads the posts by.</summary>
        public float FacingYaw { get; }

        /// <summary>The order's aimed point (a Go To's).</summary>
        public V3 AimedAt { get; }

        /// <summary>The order carried an aimed point.</summary>
        public bool HasAimedAt { get; }

        /// <summary>Game time (s) it was made.</summary>
        public float MadeAt { get; }

        /// <summary>The bots holding it, by profile id, in the order they joined.</summary>
        public IReadOnlyList<string> Members => _members;

        /// <summary>Grows by one each time a bot joins or leaves, so the area's plan is made again.</summary>
        public int Version { get; private set; }

        /// <summary>Records a bot's first arrival at its post; true the first time only (the "OnPosition" voice line).</summary>
        public bool NoteArrived(string botId)
        {
            return botId != null && _arrived.Add(botId);
        }

        /// <summary>Puts a bot among the area's members and bumps the version, so the plan is made again. Called by AreaBook only.</summary>
        /// <param name="botId">The bot's id.</param>
        internal void Add(string botId)
        {
            _members.Add(botId);
            Version++;
        }

        /// <summary>
        /// Takes a bot out of the area's members, forgets that it arrived and bumps the version. Returns false when it was not a member.
        /// Called by AreaBook only.
        /// </summary>
        /// <param name="botId">The bot's id.</param>
        internal bool Remove(string botId)
        {
            if (!_members.Remove(botId))
            {
                return false;
            }
            _arrived.Remove(botId);
            Version++;
            return true;
        }
    }

    /// <summary>What happened to a squad's areas.</summary>
    public enum AreaEventKind
    {
        /// <summary>An order made an area (its members are read when the event is logged).</summary>
        Made,
        /// <summary>A bot left an area.</summary>
        Left,
        /// <summary>An area ended: its last bot left.</summary>
        Ended,
    }

    /// <summary>One change of a squad's areas, for the log.</summary>
    public readonly struct AreaEvent
    {
        /// <summary>What happened.</summary>
        public readonly AreaEventKind Kind;

        /// <summary>The area.</summary>
        public readonly HeldArea Area;

        /// <summary>The bot, for <see cref="AreaEventKind.Left"/>; null otherwise.</summary>
        public readonly string BotId;

        /// <summary>Why, for Left and Ended: the order or event, in the log's words (AreaRules).</summary>
        public readonly string Reason;

        /// <summary>Creates an event.</summary>
        public AreaEvent(AreaEventKind kind, HeldArea area, string botId, string reason)
        {
            Kind = kind;
            Area = area;
            BotId = botId;
            Reason = reason;
        }
    }

    /// <summary>What a bot held before a command ran (AreaBook.Before), for <see cref="AreaBook.After"/>.</summary>
    public readonly struct AreaBefore
    {
        /// <summary>The area the bot held, or null.</summary>
        public readonly HeldArea Area;

        /// <summary>How many times the bot had joined an area.</summary>
        public readonly int Joins;

        /// <summary>Creates a snapshot.</summary>
        public AreaBefore(HeldArea area, int joins)
        {
            Area = area;
            Joins = joins;
        }
    }

    /// <summary>
    /// One squad's held areas (the plan's A1, A2 and A7). A bot holds at most one. An area ends only when its last bot leaves: by
    /// an order or an event, never by the player's distance, by combat or by time. Main thread only.
    /// </summary>
    public sealed class AreaBook
    {
        private readonly List<HeldArea> _areas = new();
        private readonly Dictionary<string, HeldArea> _byBot = new();
        private readonly Dictionary<string, int> _joins = new();
        private readonly List<AreaEvent> _events = new();
        private HeldArea _lastTeam;
        private int _lastId;

        /// <summary>The areas held now, oldest first.</summary>
        public IReadOnlyList<HeldArea> Areas => _areas;

        /// <summary>Grows by one each time any bot joins or leaves any area, so the guard and Defend plans are made again.</summary>
        public int Roster { get; private set; }

        /// <summary>The area a bot holds, or null.</summary>
        public HeldArea Of(string botId)
        {
            return botId != null && _byBot.TryGetValue(botId, out var area) ? area : null;
        }

        /// <summary>
        /// Puts a bot into the area of an order (the plan's A2). A team order's bots share one area: a bot of the same order (same
        /// origin and, for Go To, the same aimed point) arriving within OrderWindow s of the area's making joins it. Anything else
        /// makes a new area. A bot that held another area leaves it first, with the order as the reason; an area left empty ends.
        /// Joining the area it already holds changes nothing.
        /// </summary>
        /// <param name="botId">The bot's profile id; null or empty joins nothing.</param>
        /// <param name="order">The order.</param>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="settings">Tunables.</param>
        /// <returns>The area the bot now holds, or null.</returns>
        public HeldArea Join(string botId, AreaOrder order, float now, AreaHoldSettings settings)
        {
            if (string.IsNullOrEmpty(botId))
            {
                return null;
            }
            _joins[botId] = Joins(botId) + 1;
            var target = order.Team ? SameOrder(order, now, settings) : null;
            var current = Of(botId);
            if (target != null && target == current)
            {
                return current;
            }
            if (current != null)
            {
                Leave(botId, AreaRules.OriginText(order.Origin));
            }
            if (target == null)
            {
                target = new HeldArea(++_lastId, order, now);
                _areas.Add(target);
                if (order.Team)
                {
                    _lastTeam = target;
                }
                _events.Add(new AreaEvent(AreaEventKind.Made, target, null, null));
            }
            target.Add(botId);
            _byBot[botId] = target;
            Roster++;
            return target;
        }

        /// <summary>Takes a bot out of its area; an area left empty ends. False when it held none.</summary>
        /// <param name="botId">The bot's profile id.</param>
        /// <param name="reason">The order or event, in the log's words.</param>
        public bool Leave(string botId, string reason)
        {
            var area = Of(botId);
            if (area == null)
            {
                return false;
            }
            area.Remove(botId);
            _byBot.Remove(botId);
            Roster++;
            _events.Add(new AreaEvent(AreaEventKind.Left, area, botId, reason));
            if (area.Members.Count == 0)
            {
                _areas.Remove(area);
                if (_lastTeam == area)
                {
                    _lastTeam = null;
                }
                _events.Add(new AreaEvent(AreaEventKind.Ended, area, null, reason));
            }
            return true;
        }

        /// <summary>What the bot holds before a command's handler runs.</summary>
        public AreaBefore Before(string botId)
        {
            return new AreaBefore(Of(botId), Joins(botId));
        }

        /// <summary>
        /// After a command's handler ran (the plan's A7): a bot that held an area, still holds it, was not joined to an area by this
        /// command and had its intents cleared (every MCS order that takes a bot away does: McsBotPlayerData.SetIntent) leaves it,
        /// with the command as the reason. A refused order clears nothing, so the area stays.
        /// </summary>
        /// <param name="botId">The bot's profile id.</param>
        /// <param name="before">What <see cref="Before"/> returned.</param>
        /// <param name="intentsCleared">The handler cleared the bot's intents.</param>
        /// <param name="commandType">The command (McsCommandContext.CommandType).</param>
        /// <returns>True when the bot left its area.</returns>
        public bool After(string botId, AreaBefore before, bool intentsCleared, string commandType)
        {
            if (before.Area == null || !intentsCleared || Of(botId) != before.Area || Joins(botId) != before.Joins)
            {
                return false;
            }
            return Leave(botId, AreaRules.ReasonFor(commandType));
        }

        /// <summary>
        /// One tick: a bot that is no longer alive leaves its area ("died"; the last one leaving ends it, the plan's A7). Nothing
        /// else ends an area here; the player's position is taken so that no distance rule can be added unnoticed (the harness
        /// ticks with the player far away).
        /// </summary>
        /// <param name="alive">The squad's living carry bots' profile ids.</param>
        /// <param name="player">The player's position (not used: an area is never ended by distance).</param>
        public void Tick(ICollection<string> alive, V3 player)
        {
            List<string> dead = null;
            foreach (var pair in _byBot)
            {
                if (!alive.Contains(pair.Key))
                {
                    (dead ??= new List<string>()).Add(pair.Key);
                }
            }
            if (dead == null)
            {
                return;
            }
            dead.Sort(string.CompareOrdinal);
            foreach (var id in dead)
            {
                Leave(id, AreaRules.DIED);
            }
        }

        /// <summary>True when the squad has living bots and every one of them holds an area: no bot is left following the player.</summary>
        public bool EveryoneHolds(IEnumerable<string> alive)
        {
            var any = false;
            foreach (var id in alive)
            {
                if (Of(id) == null)
                {
                    return false;
                }
                any = true;
            }
            return any;
        }

        /// <summary>Adds the events since the last call to <paramref name="into"/> and forgets them.</summary>
        public void TakeEvents(List<AreaEvent> into)
        {
            into.AddRange(_events);
            _events.Clear();
        }

        /// <summary>
        /// How many times the bot has joined an area so far (0 for none or a null id). Before and After compare it to tell that a
        /// command's own handler joined the bot to an area, as opposed to leaving it in the one it held.
        /// </summary>
        /// <param name="botId">The bot's id, or null.</param>
        private int Joins(string botId)
        {
            return botId != null && _joins.TryGetValue(botId, out var count) ? count : 0;
        }

        /// <summary>The team area a bot of this order joins, or null: the last one a team order made, still held and recent.</summary>
        private HeldArea SameOrder(AreaOrder order, float now, AreaHoldSettings settings)
        {
            var area = _lastTeam;
            if (area == null || area.Origin != order.Origin || now - area.MadeAt > settings.OrderWindow
                || order.HasAimedAt != area.HasAimedAt || (order.HasAimedAt && V3.Distance(order.AimedAt, area.AimedAt) > 0.01f))
            {
                return null;
            }
            return area;
        }
    }

    /// <summary>
    /// One area bot's walk to its post: failed checks in a row give the area up (the plan's A8). One per carry bot, held in
    /// C2Sain/BotForkState.cs. Main thread only.
    /// </summary>
    public sealed class AreaWalk
    {
        private float _next = float.NegativeInfinity;

        /// <summary>Failed checks in a row.</summary>
        public int Failures { get; private set; }

        /// <summary>True when the next check is due.</summary>
        public bool Due(float now)
        {
            return now >= _next;
        }

        /// <summary>
        /// Records a check: a bot off the navmesh is not judged (the reach watch puts it back); a bot with a complete path to its
        /// post, or to the area's anchor (every post connects to it), starts over; otherwise one more failure.
        /// </summary>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="onNavMesh">The bot stands on the navmesh.</param>
        /// <param name="reachable">There is a complete path from it to its post or to the anchor.</param>
        /// <param name="settings">Tunables.</param>
        /// <returns>True when the bot has failed PathFailures checks in a row: it gives the area up.</returns>
        public bool Note(float now, bool onNavMesh, bool reachable, AreaHoldSettings settings)
        {
            _next = now + settings.PathCheckSeconds;
            if (!onNavMesh)
            {
                return false;
            }
            if (reachable)
            {
                Failures = 0;
                return false;
            }
            if (++Failures < settings.PathFailures)
            {
                return false;
            }
            Failures = 0;
            return true;
        }

        /// <summary>Forgets the failures: the bot arrived, joined or left an area.</summary>
        public void Reset()
        {
            _next = float.NegativeInfinity;
            Failures = 0;
        }
    }

    /// <summary>The area rules that need no state, and the words of the log lines.</summary>
    public static class AreaRules
    {
        /// <summary>C2Gate's reason while a bot holding an area is left to the Guard layer (the overlay and the "brain:" line).</summary>
        public const string GATE_REASON = "holding an area";

        /// <summary>The reason a dead bot leaves its area with.</summary>
        public const string DIED = "died";

        /// <summary>The reason a bot that cannot reach its area leaves with (its voice line is "Can't get there.").</summary>
        public const string CANT_GET_THERE = "can't get there";

        /// <summary>Why an order that cannot be carried out is refused: no complete path from the player to the area's anchor.</summary>
        public const string NO_PATH_FROM_YOU = "no walkable path from you to it";

        /// <summary>Why a Hold Position is refused when no walkable ground is near the one it anchors on.</summary>
        public const string NO_GROUND = "no walkable ground there";

        /// <summary>An order's words in the log: "go to" or "hold position".</summary>
        public static string OriginText(AreaOrigin origin)
        {
            return origin == AreaOrigin.GoTo ? "go to" : "hold position";
        }

        /// <summary>
        /// The reason word for a command that took a bot out of its area (McsCommandContext.CommandType, the ECommandType names):
        /// the orders the plan lists (A7) by name; any other command that clears a bot's intents as "command &lt;type&gt;".
        /// </summary>
        public static string ReasonFor(string commandType)
        {
            return commandType switch
            {
                "Regroup" => "regroup",
                "FollowMe" => "break off",
                "DefendMe" => "defend me",
                "GoToPoint" => "go to",
                "HoldPosition" => "hold position",
                "Teleport" => "force teleport",
                "EscortWorld" => "escort",
                "EscortBtr" => "escort",
                "ClearArea" => "clear area",
                "QuestProxyAction" => "quest task",
                "LootProxyAction" => "loot task",
                "InteractionProxyAction" => "interaction task",
                "StationaryWeaponProxyAction" => "stationary weapon task",
                "DropTargetLoot" => "drop loot",
                "GoToExfil" => "extraction",
                "OnYourOwn" => "on your own",
                _ => "command " + commandType,
            };
        }

        /// <summary>
        /// What a distance rule measures from for a bot: its area's anchor, or the player when it holds none (the plan's A6).
        /// </summary>
        public static V3 Centre(HeldArea area, V3 player)
        {
            return area != null ? area.Anchor : player;
        }

        /// <summary>
        /// What the squad's shared target is ranked by distance to: the player while any living bot follows them (not holding an
        /// area); when every bot holds an area, the anchor nearest the enemy (the player is then nobody's concern).
        /// </summary>
        /// <param name="enemy">The enemy's last known position.</param>
        /// <param name="player">The player's position.</param>
        /// <param name="anyFollowing">Some living bot holds no area.</param>
        /// <param name="anchors">The anchors of the areas held.</param>
        public static float TargetDistance(V3 enemy, V3 player, bool anyFollowing, IReadOnlyList<V3> anchors)
        {
            if (anyFollowing || anchors == null || anchors.Count == 0)
            {
                return V3.Distance(player, enemy);
            }
            var best = float.PositiveInfinity;
            for (var i = 0; i < anchors.Count; i++)
            {
                best = Math.Min(best, V3.Distance(anchors[i], enemy));
            }
            return best;
        }

        /// <summary>
        /// Whether a place (a threat, a contact report, a sighting, a heard sound) concerns a bot: any place for a bot without an
        /// area; for an area bot only within ThreatRange of the anchor.
        /// </summary>
        public static bool Counts(V3 place, HeldArea area, AreaHoldSettings settings)
        {
            return area == null || V3.Distance(place, area.Anchor) <= settings.ThreatRange;
        }

        /// <summary>
        /// The way an area faces (the plan's A3): a Go To from the player to its anchor (the player's view when that is level with
        /// them, within 0.5 m seen from above); a team Hold Position the player's view; a member Hold Position the bot's view.
        /// </summary>
        /// <param name="origin">The order.</param>
        /// <param name="team">A team order.</param>
        /// <param name="player">The player's position at the order.</param>
        /// <param name="playerLookYaw">The player's view then.</param>
        /// <param name="botLookYaw">The bot's view then.</param>
        /// <param name="anchor">The area's anchor.</param>
        public static float FacingYaw(AreaOrigin origin, bool team, V3 player, float playerLookYaw, float botLookYaw, V3 anchor)
        {
            if (origin == AreaOrigin.GoTo)
            {
                var dx = anchor.X - player.X;
                var dz = anchor.Z - player.Z;
                return dx * dx + dz * dz >= 0.25f ? GuardFormation.YawOf(dx, dz) : GuardFormation.Normalize(playerLookYaw);
            }
            return GuardFormation.Normalize(team ? playerLookYaw : botLookYaw);
        }

        /// <summary>
        /// Where a Hold Position anchors (the plan's A3), before the game snaps it to the navmesh: a team order where the player
        /// stands, a member order where its bot stands. (A Go To anchors where its aim resolves: Core/GoToResolve.cs.)
        /// </summary>
        public static V3 HoldAnchor(bool team, V3 player, V3 bot)
        {
            return team ? player : bot;
        }

        /// <summary>
        /// Fork v23.1 (PLAN-BUILD-23.1.md A1): whether an area's ring covers only the front half of its facing
        /// (GuardFormation.FrontYaws), so its bots watch the way the order faced: every Go To area and a member Hold Position. A team
        /// Hold Position is anchored where the player stands and keeps the ring all round them.
        /// </summary>
        /// <param name="origin">The order.</param>
        /// <param name="team">A team order.</param>
        public static bool FacesFront(AreaOrigin origin, bool team)
        {
            return origin == AreaOrigin.GoTo || !team;
        }

        /// <summary>
        /// Fork v23.1 (PLAN-BUILD-23.1.md B1): the squad size an area bot's shuffle rolls with (DefendShuffle.Tick's livingBots):
        /// every living carry bot of the squad, wherever it is, so the last-bot-alive chance applies only to the last bot alive. Never
        /// fewer than the bots of its own area, which also stands in while the squad is not counted yet (0). Up to fork v23 the
        /// area's bot count was passed, so a bot alone in its area moved at the solo chance, every 3.9 s in the v23 raids of
        /// 2026-12-07 against 15.3 s for bots sent together.
        /// </summary>
        /// <param name="squadLiving">The squad's living carry bots at the last squad tick, or 0 when not counted.</param>
        /// <param name="areaBots">The living bots of the area.</param>
        public static int ShuffleCount(int squadLiving, int areaBots)
        {
            return Math.Max(squadLiving, areaBots);
        }

        /// <summary>Fork v23.1: the end of an area plan's header, naming its ring: "; front-facing ring" or "; full ring".</summary>
        public static string RingText(bool front)
        {
            return front ? "; front-facing ring" : "; full ring";
        }

        /// <summary>
        /// Fork v23.1 (PLAN-BUILD-23.1.md A7): the end of an area post's line, saying where its watch points against the area's
        /// facing: ", watching 30 deg left of the area's front", ", watching 30 deg right of the area's front" or, within half a
        /// degree, ", watching the area's front". The log tools read these words (append, never reword).
        /// </summary>
        /// <param name="watchYaw">The yaw the post watches.</param>
        /// <param name="facingYaw">The area's facing.</param>
        public static string WatchClause(float watchYaw, float facingYaw)
        {
            var off = GuardFormation.SignedAngle(facingYaw, watchYaw);
            var degrees = Math.Abs(off).ToString("0", CultureInfo.InvariantCulture);
            return degrees == "0"
                ? ", watching the area's front"
                : ", watching " + degrees + " deg " + (off > 0f ? "right" : "left") + " of the area's front";
        }

        /// <summary>The horizontal unit view direction of a yaw (GuardFormation's convention: 0 toward +Z, 90 toward +X).</summary>
        public static V3 Direction(float yaw)
        {
            var turn = yaw * Math.PI / 180.0;
            return new V3((float)Math.Sin(turn), 0f, (float)Math.Cos(turn));
        }

        /// <summary>A position as the lines write it, "(1.0, -2.0, 3.0)", in the invariant culture.</summary>
        public static string Place(V3 position)
        {
            return "(" + One(position.X) + ", " + One(position.Y) + ", " + One(position.Z) + ")";
        }

        /// <summary>"area: &lt;bots&gt; hold an area at &lt;anchor&gt;, &lt;d&gt; m from you (&lt;order&gt;); area &lt;id&gt;".</summary>
        public static string MadeText(IEnumerable<string> bots, HeldArea area, float metresFromYou)
        {
            return "area: " + string.Join(", ", bots) + " hold an area at " + Place(area.Anchor) + ", "
                + metresFromYou.ToString("0", CultureInfo.InvariantCulture) + " m from you (" + OriginText(area.Origin) + "); area " + Id(area);
        }

        /// <summary>"area: &lt;bot&gt; left the area (&lt;reason&gt;); area &lt;id&gt;".</summary>
        public static string LeftText(string bot, string reason, HeldArea area)
        {
            return "area: " + bot + " left the area (" + reason + "); area " + Id(area);
        }

        /// <summary>"area: ended (&lt;reason&gt;); area &lt;id&gt;".</summary>
        public static string EndedText(string reason, HeldArea area)
        {
            return "area: ended (" + reason + "); area " + Id(area);
        }

        /// <summary>"area: hold position refused: &lt;why&gt;".</summary>
        public static string HoldRefusedText(string why)
        {
            return "area: hold position refused: " + why;
        }

        /// <summary>"area: kept the ways in near area &lt;id&gt; (&lt;d&gt; m from its anchor)".</summary>
        public static string KeptWaysText(HeldArea area, float metres)
        {
            return "area: kept the ways in near area " + Id(area) + " (" + metres.ToString("0", CultureInfo.InvariantCulture)
                + " m from its anchor)";
        }

        /// <summary>"area: no ways in known at area &lt;id&gt;, tracing".</summary>
        public static string TracingText(HeldArea area)
        {
            return "area: no ways in known at area " + Id(area) + ", tracing";
        }

        /// <summary>"area: traced the ways in at area &lt;id&gt;: &lt;n&gt; way(s) in; &lt;timing&gt;".</summary>
        public static string TracedText(HeldArea area, int ways, string timing)
        {
            return "area: traced the ways in at area " + Id(area) + ": " + ways.ToString(CultureInfo.InvariantCulture) + " way(s) in; " + timing;
        }

        /// <summary>"area: could not trace the ways in at area &lt;id&gt;; &lt;timing&gt;".</summary>
        public static string NoTraceText(HeldArea area, string timing)
        {
            return "area: could not trace the ways in at area " + Id(area) + "; " + timing;
        }

        /// <summary>Whose plan an area's plan line names: "&lt;player&gt;'s area &lt;id&gt;".</summary>
        public static string PlanSubject(string player, HeldArea area)
        {
            return player + "'s area " + Id(area);
        }

        /// <summary>The names of an area's living members, in its order, for the "hold an area" line.</summary>
        public static List<string> Names(HeldArea area, Func<string, string> nameOf)
        {
            return area.Members.Select(nameOf).ToList();
        }

        private static string Id(HeldArea area) => area.Id.ToString(CultureInfo.InvariantCulture);

        private static string One(float value) => value.ToString("0.0", CultureInfo.InvariantCulture);
    }
}
