// SquadDefend.cs -- fork v19: the Unity side of Defend Me in a fight (the plan's G): what each bot saw or heard, the help calls and
// group contacts (rules in Core/DefendHelp.cs), the helpers' support spots, their voice lines and the "defend:" log lines. Since fork
// v22 a held Go To or Hold Position area runs the same rules among its own members, around its anchor instead of the player.
//
// Owner: one SquadDefend per player squad for Defend Me, held by TeamModes' squad entry, and (fork v22) one per held area, held by
// that area's state (TeamModesAreas.cs). Callers: TeamModes.Pump ticks the squad's while it has a Defend Me zone and stops it
// otherwise, and ticks an area's while it is held; TeamModes.GetDefendPost and GetAreaPost ask it for a helper's support spot and
// whether a group contact is on; DecisionPolicy and EngageTactics (through TeamModes.TryGetHold) ask whether a bot is under the hold
// and around which spot; SquadCombat.ForcedEnemy asks a bot's role and the caller's target. Writes the bots' SAIN enemy records (a
// helper gets a squadmate sighting of its caller's target) and says voice lines. Main thread only.
//
// Log lines with "Diagnostics: diagnostic log" on (read by .for-claude-to-reference/tools/mcs_cohesion_stats.py and mcs_fork_log_summary.py).
// A held area's lines start "area help:" instead of "defend:", with the same words after it:
//   defend: <caller> calls for help (<N> enemies in its sector); <helper> is coming
//   defend: <helper> is no longer needed by <caller>: <why>
//   defend: <helper> is back at its spot
//   defend: group contact (<N> enemies); the whole squad engages
//   defend: group contact over
//   defend: no support spot for <helper> near <caller>
// Reads and writes no files.

using System.Collections.Generic;
using EFT;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Models;
using MiyakoCarryService.Client.Utils;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>One squad's Defend Me help state in the game; see the file header.</summary>
    internal sealed class SquadDefend
    {
        /// <summary>A helper's support spot, and which Defend plan and caller it was picked for.</summary>
        private sealed class Support
        {
            public int PlanSerial;
            public string Caller;
            public GuardPost Post;
        }

        /// <summary>Seconds between two ticks of one squad's help rules (the plan: twice a second).</summary>
        private const float TICK_INTERVAL = 0.5f;

        /// <summary>A helper's support spot is at least this far from its caller (m; the plan's G3: 3-8 m).</summary>
        private const float SUPPORT_MIN = 3f;

        /// <summary>A helper's support spot is at most this far from its caller (m).</summary>
        private const float SUPPORT_MAX = 8f;

        /// <summary>The help rules' tunables, refreshed from the settings before every tick.</summary>
        private readonly DefendHelpSettings _settings = new();

        /// <summary>The help rules.</summary>
        public readonly DefendHelp Help = new();

        /// <summary>Fork v22: true for a held area's help state, whose log lines start "area help:" instead of "defend:".</summary>
        private readonly bool _area;

        /// <summary>Creates a help state: the squad's Defend Me one, or (fork v22, <paramref name="area"/>) a held area's.</summary>
        public SquadDefend(bool area = false)
        {
            _area = area;
        }

        private readonly Dictionary<string, Support> _support = new();
        private readonly Dictionary<string, string> _callerTargets = new();

        /// <summary>For each helper, the caller's target it has been given a squadmate sighting of (UpdateHelpers).</summary>
        private readonly Dictionary<string, string> _handedOver = new();
        private readonly List<DefendBot> _bots = new();
        private readonly List<ThreatSighting> _sightings = new();
        private readonly Dictionary<string, Player> _seen = new();
        private float _next;

        /// <summary>The rules' tunables as last refreshed (the hold radius among them).</summary>
        public DefendHelpSettings Settings => _settings;

        /// <summary>A bot's role for the shared target (Core/SquadFocus.cs FocusRole).</summary>
        /// <param name="botId">The bot's profile id.</param>
        /// <param name="defending">The squad has a Defend Me zone.</param>
        public FocusRole RoleOf(string botId, bool defending)
        {
            if (!defending)
            {
                return FocusRole.Normal;
            }
            if (Help.GroupActive)
            {
                return FocusRole.DefendGroup;
            }
            return Help.CallerOf(botId) != null ? FocusRole.DefendHelper : FocusRole.DefendHeld;
        }

        /// <summary>The enemy a helper's caller is fighting, or null.</summary>
        public string CallerTargetOf(string helperId)
        {
            return helperId != null && _callerTargets.TryGetValue(helperId, out var target) ? target : null;
        }

        /// <summary>
        /// Whether the Defend Me hold applies to a bot and around which spot: a bot holding its Defend spot (the squad's centre
        /// when the plan gave it none: the player under Defend Me, or, since fork v22, a held area's anchor), or a helper that has
        /// not yet reached its support spot. Not in a group contact, and not a helper that has arrived. Records a helper's arrival.
        /// </summary>
        /// <param name="botOwner">The carry bot.</param>
        /// <param name="defending">The squad has a Defend Me zone, or the bot holds an area.</param>
        /// <param name="ownPost">The bot's Defend plan or area plan post, or null.</param>
        /// <param name="centre">The player's position, or (fork v22) the area's anchor.</param>
        /// <param name="anchor">The spot the hold is around.</param>
        public bool TryGetHoldAnchor(BotOwner botOwner, bool defending, GuardPost ownPost, Vector3 centre, out Vector3 anchor)
        {
            anchor = default;
            if (!defending)
            {
                return false;
            }
            var id = botOwner.ProfileId;
            switch (RoleOf(id, true))
            {
                case FocusRole.DefendHeld:
                    anchor = ownPost?.Spot ?? centre;
                    return true;
                case FocusRole.DefendHelper:
                    if (!_support.TryGetValue(id, out var support) || support.Post == null || Help.HasArrived(id))
                    {
                        return false;
                    }
                    anchor = support.Post.Spot;
                    return !Help.NoteHelper(id, Vector3.Distance(botOwner.Position, anchor), _settings.HoldRadius);
                default:
                    return false;
            }
        }

        /// <summary>
        /// A helper's support spot: 3-8 m from its caller in the caller's sector (GuardPlanner.PlanSupport), else a follow spot near the
        /// caller. Picked once per plan and caller; null when none was found (the helper then keeps its own spot) or the bot is
        /// not helping. Writes "defend: no support spot ..." ("area help: ..." for an area) once for a failed search.
        /// </summary>
        /// <param name="helper">The helping bot.</param>
        /// <param name="centre">The player's position, or (fork v22) the area's anchor: the support spot lies between it and the caller.</param>
        /// <param name="look">The player's view direction, or the area's facing: kept clear.</param>
        /// <param name="members">The squad's (or area's) living carry bots.</param>
        /// <param name="posts">The plan's posts by bot id.</param>
        /// <param name="planSerial">Changes when the plan is made again.</param>
        /// <param name="indoors">True inside the game's indoor zones.</param>
        /// <param name="doors">Fork v21: the door zones around the centre, or null (build 20's rules).</param>
        public GuardPost SupportPost(BotOwner helper, Vector3 centre, Vector3 look, List<BotOwner> members, Dictionary<string, GuardPost> posts,
            int planSerial, bool indoors, IReadOnlyList<Core.PlanDoor> doors)
        {
            var callerId = Help.CallerOf(helper.ProfileId);
            var caller = Find(members, callerId);
            if (caller == null)
            {
                return null;
            }
            if (_support.TryGetValue(helper.ProfileId, out var support) && support.PlanSerial == planSerial && support.Caller == callerId)
            {
                return support.Post;
            }
            posts.TryGetValue(callerId, out var callerPost);
            var others = new List<GuardPost>();
            foreach (var pair in posts)
            {
                if (pair.Key != helper.ProfileId)
                {
                    others.Add(pair.Value);
                }
            }
            GuardPost spot;
            using (ForkCost.Begin(CostKind.Defend))
            {
                spot = GuardPlanner.PlanSupport(centre, look, callerPost, caller.Position, helper.Position, members.Count,
                    indoors, others, SUPPORT_MIN, SUPPORT_MAX, doors);
            }
            _support[helper.ProfileId] = new Support { PlanSerial = planSerial, Caller = callerId, Post = spot };
            if (spot == null && ForkConfig.DebugLog?.Value == true)
            {
                McsLogger.LogInfo(_area
                    ? $"[{ForkLog.Tag}] area help: no support spot for {ForkLog.BotName(helper)} near {ForkLog.BotName(caller)}"
                    : $"[{ForkLog.Tag}] defend: no support spot for {ForkLog.BotName(helper)} near {ForkLog.BotName(caller)}");
            }
            return spot;
        }

        /// <summary>
        /// One tick while the squad defends (or, fork v22, while an area is held), when due (every TICK_INTERVAL s): gathers each bot's
        /// recent sightings, runs the help rules, speaks and logs what happened, gives each helper its caller's target (and a squadmate
        /// sighting of it) and its support spot. Side effects: as listed.
        /// </summary>
        /// <param name="player">The squad's player.</param>
        /// <param name="centre">What the sectors are bearings from: the player's position, or the area's anchor.</param>
        /// <param name="look">The player's view direction, or the area's facing, kept clear by a support spot.</param>
        /// <param name="members">The squad's (or area's) living carry bots.</param>
        /// <param name="posts">The plan's posts by bot id.</param>
        /// <param name="planSerial">Changes when the plan is made again.</param>
        /// <param name="indoors">True inside the game's indoor zones.</param>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="doors">Fork v21: the door zones around the centre for a support spot, or null (build 20's rules).</param>
        public void Tick(Player player, Vector3 centre, Vector3 look, List<BotOwner> members, Dictionary<string, GuardPost> posts, int planSerial,
            bool indoors, float now, IReadOnlyList<Core.PlanDoor> doors)
        {
            if (now < _next)
            {
                return;
            }
            RefreshSettings();
            _next = now + TICK_INTERVAL;

            _bots.Clear();
            _sightings.Clear();
            _seen.Clear();
            foreach (var member in members)
            {
                posts.TryGetValue(member.ProfileId, out var post);
                _bots.Add(new DefendBot
                {
                    Id = member.ProfileId,
                    Position = ToV3(member.Position),
                    HasSpot = post != null,
                    Spot = post != null ? ToV3(post.Spot) : default,
                    HasSector = post != null,
                    SectorYaw = post?.SectorYaw ?? 0f,
                });
                GatherSightings(member, player);
            }

            var events = Help.Update(now, ToV3(centre), _bots, _sightings, _settings);
            foreach (var e in events)
            {
                Announce(e, members);
            }
            UpdateHelpers(player, centre, look, members, posts, planSerial, indoors, doors);
        }

        /// <summary>Forgets the help state: Defend Me is over (or the area ended).</summary>
        public void Stop()
        {
            Help.Reset();
            _support.Clear();
            _callerTargets.Clear();
            _handedOver.Clear();
            _next = 0f;
        }

        /// <summary>
        /// Adds what one bot saw or heard recently (its SAIN enemy records): the place it saw the enemy, or heard it when that is the
        /// newer, and how long ago.
        /// </summary>
        private void GatherSightings(BotOwner member, Player player)
        {
            var enemies = SainBridge.GetSain(member)?.EnemyController?.Enemies;
            if (enemies == null)
            {
                return;
            }
            foreach (var enemy in enemies.Values)
            {
                if (enemy == null || !SquadCombat.IsTargetable(enemy.EnemyPlayer, player) || enemy.EnemyPlayer.HealthController?.IsAlive != true)
                {
                    continue;
                }
                var seen = enemy.Seen ? (enemy.IsVisible ? 0f : enemy.TimeSinceSeen) : float.PositiveInfinity;
                var heard = enemy.Heard ? enemy.TimeSinceHeard : float.PositiveInfinity;
                var age = Mathf.Min(seen, heard);
                if (!(age <= _settings.SightWindow))
                {
                    continue;
                }
                var place = heard < seen ? enemy.Hearing?.LastHeardPosition : enemy.IsVisible ? enemy.EnemyPosition : enemy.LastKnownPosition;
                if (!place.HasValue)
                {
                    continue;
                }
                _sightings.Add(new ThreatSighting { BotId = member.ProfileId, EnemyId = enemy.EnemyProfileId, Position = ToV3(place.Value), Age = age });
                _seen[enemy.EnemyProfileId] = enemy.EnemyPlayer;
            }
        }

        /// <summary>Speaks and logs one event of the help rules.</summary>
        private void Announce(DefendEvent e, List<BotOwner> members)
        {
            var caller = Find(members, e.Caller);
            var helper = Find(members, e.Helper);
            string line = null;
            switch (e.Kind)
            {
                case DefendEventKind.HelpCalled:
                    Say(caller, EPhraseTrigger.NeedHelp, "McsFork/NeedHelp");
                    Say(helper, EPhraseTrigger.Gogogo, "McsFork/ComingToHelp");
                    line = $"{ForkLog.BotName(caller)} calls for help ({e.Count} enemies in its sector); {ForkLog.BotName(helper)} is coming";
                    break;
                case DefendEventKind.HelpEnded:
                    line = $"{ForkLog.BotName(helper) ?? "a bot"} is no longer needed by {ForkLog.BotName(caller) ?? "a bot"}: {e.Why}";
                    break;
                case DefendEventKind.HelperBack:
                    line = $"{ForkLog.BotName(helper)} is back at its spot";
                    break;
                case DefendEventKind.GroupStarted:
                    line = $"group contact ({e.Count} enemies); the whole squad engages";
                    break;
                case DefendEventKind.GroupEnded:
                    line = "group contact over";
                    break;
            }
            if (line != null && ForkConfig.DebugLog?.Value == true)
            {
                McsLogger.LogInfo(_area ? $"[{ForkLog.Tag}] area help: {line}" : $"[{ForkLog.Tag}] defend: {line}");
            }
        }

        /// <summary>
        /// For every helper: its caller's target (the caller's SAIN enemy, else the newest sighting the caller made), handed once to
        /// the helper's SAIN as a squadmate sighting (with "Combat: fight as one" on), as soon as someone has seen or heard it in the
        /// last SightWindow s, and its support spot (which arrival is measured against).
        /// </summary>
        private void UpdateHelpers(Player player, Vector3 centre, Vector3 look, List<BotOwner> members, Dictionary<string, GuardPost> posts,
            int planSerial, bool indoors, IReadOnlyList<Core.PlanDoor> doors)
        {
            foreach (var member in members)
            {
                var id = member.ProfileId;
                var callerId = Help.CallerOf(id);
                if (callerId == null)
                {
                    _callerTargets.Remove(id);
                    _handedOver.Remove(id);
                    _support.Remove(id);
                    continue;
                }
                var target = CallerEnemy(members, callerId);
                if (target != null)
                {
                    _callerTargets[id] = target;
                    // With "Combat: fight as one" off, nobody's choice of enemy is touched (the plan's A4).
                    var sain = SquadCombat.FocusOn ? SainBridge.GetSain(member) : null;
                    if (sain != null && !(_handedOver.TryGetValue(id, out var given) && given == target)
                        && _seen.TryGetValue(target, out var enemy) && TryNewestSighting(target, out var position))
                    {
                        SainBridge.ShareSighting(sain, enemy, position);
                        _handedOver[id] = target;
                    }
                }
                var support = SupportPost(member, centre, look, members, posts, planSerial, indoors, doors);
                if (support != null)
                {
                    Help.NoteHelper(id, Vector3.Distance(member.Position, support.Spot), _settings.HoldRadius);
                }
            }
        }

        /// <summary>The caller's enemy: its SAIN goal enemy, else the enemy of its newest sighting, else null.</summary>
        private string CallerEnemy(List<BotOwner> members, string callerId)
        {
            var goal = SainBridge.GetSain(Find(members, callerId))?.GoalEnemy?.EnemyProfileId;
            if (goal != null)
            {
                return goal;
            }
            string newest = null;
            var age = float.PositiveInfinity;
            foreach (var sighting in _sightings)
            {
                if (sighting.BotId == callerId && sighting.Age < age)
                {
                    age = sighting.Age;
                    newest = sighting.EnemyId;
                }
            }
            return newest;
        }

        /// <summary>Where the squad most recently saw or heard an enemy.</summary>
        private bool TryNewestSighting(string enemyId, out Vector3 position)
        {
            position = default;
            var age = float.PositiveInfinity;
            foreach (var sighting in _sightings)
            {
                if (sighting.EnemyId == enemyId && sighting.Age < age)
                {
                    age = sighting.Age;
                    position = new Vector3(sighting.Position.X, sighting.Position.Y, sighting.Position.Z);
                }
            }
            return age < float.PositiveInfinity;
        }

        /// <summary>Copies the "Defend Me" settings into the rules' tunables.</summary>
        private void RefreshSettings()
        {
            if (ForkConfig.DefendHelpAt == null)
            {
                return;
            }
            _settings.HelpAt = ForkConfig.DefendHelpAt.Value;
            _settings.GroupAt = ForkConfig.DefendGroupAt.Value;
            _settings.HoldRadius = ForkConfig.DefendHoldRadius.Value;
        }

        /// <summary>The member with this profile id, or null.</summary>
        private static BotOwner Find(List<BotOwner> members, string id)
        {
            if (id == null)
            {
                return null;
            }
            foreach (var member in members)
            {
                if (member.ProfileId == id)
                {
                    return member;
                }
            }
            return null;
        }

        /// <summary>Has a bot say a voice line with a fork subtitle.</summary>
        private static void Say(BotOwner botOwner, EPhraseTrigger trigger, string key)
        {
            botOwner?.TalkMsg(new McsMsg { PhraseTrigger = trigger, Keys = [key] });
        }

        /// <summary>Unity vector to the core's vector.</summary>
        private static V3 ToV3(Vector3 v) => new(v.x, v.y, v.z);
    }
}
