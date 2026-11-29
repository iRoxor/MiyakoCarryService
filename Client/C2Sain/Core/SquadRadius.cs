// SquadRadius.cs -- the fight radius (fork v19): what that radius, the Defend Me hold and (fork v20) a bot's wounds do to one SAIN
// decision.
//
// Callers: C2Sain/DecisionPolicy.cs calls SquadDecisionRules.Judge on every SAIN decision that reaches the shared stance rules (and
// IsWounded to keep the chase leash's timer off a wounded bot's chase), with one CoverVetoLatch per carry bot (held in
// C2Sain/BotForkState.cs). The radius itself is Core/Stance.cs StanceRules.FightRadius;
// C2Sain/C2Gate.cs uses it for the leash pull and C2Sain/SquadCombat.cs for the SAIN target hook. The Defend Me hold's own table is
// DefendHoldRules (Core/DefendHelp.cs). Unity-free so the logic harness (.for-claude-to-reference/harnesses/mcs_fork_logic) can
// drive it. Reads and writes no files.
//
// Why (PLAN-BUILD-19.md, the user's report of 2026-11-24): in a Factory night raid four Aggressive bots fought "3 different
// fights" and left the player; two walked 15 flank legs against about six enemy positions and stood 42 and 53 m away when the
// player died. Build 16, distance from the player at brain changes in combat (the v19 falsifiers compare against these):
// Customs and Interchange median 25 m, p75 45 m, p90 65 m, max 240 m, 50% over 25 m, 33% over 40 m (363 samples); Factory median
// 15 m, p75 21 m, p90 34 m, max 61 m, 16% over 25 m, 7% over 40 m (722 samples)
// (evidence/2026-11-24-build-16-customs-factory).

namespace MiyakoCarryService.Client.C2Sain.Core
{
    /// <summary>Tunables for <see cref="SquadDecisionRules"/>; the plugin uses the defaults.</summary>
    public sealed class SquadDecisionSettings
    {
        /// <summary>
        /// Fork v20: seconds after a held Defend Me bot last saw or heard its enemy during which it may stay frozen (SAIN's
        /// Freeze, which does not scan); after that it gets None and the Guard layer watches its sector (DefendHoldRules). The
        /// value is PLAN-BUILD-20.md's; not measured in game. Its falsifier: a frozen-view line of 8 s or more for a held Defend bot
        /// in SAIN's Freeze.
        /// </summary>
        public float DefendFreezeWindow = 4f;

        /// <summary>
        /// Seconds cover moves stay vetoed after SAIN's chosen cover point was found out of bounds. SAIN clears the cover point
        /// when its SeekCover action stops (SAIN 4.5.1: SeekCoverAction.Stop calls StopSeekingCover), so without this the veto
        /// would vanish on the next decision, SAIN would start the same SeekCover again, pick the same far point, and the bot would
        /// flicker between the two about ten times a second. Not measured in game.
        /// </summary>
        public float CoverLatchSeconds = 3f;
    }

    /// <summary>What to do with SAIN's combat decision under the radius and hold rules.</summary>
    public enum SoloOut
    {
        /// <summary>Leave it as it is.</summary>
        Keep,
        /// <summary>None: SAIN's layers stand down and the Guard layer walks the bot to its post or spot.</summary>
        ToNone,
        /// <summary>StandAndShoot (the enemy is visible).</summary>
        ToStand,
        /// <summary>Freeze: stay put and listen.</summary>
        ToFreeze,
        /// <summary>Fork v20: SeekCover, in place of a wounded bot's chase (SAIN still fires at a visible enemy and lets it heal).</summary>
        ToSeekCover,
    }

    /// <summary>What to do with SAIN's squad decision.</summary>
    public enum SquadOut
    {
        /// <summary>Leave it as it is.</summary>
        Keep,
        /// <summary>None.</summary>
        ToNone,
    }

    /// <summary>Why a decision was changed (None: it was not).</summary>
    public enum SquadRuleReason
    {
        /// <summary>Nothing was changed.</summary>
        None,
        /// <summary>A Defend Me bot holds its spot.</summary>
        DefendHold,
        /// <summary>A chase whose destination lies beyond the fight radius from the player.</summary>
        ChaseBeyondRadius,
        /// <summary>A cover move whose cover point lies beyond the fight radius from the player (or one of the last seconds' latch).</summary>
        CoverBeyondRadius,
        /// <summary>Fork v20: a chase by a bot below the wounded share of its health.</summary>
        Wounded,
        /// <summary>Fork v21: a SeekCover into a doorway another carry bot stands in or is moving to (or the latch of the last seconds').</summary>
        CoverDoorway,
    }

    /// <summary>One SAIN decision and the geometry the rules need; built by DecisionPolicy.</summary>
    public struct SquadDecisionInput
    {
        /// <summary>SAIN's combat decision, as the earlier rules left it.</summary>
        public HfSolo Solo;

        /// <summary>SAIN's squad decision, as the earlier rules left it.</summary>
        public HfSquad Squad;

        /// <summary>Whether the bot can see the decision's enemy.</summary>
        public bool Visible;

        /// <summary>The stance's fight radius from the player (m); infinity for none (Hyper-aggressive).</summary>
        public float Radius;

        /// <summary>Whether the enemy's last known position (where a chase would end) is known.</summary>
        public bool DestinationKnown;

        /// <summary>Metres from the player to the enemy's last known position.</summary>
        public float DestinationToPlayer;

        /// <summary>Whether SAIN's cover point can be read (only for SeekCover, once SAIN has chosen one).</summary>
        public bool CoverKnown;

        /// <summary>Metres from the player to that cover point.</summary>
        public float CoverToPlayer;

        /// <summary>Metres from the hold anchor (the bot's Defend spot, or a helper's support spot) to that cover point.</summary>
        public float CoverToAnchor;

        /// <summary>
        /// Fork v21: the cover point lies in a door zone that another carry bot stands in or is moving to (DoorZones.Holder);
        /// false with "Guard: keep doorways clear" off.
        /// </summary>
        public bool CoverDoorHeld;

        /// <summary>Whether the Defend Me hold applies to the bot (not a helper that has arrived, not in a group contact).</summary>
        public bool Held;

        /// <summary>Metres from the bot to the hold anchor.</summary>
        public float BotToAnchor;

        /// <summary>The Defend Me hold radius (m).</summary>
        public float HoldRadius;

        /// <summary>Fork v20: seconds since the decision's enemy was last seen or heard (infinity for never); read by the hold.</summary>
        public float SinceKnown;

        /// <summary>Fork v20: the bot's health as a share of its maximum (1 at full): current over maximum of all its body parts together.</summary>
        public float HealthShare;

        /// <summary>
        /// Fork v20: a bot whose health share is below this stops chasing; 0 turns the rule off. The "Combat: wounded bots stop
        /// chasing below" setting over 100.
        /// </summary>
        public float WoundedBelow;

        /// <summary>Fork v20: the bot's stance; Hyper-aggressive bots chase whatever their health.</summary>
        public CarryStance Stance;
    }

    /// <summary>The answer of <see cref="SquadDecisionRules.Judge"/>.</summary>
    public readonly struct SquadDecisionResult
    {
        /// <summary>What to do with the combat decision.</summary>
        public readonly SoloOut Solo;

        /// <summary>What to do with the squad decision.</summary>
        public readonly SquadOut Squad;

        /// <summary>Why, when either changes; the last rule that changed something.</summary>
        public readonly SquadRuleReason Reason;

        /// <summary>Creates an answer.</summary>
        public SquadDecisionResult(SoloOut solo, SquadOut squad, SquadRuleReason reason)
        {
            Solo = solo;
            Squad = squad;
            Reason = reason;
        }
    }

    /// <summary>The geometry tests of the fight radius and the decision groups they apply to. Pure functions.</summary>
    public static class RadiusRules
    {
        /// <summary>
        /// True when a distance from the player lies beyond a finite radius above 0. A distance equal to the radius is inside it;
        /// an infinite or non-positive radius means no limit.
        /// </summary>
        /// <param name="distance">Metres from the player.</param>
        /// <param name="radius">The radius (m).</param>
        public static bool Beyond(float distance, float radius)
        {
            return radius > 0f && !float.IsPositiveInfinity(radius) && distance > radius;
        }

        /// <summary>True for the combat decisions that move a bot toward its enemy: RushEnemy, Search, MoveToEngage and CreepOnEnemy.</summary>
        public static bool IsSoloChase(HfSolo solo)
        {
            return solo is HfSolo.RushEnemy or HfSolo.Search or HfSolo.MoveToEngage or HfSolo.CreepOnEnemy;
        }

        /// <summary>True for the squad decisions that move a bot toward an enemy: GroupSearch, Help, PushSuppressedEnemy, Surround and Search.</summary>
        public static bool IsSquadChase(HfSquad squad)
        {
            return squad is HfSquad.GroupSearch or HfSquad.Help or HfSquad.PushSuppressedEnemy or HfSquad.Surround or HfSquad.Search;
        }

        /// <summary>True for the combat decisions that move a bot to a cover point SAIN chooses: SeekCover and ShiftCover.</summary>
        public static bool IsCoverMove(HfSolo solo)
        {
            return solo is HfSolo.SeekCover or HfSolo.ShiftCover;
        }
    }

    /// <summary>
    /// Keeps cover moves vetoed for a few seconds after one was found to lead out of bounds (see
    /// <see cref="SquadDecisionSettings.CoverLatchSeconds"/>). One per carry bot, held in BotForkState. Main thread only.
    /// </summary>
    public sealed class CoverVetoLatch
    {
        private float _until = float.NegativeInfinity;

        /// <summary>
        /// Records what this decision saw and says whether a cover move is vetoed now: because its point is out of bounds, or because
        /// one was within the last <paramref name="holdSeconds"/>.
        /// </summary>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="outOfBounds">This decision's cover point lies beyond a limit.</param>
        /// <param name="holdSeconds">Seconds the veto lasts after the last out-of-bounds sighting.</param>
        public bool Check(float now, bool outOfBounds, float holdSeconds)
        {
            if (outOfBounds)
            {
                _until = now + holdSeconds;
            }
            return outOfBounds || now < _until;
        }

        /// <summary>Forgets the latch.</summary>
        public void Reset()
        {
            _until = float.NegativeInfinity;
        }
    }

    /// <summary>
    /// The shared v19 rules for one decision, in this order: the Defend Me hold (DefendHoldRules), then (fork v20) a wounded bot's
    /// chase, then a chase whose destination lies beyond the fight radius, then a cover move whose cover point lies beyond it, then
    /// (fork v21) a SeekCover into a doorway another carry bot holds. A wounded bot's combat chase becomes SeekCover and its squad
    /// chase None (IsWounded); that SeekCover is judged as any cover move, so cover beyond the radius or in a held doorway still
    /// becomes None. A chase beyond the radius is replaced by StandAndShoot when the enemy is visible and by None otherwise; a cover
    /// move beyond the radius, or into a held doorway, becomes None (the plan's B3 and build 21's F), so the Guard layer's combat
    /// post near the player takes the bot. ShiftCover's point is picked by SAIN after the decision, so the doorway rule cannot see
    /// it (build 20's line-of-fire test and the bots passing through each other cover that case).
    /// </summary>
    public static class SquadDecisionRules
    {
        /// <summary>Fork v21: the overlay and "brain:" line's reason for a cover move refused because a doorway is held.</summary>
        public const string DOORWAY_REASON = "cover in a doorway another bot holds";

        /// <summary>
        /// Fork v20: whether a bot is too hurt to chase, or (addendum I5) to flank: the rule is on, its health share is below the
        /// threshold (exactly at it is not below), and its stance retreats when wounded (every stance but Hyper-aggressive). The
        /// user's build 19 raid: 冉星 went to SAIN's Search with 109 of 440 health at 04:49 and died at 04:51 (PLAN-BUILD-20.md,
        /// evidence 6).
        /// </summary>
        /// <param name="healthShare">The bot's health as a share of its maximum.</param>
        /// <param name="woundedBelow">The threshold share; 0 turns the rule off.</param>
        /// <param name="stance">The bot's stance.</param>
        public static bool IsWounded(float healthShare, float woundedBelow, CarryStance stance)
        {
            return woundedBelow > 0f && healthShare < woundedBelow && StanceRules.RetreatsWhenWounded(stance);
        }

        /// <summary>The overlay and "brain:" line's reason for a wounded bot's replaced chase, such as "wounded (24%)", rounded down.</summary>
        /// <param name="healthShare">The bot's health as a share of its maximum.</param>
        public static string WoundedText(float healthShare)
        {
            var percent = (int)System.Math.Floor(healthShare * 100f);
            return "wounded (" + percent.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%)";
        }

        /// <summary>Applies the rules to one decision.</summary>
        /// <param name="now">Game time in seconds.</param>
        /// <param name="input">The decision and the geometry.</param>
        /// <param name="latch">The bot's cover latch; read and written for cover moves only. Null: no latch.</param>
        /// <param name="settings">Tunables; read on every call.</param>
        /// <param name="doorLatch">Fork v21: the bot's doorway cover latch, separate from <paramref name="latch"/> so a held doorway
        /// never reads as cover beyond the radius or the hold; read and written for SeekCover only. Null: the doorway rule is off.</param>
        public static SquadDecisionResult Judge(float now, SquadDecisionInput input, CoverVetoLatch latch, SquadDecisionSettings settings,
            CoverVetoLatch doorLatch = null)
        {
            var solo = SoloOut.Keep;
            var squad = SquadOut.Keep;
            var reason = SquadRuleReason.None;

            var cover = RadiusRules.IsCoverMove(input.Solo);
            var outsideRadius = cover && input.CoverKnown && RadiusRules.Beyond(input.CoverToPlayer, input.Radius);
            var outsideHold = cover && input.Held && input.CoverKnown && input.CoverToAnchor > input.HoldRadius;
            var latched = cover && latch != null && latch.Check(now, outsideRadius || outsideHold, settings.CoverLatchSeconds);

            if (input.Held)
            {
                bool? coverBeyond = latched ? true : input.CoverKnown ? input.CoverToAnchor > input.HoldRadius : (bool?)null;
                var hold = DefendHoldRules.Judge(input.Solo, input.Squad, input.BotToAnchor, coverBeyond, input.HoldRadius, input.SinceKnown,
                    settings.DefendFreezeWindow);
                if (hold.Move != HoldMove.Keep)
                {
                    solo = input.Visible ? SoloOut.ToStand : hold.Move == HoldMove.StandOrFreeze ? SoloOut.ToFreeze : SoloOut.ToNone;
                    reason = SquadRuleReason.DefendHold;
                }
                if (hold.DropSquad)
                {
                    squad = SquadOut.ToNone;
                    reason = SquadRuleReason.DefendHold;
                }
            }

            if (IsWounded(input.HealthShare, input.WoundedBelow, input.Stance))
            {
                if (solo == SoloOut.Keep && RadiusRules.IsSoloChase(input.Solo))
                {
                    solo = SoloOut.ToSeekCover;
                    reason = SquadRuleReason.Wounded;
                    // The SeekCover that replaces the chase is judged by its cover point (when SAIN has chosen one) like any other.
                    outsideRadius = input.CoverKnown && RadiusRules.Beyond(input.CoverToPlayer, input.Radius);
                    latched = latch != null && latch.Check(now, outsideRadius, settings.CoverLatchSeconds);
                }
                if (squad == SquadOut.Keep && RadiusRules.IsSquadChase(input.Squad))
                {
                    squad = SquadOut.ToNone;
                    reason = SquadRuleReason.Wounded;
                }
            }

            var destinationBeyond = input.DestinationKnown && RadiusRules.Beyond(input.DestinationToPlayer, input.Radius);
            if (destinationBeyond && solo == SoloOut.Keep && RadiusRules.IsSoloChase(input.Solo))
            {
                solo = input.Visible ? SoloOut.ToStand : SoloOut.ToNone;
                reason = SquadRuleReason.ChaseBeyondRadius;
            }
            if (destinationBeyond && squad == SquadOut.Keep && RadiusRules.IsSquadChase(input.Squad))
            {
                squad = SquadOut.ToNone;
                reason = SquadRuleReason.ChaseBeyondRadius;
            }

            if (solo == SoloOut.Keep && cover && (outsideRadius || latched))
            {
                solo = SoloOut.ToNone;
                reason = SquadRuleReason.CoverBeyondRadius;
            }
            if (solo == SoloOut.ToSeekCover && (outsideRadius || latched))
            {
                solo = SoloOut.ToNone;
                reason = SquadRuleReason.CoverBeyondRadius;
            }

            // Fork v21: a SeekCover, SAIN's own or a wounded bot's, into a doorway another carry bot holds.
            var seeks = (solo == SoloOut.Keep && input.Solo == HfSolo.SeekCover) || solo == SoloOut.ToSeekCover;
            if (seeks && doorLatch != null && doorLatch.Check(now, input.CoverKnown && input.CoverDoorHeld, settings.CoverLatchSeconds))
            {
                solo = SoloOut.ToNone;
                reason = SquadRuleReason.CoverDoorway;
            }
            return new SquadDecisionResult(solo, squad, reason);
        }
    }
}
