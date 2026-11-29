// SquadFocus.cs -- fork v19: the one enemy a squad fights, when it changes, which bots are pointed at it and when the guard posts
// turn toward it.
//
// Callers (all in C2Sain):
//   - SquadCombat holds one SquadFocus, one AttackLog and one FacingTracker per player squad. TeamModes.Pump has it choose twice a
//     second: it gathers the candidates from the carry bots' SAIN enemy records, asks SquadFocus.Update, and when the target changes
//     hands every bot a squadmate sighting of it and writes the "focus:" line.
//   - SainSelectEnemyPatch (a postfix on SAIN's SAINEnemyController.SelectEnemy) asks SquadHookRules whether to replace SAIN's pick
//     with the target, ten times a second per carry bot.
//   - TeamModes.GetGuardPost asks FacingRules whether the guard plan should face the target instead of nothing or an old report.
//   - ApplyDamagePatch, McsAILeadPlayer.MarkLeadAttacker and PlayHitEffectPatch fill the AttackLog through TeamModes.MarkHostile
//     (since fork v20 PlayHitEffectPatch only for a shooter aiming at the squad, Core/NearMiss.cs).
// Unity-free so the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) can drive it. Reads and writes no files.
//
// Why (PLAN-BUILD-19.md; the user's report of 2026-11-24): the carry bots "act as if they are multiple solo units", each fighting
// whoever SAIN picked for it. In the Factory raid where the player died, two Aggressive bots walked 15 flank legs against about six
// enemy positions and the four bots heard seven different enemies between them. SAIN picks per bot in
// SAINEnemyController.SelectEnemy (SAIN 4.5.1): a dog-fight enemy, the current goal enemy if still valid, visible enemies, the
// enemy that shot the bot in the last 2 s, and so on. Nothing shared a target.

using System.Collections.Generic;

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>Tunables for the shared target; the plugin uses the defaults.</summary>
    public sealed class FocusSettings
    {
        /// <summary>
        /// Class 1: an enemy that hit the player, or (fork v20) whose bullet passed near them while it aimed at the squad, this
        /// recently (s) ranks first.
        /// </summary>
        public float ShotAtYouWindow = 10f;

        /// <summary>Class 2, and the guard plan's rule: a contact report this recent (s) counts.</summary>
        public float ReportWindow = 20f;

        /// <summary>Class 3: an enemy that hit a carry bot this recently (s).</summary>
        public float HitBotWindow = 5f;

        /// <summary>
        /// Class 4: seconds an enemy still counts as seen by a bot after SAIN last saw it. One second, so a target stepping behind a
        /// post for a moment does not hand the squad to another enemy (not measured in game).
        /// </summary>
        public float SeenWindow = 1f;

        /// <summary>The target is dropped once no carry bot has known where it is for this long (s).</summary>
        public float ForgetSeconds = 10f;

        /// <summary>Within one class, another enemy takes over only when its distance to the player is at most this share of the target's.</summary>
        public float NearerShare = 0.7f;

        /// <summary>
        /// SAIN's own pick is kept when it is visible within this many metres of the bot, or (fork v20) its last known position is
        /// within them and was updated within <see cref="CloseKnownWindow"/> seconds (a close threat).
        /// </summary>
        public float CloseThreatRadius = 10f;

        /// <summary>
        /// Fork v20: seconds since a close pick was last seen or heard during which it still holds the bot's attention unseen.
        /// Build 19 needed sight: on Labs (2026-11-28) a bot 24 m from the player had Whitemane unseen 9.8 m away, was pointed at
        /// the squad's target instead, turned away and was killed by Whitemane 9.5 s later (PLAN-BUILD-20.md, evidence 4). The
        /// value is the plan's; not measured in game.
        /// </summary>
        public float CloseKnownWindow = 5f;

        /// <summary>SAIN's own pick is kept when it hit this bot within this many seconds.</summary>
        public float CloseHitWindow = 3f;

        /// <summary>
        /// SAIN's own pick is kept while SAIN runs a dog fight for the bot (always true in the plugin). SAIN's SelectEnemy returns the
        /// dog-fight enemy first and SAIN then decides DogFight whatever enemy was chosen, so replacing it would aim a dog fight at the
        /// squad's target. False is a deliberately wrong value for the harness.
        /// </summary>
        public bool KeepDogFight = true;

        /// <summary>The target is pushed onto a bot only when its last known position is within the bot's fight radius plus this (m) of the player.</summary>
        public float RadiusMargin = 20f;

        /// <summary>Seconds between two "spread:" lines of one squad while it fights.</summary>
        public float SpreadInterval = 5f;

        /// <summary>A guard plan facing the target is remade once the target has moved this far (m) from where the plan faced it.</summary>
        public float FacingMove = 8f;
    }

    /// <summary>How much an enemy matters to the player, highest first (a smaller number outranks a larger one).</summary>
    public enum FocusClass
    {
        /// <summary>It hit the player, or its bullet passed near them while it aimed at the squad, recently.</summary>
        ShotAtYou = 1,
        /// <summary>It is the enemy of the player's latest contact report.</summary>
        Report = 2,
        /// <summary>It hit a carry bot recently.</summary>
        HitBot = 3,
        /// <summary>Some carry bot sees it.</summary>
        Seen = 4,
        /// <summary>A carry bot knows where it was.</summary>
        Known = 5,
    }

    /// <summary>Why the squad's target is what it now is (the "focus:" line names it).</summary>
    public enum FocusReason
    {
        /// <summary>No change.</summary>
        None,
        /// <summary>It shot at the player.</summary>
        ShotAtYou,
        /// <summary>The player's contact report marked it.</summary>
        Report,
        /// <summary>It hit a carry bot.</summary>
        HitBot,
        /// <summary>The nearest enemy a carry bot sees.</summary>
        Seen,
        /// <summary>The nearest enemy a carry bot knows of.</summary>
        Known,
        /// <summary>An enemy of the same class that is much nearer the player.</summary>
        Nearer,
        /// <summary>The target died.</summary>
        Dead,
        /// <summary>No carry bot has known where the target was for too long.</summary>
        Forgotten,
    }

    /// <summary>One enemy that at least one carry bot knows, as gathered for one choice.</summary>
    public struct FocusCandidate
    {
        /// <summary>The enemy's profile id.</summary>
        public string Id;

        /// <summary>Its class now (<see cref="SquadFocusRules.Classify"/>).</summary>
        public FocusClass Class;

        /// <summary>Metres from the player to its last known position.</summary>
        public float Distance;

        /// <summary>False once it is dead.</summary>
        public bool Alive;
    }

    /// <summary>The pure rules of the target choice.</summary>
    public static class SquadFocusRules
    {
        /// <summary>The class an enemy belongs to now. Pass float.PositiveInfinity for an event that never happened.</summary>
        /// <param name="sinceShotAtYou">Seconds since it hit the player or shot near them.</param>
        /// <param name="sinceReport">Seconds since the player's latest contact report named it.</param>
        /// <param name="sinceHitBot">Seconds since it hit a carry bot.</param>
        /// <param name="sinceSeen">Seconds since any carry bot saw it (0 while one does).</param>
        /// <param name="settings">Tunables.</param>
        public static FocusClass Classify(float sinceShotAtYou, float sinceReport, float sinceHitBot, float sinceSeen, FocusSettings settings)
        {
            if (sinceShotAtYou <= settings.ShotAtYouWindow)
            {
                return FocusClass.ShotAtYou;
            }
            if (sinceReport <= settings.ReportWindow)
            {
                return FocusClass.Report;
            }
            if (sinceHitBot <= settings.HitBotWindow)
            {
                return FocusClass.HitBot;
            }
            return sinceSeen <= settings.SeenWindow ? FocusClass.Seen : FocusClass.Known;
        }

        /// <summary>True when <paramref name="a"/> outranks <paramref name="b"/>: a higher class, else nearer the player, else the lower id.</summary>
        public static bool Better(FocusCandidate a, FocusCandidate b)
        {
            if (a.Class != b.Class)
            {
                return a.Class < b.Class;
            }
            if (a.Distance != b.Distance)
            {
                return a.Distance < b.Distance;
            }
            return string.CompareOrdinal(a.Id, b.Id) < 0;
        }

        /// <summary>The reason that goes with taking an enemy for its class.</summary>
        public static FocusReason ReasonFor(FocusClass focusClass)
        {
            return focusClass switch
            {
                FocusClass.ShotAtYou => FocusReason.ShotAtYou,
                FocusClass.Report => FocusReason.Report,
                FocusClass.HitBot => FocusReason.HitBot,
                FocusClass.Seen => FocusReason.Seen,
                _ => FocusReason.Known,
            };
        }

        /// <summary>The words the "focus:" line uses for a reason (read by the log tools; append new ones, never reword).</summary>
        public static string ReasonText(FocusReason reason)
        {
            return reason switch
            {
                FocusReason.ShotAtYou => "shot at you",
                FocusReason.Report => "your contact report",
                FocusReason.HitBot => "hit a bot",
                FocusReason.Seen => "seen by a bot",
                FocusReason.Known => "nearest known",
                FocusReason.Nearer => "much nearer",
                FocusReason.Dead => "target dead",
                FocusReason.Forgotten => "not known for a while",
                _ => "",
            };
        }
    }

    /// <summary>What one <see cref="SquadFocus.Update"/> call changed.</summary>
    public readonly struct FocusChange
    {
        /// <summary>True when the target is not the one before the call (including to or from none).</summary>
        public readonly bool Changed;

        /// <summary>The target before the call, or null.</summary>
        public readonly string Previous;

        /// <summary>The target after the call, or null.</summary>
        public readonly string Target;

        /// <summary>Why the new target was taken; with no new target, why the old one was dropped (Dead or Forgotten).</summary>
        public readonly FocusReason Reason;

        /// <summary>Metres from the player to the new target (0 with none).</summary>
        public readonly float Distance;

        /// <summary>
        /// Fork v20: true when the target before the call was dropped because it died. A new target's reason names its own class,
        /// so without this a change after a death could not be told apart from any other (the "focus: the old target ... died" line).
        /// </summary>
        public readonly bool PreviousDied;

        /// <summary>Creates a change record.</summary>
        public FocusChange(bool changed, string previous, string target, FocusReason reason, float distance, bool previousDied)
        {
            Changed = changed;
            Previous = previous;
            Target = target;
            Reason = reason;
            Distance = distance;
            PreviousDied = previousDied;
        }
    }

    /// <summary>
    /// One squad's target, kept between choices. The rules (the plan's A1): take the highest class with a candidate, the nearest
    /// within it. Keep the target unless a candidate of a higher class than the target's class now appears, the target is dead, no
    /// carry bot has known where it was for <see cref="FocusSettings.ForgetSeconds"/>, or a candidate of the same class is at most
    /// <see cref="FocusSettings.NearerShare"/> of the target's distance from the player. A target nobody knows right now (but not
    /// yet forgotten) ranks as the lowest class at the distance it was last seen at. Main thread only.
    /// </summary>
    public sealed class SquadFocus
    {
        private float _knownAt;

        /// <summary>The target's profile id, or null.</summary>
        public string TargetId { get; private set; }

        /// <summary>The target's class when it was last among the candidates.</summary>
        public FocusClass TargetClass { get; private set; }

        /// <summary>Metres from the player to the target when it was last among the candidates.</summary>
        public float TargetDistance { get; private set; }

        /// <summary>Forgets the target without reporting a change (the setting was switched off, or the raid ended).</summary>
        public void Reset()
        {
            TargetId = null;
            TargetDistance = 0f;
        }

        /// <summary>Chooses the target from the enemies known now.</summary>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="candidates">Every enemy some carry bot knows now, one entry each.</param>
        /// <param name="targetAlive">False when the current target is known to be dead (it may no longer be among the candidates).</param>
        /// <param name="settings">Tunables; read on every call.</param>
        public FocusChange Update(float now, IReadOnlyList<FocusCandidate> candidates, bool targetAlive, FocusSettings settings)
        {
            var previous = TargetId;
            var dead = previous != null && !targetAlive;
            if (previous != null && candidates != null)
            {
                for (var i = 0; i < candidates.Count; i++)
                {
                    dead |= candidates[i].Id == previous && !candidates[i].Alive;
                }
            }

            var haveCurrent = false;
            var current = default(FocusCandidate);
            var haveBest = false;
            var best = default(FocusCandidate);
            for (var i = 0; candidates != null && i < candidates.Count; i++)
            {
                var candidate = candidates[i];
                if (string.IsNullOrEmpty(candidate.Id) || !candidate.Alive || (dead && candidate.Id == previous))
                {
                    continue;
                }
                if (candidate.Id == previous)
                {
                    current = candidate;
                    haveCurrent = true;
                }
                if (!haveBest || SquadFocusRules.Better(candidate, best))
                {
                    best = candidate;
                    haveBest = true;
                }
            }

            var reason = FocusReason.None;
            if (TargetId != null)
            {
                if (dead)
                {
                    TargetId = null;
                    reason = FocusReason.Dead;
                }
                else if (haveCurrent)
                {
                    _knownAt = now;
                }
                else if (now - _knownAt >= settings.ForgetSeconds)
                {
                    TargetId = null;
                    reason = FocusReason.Forgotten;
                }
            }

            if (TargetId == null)
            {
                if (haveBest)
                {
                    Take(now, best);
                    reason = SquadFocusRules.ReasonFor(best.Class);
                }
            }
            else
            {
                var currentClass = haveCurrent ? current.Class : FocusClass.Known;
                var currentDistance = haveCurrent ? current.Distance : TargetDistance;
                if (haveBest && best.Id != TargetId && best.Class < currentClass)
                {
                    Take(now, best);
                    reason = SquadFocusRules.ReasonFor(best.Class);
                }
                else if (haveBest && best.Id != TargetId && best.Class == currentClass && best.Distance <= currentDistance * settings.NearerShare)
                {
                    Take(now, best);
                    reason = FocusReason.Nearer;
                }
                else if (haveCurrent)
                {
                    TargetClass = current.Class;
                    TargetDistance = current.Distance;
                }
            }

            // The reason is set only where the target changes (taken, dropped), so it is None whenever the target stays.
            return new FocusChange(previous != TargetId, previous, TargetId, reason, TargetId != null ? TargetDistance : 0f, dead);
        }

        /// <summary>Makes a candidate the target.</summary>
        private void Take(float now, FocusCandidate candidate)
        {
            TargetId = candidate.Id;
            TargetClass = candidate.Class;
            TargetDistance = candidate.Distance;
            _knownAt = now;
        }
    }

    /// <summary>What a bot is doing in its squad, as far as the shared target is concerned.</summary>
    public enum FocusRole
    {
        /// <summary>Not under Defend Me: the squad's target applies.</summary>
        Normal,
        /// <summary>Under Defend Me, holding its spot: SAIN's own pick stands.</summary>
        DefendHeld,
        /// <summary>Answering a help call: the caller's target applies.</summary>
        DefendHelper,
        /// <summary>Under Defend Me with a group contact on: the squad's target applies.</summary>
        DefendGroup,
    }

    /// <summary>The rules of the SAIN target hook (the plan's A3). Pure functions.</summary>
    public static class SquadHookRules
    {
        /// <summary>
        /// The enemy this bot should be pointed at, or null for SAIN's own pick: none with the setting off or in the Passive stance
        /// (its own rules decide) or for a Defend Me bot holding its spot; the caller's target for a helper; the squad's target
        /// otherwise.
        /// </summary>
        /// <param name="focusOn">The "Combat: fight as one" setting.</param>
        /// <param name="stance">The bot's stance.</param>
        /// <param name="role">Its role in the squad.</param>
        /// <param name="squadTarget">The squad's target, or null.</param>
        /// <param name="callerTarget">The target of the bot it is helping, or null.</param>
        public static string Wanted(bool focusOn, CarryStance stance, FocusRole role, string squadTarget, string callerTarget)
        {
            if (!focusOn || stance == CarryStance.Passive)
            {
                return null;
            }
            return role switch
            {
                FocusRole.DefendHeld => null,
                FocusRole.DefendHelper => callerTarget,
                _ => squadTarget,
            };
        }

        /// <summary>
        /// True when SAIN's own pick is a close direct threat and stays: SAIN is in a dog fight, or the pick is visible within
        /// CloseThreatRadius of the bot, or (fork v20) the bot knows it is that close, its last known position within
        /// CloseThreatRadius and updated within CloseKnownWindow seconds, or it hit this bot within CloseHitWindow seconds. The
        /// known-position rule uses what the bot knows, never where the enemy really is.
        /// </summary>
        /// <param name="dogFight">SAIN runs a dog fight for the bot.</param>
        /// <param name="pickVisible">The bot sees SAIN's pick.</param>
        /// <param name="pickDistance">Metres from the bot to SAIN's pick.</param>
        /// <param name="pickKnownDistance">Metres from the bot to the pick's last known position (infinity when it has none).</param>
        /// <param name="sincePickKnown">Seconds since the pick's last known position was updated: since it was seen or heard.</param>
        /// <param name="sincePickHitMe">Seconds since SAIN's pick hit this bot (infinity for never).</param>
        /// <param name="settings">Tunables.</param>
        public static bool KeepSainPick(bool dogFight, bool pickVisible, float pickDistance, float pickKnownDistance, float sincePickKnown,
            float sincePickHitMe, FocusSettings settings)
        {
            return (settings.KeepDogFight && dogFight)
                || (pickVisible && pickDistance <= settings.CloseThreatRadius)
                || (pickKnownDistance <= settings.CloseThreatRadius && sincePickKnown <= settings.CloseKnownWindow)
                || sincePickHitMe <= settings.CloseHitWindow;
        }

        /// <summary>
        /// Whether to replace SAIN's pick with the wanted enemy: there is one, it is not SAIN's pick already, the bot knows it, SAIN's
        /// pick (when there is one) is not a close direct threat, and the wanted enemy's last known position is within the bot's fight
        /// radius plus RadiusMargin of the player.
        /// </summary>
        /// <param name="wanted">What <see cref="Wanted"/> returned.</param>
        /// <param name="pickId">SAIN's pick's profile id, or null when SAIN picked nothing.</param>
        /// <param name="knowsWanted">SAIN counts the wanted enemy as known, with a last known position, for this bot.</param>
        /// <param name="wantedToPlayer">Metres from the player to the wanted enemy's last known position.</param>
        /// <param name="radius">The bot's fight radius (m); infinity for none.</param>
        /// <param name="keepPick">What <see cref="KeepSainPick"/> returned for SAIN's pick.</param>
        /// <param name="settings">Tunables.</param>
        public static bool ShouldOverride(string wanted, string pickId, bool knowsWanted, float wantedToPlayer, float radius, bool keepPick, FocusSettings settings)
        {
            if (string.IsNullOrEmpty(wanted) || wanted == pickId || !knowsWanted)
            {
                return false;
            }
            if (pickId != null && keepPick)
            {
                return false;
            }
            return wantedToPlayer <= radius + settings.RadiusMargin;
        }
    }

    /// <summary>
    /// When each enemy last attacked one squad: shot at the player (a hit or a near miss), hit a carry bot, and hit which bot.
    /// Fork v18's HostileSet remembers only that an enemy attacked, once; the target choice needs when, and since the fork v20
    /// addendum (I2) the Reactive gate asks when any enemy last hit the player or shot near them. Filled through
    /// TeamModes.MarkHostile in every stance. Cleared with the squad's entry at raid end. Main thread only.
    /// </summary>
    public sealed class AttackLog
    {
        private readonly Dictionary<string, float> _shotAtYou = new();
        private readonly Dictionary<string, float> _hitBot = new();
        private readonly Dictionary<string, float> _hitBotByVictim = new();
        private float _lastHitYou = float.NegativeInfinity;
        private float _lastNearYou = float.NegativeInfinity;

        /// <summary>Records one attack. A bullet near a bot is not a hit and is not recorded.</summary>
        /// <param name="enemyId">The attacker's profile id; null or empty records nothing.</param>
        /// <param name="cause">What it did.</param>
        /// <param name="victimBotId">The carry bot it hit, for HitBot; may be null.</param>
        /// <param name="now">Game time in seconds.</param>
        public void Record(string enemyId, HostileCause cause, string victimBotId, float now)
        {
            if (string.IsNullOrEmpty(enemyId))
            {
                return;
            }
            switch (cause)
            {
                case HostileCause.HitPlayer:
                case HostileCause.ShotNearPlayer:
                    _shotAtYou[enemyId] = now;
                    if (cause == HostileCause.HitPlayer)
                    {
                        _lastHitYou = now;
                    }
                    else
                    {
                        _lastNearYou = now;
                    }
                    break;
                case HostileCause.HitBot:
                    _hitBot[enemyId] = now;
                    if (!string.IsNullOrEmpty(victimBotId))
                    {
                        _hitBotByVictim[victimBotId + "|" + enemyId] = now;
                    }
                    break;
            }
        }

        /// <summary>
        /// Fork v20 (PLAN-BUILD-20.md addendum I2): whether, within the last <paramref name="window"/> seconds (exactly at it
        /// counts), any enemy hit the player, and whether any enemy's bullet passed near them. A near miss is recorded only when its
        /// shooter aimed at the squad (C2Sain/NearMissWatch.cs). TeamModes asks for the Reactive gate: MCS's own record of the
        /// player's attacker is set by hits only, so before the addendum a near miss never released the squad.
        /// </summary>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="window">Seconds that count as just now.</param>
        /// <param name="hit">Some enemy hit the player within the window.</param>
        /// <param name="nearMiss">Some enemy's bullet passed near the player within the window.</param>
        public void ShotAtYouWithin(float now, float window, out bool hit, out bool nearMiss)
        {
            hit = now - _lastHitYou <= window;
            nearMiss = now - _lastNearYou <= window;
        }

        /// <summary>Seconds since this enemy hit the player or shot near them; infinity when it never did.</summary>
        public float SinceShotAtYou(string enemyId, float now)
        {
            return Since(_shotAtYou, enemyId, now);
        }

        /// <summary>Seconds since this enemy hit any carry bot; infinity when it never did.</summary>
        public float SinceHitBot(string enemyId, float now)
        {
            return Since(_hitBot, enemyId, now);
        }

        /// <summary>Seconds since this enemy hit this carry bot; infinity when it never did.</summary>
        public float SinceHitThisBot(string botId, string enemyId, float now)
        {
            return botId == null || enemyId == null ? float.PositiveInfinity : Since(_hitBotByVictim, botId + "|" + enemyId, now);
        }

        /// <summary>Forgets every attack.</summary>
        public void Clear()
        {
            _shotAtYou.Clear();
            _hitBot.Clear();
            _hitBotByVictim.Clear();
            _lastHitYou = float.NegativeInfinity;
            _lastNearYou = float.NegativeInfinity;
        }

        /// <summary>Seconds since the time recorded under a key, or infinity.</summary>
        private static float Since(Dictionary<string, float> times, string key, float now)
        {
            return key != null && times.TryGetValue(key, out var at) ? now - at : float.PositiveInfinity;
        }
    }

    /// <summary>The guard plan's rule for facing the target (the plan's D).</summary>
    public static class FacingRules
    {
        /// <summary>
        /// Whether a guard plan faces the squad's target: only while the squad fights, with a target, and with no contact report of
        /// the player's newer than ReportWindow (that report keeps the plan's attention).
        /// </summary>
        /// <param name="inCombat">The squad's mode is Combat.</param>
        /// <param name="hasTarget">The squad has a target.</param>
        /// <param name="hasPlayerReport">The player has made a contact report (a heard sound is not one).</param>
        /// <param name="reportAge">Seconds since it.</param>
        /// <param name="settings">Tunables.</param>
        public static bool FaceTarget(bool inCombat, bool hasTarget, bool hasPlayerReport, float reportAge, FocusSettings settings)
        {
            return inCombat && hasTarget && !(hasPlayerReport && reportAge <= settings.ReportWindow);
        }
    }

    /// <summary>
    /// Where a guard plan faces the target, with a version number that changes only when the target changes or moves more than
    /// FacingMove from that place, so the plan is not remade every time the target takes a step. Main thread only.
    /// </summary>
    public sealed class FacingTracker
    {
        private string _target;

        /// <summary>Grows by one each time the facing place changes; 0 before the first.</summary>
        public int Version { get; private set; }

        /// <summary>The place the current version faces.</summary>
        public V3 Anchor { get; private set; }

        /// <summary>Updates the facing place and returns its version.</summary>
        /// <param name="targetId">The target's profile id.</param>
        /// <param name="position">Its last known position.</param>
        /// <param name="move">Metres it may move from <see cref="Anchor"/> before the plan faces the new place.</param>
        public int Update(string targetId, V3 position, float move)
        {
            if (Version == 0 || targetId != _target || V3.Distance(position, Anchor) > move)
            {
                _target = targetId;
                Anchor = position;
                Version++;
            }
            return Version;
        }
    }
}
