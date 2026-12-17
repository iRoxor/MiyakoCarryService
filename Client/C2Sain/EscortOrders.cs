// EscortOrders.cs -- fork v23: the command side of an escort's destination. Core/EscortTarget.cs holds the rules; this file answers
// their casts, navmesh samples and path queries with Unity's physics and navmesh, runs them at the order and during the walk, and
// writes the "escort:" lines.
//
// Callers: CommandMgr (the escort menus' NameEntry; EscortToWorldPosCommandAction's TryResolve, which makes the destination walkable
// once, at the order, and refuses the order when there is none); McsBaseLayer (CanGetPathToRun's TryWalkFallback before it counts a
// failed path, its give-up branch's TryReResolve and LogGaveUp, and EndEscortToPointByWay's BtrArrivalTarget and LogArrived).
// State: the per-bot order in BotForkState.Escort (Core/EscortTarget.cs's EscortOrderState); module statics only for the probe, the
// tunables and the fault limiter. Writes the bot's TargetPos at the order and at the retry, says "Can't get there." when it refuses.
// Main thread only.
//
// With "Diagnostics: diagnostic log" on it writes to the BepInEx log the "escort:" lines (words in Core/EscortTarget.cs). Reads and writes no
// files.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using EFT;
using MiyakoCarryService.Client.C2Sain.Core;
using MiyakoCarryService.Client.Datas;
using MiyakoCarryService.Client.Enums;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Models;
using MiyakoCarryService.Client.Utils;
using UnityEngine;
using UnityEngine.AI;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>The escort's destination at the order and the walk's fallbacks; see the file header. Main thread only.</summary>
    internal static class EscortOrders
    {
        /// <summary>The key of the escort menus' target name in a command's Extensions (a string McsValue).</summary>
        public const string NAME_KEY = "McsFork.EscortName";

        /// <summary>Seconds between two "to the BTR" ground lines of one bot while a door point stays without a path.</summary>
        private const float BTR_LINE_SECONDS = 10f;

        /// <summary>The escort rules' casts, navmesh samples and path queries in the game (EscortTarget's IEscortProbe).</summary>
        private sealed class UnityProbe : IEscortProbe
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

            /// <summary>
            /// Asks the navmesh for a complete path between two points (C2Nav.TryCompletePath). Returns whether there is one; its last
            /// corner is the end. Reads the navmesh only; allocates a path object.
            /// </summary>
            /// <param name="start">Where the path starts.</param>
            /// <param name="to">Where it should end.</param>
            /// <param name="end">The path's last corner, or the default when there is no complete path.</param>
            public bool TryPath(V3 start, V3 to, out V3 end)
            {
                if (C2Nav.TryCompletePath(ToUnity(start), ToUnity(to), out var corners))
                {
                    end = ToCore(corners[corners.Length - 1]);
                    return true;
                }
                end = default;
                return false;
            }
        }

        private static readonly EscortTargetSettings _settings = new();
        private static readonly UnityProbe _probe = new();

        /// <summary>Time.time of the last logged fault.</summary>
        private static float _nextFaultLog;

        /// <summary>
        /// The Extensions entry an escort menu puts in its command's context so the order's log line can name the target.
        /// </summary>
        /// <param name="name">The target's name as the menu shows it.</param>
        public static Dictionary<string, McsValue> NameEntry(string name)
        {
            return new Dictionary<string, McsValue>
            {
                [NAME_KEY] = new McsValue { Type = EMcsValueType.String, StringValue = name ?? "" }
            };
        }

        /// <summary>
        /// The destination for an escort order (the plan's A1 to A3): the raw point the menu gave, made walkable once, with a complete path
        /// from the player's walkable ground (the bot's when the player is off the navmesh). Keeps the raw point and the choice in the
        /// bot's escort state and writes the order's "escort:" line. When no walkable ground lies within 12 m the bot says "Can't get
        /// there." and the order does nothing for it. A fault here lets the order go ahead with the raw point, as before build 23.
        /// </summary>
        /// <param name="ctx">The command; its Position is the raw point and its Extensions may name the target.</param>
        /// <param name="botOwner">The carry bot.</param>
        /// <param name="target">The point to escort to: the destination found, or the context's own position when nothing could be resolved.</param>
        /// <returns>True when the order goes ahead.</returns>
        public static bool TryResolve(McsCommandContext ctx, BotOwner botOwner, out Vector3? target)
        {
            target = ctx.Position;
            var data = botOwner.GetMcsBotPlayerData();
            if (data == null || !ctx.Position.HasValue)
            {
                return true;
            }
            var raw = ToCore(ctx.Position.Value);
            var name = NameOf(ctx);
            var bot = ForkLog.BotName(botOwner);
            var stamp = Stopwatch.GetTimestamp();
            var spot = default(EscortSpot);
            string why = null;
            try
            {
                var pick = ChooseStart(data.LeadPlayer ?? ctx.McsLeadPlayer, botOwner, out var start);
                if (pick == EscortStart.None)
                {
                    why = EscortTarget.NO_START;
                }
                else
                {
                    spot = EscortTarget.Resolve(raw, ToCore(start), _probe, _settings);
                    if (!spot.Found)
                    {
                        why = EscortTarget.NoGround(_settings);
                    }
                }
            }
            catch (Exception e)
            {
                Fault("resolving an escort's destination", e);
                data.Fork.Escort.Begin(raw, raw, name);
                return true;
            }
            var ms = ElapsedMs(stamp);
            if (why != null)
            {
                Log(EscortTarget.RefusedText(bot, name, raw, why, spot.Queries, ms));
                Refuse(botOwner);
                target = null;
                return false;
            }
            Log(EscortTarget.OrderedText(bot, name, raw, spot, ms));
            data.Fork.Escort.Begin(raw, spot.Point, name);
            target = ToUnity(spot.Point);
            return true;
        }

        /// <summary>
        /// The plan's B1 and B3, tried by CanGetPathToRun after the path from the player's position 2 s ahead (and the single better
        /// destination sample) failed, before it counts a failed path: the player's own position, then the bot's, each accepted by the same
        /// test CanGetPathToRun applies to its own path; for a BTR escort, then ground within 2 m, then 4 m, of the door point with a
        /// complete path from the bot. Only for escorts. Never throws.
        /// </summary>
        /// <param name="bot">The carry bot.</param>
        /// <param name="data">The bot's data (its intents say whether it escorts, and to the BTR).</param>
        /// <param name="targetPos">The destination the walk was testing a path to (the BTR's door point for a BTR escort).</param>
        /// <param name="corners">The accepted path's corners, from the start that worked.</param>
        /// <returns>True when a path was found.</returns>
        public static bool TryWalkFallback(BotOwner bot, McsBotPlayerData data, Vector3 targetPos, out Vector3[] corners)
        {
            corners = null;
            var world = data.HasIntent(Intents.ShouldEscort);
            var toBtr = data.HasIntent(Intents.ShouldEscortToBtr);
            if (!world && !toBtr)
            {
                return false;
            }
            try
            {
                foreach (var kind in EscortTarget.FallbackStarts)
                {
                    if (TryStart(kind, bot, data, out var start) && AcceptedPath(start, targetPos, out corners))
                    {
                        return true;
                    }
                }
                if (toBtr && EscortTarget.BtrGround(ToCore(targetPos), ToCore(bot.Position), _probe, _settings, out var ground, out _)
                    && C2Nav.TryCompletePath(bot.Position, ToUnity(ground), out corners))
                {
                    var escort = data.Fork.Escort;
                    var now = Time.time;
                    escort.NoteBtrReach(ground, now);
                    if (now >= escort.NextBtrLine)
                    {
                        escort.NextBtrLine = now + BTR_LINE_SECONDS;
                        Log(EscortTarget.BtrGroundText(ForkLog.BotName(bot), ToCore(targetPos), ground));
                    }
                    return true;
                }
            }
            catch (Exception e)
            {
                Fault("looking for another escort path", e);
            }
            corners = null;
            return false;
        }

        /// <summary>
        /// The plan's B2: the walk failed its fifth path in a row. Once per order, runs the order's search again from the bot's own
        /// walkable ground against the order's raw point; when it finds a destination the bot's TargetPos becomes it and the walk goes on.
        /// Only for a world escort. Never throws.
        /// </summary>
        /// <param name="bot">The carry bot.</param>
        /// <param name="data">The bot's data.</param>
        /// <returns>True when the walk should carry on to the new destination instead of giving up.</returns>
        public static bool TryReResolve(BotOwner bot, McsBotPlayerData data)
        {
            if (!data.HasIntent(Intents.ShouldEscort))
            {
                return false;
            }
            var escort = data.Fork.Escort;
            if (!escort.BeginReResolve())
            {
                return false;
            }
            try
            {
                var stamp = Stopwatch.GetTimestamp();
                if (!C2Nav.TryNearestWalkable(bot.Position, out var start))
                {
                    return false;
                }
                var spot = EscortTarget.Resolve(escort.Raw, ToCore(start), _probe, _settings);
                if (!spot.Found)
                {
                    return false;
                }
                escort.Retarget(spot.Point);
                data.TargetPos = ToUnity(spot.Point);
                Log(EscortTarget.ReResolvedText(ForkLog.BotName(bot), spot, ElapsedMs(stamp)));
                return true;
            }
            catch (Exception e)
            {
                Fault("resolving an escort's destination again", e);
                return false;
            }
        }

        /// <summary>
        /// Writes the "gave up" line of an escort whose walk is about to be cleared (CanGetPathToRun, before it clears the intents). Does
        /// nothing for a bot that is not escorting.
        /// </summary>
        /// <param name="bot">The carry bot.</param>
        /// <param name="data">The bot's data.</param>
        /// <param name="failures">The failed paths in a row that ended the walk.</param>
        public static void LogGaveUp(BotOwner bot, McsBotPlayerData data, int failures)
        {
            if (!data.HasIntent(Intents.ShouldEscort) && !data.HasIntent(Intents.ShouldEscortToBtr))
            {
                return;
            }
            var target = data.TargetPos.HasValue ? ToCore(data.TargetPos.Value) : data.Fork.Escort.Target;
            Log(EscortTarget.GaveUpText(ForkLog.BotName(bot), failures, target));
        }

        /// <summary>
        /// Writes the "arrived" line of an escort that reached its destination (EndEscortToPointByWay), once per world escort order and
        /// at most once per EscortOrderState.ARRIVAL_LINE_SECONDS for a BTR escort: MCS's arrival test runs again on every tick of the
        /// 3 s it keeps the escort's intents after an arrival.
        /// </summary>
        /// <param name="bot">The carry bot.</param>
        /// <param name="data">The bot's data.</param>
        /// <param name="at">The destination it arrived at.</param>
        /// <param name="btr">True for a BTR escort.</param>
        public static void LogArrived(BotOwner bot, McsBotPlayerData data, Vector3 at, bool btr)
        {
            if (data.Fork.Escort.TryNoteArrival(btr, Time.time))
            {
                Log(EscortTarget.ArrivedText(ForkLog.BotName(bot), ToCore(at), btr));
            }
        }

        /// <summary>
        /// Where a BTR escort counts as arrived: the ground it was last sent to while the BTR's door point has no path (while that is
        /// fresh), else the door point itself.
        /// </summary>
        /// <param name="data">The bot's data.</param>
        /// <param name="doorPoint">The BTR's door point.</param>
        public static Vector3 BtrArrivalTarget(McsBotPlayerData data, Vector3 doorPoint)
        {
            return data.Fork.Escort.TryBtrReach(Time.time, out var ground) ? ToUnity(ground) : doorPoint;
        }

        /// <summary>
        /// Which position the order's paths start from (EscortTarget.PickStart): the player's walkable point within the on-mesh radius
        /// when the player stands on the navmesh, else the bot's walkable ground.
        /// </summary>
        private static EscortStart ChooseStart(Player lead, BotOwner bot, out Vector3 start)
        {
            var playerPoint = Vector3.zero;
            var playerOn = false;
            if (lead != null && NavMesh.SamplePosition(lead.Position, out var playerHit, C2Nav.OffMesh.OnMeshRadius, NavMesh.AllAreas))
            {
                playerOn = true;
                playerPoint = playerHit.position;
            }
            var botOn = C2Nav.TryNearestWalkable(bot.Position, out var botPoint);
            var pick = EscortTarget.PickStart(playerOn, botOn);
            start = pick == EscortStart.Player ? playerPoint : botPoint;
            return pick;
        }

        /// <summary>One of the walk's fallback starts (EscortTarget.FallbackStarts): the walkable ground nearest the player, or the bot.</summary>
        private static bool TryStart(EscortStart kind, BotOwner bot, McsBotPlayerData data, out Vector3 start)
        {
            start = default;
            if (kind == EscortStart.Bot)
            {
                start = bot.Position;
                return true;
            }
            var lead = data.LeadPlayer;
            return kind == EscortStart.Player && lead != null && C2Nav.TryNearestWalkable(lead.Position, out start);
        }

        /// <summary>
        /// The test CanGetPathToRun applies to its own path, for a fallback start: a complete or partial path whose last corner lies within
        /// max(2, sample radius) of the target (the radius is 1.5 m, or 5 m beyond 50 m), and for a partial path within 0.25 m of its height.
        /// </summary>
        private static bool AcceptedPath(Vector3 start, Vector3 target, out Vector3[] corners)
        {
            corners = null;
            var path = new NavMeshPath();
            NavMesh.CalculatePath(start, target, -1, path);
            if (path.status != NavMeshPathStatus.PathComplete && path.status != NavMeshPathStatus.PathPartial)
            {
                return false;
            }
            var found = path.corners;
            if (found == null || found.Length == 0)
            {
                return false;
            }
            var last = found[found.Length - 1];
            var sampleRadius = (target - start).sqrMagnitude > 50f * 50f ? 5f : 1.5f;
            if ((target - last).magnitude > Math.Max(2f, sampleRadius))
            {
                return false;
            }
            if (path.status == NavMeshPathStatus.PathPartial && Math.Abs(last.y - target.y) > 0.25f)
            {
                return false;
            }
            corners = found;
            return true;
        }

        /// <summary>The target's name the menu put in the command's Extensions, or null.</summary>
        private static string NameOf(McsCommandContext ctx)
        {
            return ctx.Extensions != null && ctx.Extensions.TryGetValue(NAME_KEY, out var value) ? value?.StringValue : null;
        }

        /// <summary>Milliseconds since a Stopwatch timestamp.</summary>
        private static double ElapsedMs(long stamp)
        {
            return (Stopwatch.GetTimestamp() - stamp) * 1000.0 / Stopwatch.Frequency;
        }

        /// <summary>Has the bot refuse an order it cannot carry out.</summary>
        private static void Refuse(BotOwner botOwner)
        {
            botOwner.TalkMsg(new McsMsg { PhraseTrigger = EPhraseTrigger.Negative, Keys = ["McsFork/CantGetThere"] });
        }

        /// <summary>The Unity vector of a Core point (the rules are Unity-free; this file is the boundary).</summary>
        /// <param name="v">The Core point.</param>
        private static Vector3 ToUnity(V3 v) => new(v.X, v.Y, v.Z);

        /// <summary>The Core point of a Unity vector.</summary>
        /// <param name="v">The Unity vector.</param>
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
                McsLogger.LogError($"[{ForkLog.Tag}] {what} (EscortTarget) failed: {e}");
            }
        }
    }
}
