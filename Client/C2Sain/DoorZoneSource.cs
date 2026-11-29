// DoorZoneSource.cs -- fork v21: the game side of the door zones: one zone per door link, found near the carry bots and the player,
// and each squad's list of zones.
//
// Callers: C2Sain/DoorWatch.cs (the doorway measurement) takes each link's zone through TryZone; C2Sain/TeamModes.cs keeps one
// SquadDoors per squad for its plans and follow spots; C2Sain/DoorwayClear.cs asks for the zones around a point (the stand in a
// doorway and the in-fight cover rule). BrainMgr.OnRaidEnded calls Clear. A zone is made from the link's closed-door side points
// (NavMeshDoorLink.Close1 and Close2_Normal) or, when those make no frame, from the door's collider bounds and transform; the swing
// direction (MidOpen - MidClose) names the zone's "into" side. The links near a bot are the ones MCS's door opener reads
// (BotOwner.NearDoorData.CurrentDoorLinks(): the doors of the 10 x 5 x 10 m navigation voxel it is in), and the ones around a point
// come from the same voxel data (BotVoxelesPersonalData.GetVoxelesExtended). A door counts open or closed. Until fork v21 the
// zone conversion was DoorWatch's own; its numbers are unchanged, so the doorway measurement is too. Archways with no door object
// have no link. The rules are Core/DoorZones.cs. Reads and writes no files.

using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using MiyakoCarryService.Client.C2Sain.Core;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>Door zones from the game's door links. Main thread only.</summary>
    internal static class DoorZoneSource
    {
        /// <summary>
        /// Voxels either side of the player's that are searched for door links: 2 reaches 20 m or more in every horizontal
        /// direction (voxels are 10 m wide), which covers a plan's zone range.
        /// </summary>
        public const int PLAYER_VOXELS = 2;

        /// <summary>Voxels either side of a point's that are searched for the doors around it (a bot, a cover point).</summary>
        public const int POINT_VOXELS = 1;

        /// <summary>
        /// The zone of every door link seen this raid, by door id (or "link N"), or null for one that makes no zone. Door geometry
        /// does not move, so each is made once. Owned here; cleared at raid end.
        /// </summary>
        private static readonly Dictionary<string, DoorZone?> _zones = new();

        /// <summary>A door link's zone and its key (the door's id); false for a link without a door object or whose door makes no zone.</summary>
        public static bool TryZone(NavMeshDoorLink link, out string key, out DoorZone zone)
        {
            key = null;
            zone = default;
            if (link == null)
            {
                return false;
            }
            var door = link.Door;
            if (door == null)
            {
                return false;
            }
            key = string.IsNullOrEmpty(door.Id) ? "link " + link.Id : door.Id;
            if (!_zones.TryGetValue(key, out var known))
            {
                var into = FollowWatch.ToV3(link.MidOpen - link.MidClose);
                known = DoorZones.TryMake(FollowWatch.ToV3(link.Close1), FollowWatch.ToV3(link.Close2_Normal), into, out var made)
                    || TryFromCollider(door, into, out made) ? made : (DoorZone?)null;
                _zones[key] = known;
            }
            zone = known.GetValueOrDefault();
            return known.HasValue;
        }

        /// <summary>Adds the zones of the door links in a bot's voxel, each door once.</summary>
        /// <param name="bot">The carry bot.</param>
        /// <param name="seen">Keys already added; added to.</param>
        /// <param name="into">The list added to.</param>
        public static void AddNear(BotOwner bot, HashSet<string> seen, List<DoorZone> into)
        {
            Add(bot?.NearDoorData?.CurrentDoorLinks(), seen, into);
        }

        /// <summary>
        /// Adds the zones of the door links in the voxels around a point, read through a bot's navigation data, each door once.
        /// </summary>
        /// <param name="bot">Any living carry bot (its data is the map's).</param>
        /// <param name="point">The point.</param>
        /// <param name="voxels">Voxels either side of the point's.</param>
        /// <param name="seen">Keys already added; added to.</param>
        /// <param name="into">The list added to.</param>
        public static void AddAround(BotOwner bot, Vector3 point, int voxels, HashSet<string> seen, List<DoorZone> into)
        {
            var data = bot?.VoxelesPersonalData;
            if (data == null)
            {
                return;
            }
            foreach (var voxel in data.GetVoxelesExtended(point, voxels, false))
            {
                Add(voxel?.DoorLinks, seen, into);
            }
        }

        /// <summary>Forgets every zone. Called at raid end.</summary>
        public static void Clear()
        {
            _zones.Clear();
        }

        /// <summary>Adds the zones of a list of links, each door once.</summary>
        private static void Add(List<NavMeshDoorLink> links, HashSet<string> seen, List<DoorZone> into)
        {
            if (links == null)
            {
                return;
            }
            foreach (var link in links)
            {
                if (TryZone(link, out var key, out var zone) && seen.Add(key))
                {
                    into.Add(zone);
                }
            }
        }

        /// <summary>
        /// A zone from the door's collider bounds and transform: the frame runs along the door's own horizontal axis that lies along
        /// the longer horizontal side of the collider's box, as wide as that side, at the bottom of the box.
        /// </summary>
        private static bool TryFromCollider(Door door, V3 into, out DoorZone zone)
        {
            zone = default;
            var collider = door.Collider;
            if (collider == null)
            {
                return false;
            }
            var bounds = collider.bounds;
            var longer = bounds.size.x >= bounds.size.z ? Vector3.right : Vector3.forward;
            var right = Flat(door.transform.right);
            var forward = Flat(door.transform.forward);
            var frame = Mathf.Abs(Vector3.Dot(right, longer)) >= Mathf.Abs(Vector3.Dot(forward, longer)) ? right : forward;
            if (frame == Vector3.zero)
            {
                frame = longer;
            }
            var half = Mathf.Max(bounds.size.x, bounds.size.z) / 2f;
            var centre = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            return DoorZones.TryMake(FollowWatch.ToV3(centre - frame * half), FollowWatch.ToV3(centre + frame * half), into, out zone);
        }

        /// <summary>A direction's horizontal unit vector, or zero.</summary>
        private static Vector3 Flat(Vector3 direction)
        {
            direction.y = 0f;
            return direction.normalized;
        }
    }

    /// <summary>
    /// One squad's door zones (owned by its TeamModes entry): the doorways the last indoor plan traced, and the list of zones around
    /// the player, made again at most once a second. Main thread only.
    /// </summary>
    internal sealed class SquadDoors
    {
        /// <summary>Seconds a squad's zone list is reused before it is made again.</summary>
        private const float REFRESH = 1f;

        /// <summary>The player moving this far (m) also makes the list again.</summary>
        private const float REFRESH_MOVE = 1f;

        private readonly DoorPlanSettings _settings = new();
        private readonly List<DoorZone> _traced = new();
        private readonly List<PlanDoor> _doors = new();
        private readonly List<DoorZone> _links = new();
        private readonly HashSet<string> _seen = new();
        private float _madeAt = float.NegativeInfinity;
        private Vector3 _madeFor;

        /// <summary>The squad's zones around the player now (DoorZones.Gather), made again when older than a second or the player moved 1 m.</summary>
        /// <param name="player">The player.</param>
        /// <param name="members">The squad's living carry bots.</param>
        /// <param name="now">Game time in seconds.</param>
        public IReadOnlyList<PlanDoor> Around(Vector3 player, List<BotOwner> members, float now)
        {
            if (now - _madeAt >= REFRESH || (player - _madeFor).sqrMagnitude >= REFRESH_MOVE * REFRESH_MOVE)
            {
                Collect(player, members);
                DoorZones.Gather(_links, _traced, FollowWatch.ToV3(player), _settings, _doors);
                _madeAt = now;
                _madeFor = player;
            }
            return _doors;
        }

        /// <summary>What a guard plan job starts from: the door zones near the player and the bots now, and the last traced doorways.</summary>
        public DoorSet ForJob(Vector3 player, List<BotOwner> members)
        {
            Collect(player, members);
            var set = new DoorSet();
            set.Links.AddRange(_links);
            set.Traced.AddRange(_traced);
            return set;
        }

        /// <summary>Takes a finished job's traced doorways (null: the job traced none, the old ones stay).</summary>
        public void SetTraced(List<DoorZone> traced)
        {
            if (traced == null)
            {
                return;
            }
            _traced.Clear();
            _traced.AddRange(traced);
            _madeAt = float.NegativeInfinity;
        }

        /// <summary>Fills _links with the door zones near each bot and in the voxels around the player.</summary>
        private void Collect(Vector3 player, List<BotOwner> members)
        {
            _links.Clear();
            _seen.Clear();
            foreach (var member in members)
            {
                DoorZoneSource.AddNear(member, _seen, _links);
            }
            if (members.Count > 0)
            {
                DoorZoneSource.AddAround(members[0], player, DoorZoneSource.PLAYER_VOXELS, _seen, _links);
            }
        }
    }
}
