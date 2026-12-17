// AreaOrders.cs -- fork v22: the command side of the held areas: where a Go To resolves (the floor under the point aimed at,
// Core/GoToResolve.cs, answered here with Unity's physics and navmesh), the Go To and Hold Position orders that put a bot into an
// area, a Go To's own spot with held areas off, and the watch around every command that takes a bot out of its area.
//
// Callers: CommandMgr's Go To menu entries (AimGoTo, the resolver), its GoToPointCommandAction (TryResolveGoTo, HoldAt, SpotNear) and
// HoldPositionCommandAction (HoldHere); CommandUtils.Execute around every handler (Before, After). State: the last aim and the last
// resolution, so the bots of one order share one point (module statics, written here only). Writes the bots' MCS intents and targets
// and, through TeamModes, their area; says voice lines. Main thread only.
//
// With "Diagnostics: diagnostic log" on it writes to the BepInEx log the "go to:" lines (words in Core/GoToResolve.cs) and "area: hold
// position refused: <why>" (Core/AreaHold.cs). Reads and writes no files.

using System;
using Comfort.Common;
using EFT;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Datas;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Models;
using MiyakoCarryService.Client.Utils;
using UnityEngine;
using UnityEngine.AI;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>What a bot held before a command ran, for <see cref="AreaOrders.After"/>.</summary>
    internal struct CommandWatch
    {
        public BotOwner Bot;
        public McsBotPlayerData Data;
        public AreaBefore Before;
        public int Resets;
    }

    /// <summary>The held areas' orders and the Go To's floor; see the file header. Main thread only.</summary>
    internal static class AreaOrders
    {
        /// <summary>Seconds a menu aim (its surface and eye) is used for the point it hit; a resolver runs just before its handlers.</summary>
        private const float AIM_MEMORY = 2f;

        /// <summary>The eye height (m) a command without a menu aim (another mod, a Fika host) is seen from.</summary>
        private const float EYE_HEIGHT = 1.6f;

        /// <summary>The surface a Go To menu aim hit, and where it was seen from.</summary>
        private sealed class Aim
        {
            public float At;
            public Vector3 Hit;
            public Vector3 Normal;
            public Vector3 Origin;
            public string Collider;
        }

        /// <summary>One order's resolved point: for which player, aimed where, when; Found false for a refused order.</summary>
        private sealed class Resolution
        {
            public string LeadId;
            public Vector3 Hit;
            public float At;
            public bool Found;
            public Vector3 Point;
        }

        /// <summary>The resolver's casts and samples in the game (GoToResolve's IGoToProbe).</summary>
        private sealed class UnityProbe : IGoToProbe
        {
            /// <summary>
            /// Casts a ray straight down from a point against the game's high-poly and terrain colliders. Returns whether it hit within
            /// the distance; the hit point is the floor. Reads physics only.
            /// </summary>
            /// <param name="from">Where the ray starts.</param>
            /// <param name="distance">How far down the ray goes, in metres.</param>
            /// <param name="floor">The point it hit, or the default when nothing was hit.</param>
            public bool TryDown(V3 from, float distance, out V3 floor)
            {
                if (Physics.Raycast(ToUnity(from), Vector3.down, out var hit, distance, LayersMaskController.HighPolyWithTerrainMask))
                {
                    floor = ToCore(hit.point);
                    return true;
                }
                floor = default;
                return false;
            }

            /// <summary>
            /// Finds the nearest point of the navmesh within a radius of a point. Returns whether there is one. Reads the navmesh only.
            /// </summary>
            /// <param name="at">The point to search around.</param>
            /// <param name="radius">How far from it a navmesh point may lie, in metres.</param>
            /// <param name="point">The navmesh point, or the default when none is near.</param>
            public bool TrySample(V3 at, float radius, out V3 point)
            {
                if (NavMesh.SamplePosition(ToUnity(at), out var hit, radius, NavMesh.AllAreas))
                {
                    point = ToCore(hit.position);
                    return true;
                }
                point = default;
                return false;
            }
        }

        private static readonly GoToResolveSettings _resolve = new();
        private static readonly UnityProbe _probe = new();
        private static Aim _aim;
        private static Resolution _resolution;

        /// <summary>Time.time of the last logged fault of a command watch or an order.</summary>
        private static float _nextFaultLog;

        /// <summary>The "Orders: Go To and Hold Position hold an area" setting; on before the settings are bound.</summary>
        public static bool Enabled => ForkConfig.AreaHold?.Value != false;

        /// <summary>
        /// A Go To menu entry's resolver: casts the player's crosshair ray as MCS always has (no distance limit) and keeps the
        /// surface it hit for the order's resolution. Null (the order is not sent) when the ray hits nothing.
        /// </summary>
        /// <param name="shouldCheckExclude">True for a team order, which excluded bots skip.</param>
        public static McsCommandContext AimGoTo(bool shouldCheckExclude)
        {
            var player = Singleton<GameWorld>.Instance.MainPlayer;
            var ray = player.InteractionRay;
            if (!Physics.Raycast(ray, out var hit, float.MaxValue, LayersMaskController.HighPolyWithTerrainMask))
            {
                return null;
            }
            _aim = new Aim
            {
                At = Time.time, Hit = hit.point, Normal = hit.normal, Origin = ray.origin,
                Collider = hit.collider != null ? hit.collider.name : null,
            };
            return new McsCommandContext { Position = hit.point, ShouldCheckExclude = shouldCheckExclude };
        }

        /// <summary>
        /// The point a Go To sends this bot's squad to: the floor under the aimed point (resolved once per order, with a complete
        /// walkable path from the player; the "go to:" line says which, with the diagnostic log on). When there is none the bot says
        /// "Can't get there." and the order does nothing for it.
        /// </summary>
        /// <param name="ctx">The command; its Position is the aimed point.</param>
        /// <param name="botOwner">The carry bot.</param>
        /// <param name="point">The resolved point, on the navmesh.</param>
        /// <returns>True when the order goes ahead.</returns>
        public static bool TryResolveGoTo(McsCommandContext ctx, BotOwner botOwner, out Vector3 point)
        {
            point = default;
            var data = botOwner.GetMcsBotPlayerData();
            var lead = data?.LeadPlayer ?? ctx.McsLeadPlayer;
            if (lead == null || !ctx.Position.HasValue)
            {
                return false;
            }
            var hit = ctx.Position.Value;
            var found = _resolution;
            if (found == null || found.LeadId != lead.ProfileId || (found.Hit - hit).sqrMagnitude > 0.0001f
                || Time.time - found.At > TeamModes.AreaSettings.OrderWindow)
            {
                found = _resolution = Resolve(lead, hit);
            }
            if (!found.Found)
            {
                Refuse(botOwner);
                return false;
            }
            point = found.Point;
            return true;
        }

        /// <summary>
        /// A Go To with held areas on: the bot is sent to hold the area at the resolved point (a team order's bots share one), facing
        /// from the player to it. It says "Going" and, like Hold Position, keeps MCS's ShouldHoldPosition intent while it holds.
        /// </summary>
        /// <param name="ctx">The command.</param>
        /// <param name="botOwner">The carry bot.</param>
        /// <param name="point">The resolved point.</param>
        public static void HoldAt(McsCommandContext ctx, BotOwner botOwner, Vector3 point)
        {
            var data = botOwner.GetMcsBotPlayerData();
            if (data?.McsAILeadPlayer == null || data.LeadPlayer == null)
            {
                return;
            }
            botOwner.TalkMsg(new McsMsg
            {
                PhraseTrigger = EPhraseTrigger.Going,
                Keys = botOwner.Memory.HaveEnemy ? [Locales.ONFIGHT] : null
            });
            Order(ctx, botOwner, data, AreaOrigin.GoTo, point);
        }

        /// <summary>
        /// A Hold Position with held areas on: a team order holds an area where the player stands, a member order one where the bot
        /// stands (snapped to the walkable ground), facing as the player or the bot looked. Refused, with "Can't get there.", when
        /// there is no walkable ground there or no complete path from the player to it; the bot then goes on as before.
        /// </summary>
        /// <param name="ctx">The command; ShouldCheckExclude marks a team order.</param>
        /// <param name="botOwner">The carry bot.</param>
        public static void HoldHere(McsCommandContext ctx, BotOwner botOwner)
        {
            var data = botOwner.GetMcsBotPlayerData();
            var player = data?.LeadPlayer;
            if (data?.McsAILeadPlayer == null || player == null)
            {
                return;
            }
            var source = ToUnity(AreaRules.HoldAnchor(ctx.ShouldCheckExclude, ToCore(player.Position), ToCore(botOwner.Position)));
            string why = null;
            if (!C2Nav.TryNearestWalkable(source, out var anchor))
            {
                why = AreaRules.NO_GROUND;
            }
            else if (!PathFromPlayer(player, anchor))
            {
                why = AreaRules.NO_PATH_FROM_YOU;
            }
            if (why != null)
            {
                Log(AreaRules.HoldRefusedText(why));
                Refuse(botOwner);
                return;
            }
            botOwner.TalkMsg(new McsMsg
            {
                PhraseTrigger = EPhraseTrigger.HoldPosition
            });
            Order(ctx, botOwner, data, AreaOrigin.HoldPosition, anchor);
        }

        /// <summary>
        /// Fork v22 (the plan's B3): a Go To's own spot for one bot with held areas off, as MCS picked it (a random 1-4 m offset on X
        /// and Z, snapped within 3 m, then 2 m toward the bot along the walkable ground), but only on the resolved point's floor
        /// (GoToResolve.SameFloor): a snap or a step to another height gives the resolved point itself instead (build 21.1 took any
        /// height when its 2 m band failed).
        /// </summary>
        /// <param name="point">The resolved point.</param>
        /// <param name="botOwner">The carry bot.</param>
        public static Vector3 SpotNear(Vector3 point, BotOwner botOwner)
        {
            var offset = new Vector3(MyExtensions.Random(1f, 4f) * MyExtensions.RandomSing(), 0f, MyExtensions.Random(1f, 4f) * MyExtensions.RandomSing());
            var wanted = point + offset;
            var spot = point;
            if (Tools.BetterDestination(3f, wanted, out var better) && SameFloor(better, point))
            {
                spot = better;
            }
            else if (NavMesh.SamplePosition(wanted, out var near, 3f, NavMesh.AllAreas) && SameFloor(near.position, point))
            {
                spot = near.position;
            }
            var toBot = botOwner.Position - spot;
            toBot.y = 0f;
            toBot = toBot.normalized * 2f;
            var moved = NavMesh.Raycast(spot, toBot + spot, out var edge, NavMesh.AllAreas) ? edge.position : toBot + spot;
            return SameFloor(moved, point) ? moved : spot;
        }

        /// <summary>What the command's bot holds before the handler runs (CommandUtils.Execute). Never throws.</summary>
        public static CommandWatch Before(McsCommandContext ctx)
        {
            try
            {
                var botOwner = ctx?.McsBotPlayer?.AIData?.BotOwner;
                var data = botOwner?.GetMcsBotPlayerData();
                if (data?.McsAILeadPlayer == null)
                {
                    return default;
                }
                return new CommandWatch
                {
                    Bot = botOwner, Data = data, Before = TeamModes.BeforeCommand(data.McsAILeadPlayer, botOwner.ProfileId),
                    Resets = data.IntentResets,
                };
            }
            catch (Exception e)
            {
                Fault("watching a command's bot", e);
                return default;
            }
        }

        /// <summary>
        /// After the handler: a bot whose intents the command cleared leaves the area it held, with the command as the reason, unless
        /// the command put it into an area. Never throws.
        /// </summary>
        public static void After(McsCommandContext ctx, CommandWatch watch)
        {
            if (watch.Data == null)
            {
                return;
            }
            try
            {
                TeamModes.AfterCommand(watch.Data.McsAILeadPlayer, watch.Bot, watch.Data, watch.Before, watch.Data.IntentResets != watch.Resets,
                    ctx.CommandType);
            }
            catch (Exception e)
            {
                Fault("taking a commanded bot out of its area", e);
            }
        }

        /// <summary>
        /// Gives a bot an area order: drops a stationary weapon, clears its tasks as MCS's Go To and Hold Position do, keeping Follow
        /// Me and formation, sets ShouldHoldPosition, and joins it to the order's area (TeamModes.JoinArea).
        /// </summary>
        private static void Order(McsCommandContext ctx, BotOwner botOwner, McsBotPlayerData data, AreaOrigin origin, Vector3 anchor)
        {
            var player = data.LeadPlayer;
            var team = ctx.ShouldCheckExclude;
            var look = player.LookDirection;
            var botLook = botOwner.LookDirection;
            var order = new AreaOrder
            {
                Origin = origin,
                Team = team,
                Anchor = ToCore(anchor),
                FacingYaw = AreaRules.FacingYaw(origin, team, ToCore(player.Position), GuardFormation.YawOf(look.x, look.z),
                    GuardFormation.YawOf(botLook.x, botLook.z), ToCore(anchor)),
                AimedAt = origin == AreaOrigin.GoTo && ctx.Position.HasValue ? ToCore(ctx.Position.Value) : default,
                HasAimedAt = origin == AreaOrigin.GoTo,
            };
            botOwner.WeaponManager?.Stationary?.DropCurWeapon(false, true);
            data.SetIntent([Intents.ShouldFollowMe, Intents.ShouldKeepFormation], Intents.ShouldHoldPosition);
            data.MoveResetRequested = true;
            data.IsLooting = false;
            data.TargetPos = null;
            data.ProxyTargetId = null;
            botOwner.Mover._lastTimePosChanged = Time.time;
            botOwner.StopMove();
            TeamModes.JoinArea(data.McsAILeadPlayer, botOwner, data, order);
        }

        /// <summary>
        /// One order's resolution: the floor under the aimed point (GoToResolve) with a complete walkable path from the player to it,
        /// and its "go to:" line.
        /// </summary>
        private static Resolution Resolve(Player lead, Vector3 hit)
        {
            var aim = AimFor(lead, hit);
            var surface = GoToResolve.Surface(ToCore(aim.Normal), _resolve);
            var spot = GoToResolve.Resolve(ToCore(hit), ToCore(aim.Normal), ToCore(aim.Origin), _probe, _resolve);
            var result = new Resolution { LeadId = lead.ProfileId, Hit = hit, At = Time.time };
            if (!spot.Found)
            {
                Log(GoToResolve.RefusedText(surface, aim.Collider, ToCore(hit), GoToResolve.NO_FLOOR));
                return result;
            }
            var point = ToUnity(spot.Point);
            if (!PathFromPlayer(lead, point))
            {
                Log(GoToResolve.RefusedText(surface, aim.Collider, ToCore(hit), AreaRules.NO_PATH_FROM_YOU));
                return result;
            }
            Log(GoToResolve.ResolvedText(surface, aim.Collider, ToCore(hit), spot));
            result.Found = true;
            result.Point = point;
            return result;
        }

        /// <summary>
        /// The surface under an aimed point: the menu's aim when it hit this point just now, else a cast from the player's eye height
        /// to it (another mod's dispatch, a Fika host); an unknown surface is judged as not a floor.
        /// </summary>
        private static Aim AimFor(Player lead, Vector3 hit)
        {
            if (_aim != null && (_aim.Hit - hit).sqrMagnitude <= 0.0001f && Time.time - _aim.At <= AIM_MEMORY)
            {
                return _aim;
            }
            var origin = lead.Position + Vector3.up * EYE_HEIGHT;
            var toHit = hit - origin;
            var aim = new Aim { At = Time.time, Hit = hit, Origin = origin };
            if (toHit.sqrMagnitude > 0.0001f && Physics.Raycast(origin, toHit.normalized, out var seen, toHit.magnitude + 0.5f,
                    LayersMaskController.HighPolyWithTerrainMask) && Vector3.Distance(seen.point, hit) <= 0.5f)
            {
                aim.Normal = seen.normal;
                aim.Collider = seen.collider != null ? seen.collider.name : null;
            }
            return aim;
        }

        /// <summary>A complete walkable path from the walkable ground nearest the player to a point (the plan's A8 and B1).</summary>
        private static bool PathFromPlayer(Player player, Vector3 point)
        {
            return C2Nav.TryNearestWalkable(player.Position, out var start) && C2Nav.TryCompletePath(start, point, out _);
        }

        /// <summary>Has the bot refuse an order it cannot carry out.</summary>
        private static void Refuse(BotOwner botOwner)
        {
            botOwner.TalkMsg(new McsMsg { PhraseTrigger = EPhraseTrigger.Negative, Keys = ["McsFork/CantGetThere"] });
        }

        private static bool SameFloor(Vector3 spot, Vector3 point) => GoToResolve.SameFloor(ToCore(spot), ToCore(point), _resolve);

        private static Vector3 ToUnity(V3 v) => new(v.X, v.Y, v.Z);

        private static V3 ToCore(Vector3 v) => new(v.x, v.y, v.z);

        /// <summary>Writes one line to the BepInEx log with the diagnostic log on.</summary>
        private static void Log(string text)
        {
            if (ForkConfig.DebugLog?.Value == true)
            {
                McsLogger.LogInfo($"[{ForkLog.Tag}] {text}");
            }
        }

        /// <summary>Logs a fault at most every 30 s.</summary>
        private static void Fault(string what, Exception e)
        {
            if (Time.time >= _nextFaultLog)
            {
                _nextFaultLog = Time.time + 30f;
                McsLogger.LogError($"[{ForkLog.Tag}] {what} (AreaHold) failed: {e}");
            }
        }
    }
}
