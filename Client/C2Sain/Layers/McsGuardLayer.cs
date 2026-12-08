// McsGuardLayer.cs -- the fork's priority-19 floor layer for carry bots.
//
// Registered by BrainMgr.InitCustomLayerMaps and injected per bot like MCS's own
// layer. It is always active for carry bots, so it runs whenever nothing above
// it is: the C2 layer has stepped aside (C2Gate) and SAIN has no decision. That
// happens while guarding (player standing still), in combat when this bot has
// nothing to shoot, after a chase is cut (it walks the bot back), and during an
// Aggressive bot's flank leg (EngageTactics vetoes SAIN's decisions for the leg).
//
// Behaviour, in order:
//   - flank leg: go to the leg's point, sprinting while far from it;
//   - a held area (fork v22, a Go To or Hold Position; the C2 layer steps aside for it
//     outside combat): heal when hurt (outside combat); go to this bot's area spot
//     (TeamModes.GetAreaPost, planned around the area's anchor like a Defend spot), in
//     30 m hops when far, sprinting while the anchor is more than 15 m off, giving the
//     area up after five failed walk checks in a row; then watch from it, saying "On
//     position" the first time it gets there. With no spot, one near the anchor;
//   - Defend Me (the squad has a Defend zone, in combat or not): go to this bot's
//     Defend spot 3-5 m from the player, or (fork v21.1, indoors, for a bot sent
//     out) just outside a nearby way into the room (TeamModes.GetDefendPost),
//     watching outward on short shifts between spots, then watch from it;
//   - guard: go to this bot's post in the squad's guard plan (TeamModes.GetGuardPost,
//     planned by GuardPlanner: a protection detail around the player outdoors,
//     the approaches indoors, facing a contact report when there is one), then
//     watch from it. A bot counts as at its post or spot within 1.25 m, or once it
//     stalls within 3 m of it (Core/ArrivalWatch.cs, since fork v7);
//   - with no post or spot, fall back to a follow spot near the player (a held area's
//     bot: near its anchor, never the player, and since fork v23.1 watching the area's
//     facing for a Go To or a member Hold Position).
// Since fork v21, with "Guard: keep doorways clear" on, follow spots stay out of
// door zones, and a bot that DoorwayClear finds standing in a doorway walks back to
// its post (once per post) or gives it up for a follow spot until its plan offers
// another (Core/DoorClear.cs).
// Writes the bot's fork state (guard spot, watch direction and, since fork v24, the
// scan half-width the post's look scan sweeps, cover flag, post kind, pose and
// doorway part, hurry and look-outward flags, the area walk's failed checks) and,
// through TeamModes, drops a bot from an area it cannot reach. Reads and writes no
// files.

using System;
using System.Collections.Generic;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using MiyakoCarryService.Client.Api;
using MiyakoCarryService.Client.Bots.Brain.Layers;
using MiyakoCarryService.Client.Bots.Brain.Logics;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.C2Sain.Logics;
using MiyakoCarryService.Client.Datas;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Mgrs;
using MiyakoCarryService.Client.Models;
using MiyakoCarryService.Client.Utils;
using UnityEngine;
using UnityEngine.AI;

namespace MiyakoCarryService.Client.C2Sain.Layers
{
    /// <summary>Guard and flank-leg behaviour for carry bots when neither C2 nor SAIN is driving.</summary>
    public class McsGuardLayer : McsBaseLayer
    {
        /// <summary>Re-pick a fallback follow spot once the player has moved this far (m) from where it was picked.</summary>
        private const float RESPOT_PLAYER_MOVE = 4f;

        /// <summary>When a bot counts as at its spot: within 1.25 m, or stalled within 3 m (Core/ArrivalWatch.cs).</summary>
        private static readonly ArrivalSettings _arrival = new();

        /// <summary>Seconds between re-evaluations while moving or watching.</summary>
        private const float EVAL_INTERVAL = 0.5f;

        /// <summary>
        /// Under Defend Me, a bot this close (m) to its spot keeps watching outward as it walks there (a
        /// shift); farther away (coming in from elsewhere) it looks where it is going.
        /// </summary>
        private const float SHIFT_LOOK_DISTANCE = 8f;

        /// <summary>
        /// Fork v22: an area bot farther than this (m) from its spot walks toward the point this far along its path to it, re-aimed
        /// each decision, as MCS's Go To walked (UpdateCommonMoveTarget's 30 m).
        /// </summary>
        private const float AREA_HOP = 30f;

        /// <summary>Fork v22: a bot within this (m) of the navmesh counts as on it for the area walk check.</summary>
        private const float ON_MESH = 1.5f;

        private float _nextEval;

        /// <summary>Creates the layer; BigBrain calls this once per bot.</summary>
        public McsGuardLayer(BotOwner botOwner, int priority) : base(botOwner, priority)
        {
        }

        /// <summary>Adds the guard logics' end checks to MCS's action map.</summary>
        public override void InitActionMap()
        {
            base.InitActionMap();
            RegisterAction(typeof(GuardMoveLogic), EndGuardMove);
            RegisterAction(typeof(GuardWatchLogic), EndGuardWatch);
        }

        /// <summary>Always active for a carry bot with a living lead: this layer is the floor.</summary>
        public override bool IsActive()
        {
            return IsMcsBotPlayer && McsBotPlayerData?.LeadPlayer != null;
        }

        /// <summary>
        /// Chooses between a flank leg, walking to the guard spot and standing watch. Side effects: may
        /// pick a new guard spot and sets the bot's move target.
        /// </summary>
        public override Action GetNextAction()
        {
            try
            {
                var now = Time.time;
                _nextEval = now + EVAL_INTERVAL;

                var data = McsBotPlayerData;
                var lead = data?.LeadPlayer;
                if (data == null || lead == null)
                {
                    return new Action(typeof(HoldPositionLogic), "C2Sain:GuardNoLead");
                }

                var fork = data.Fork;
                var leadPos = lead.Position;
                fork.LeavingDoorway = false; // Fork v21: a follow's walk out of a doorway ends when this layer takes the bot

                if (fork.Engage.FlankActive)
                {
                    var point = new Vector3(fork.Engage.FlankPoint.X, fork.Engage.FlankPoint.Y, fork.Engage.FlankPoint.Z);
                    fork.MoveFast = Vector3.Distance(BotOwner.Position, point) > EngageTactics.FLANK_SPRINT_DISTANCE;
                    _currentMoveTarget = point;
                    ApplyMovePoint();
                    return new Action(typeof(GuardMoveLogic), "C2Sain:Flank");
                }

                // Fork v22: a bot holding a Go To or Hold Position area is steered around its anchor, never the player (A5 and A6).
                var area = fork.Area;
                var centre = area != null ? new Vector3(area.Anchor.X, area.Anchor.Y, area.Anchor.Z) : leadPos;
                // The C2 layer stands aside for an area bot outside combat too, so it heals here with MCS's heal logic, as a Defend Me
                // bot does under the C2 layer (SAIN makes no decision, and so heals nobody, without an enemy).
                if (area != null && TeamModes.Get(data.McsAILeadPlayer)?.Mode != TeamMode.Combat && C2Gate.NeedsHeal(BotOwner))
                {
                    RefreshStuckTimer();
                    return new Action(typeof(HealLogic), "C2Sain:AreaHeal");
                }

                var distanceToCentre = Vector3.Distance(BotOwner.Position, centre);
                fork.MoveFast = fork.Leash.Returning || distanceToCentre > 15f;

                var defending = area == null && TeamModes.IsDefending(data.McsAILeadPlayer);
                var post = area != null ? TeamModes.GetAreaPost(data.McsAILeadPlayer, BotOwner)
                    : defending ? TeamModes.GetDefendPost(data.McsAILeadPlayer, BotOwner) : TeamModes.GetGuardPost(data.McsAILeadPlayer, BotOwner);
                // Fork v21: a post given up after a stand in a doorway stays given up until the plan offers another.
                var doorRules = DoorwayClear.On;
                if (doorRules && post != null && post == fork.GivenUpPost)
                {
                    post = null;
                }
                var leaving = doorRules && fork.DoorStand.Take();
                if (leaving)
                {
                    post = LeaveDoorway(data, fork, post);
                }
                if (post != null)
                {
                    fork.HasGuardSpot = true;
                    fork.GuardSpot = post.Spot;
                    fork.GuardSpotForPlayer = centre;
                    fork.GuardOutward = post.Watch;
                    fork.GuardScanHalfWidth = post.ScanHalfWidth;
                    fork.GuardSpotCovered = post.Covered;
                    fork.GuardPostKind = post.Kind;
                    fork.GuardPose = post.Pose;
                    fork.GuardPostTag = post.Tag;
                }
                else if (leaving || fork.GuardPostKind != "follow" || !fork.HasGuardSpot || Vector3.Distance(fork.GuardSpotForPlayer, centre) > RESPOT_PLAYER_MOVE)
                {
                    PickFollowSpot(fork, centre);
                    if (leaving && fork.HasGuardSpot)
                    {
                        DoorwayClear.LogMovedOut(data, DoorMove.FollowSpot);
                    }
                }

                var toSpot = fork.HasGuardSpot ? Vector3.Distance(BotOwner.Position, fork.GuardSpot) : 0f;
                fork.LookOutwardWhileMoving = (defending || area != null) && post != null && toSpot <= SHIFT_LOOK_DISTANCE;
                if (fork.HasGuardSpot && !Arrived(fork, data))
                {
                    if (area != null)
                    {
                        return WalkToArea(data, fork, centre, fork.GuardSpot, now);
                    }
                    _currentMoveTarget = fork.GuardSpot;
                    ApplyMovePoint();
                    return new Action(typeof(GuardMoveLogic), fork.Leash.Returning ? "C2Sain:Return" : defending ? "C2Sain:ToDefendSpot" : "C2Sain:ToGuardSpot");
                }

                // Fork v22: "On position" the first time an area bot reaches its spot.
                if (area != null && fork.HasGuardSpot && area.NoteArrived(BotOwner.ProfileId))
                {
                    fork.AreaWalk.Reset();
                    BotOwner.TalkMsg(new McsMsg { PhraseTrigger = EPhraseTrigger.OnPosition });
                }

                if (!fork.HasGuardSpot && distanceToCentre > ForkConfig.FollowDistance.Value)
                {
                    if (area != null)
                    {
                        return WalkToArea(data, fork, centre, centre, now);
                    }
                    if (TryRefreshLeadTarget(leadPos, now))
                    {
                        ApplyMovePoint();
                        return new Action(typeof(GuardMoveLogic), "C2Sain:GuardFollow");
                    }
                }

                if (area != null)
                {
                    return new Action(typeof(GuardWatchLogic), fork.GuardSpotCovered ? "C2Sain:AreaFromCover" : "C2Sain:Area");
                }
                if (defending)
                {
                    return new Action(typeof(GuardWatchLogic), fork.GuardSpotCovered ? "C2Sain:DefendFromCover" : "C2Sain:Defend");
                }
                return new Action(typeof(GuardWatchLogic), fork.GuardSpotCovered ? "C2Sain:WatchFromCover" : "C2Sain:Watch");
            }
            catch (Exception e)
            {
                McsLogger.LogError(e);
                return new Action(typeof(HoldPositionLogic), "C2Sain:GuardException");
            }
        }

        /// <summary>
        /// Fork v22: an area bot's walk to <paramref name="spot"/> (its area spot, or the anchor when it has none): farther than
        /// AREA_HOP, toward the point that far along its path. Once a second its walk is checked (the plan's A8): after five checks in
        /// a row with no complete path to the spot or the anchor while it stands on the navmesh, it gives the area up
        /// (TeamModes.GiveUpArea) and holds until the C2 layer takes it back. Writes _currentMoveTarget, the bot's walk target and the
        /// walk's failed checks.
        /// </summary>
        /// <param name="data">The carry bot's MCS data.</param>
        /// <param name="fork">Its fork state.</param>
        /// <param name="anchor">The area's anchor.</param>
        /// <param name="spot">Where the bot walks to.</param>
        /// <param name="now">Time.time.</param>
        private Action WalkToArea(McsBotPlayerData data, BotForkState fork, Vector3 anchor, Vector3 spot, float now)
        {
            var from = BotOwner.Position;
            var far = Vector3.Distance(from, spot) > AREA_HOP;
            var due = fork.AreaWalk.Due(now);
            Vector3[] corners = null;
            var reaches = (far || due) && C2Nav.TryCompletePath(from, spot, out corners);
            if (due)
            {
                var onMesh = NavMesh.SamplePosition(from, out _, ON_MESH, NavMesh.AllAreas);
                var reachable = reaches || (onMesh && C2Nav.TryCompletePath(from, anchor, out _));
                if (fork.AreaWalk.Note(now, onMesh, reachable, TeamModes.AreaSettings))
                {
                    TeamModes.GiveUpArea(data.McsAILeadPlayer, BotOwner, data);
                    return new Action(typeof(HoldPositionLogic), "C2Sain:AreaGaveUp");
                }
            }
            _currentMoveTarget = far && reaches ? GetPointAlongPathAtDistance(corners, AREA_HOP) : spot;
            ApplyMovePoint();
            return new Action(typeof(GuardMoveLogic), "C2Sain:ToAreaSpot");
        }

        /// <summary>
        /// Whether the bot is at its guard or Defend spot: within 1.25 m, or stalled within 3 m of it
        /// (Core/ArrivalWatch.cs). Fork v3-v6 required the 1.25 m, so a bot that physically stopped
        /// short stayed in the walk step for good, looking where it last walked. Logs, with "Debug:
        /// diagnostic log" on, the first time a spot is reached by stalling.
        /// </summary>
        private bool Arrived(BotForkState fork, MiyakoCarryService.Client.Datas.McsBotPlayerData data)
        {
            var wasByStall = fork.Arrival.ArrivedByStall;
            var p = BotOwner.Position;
            var arrived = fork.Arrival.Update(Time.time, new V3(p.x, p.y, p.z), new V3(fork.GuardSpot.x, fork.GuardSpot.y, fork.GuardSpot.z), _arrival);
            if (fork.Arrival.ArrivedByStall && !wasByStall && ForkConfig.DebugLog?.Value == true)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] arrival: {ForkLog.BotName(data.Player)} stalled {fork.Arrival.Distance:0.0} m short of its {fork.GuardPostKind} spot; watching from there");
            }
            return arrived;
        }

        /// <summary>
        /// Fork v21: what a bot that has stood in a doorway does (DoorClearRules.Choose): walk back to its post, once per post, when
        /// the post still lies clear of the doorways (a long angle always does) and the bot is short of it; otherwise give the post up
        /// for a follow spot. Writes the bot's sent-back and given-up posts, restarts its arrival watch and logs a walk back.
        /// </summary>
        /// <param name="data">The carry bot's MCS data.</param>
        /// <param name="fork">Its fork state.</param>
        /// <param name="post">Its plan's post, or null.</param>
        /// <returns>The post to hold, or null for a follow spot.</returns>
        private GuardPost LeaveDoorway(MiyakoCarryService.Client.Datas.McsBotPlayerData data, BotForkState fork, GuardPost post)
        {
            var allowed = post != null && (post.Tag == PostTag.LongAngle
                || DoorZones.IndexAt(TeamModes.DoorsOf(data.McsAILeadPlayer), FollowWatch.ToV3(post.Spot)) < 0);
            var toPost = post != null ? Vector3.Distance(BotOwner.Position, post.Spot) : 0f;
            var move = DoorClearRules.Choose(post != null, allowed, toPost, _arrival.AtSpotMetres, post != null && fork.SentBackPost == post);
            if (move == DoorMove.WalkToPost)
            {
                fork.SentBackPost = post;
                fork.Arrival.Clear();
                DoorwayClear.LogMovedOut(data, move);
                return post;
            }
            if (post != null)
            {
                fork.GivenUpPost = post;
            }
            return null;
        }

        /// <summary>
        /// Fallback when the bot's plan has no post for it: a follow spot near the player (fork v22: near its area's anchor),
        /// watching away from them; since fork v21 outside the door zones. Since fork v23.1 a bot of a front-facing area
        /// (AreaRules.FacesFront) watches the area's facing instead, with or without a follow spot. Since fork v24 it scans the
        /// default arc there (no scan half-width). Writes the result to the fork state.
        /// </summary>
        private void PickFollowSpot(BotForkState fork, Vector3 leadPos)
        {
            fork.GuardPostKind = "follow";
            fork.GuardScanHalfWidth = 0f;
            fork.GuardSpotCovered = false;
            fork.GuardSpotForPlayer = leadPos;
            fork.GuardPose = DoorStack.WATCH_POSE;
            fork.GuardPostTag = PostTag.None;
            var area = fork.Area;
            var front = area != null && AreaRules.FacesFront(area.Origin, area.Team) ? GuardPlanner.Facing(area.FacingYaw) : (Vector3?)null;
            if (C2Nav.TryPickFollowSpot(leadPos, BotOwner.Position, out var followSpot, out _,
                TeamModes.DoorsAround(McsBotPlayerData?.McsAILeadPlayer, BotOwner)))
            {
                var away = followSpot - leadPos;
                away.y = 0f;
                fork.HasGuardSpot = true;
                fork.GuardSpot = followSpot;
                fork.GuardOutward = front ?? away;
                return;
            }
            fork.HasGuardSpot = false;
            if (front != null)
            {
                fork.GuardOutward = front.Value;
            }
        }

        /// <summary>Ends a guard move on arrival or at the next evaluation.</summary>
        private bool EndGuardMove()
        {
            return Time.time >= _nextEval || BotOwner.GoToSomePointData.IsCome();
        }

        /// <summary>Ends a watch at the next evaluation so a moving player or new threat is noticed.</summary>
        private bool EndGuardWatch()
        {
            return Time.time >= _nextEval;
        }
    }
}
