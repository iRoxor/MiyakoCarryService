// DefendHelp.cs -- fork v19: Defend Me in a fight. The bots hold their spots, and help is sized to the threat: one enemy is the
// job of the bot whose sector it is in, a bot facing two or more calls one helper, and a group brings the whole squad.
//
// Callers (all in C2Sain): SquadDefend holds one DefendHelp per squad and TeamModes.Pump has it ticked twice a second while the
// squad has a Defend Me zone, with the Defend plan's spots and sectors and what each carry bot saw or heard (from SAIN's enemy
// records). SquadDefend writes the "defend:" lines, the voice lines and the helpers' support spots.
// DefendHoldRules is the hold itself, applied to SAIN's decisions by Core/SquadRadius.cs SquadDecisionRules. Unity-free so the logic
// harness (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it. Reads and writes no files.
//
// Why (the user's addition to PLAN-BUILD-19.md, 2026-11-24): "It would be disastrous if every Carry Bot abandoned their patrol point
// to fight a single Scav. Perhaps we can make it so that if one Carry Bot witnesses/hears multiple hostiles, then they can ask for
// help from one of the other Carry Bots, and if it's a whole group of enemies, then the whole group would assist." Before v19, SAIN
// took each Defend Me bot wherever it wanted in a fight; the spots resumed only afterwards. The user confirmed the defaults on
// 2026-11-24: one helper at 2 enemies, everyone at 3, an 8 m hold around each spot.

using System.Collections.Generic;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>Tunables for <see cref="DefendHelp"/> and the Defend Me hold; the plugin copies the first three from its settings.</summary>
    public sealed class DefendHelpSettings
    {
        /// <summary>Setting "Defend Me: call for help at": a bot facing this many enemies calls one helper.</summary>
        public int HelpAt = 2;

        /// <summary>Setting "Defend Me: whole squad at": one bot facing this many brings the whole squad in.</summary>
        public int GroupAt = 3;

        /// <summary>Setting "Defend Me: hold radius" (m): a bot holding its spot may not be taken farther from it than this.</summary>
        public float HoldRadius = 8f;

        /// <summary>So many enemies more than GroupAt across the whole squad also bring everyone in (4 with the default 3).</summary>
        public int GroupAcrossExtra = 1;

        /// <summary>An enemy counts while it was seen or heard within this many seconds.</summary>
        public float SightWindow = 10f;

        /// <summary>An enemy counts only within this many metres of the spot of the bot it counts for.</summary>
        public float Range = 40f;

        /// <summary>A help call ends once the caller has faced fewer than HelpAt enemies for this long (s).</summary>
        public float HelpEndSeconds = 10f;

        /// <summary>A group contact ends once no bot has faced HelpAt enemies or more for this long (s).</summary>
        public float GroupEndSeconds = 15f;
    }

    /// <summary>One living carry bot of a defending squad.</summary>
    public struct DefendBot
    {
        /// <summary>Its profile id.</summary>
        public string Id;

        /// <summary>Where it stands.</summary>
        public V3 Position;

        /// <summary>Whether the Defend plan gave it a spot.</summary>
        public bool HasSpot;

        /// <summary>That spot.</summary>
        public V3 Spot;

        /// <summary>Whether it has a sector (a Defend plan post).</summary>
        public bool HasSector;

        /// <summary>Yaw from the player of its sector's middle (degrees, GuardFormation's convention).</summary>
        public float SectorYaw;
    }

    /// <summary>One enemy as one bot saw or heard it.</summary>
    public struct ThreatSighting
    {
        /// <summary>The bot that saw or heard it.</summary>
        public string BotId;

        /// <summary>The enemy's profile id.</summary>
        public string EnemyId;

        /// <summary>Where that bot placed it.</summary>
        public V3 Position;

        /// <summary>Seconds since the bot saw or heard it.</summary>
        public float Age;
    }

    /// <summary>What happened in one <see cref="DefendHelp.Update"/>.</summary>
    public enum DefendEventKind
    {
        /// <summary>A bot called for help and a helper was picked.</summary>
        HelpCalled,
        /// <summary>A help call ended; the helper returns to its own spot.</summary>
        HelpEnded,
        /// <summary>A helper (released earlier) is back within the hold radius of its own spot.</summary>
        HelperBack,
        /// <summary>A group contact began: the whole squad engages.</summary>
        GroupStarted,
        /// <summary>The group contact is over.</summary>
        GroupEnded,
    }

    /// <summary>One event of the help rules.</summary>
    public readonly struct DefendEvent
    {
        /// <summary>What happened.</summary>
        public readonly DefendEventKind Kind;

        /// <summary>The calling bot's id, for the help events.</summary>
        public readonly string Caller;

        /// <summary>The helping bot's id, for the help events.</summary>
        public readonly string Helper;

        /// <summary>Enemies that count: for the caller (HelpCalled) or across the squad (GroupStarted).</summary>
        public readonly int Count;

        /// <summary>For HelpEnded, why: "the threat is over", "its own sector is threatened" or "a bot is gone".</summary>
        public readonly string Why;

        /// <summary>Creates an event.</summary>
        public DefendEvent(DefendEventKind kind, string caller, string helper, int count, string why)
        {
            Kind = kind;
            Caller = caller;
            Helper = helper;
            Count = count;
            Why = why;
        }
    }

    /// <summary>What the Defend Me hold does with a combat decision.</summary>
    public enum HoldMove
    {
        /// <summary>Leave it.</summary>
        Keep,
        /// <summary>
        /// StandAndShoot when the enemy is visible, otherwise Freeze. Since fork v20 only for an enemy seen or heard within the
        /// freeze window; for an older one the hold answers StandOrNone.
        /// </summary>
        StandOrFreeze,
        /// <summary>StandAndShoot when the enemy is visible, otherwise None, so the Guard layer walks the bot back.</summary>
        StandOrNone,
    }

    /// <summary>The answer of <see cref="DefendHoldRules.Judge"/>.</summary>
    public readonly struct HoldVerdict
    {
        /// <summary>What to do with the combat decision.</summary>
        public readonly HoldMove Move;

        /// <summary>True when the squad decision becomes None (a squad chase).</summary>
        public readonly bool DropSquad;

        /// <summary>Creates a verdict.</summary>
        public HoldVerdict(HoldMove move, bool dropSquad)
        {
            Move = move;
            DropSquad = dropSquad;
        }
    }

    /// <summary>
    /// The Defend Me hold (the plan's G1), applied to a bot that holds its spot or a helper on its way to its support spot. A bot
    /// within the hold radius of its anchor stands or freezes instead of chasing or moving to far cover; a bot already farther than
    /// the radius gets None instead (unless it sees the enemy), so the Guard layer walks it back. Shooting, cover moves that stay
    /// within the radius, retreats, grenades dodged and dog fights are left alone. Since fork v20 a bot freezes (its own Freeze
    /// too) only while the enemy was seen or heard within the freeze window; after that it gets None, so the Guard layer holds the
    /// spot, scans the sector and turns to new sounds: SAIN's Freeze does not look around (on Labs, 2026-11-28, the last bot stared
    /// at 88 degrees for 51 s while Beard moved through 49-140 degrees 15-21 m away). Pure function.
    /// </summary>
    public static class DefendHoldRules
    {
        /// <summary>What the hold does with one decision.</summary>
        /// <param name="solo">SAIN's combat decision.</param>
        /// <param name="squad">SAIN's squad decision.</param>
        /// <param name="botToAnchor">Metres from the bot to its anchor (its spot, or a helper's support spot).</param>
        /// <param name="coverBeyond">Whether the cover move leads beyond the radius from the anchor; null when SAIN's cover point
        /// cannot be read, in which case a cover move is replaced only once the bot is already beyond the radius.</param>
        /// <param name="holdRadius">The hold radius (m).</param>
        /// <param name="sinceKnown">Seconds since the decision's enemy was last seen or heard (infinity for never).</param>
        /// <param name="freezeWindow">Seconds during which a bot that has lost its enemy may stay frozen.</param>
        public static HoldVerdict Judge(HfSolo solo, HfSquad squad, float botToAnchor, bool? coverBeyond, float holdRadius,
            float sinceKnown, float freezeWindow)
        {
            var away = botToAnchor > holdRadius;
            var move = HoldMove.Keep;
            if (RadiusRules.IsSoloChase(solo))
            {
                move = away ? HoldMove.StandOrNone : HoldMove.StandOrFreeze;
            }
            else if (RadiusRules.IsCoverMove(solo))
            {
                if (coverBeyond ?? away)
                {
                    move = away ? HoldMove.StandOrNone : HoldMove.StandOrFreeze;
                }
            }
            else if (solo == HfSolo.Freeze && away)
            {
                // Freeze away from the anchor would hold the bot there for good; None lets the Guard layer walk it back.
                move = HoldMove.StandOrNone;
            }
            // Fork v20: with the enemy's trail cold, a frozen bot would only stare; None hands it to the Guard layer's watch.
            var cold = !(sinceKnown <= freezeWindow);
            if (cold && (move == HoldMove.StandOrFreeze || (move == HoldMove.Keep && solo == HfSolo.Freeze)))
            {
                move = HoldMove.StandOrNone;
            }
            return new HoldVerdict(move, RadiusRules.IsSquadChase(squad));
        }
    }

    /// <summary>
    /// One squad's Defend Me help state (the plan's G2-G5): counts the enemies each bot faces, calls one helper for a bot facing
    /// HelpAt or more, starts and ends group contacts. Main thread only.
    /// </summary>
    public sealed class DefendHelp
    {
        private readonly Dictionary<string, int> _counts = new();
        private readonly Dictionary<string, string> _helperByCaller = new();
        private readonly Dictionary<string, float> _calmSince = new();
        private readonly HashSet<string> _arrived = new();
        private readonly HashSet<string> _returning = new();
        private readonly Dictionary<string, ThreatSighting> _freshest = new();
        private float _groupCalmSince = -1f;

        /// <summary>True while a group contact is on.</summary>
        public bool GroupActive { get; private set; }

        /// <summary>The middle of the enemies that started the group contact.</summary>
        public V3 GroupCentre { get; private set; }

        /// <summary>Grows by one whenever a group contact starts or ends, so the Defend plan is made again.</summary>
        public int GroupVersion { get; private set; }

        /// <summary>The enemies a bot faced at the last update (0 for an unknown bot).</summary>
        public int CountOf(string botId)
        {
            return botId != null && _counts.TryGetValue(botId, out var count) ? count : 0;
        }

        /// <summary>The caller a helping bot answers, or null when it is not helping.</summary>
        public string CallerOf(string helperId)
        {
            foreach (var pair in _helperByCaller)
            {
                if (pair.Value == helperId)
                {
                    return pair.Key;
                }
            }
            return null;
        }

        /// <summary>The helper of a calling bot, or null.</summary>
        public string HelperOf(string callerId)
        {
            return callerId != null && _helperByCaller.TryGetValue(callerId, out var helper) ? helper : null;
        }

        /// <summary>
        /// Records how far a helper is from its support spot and says whether it has arrived: once within the hold radius it stays
        /// arrived, and the hold no longer applies to it.
        /// </summary>
        /// <param name="helperId">The helping bot.</param>
        /// <param name="distanceToSupport">Metres from it to its support spot.</param>
        /// <param name="holdRadius">The hold radius (m).</param>
        public bool NoteHelper(string helperId, float distanceToSupport, float holdRadius)
        {
            if (distanceToSupport <= holdRadius)
            {
                _arrived.Add(helperId);
            }
            return _arrived.Contains(helperId);
        }

        /// <summary>Whether a helper has reached its support spot since it was called.</summary>
        public bool HasArrived(string helperId)
        {
            return helperId != null && _arrived.Contains(helperId);
        }

        /// <summary>Forgets everything (Defend Me ended, or the raid).</summary>
        public void Reset()
        {
            _counts.Clear();
            _helperByCaller.Clear();
            _calmSince.Clear();
            _arrived.Clear();
            _returning.Clear();
            _groupCalmSince = -1f;
            if (GroupActive)
            {
                GroupActive = false;
                GroupVersion++;
            }
        }

        /// <summary>
        /// One tick of the rules. Counts the enemies per bot (G2), then handles the group contact (G4) or the help calls (G3), then
        /// reports released helpers that are home again.
        /// </summary>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="player">The player's position (sectors are bearings from it).</param>
        /// <param name="bots">The squad's living carry bots.</param>
        /// <param name="sightings">What each bot saw or heard recently.</param>
        /// <param name="settings">Tunables; read on every call.</param>
        public List<DefendEvent> Update(float now, V3 player, IReadOnlyList<DefendBot> bots, IReadOnlyList<ThreatSighting> sightings, DefendHelpSettings settings)
        {
            var events = new List<DefendEvent>();
            var total = Count(player, bots, sightings, settings, out var centre);

            if (GroupActive)
            {
                if (AnyAtLeast(bots, settings.HelpAt))
                {
                    _groupCalmSince = -1f;
                }
                else if (_groupCalmSince < 0f)
                {
                    _groupCalmSince = now;
                }
                else if (now - _groupCalmSince >= settings.GroupEndSeconds)
                {
                    GroupActive = false;
                    GroupVersion++;
                    _groupCalmSince = -1f;
                    events.Add(new DefendEvent(DefendEventKind.GroupEnded, null, null, 0, null));
                }
            }
            else if (AnyAtLeast(bots, settings.GroupAt) || total >= settings.GroupAt + settings.GroupAcrossExtra)
            {
                GroupActive = true;
                GroupVersion++;
                GroupCentre = centre;
                _groupCalmSince = -1f;
                _helperByCaller.Clear();
                _calmSince.Clear();
                _arrived.Clear();
                _returning.Clear();
                events.Add(new DefendEvent(DefendEventKind.GroupStarted, null, null, total, null));
            }
            else
            {
                EndHelp(now, bots, settings, events);
                CallHelp(bots, settings, events);
            }

            ReportReturns(bots, settings, events);
            return events;
        }

        /// <summary>
        /// Fills the per-bot counts. Each enemy seen or heard within the window counts once, from its freshest sighting, for the bot
        /// whose sector its bearing from the player falls nearest (the one that saw it when no bot has a sector), and only within
        /// Range of that bot's spot (its position without a spot). Returns the enemies counted across the squad and their middle.
        /// </summary>
        private int Count(V3 player, IReadOnlyList<DefendBot> bots, IReadOnlyList<ThreatSighting> sightings, DefendHelpSettings settings, out V3 centre)
        {
            _counts.Clear();
            _freshest.Clear();
            for (var i = 0; sightings != null && i < sightings.Count; i++)
            {
                var sighting = sightings[i];
                if (string.IsNullOrEmpty(sighting.EnemyId) || !(sighting.Age <= settings.SightWindow))
                {
                    continue;
                }
                if (!_freshest.TryGetValue(sighting.EnemyId, out var best) || sighting.Age < best.Age)
                {
                    _freshest[sighting.EnemyId] = sighting;
                }
            }

            float x = 0f, y = 0f, z = 0f;
            var total = 0;
            foreach (var sighting in _freshest.Values)
            {
                var owner = OwnerIndex(player, bots, sighting);
                if (owner < 0)
                {
                    continue;
                }
                var bot = bots[owner];
                if (V3.Distance(bot.HasSpot ? bot.Spot : bot.Position, sighting.Position) > settings.Range)
                {
                    continue;
                }
                _counts[bot.Id] = CountOf(bot.Id) + 1;
                x += sighting.Position.X;
                y += sighting.Position.Y;
                z += sighting.Position.Z;
                total++;
            }
            centre = total > 0 ? new V3(x / total, y / total, z / total) : player;
            return total;
        }

        /// <summary>
        /// The index of the bot an enemy counts for: the one whose sector's middle is nearest the enemy's bearing from the player
        /// (ties go to the lower id); with no sector anywhere, the bot that saw it. -1 when neither exists.
        /// </summary>
        private static int OwnerIndex(V3 player, IReadOnlyList<DefendBot> bots, ThreatSighting sighting)
        {
            var bearing = GuardFormation.YawOf(sighting.Position.X - player.X, sighting.Position.Z - player.Z);
            var best = -1;
            var bestAngle = float.MaxValue;
            for (var i = 0; i < bots.Count; i++)
            {
                if (!bots[i].HasSector)
                {
                    continue;
                }
                var angle = GuardFormation.AngleBetween(bearing, bots[i].SectorYaw);
                if (angle < bestAngle || (angle == bestAngle && string.CompareOrdinal(bots[i].Id, bots[best].Id) < 0))
                {
                    best = i;
                    bestAngle = angle;
                }
            }
            if (best >= 0)
            {
                return best;
            }
            for (var i = 0; i < bots.Count; i++)
            {
                if (bots[i].Id == sighting.BotId)
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>True when any listed bot faces at least this many enemies.</summary>
        private bool AnyAtLeast(IReadOnlyList<DefendBot> bots, int count)
        {
            for (var i = 0; i < bots.Count; i++)
            {
                if (CountOf(bots[i].Id) >= count)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Ends the help calls that are over: a bot of the pair is gone, the helper's own sector is threatened, or the caller has
        /// faced fewer than HelpAt enemies for HelpEndSeconds.
        /// </summary>
        private void EndHelp(float now, IReadOnlyList<DefendBot> bots, DefendHelpSettings settings, List<DefendEvent> events)
        {
            var callers = new List<string>(_helperByCaller.Keys);
            callers.Sort(string.CompareOrdinal);
            foreach (var caller in callers)
            {
                var helper = _helperByCaller[caller];
                string why = null;
                if (IndexOf(bots, caller) < 0 || IndexOf(bots, helper) < 0)
                {
                    why = "a bot is gone";
                }
                else if (CountOf(helper) >= 1)
                {
                    why = "its own sector is threatened";
                }
                else if (CountOf(caller) < settings.HelpAt)
                {
                    if (!_calmSince.TryGetValue(caller, out var since))
                    {
                        _calmSince[caller] = now;
                    }
                    else if (now - since >= settings.HelpEndSeconds)
                    {
                        why = "the threat is over";
                    }
                }
                else
                {
                    _calmSince.Remove(caller);
                }

                if (why == null)
                {
                    continue;
                }
                _helperByCaller.Remove(caller);
                _calmSince.Remove(caller);
                _arrived.Remove(helper);
                _returning.Add(helper);
                events.Add(new DefendEvent(DefendEventKind.HelpEnded, caller, helper, CountOf(caller), why));
            }
        }

        /// <summary>
        /// Picks a helper for each bot facing HelpAt or more without one, busiest caller first: the nearest bot that faces nobody,
        /// is not helping already and has no help call of its own.
        /// </summary>
        private void CallHelp(IReadOnlyList<DefendBot> bots, DefendHelpSettings settings, List<DefendEvent> events)
        {
            var callers = new List<int>();
            for (var i = 0; i < bots.Count; i++)
            {
                if (CountOf(bots[i].Id) >= settings.HelpAt && HelperOf(bots[i].Id) == null)
                {
                    callers.Add(i);
                }
            }
            callers.Sort((a, b) => CountOf(bots[a].Id) != CountOf(bots[b].Id)
                ? CountOf(bots[b].Id).CompareTo(CountOf(bots[a].Id))
                : string.CompareOrdinal(bots[a].Id, bots[b].Id));

            foreach (var c in callers)
            {
                var caller = bots[c];
                var best = -1;
                var bestDistance = float.MaxValue;
                for (var i = 0; i < bots.Count; i++)
                {
                    var id = bots[i].Id;
                    if (i == c || CountOf(id) > 0 || CallerOf(id) != null || HelperOf(id) != null)
                    {
                        continue;
                    }
                    var distance = V3.Distance(bots[i].Position, caller.Position);
                    if (distance < bestDistance || (distance == bestDistance && string.CompareOrdinal(id, bots[best].Id) < 0))
                    {
                        best = i;
                        bestDistance = distance;
                    }
                }
                if (best < 0)
                {
                    continue;
                }
                var helper = bots[best].Id;
                _helperByCaller[caller.Id] = helper;
                _arrived.Remove(helper);
                _returning.Remove(helper);
                events.Add(new DefendEvent(DefendEventKind.HelpCalled, caller.Id, helper, CountOf(caller.Id), null));
            }
        }

        /// <summary>Reports each released helper once it is back within the hold radius of its own spot, and forgets one that is gone.</summary>
        private void ReportReturns(IReadOnlyList<DefendBot> bots, DefendHelpSettings settings, List<DefendEvent> events)
        {
            if (_returning.Count == 0)
            {
                return;
            }
            var done = new List<string>();
            var waiting = new List<string>(_returning);
            waiting.Sort(string.CompareOrdinal);
            foreach (var helper in waiting)
            {
                var i = IndexOf(bots, helper);
                if (i < 0)
                {
                    done.Add(helper);
                }
                else if (bots[i].HasSpot && V3.Distance(bots[i].Position, bots[i].Spot) <= settings.HoldRadius)
                {
                    done.Add(helper);
                    events.Add(new DefendEvent(DefendEventKind.HelperBack, null, helper, 0, null));
                }
            }
            foreach (var helper in done)
            {
                _returning.Remove(helper);
            }
        }

        /// <summary>The place of a bot in the list, or -1.</summary>
        private static int IndexOf(IReadOnlyList<DefendBot> bots, string id)
        {
            for (var i = 0; i < bots.Count; i++)
            {
                if (bots[i].Id == id)
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
