// ForkInfo.cs -- identity of the C2/SAIN fork build.
//
// Read by MiyakoCarryServiceClient.Start (startup log line), ForkDebug (the
// in-raid debug overlay), since v4 MenuTaskBarAwakePatch (MCS's debug dump) and,
// since v7, ForkLog (the tag on every diagnostic line, with the raid clock), so a
// log, screenshot or dump names the build it came from. The fork's only
// records are the BepInEx log and that dump, a one-off report per session that
// nobody pools across builds, so one behaviour counter is enough; there is no
// schema version. Since v21.1 the counter has a minor part (ForkMinor), printed
// as "v21.1"; a build whose minor is 0 prints only the major ("v22",
// Core/VersionStamp.cs), so builds before 21.1 stamped what they always did.

using System;
using System.Reflection;
using MiyakoCarryService.Client.C2Sain.Core;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>Version stamp of the fork. Bump on any change a player could observe.</summary>
    internal static class ForkInfo
    {
        /// <summary>
        /// Behaviour version of the fork, separate from the upstream MCS version (1.1.4.0).
        ///
        /// Changelog:
        ///  1 (2026-11-04) Phase 2 core: SAIN layers kept (minus Extract/Debug), the game's
        ///    AvoidDanger and Malfunction layers kept, a priority-19 Guard layer added, team modes
        ///    C2 / Guard / Combat, the SAIN decision leash (3-5 s chases), Break off from combat,
        ///    gap crossing and MCS fast doors off by default, follow spots must be in the player's
        ///    line on the navmesh, "too far" fixed (was ~4.5 m). Measured: nothing yet; this is
        ///    the first in-raid test build. Falsifier: if guard/combat hand-offs make bots freeze
        ///    or flap between layers in the user's raid test, the gate in C2Gate goes back.
        ///  2 (2026-11-04) Test build 2, from the user's raid on bigmap with build 1 (debug dump
        ///    12-51-50: McsGuardLayer chosen 3103 times, SAIN Combat Layer 634, C2Sain:ToGuardSpot
        ///    1586, C2Sain:Watch 1453, one NullReferenceException from MCS's CalcGoalEnemy in
        ///    EnemyInfo.SetVisible; the user saw no freezes or layer flapping, so build 1's
        ///    falsifier did not fire). Added: Engage Enemy (SAIN's Chad personality, flanking,
        ///    covering fire), Engage Enemy Wrecklessly (GigaChad or Wreckless), "I see the enemy"
        ///    (contact report: guard facing the mark, enemy handed to SAIN as a squadmate
        ///    sighting), a carry-bot personality setting (one of the user's four bots rolled
        ///    Coward), bush concealment for guard spots and a see-out radius for foliage around
        ///    carry bots, Escort pacing (3 s sprints, 3-5 s watchful walks, waits for the player),
        ///    out-of-combat stims off by default, On Your Own removed, Clear Area renamed Clear
        ///    Target Area and refused in contact, MCS's enemy sharing turned into SAIN squadmate
        ///    sightings. Falsifiers: an Engage order that leaves a bot more than 60 m from the
        ///    player after it ends, or carry bots shooting through bushes farther away than the
        ///    see-out radius, sends that part back.
        ///  3 (2026-11-04) Test build 3, from the user's raid with build 2 ("performing
        ///    phenomenally"; a Goons fight cost 2 of 4 carry bots, which the user wanted: a two-way
        ///    fight). Neither build-2 falsifier was reported. Their notes: guards bunched on one side
        ///    of the player, hugged the player too closely to use cover right beside them, and copied
        ///    the player's crouch during Clear Area. Traced: each bot picked its own spot in its own
        ///    sector and, when that sector had no usable spot, fell back to a follow spot on the side
        ///    it stood on (bots trail the player, so all landed behind); and one ray from a random
        ///    point rarely hits a tree trunk. Changed: guard posts are planned per squad
        ///    (GuardPlanner): 2+ bots outdoors form an even detail 3-12 m out (setting), behind trees,
        ///    rocks, walls, vehicles or bushes when near; indoors they post on the busiest approaches
        ///    (routes traced to 12-35 m away, other floors included); a lone bot watches the
        ///    player's back; contact reports still fan toward the mark. Lean-around cover (a trunk
        ///    or rock) now scores as full cover. The player's pose is copied only while following or
        ///    escorting (MovePolicy), so Escort crouch-walks with a crouching player and Clear Area,
        ///    Go To Point, proxy tasks and Break off never copy it. Falsifiers: with 2+ bots, guards
        ///    still ending up together on one side outdoors, or indoor posts inside side rooms rather
        ///    than on hallways and stairs, sends the planner back for rework.
        ///  4 (2026-11-04) Test build 4: a crash fix and diagnostics; guard behaviour is unchanged
        ///    from v3. From the user's Woods raid with v3 (debug dump 16-31-59; the game's errors.log,
        ///    16:07:15, about 10 minutes in): one NullReferenceException in the game's
        ///    BotCalcGoal.CalcGoalForBot under MCS's CalcGoalEnemy, the same stack as the one in v1's
        ///    dump. Traced: MCS's squad list still returns dead carry bots; the game disposes a dead
        ///    bot's BotOwner (EnemyChooser set to null) and SAIN drops it, so the fork's sighting
        ///    hand-over declined it and upstream's TryRegisterEnemyForFollower ran the game's goal
        ///    calculation on the disposed bot. The exception ended MCS's once-a-second sighting
        ///    coroutine for the rest of the raid: no more of the player's sightings, aiming-enemy
        ///    marks or dead-enemy cleanup after the first carry bot died. Fixed: dead and shut-down
        ///    bots are skipped (McsAILeadPlayer.IsShutDown), and the loop survives any later exception,
        ///    logged at most once per 30 s. The user also still sees carry bots standing in the open,
        ///    and the dump's bot-second counts cannot say in which state (C2Sain:ToGuardSpot 248,
        ///    C2Sain:WatchFromCover 218, Mcs:Default 92, C2Sain:Watch 45), so this build only adds
        ///    diagnostics: the dump gains "Still In The Open (s)" by reason and names the fork build,
        ///    and the diagnostic log (renamed from "log mode changes"; same config key) gains every
        ///    guard post with its cover and path, plus a line when a bot has stood still in the open
        ///    for 5 s (OpenGroundWatch). The dump's Used Brain/Layer/Reason counts keep their meaning,
        ///    so comparing them with v3 dumps is unrestricted. Falsifier: the same exception
        ///    (BotCalcGoal.CalcGoalForBot under TryRegisterEnemyForFollower) in any later dump means
        ///    the shut-down test is wrong.
        ///  5 (2026-11-04) Test build 5, from the user's two Customs raids with v4 (copies in
        ///    miyako-carry-service/evidence/2026-11-04-build-4-raids; the user saw "no issues that
        ///    stand out"). v4's falsifier did not fire: three carry bots died, and none of the game's
        ///    12,926 error entries passed through MCS or the fork. The diagnostic log showed 21 runs of
        ///    a bot still in the open for 5 s or more, 305 s in all. Of that, 212 s (9 runs) was
        ///    C2Sain:Watch at posts planned without cover, the bot standing upright, and a quarter of
        ///    detail posts (106 of 430) were planned bare. Traced: the planner tried a post's wider
        ///    sectors (25, 50, 80 degrees) only when a narrower one had no spot at all, never because
        ///    it had no cover, and bots stood upright at bare posts. Changed: detail and
        ///    contact-report posts try wider sectors until one offers cover and take the narrowest
        ///    covered spot (GuardFormation.ChooseWindow), and bots crouch at every guard post
        ///    (GuardWatchLogic). The diagnostic log also names each loot target a bot picks for itself
        ///    (what, why, whether on a body, in a container or on the ground, how far) and whether it
        ///    took it (LootLog). Emergency resupply already searched bodies within 30 m; the user
        ///    chose to keep it running whatever "Looting: pick up loot" says.
        ///    Pooling: the open-ground numbers (dump and log) are measured as in v4, so compare v4
        ///    with v5 directly, but do not add them together, since the guard behaviour they measure
        ///    changed. Other dump counts are unaffected.
        ///    Falsifiers, from raids with the diagnostic log on: C2Sain:Watch at bare posts still half
        ///    or more of the open-ground time, or more than a fifth of detail posts still planned
        ///    bare, sends the widening back for rework. Crouched guards reacting late to enemies the
        ///    user saw (an in-raid report) sends the crouch at bare posts back.
        ///  6 (2026-11-04) Test build 6, built while the user was away, before any raid with v5. v5's
        ///    changes ship in this build too, so its falsifiers carry over.
        ///    Added: Defend Me (Team > Positions), to the user's design in the fork plan. It places the
        ///    squad's Defend zone (5 m) at the player (TeamModes.StartDefend). Each bot takes a spot 3-5 m
        ///    out in its own sector, behind cover where there is any (GuardPlanner.PlanDefend). A bot at
        ///    its spot rolls every 2-3 s: 25% to shift to another spot in its sector (80% for the last bot
        ///    alive), on a walk of at most 6 m, about 3 s, while watching outward (DefendShuffle,
        ///    ShiftDefend). In combat SAIN fights as usual and the spots resume afterwards. Leaving the
        ///    zone or Regroup ends it.
        ///    Changed: the command menus are grouped into submenus. Team > Combat / Positions / Tasks /
        ///    Reports / Settings; member > Combat / Positions / Tasks / Reports / Gear and aiming, plus
        ///    Exclude / Take Over. Every command keeps its behaviour.
        ///    Fixed: v5's wider guard sectors (up to 80 degrees) could put a post straight ahead of the
        ///    player again. Outdoor posts and Defend spots now keep 20 degrees clear of where the player
        ///    looks (of the reported enemy, for posts facing a contact report;
        ///    GuardFormationSettings.LineOfFireClearance).
        ///    Measured: nothing yet; no raid has run v5 or v6.
        ///    Pooling: guard plans and open-ground numbers stay comparable with v5. Defend Me has its own
        ///    plan header ("defend plan for") and reasons (C2Sain:ToDefendSpot, C2Sain:Defend,
        ///    C2Sain:DefendFromCover), so leave those out when comparing guard numbers with v5.
        ///    Falsifiers: Defend bots more than 6 m from a player standing still, a bot never shifting
        ///    in a minute with squadmates alive, or a Defend bot in the player's line of fire, sends
        ///    Defend Me back. Any command missing from the menus, or behaving differently from v5,
        ///    means the menu change broke something.
        ///  7 (2026-11-05) Test build 7, from the user's Customs raid with v6 (logs in
        ///    miyako-carry-service/evidence/2026-11-05-build-6-raid, Raid Review export in
        ///    user-added-files/analyzed). The user flagged 04:14-04:20, a carry bot outside the room
        ///    they healed in while a Reshala guard walked past it and up the stairs; they had been
        ///    seeing views "glued to a wall".
        ///    Measured in the export: the bot reached its spot at 04:10.8, then kept head and body at
        ///    198.0 deg, its last walking direction, until 04:22.8, while the guard passed 155-180
        ///    deg off that view at 12-14 m. The same raid's log has a 24 s C2Sain:ToGuardSpot stand
        ///    1.3 m from a post, and v4's had one 2.0 m short. Across the whole export, read with
        ///    this build's frozen-view rule (tools/raid_review_summary.py): 39 runs of 8 s or more,
        ///    570 s; 492 s of them while a fork layer drove, 25% of the carry bots' 32.5 minutes not
        ///    under SAIN, longest 35 s. By the log's squad mode: 350 s in Guard, 72 s in Combat, 38 s
        ///    in Defend, 33 s in C2.
        ///    Traced: the game ends a walk at its own reach distance (BotGoToPointData.IsCome), but
        ///    McsGuardLayer counted a bot as arrived only within 1.25 m. A bot stopped short stayed
        ///    in GuardMoveLogic, which only looks where the bot is moving.
        ///    Changed:
        ///    - a bot that stalls (no 0.3 m of progress in 2 s) within 3 m of its spot counts as
        ///      arrived (Core/ArrivalWatch.cs);
        ///    - a stalled walk looks around instead of staring ahead;
        ///    - the watch scan tries five offsets per look and takes the most open sight line, and
        ///      checks behind every fourth look (Core/LookScan.cs).
        ///    Diagnostics, at the user's request: every fork log line carries the raid clock, started
        ///    where Raid Review starts its own (ForkLog). The diagnostic log adds each carry bot's
        ///    brain-layer changes with SAIN's decision (BrainWatch), frozen views of 8 s or more with
        ///    what the guard logics were turning the head toward (FrozenViewWatch,
        ///    BotForkState.LookSource; also a "Frozen View (s)" dump line), stall arrivals and
        ///    deaths. SAIN's own decision logging exists only in its debug builds, and BigBrain logs
        ///    no layer changes.
        ///    Pooling: the dump's other counts keep their meaning. Log lines now carry a clock and the
        ///    summarizers read both forms. Open-ground and frozen-view times compare across builds,
        ///    but v7's arrival rule ends ToGuardSpot stands sooner, so ToGuardSpot open-ground time is
        ///    not comparable with v6.
        ///    Falsifiers, from raids with the diagnostic log on and their Raid Review exports:
        ///    - a frozen view of 10 s or more in C2Sain:ToGuardSpot, ToDefendSpot or Return within 3 m
        ///      of the spot, the head "where it walks", sends the arrival rule back;
        ///    - a frozen view while "scanning" longer than 13 s (three looks of at most 4 s, then a
        ///      check behind), or more than two of 10 s or more in a raid, sends the scan back. Runs
        ///      facing the squad's threat or a contact report are by design and do not count;
        ///    - in the export, frozen views while McsGuardLayer drove (the runs raid_review_summary.py
        ///      labels "fork: McsGuardLayer") above 8% of the carry bots' McsGuardLayer time (the log
        ///      summary's brain timeline) mean the look fixes fell short of v6's quarter;
        ///    - bots leaving their posts early (an arrival line far more than 1.25 m from the spot while
        ///      the path was clear) sends the 3 m radius back.
        ///    Correction (2026-11-08): Raid Review's "dir" equals its "bodyYaw" in every sample (about
        ///    290,000 checked), so the export figures above are BODY facing, not where the head looked:
        ///    "kept head and body at 198.0 deg" was the body only, and the 25% baseline is a body-facing
        ///    share. The fork's own frozen-view lines read the real view direction. The third falsifier
        ///    is read with the fork's lines instead (see v8).
        ///  8 (2026-11-08) Test build 8: hearing, from the plan's phase 3 and the user's 12 raids with v7
        ///    (11-05 to 11-08; evidence in miyako-carry-service/evidence/2026-11-08-build-7-raids).
        ///    v7 measured, from the fork's own view lines in the 4 raids that kept a log: the scan never
        ///    froze, and no v7 falsifier fired (the one 14 s walking stare was 15 m from its spot, a
        ///    creep, not a stall). What still stared: upstream Hold Position (285 s in the 11-05 Woods
        ///    raid, one run 167 s), and the whole squad facing one threat point (301 s, runs of 20-28 s,
        ///    every guard toward the same spot). Body-facing share in the exports: 25.2% (v6) to 9.4%.
        ///    Changed:
        ///    - AI footsteps: SAIN makes none for AI players, so the fork makes them (FootstepFeed,
        ///      Core/Hearing.cs FootstepCadence) and hands them to carry bots only; SAIN decides per bot
        ///      whether each is heard. While following, only steps within 30 m are handed over.
        ///    - Gunshots beyond 25 m are not heard by carry bots (SainGunshotRangePatch), so a distant
        ///      fight does not pull them away; bullets near them still count.
        ///    - A heard, unseen enemy (SainHeardPatch, HeardWatch): the bot that heard it turns to it; the
        ///      place is a squad look target for 8 s; while following, the squad halts in Guard with
        ///      posts in cover facing the sound for 15 s (TeamModes.AlertHeard); "I hear something."
        ///      once per 20 s per squad, never in Combat. Chasing heard-only enemies stays vetoed.
        ///    - Only guards whose sector covers a threat face it; the closest faces it when none does
        ///      (Core/Hearing.cs ThreatSectors, 80 degrees either side).
        ///    - The frozen-view end line names the ended run's direction (FrozenViewTracker.EndedRunYaw);
        ///      v7 printed the next run's.
        ///    Diagnostics: a "heard:" line per heard enemy (rate-limited), and plan headers say "facing
        ///    a heard sound" for an alert. Settings: Hearing: AI footsteps / gunshot range / footsteps
        ///    while following / say "I hear something.".
        ///    Pooling: guard plans, open-ground and frozen-view numbers stay comparable with v7, except
        ///    that hearing now starts alerts and threat looks that v7 never had: compare raids, do not
        ///    add v7 and v8 frozen-view seconds together. Gunshot-driven reactions beyond 25 m drop by
        ///    design.
        ///    Falsifiers, from raids with the diagnostic log on:
        ///    - no "heard:" line in a raid where AI enemies came within 30 m of the squad unseen, or the
        ///      user hearing footsteps the bots ignored, sends the footstep feed back;
        ///    - the squad stopping more than about once a minute while following with no enemy found, or
        ///      the user calling the halts annoying, sends the follow alert back (or its range down);
        ///    - a frozen view facing the squad's threat that lasts 20 s or more with every living guard
        ///      facing it at once, sends the sector rule back;
        ///    - a carry bot killed from behind by an enemy it had heard (a "heard:" line for that enemy
        ///      within 10 s before the death) means the turn toward heard enemies is too slow or too
        ///      short.
        ///    Result (2026-11-09, two Lighthouse raids; evidence/2026-11-09-build-8-lighthouse and
        ///    -lighthouse-2): 78 "heard:" lines, 9 of them footsteps at 8-18 m, which SAIN never makes
        ///    for AI, so the feed works end to end. No falsifier fired: no halts while following (every
        ///    footstep came in Guard, Defend or Combat), and the four carry-bot deaths were a 52 m
        ///    headshot and three grenades, none a shot in the back after a heard warning.
        ///  9 (2026-11-09) Test build 9: the indoor planner (GuardPlanner.TryApproachPosts,
        ///    Core/IndoorApproaches.cs), the user's HIGH priority from 2026-11-08.
        ///    Measured before it, from the indoor guard plans in the build 7 and 8 logs (evidence/
        ///    2026-11-08-build-7-raids, 2026-11-09-build-8-lighthouse-2): 86 of 317 bot places (27%)
        ///    got no post (v7 67 of 207, v8 19 of 110), so those bots just followed; the lone bot got no
        ///    post in 41 of 65 indoor plans (v7); and 105 of 173 approach posts had no cover.
        ///    Cause: an approach was the point 6 m along each route, usually past the doorway, so routes
        ///    through one door split into several approaches, and posts were searched on the straight
        ///    line toward that point, often through a wall.
        ///    Changed:
        ///    - Each route is walked in 0.75 m steps to where it leaves the player's space (out of the
        ///      player's navmesh line and line of sight, or more than 1.5 m up or down) and stays out for
        ///      2 m, then moved back to its narrowest point within 4 m when that is 1.8 m wide or less
        ///      (the doorway). Approaches are classed doorway, hallway, stairs or opening.
        ///    - A room where 60% of routes stay in view is open: the even detail is used, as outdoors.
        ///    - Guards go to the busiest approaches, an approach the player looks at counting half; a
        ///      spare bot doubles the busiest approach from the other side before a minor approach
        ///      (under 15% of routes) gets one.
        ///    - A post is 1.5-6 m from its approach on the room's side, beside the opening (20-55
        ///      degrees off its axis scores best), with a view of it at crouched eye height, not
        ///      through the player, and preferring cover and a wall beside it. It watches the opening.
        ///    - The lone bot indoors uses the same plan (the approach the player is not watching);
        ///      the old back-watching spot is the fallback.
        ///    Diagnostics: after each indoor guard plan, an "indoor approaches:" line with routes
        ///    traced, left and stayed in view, each approach (kind, routes, distance, bearing, guarded,
        ///    or why not with the failure counts), any fallback, and the time taken. The summary tool
        ///    prints these from v9.
        ///    Pooling: outdoor plans are unchanged and pool with v8. Indoor post counts do not pool
        ///    with v8 for kinds: lone bots indoors now report "approach" posts, not "solo". Indoor
        ///    no-post and open-ground rates compare across the boundary but must not be added together.
        ///    Falsifiers, from raids with the diagnostic log on:
        ///    - bots without a post in indoor guard plans at 14% or more of bot places (half of v7-v8's
        ///      27%) sends the route walk back;
        ///    - "using the even detail" in more than half of the indoor plans means the room test or
        ///      the exit rule is wrong;
        ///    - a median plan time above 30 ms, or the user noticing a hitch when the squad settles
        ///      indoors, sends MAX_ROUTES or the sampling down;
        ///    - the user seeing guards posted in the next room, facing a wall, or standing in a doorway
        ///      rather than beside it, sends the post scoring back.
        ///    Result (2026-11-09, its first raid, Lighthouse; evidence/2026-11-09-build-9-stuck-spawn):
        ///    no evidence either way. Every one of the raid's 15 guard plans was outdoors, so the indoor
        ///    planner never ran. That raid is the reason for v10.
        ///    Result (2026-11-09, two Reserve raids with v11; evidence/2026-11-09-build-11-reserve): 229
        ///    indoor approach plans, 176 used the approaches and 53 fell back to the even detail (30 open
        ///    room, 10 no post found, 10 too few routes, 3 no way out found). About 12% of indoor guard
        ///    places got no post (77 of 619 by the plan headers; falsifier at 14%). Median plan time 22 ms,
        ///    max 33 (falsifier: a median over 30 ms). No v9 falsifier fired, but each plan ran inside one
        ///    frame, 7-14 times a minute: that cost is what v12 spreads over frames.
        /// 10 (2026-11-09) Test build 10: bots stuck from spawn when the player stands off the navmesh.
        ///    Measured before it (evidence/2026-11-09-build-9-stuck-spawn, one Lighthouse raid ended by
        ///    Alt+F4): Infil spawned the player at point #13 ("Tunnel"). The 3 carry bots started 30 m away
        ///    on one spot (every earlier raid logged 0 m) and stayed there, crouched, the whole raid,
        ///    through teleport, regroup and the player walking off. All 15 guard plans had 0 posts.
        ///    Reading (inferred from the log, not proven): the player was off the navmesh. MCS sets a
        ///    follow target only when it finds a path to the player, and otherwise holds position; the
        ///    guard planner needs the player within 1.5 m of the navmesh.
        ///    Changed:
        ///    - Follow (McsBaseLayer.UpdateLeadNearMoveTarget, which also serves a guard bot with no
        ///      post): when neither a follow spot nor a path to the player works, the bot walks to the
        ///      closest spot it can reach toward the walkable point nearest the player (searched to
        ///      32 m), if that is at least 2 m closer than it is (C2Nav.TryClosestReachable,
        ///      Core/OffMesh.cs). Upstream held position for good.
        ///    - Teleport (CommandMgr.ForceTeleportCommandAction): with the player off the navmesh, the
        ///      bot lands on the walkable point nearest the player instead of at their feet, where it
        ///      could never move again.
        ///    Diagnostics: "off navmesh:" lines when the player has been off the navmesh for 3 s and
        ///    when they are back (OffMeshWatch; written whether or not the diagnostic log is on); with
        ///    the diagnostic log on, "reach:" lines for a bot's first fallback walk or its staying put,
        ///    a "teleport:" line, and "; you are off the navmesh (...)" on a plan header with fewer
        ///    posts than bots. The summary tool prints these from v10.
        ///    Pooling: UNRESTRICTED for everything earlier builds measure. The fallback runs only where
        ///    earlier builds left a bot with no move target at all, and no existing line changed format
        ///    except that plan-header suffix, which appears only with the player off the navmesh.
        ///    Falsifiers:
        ///    - a raid at Infil's Lighthouse point #13 (the Infil "Spawning at #13" line) with no
        ///      "off navmesh:" line means the player was on the navmesh there and the reading above is
        ///      wrong: look for another cause of the stuck bots;
        ///    - the user seeing a bot walk away from them, or a "reach:" walk whose spot is farther from
        ///      the player than the bot started, sends the fallback back;
        ///    - bots that again sit still for a whole raid with "reach: ... stays put: no path from the
        ///      bot" mean the bots themselves were off the navmesh (spawn snapping), which v10 does not fix.
        ///    Result (2026-11-09, one Factory raid with v10; evidence/2026-11-09-build-10-factory): no
        ///    "off navmesh:" episode. The bots spawned inside the chemical vat, a navmesh piece with no
        ///    way out that the user traced to the Expanded NavMesh mod, not MCS. v10 logged 3 "reach:"
        ///    walks from 7 m toward a spot 2 m from the player, which (a partial path ends on the bot's
        ///    own navmesh piece) was presumably still inside the vat; the user's teleport freed them.
        ///    No falsifier fired. The same raid was build 9's first indoor test: 12 of 137 indoor guard
        ///    places (9%) got no post (v7-v8 27%; falsifier at 14%), 5 of 73 indoor plans fell back to
        ///    the even detail, median plan time 20 ms (max 28). No v9 falsifier fired. Not a falsifier
        ///    but noted: 106 of 110 approach posts had no cover (v7-v8 105 of 173).
        /// 11 (2026-11-09) Test build 11: combat stances (Core/Stance.cs), the first part of the command
        ///    overhaul the user specified on 2026-11-08, with their answers of 2026-11-09.
        ///    Changed:
        ///    - Four stances replace Engage Enemy, Engage Enemy Wrecklessly, the allowed-personalities
        ///      setting, "Engage: longest order" and "I see the enemy: also engage". A Stance submenu
        ///      under Combat sets them: from the Team menu for the squad (saved to the "Stance" setting,
        ///      so it carries over), from a bot's own menu for that bot this raid only.
        ///    - Passive: SAIN's decisions become None (hold fire, let enemies pass) until a carry bot or
        ///      the player is shot at, or the player fires at an enemy ("Passive fights when you shoot",
        ///      default on); then the squad fights until it leaves combat. Normal personality.
        ///    - Defensive (the default): v10's behaviour, Normal personality, no grenades.
        ///    - Aggressive: Chad, the old Engage Enemy tactics (flank legs, covering fire) whenever SAIN
        ///      fights, chasing free within 100 m of the player ("Aggressive leash"), then back to 50 m.
        ///    - Hyper-aggressive: GigaChad or Wreckless, the old reckless rush, no leash.
        ///    - Grenades only in Aggressive and Hyper-aggressive (SainGrenadePatch on SAIN's
        ///      GrenadeThrowDecider.GetDecision, plus a ThrowGrenade-decision backstop).
        ///    - Hold Position now also binds the aggressive stances (an Engage order used to ignore it).
        ///    - Only a flank leg keeps the C2 layer off regardless of squad mode (an Engage order did for
        ///      its whole length), so Aggressive bots still follow out of combat.
        ///    Diagnostics (diagnostic log): each bot's stance at its first decision and every change,
        ///    stance orders, Passive releases with their cause and returns to holding fire, the first
        ///    held grenade throw per bot per stance, and the stance on "chase cut" lines. The summary
        ///    tool prints these from v11.
        ///    Pooling: a Defensive-only raid pools with v10 for everything v10 measures, except
        ///    personality counts (v10 kept SAIN's roll among Normal, Chad, GigaChad and Wreckless; v11
        ///    Defensive is Normal for every bot) and grenade throws (none now). Raids with any other
        ///    stance do not pool with earlier builds for chase cuts, distances from the player or
        ///    combat outcomes; split them by stance.
        ///    Falsifiers:
        ///    - a carry bot throwing a grenade in Passive or Defensive (seen, or a carry-bot grenade in
        ///      Raid Review while every bot was in those stances) means a throw path the patch misses;
        ///    - a Passive squad shooting with no "passive: ... released" line before it, or never
        ///      returning fire after a "released" line, sends the Passive gate back;
        ///    - an Aggressive bot logged chasing beyond 110 m of the player, or bots in any stance no
        ///      longer following the player out of combat, sends the leash or the C2 gate change back;
        ///    - the user finding Defensive fights noticeably different from v10 (other than no grenades
        ///      and every bot on Normal) means a v11 change leaked into Defensive.
        ///    Result (2026-11-09, two Reserve raids with v11; evidence/2026-11-09-build-11-reserve): the
        ///    user found Defensive and Aggressive working; Passive was not tried (no "passive:" line). All
        ///    16 squad stance orders applied (Aggressive from 05:18 to 16:15 in one raid, from 22:08 in the
        ///    other). The grenade patch held 6 throws, 2 for each of the 3 bots, in Defensive. All 27 chases
        ///    cut were in Defensive, at 43 m or less; none was cut in Aggressive, which logs a cut only past
        ///    its 100 m leash. Three carry bots died (13:39 in one raid; 06:43 and 22:20 in the other). No
        ///    v11 falsifier fired. The same raids' stutter check is what led to v12.
        ///    Result (2026-11-24, seven raids with v16; evidence/2026-11-24-build-16-customs-factory, build-16-analysis.txt 5a):
        ///    the leash falsifier ("an Aggressive bot logged chasing beyond 110 m of the player") FIRED. In Customs raid 1
        ///    ifdian_c0d8c, set to Aggressive at 23:47.6, ran a flank leg from 23 m out toward a point about 90 m beyond its last
        ///    leg's (24:45.5) and was 105 m from the player when it ended; Break off pulled it back at 108 m and 158 m, each time
        ///    giving up after about 20 s with the bot still 80-160 m away; a NEW flank leg began at 25:21.4 with the bot 137 m
        ///    out; "chase cut at 222 m (Aggressive)" at 26:53.9 is the only Aggressive chase cut in any evidence folder; the bot
        ///    was 239 m away when the raid ended. The range veto did not fail: flank legs, which set the decisions to None, and
        ///    Break off's fixed 20 s clock went round it. Fork v17 fixes both.
        /// 12 (2026-11-18) Test build 12: the guard planner stops holding a frame, the fork times its own
        ///    work, and carry bots wear markers that show in ECOTI's thermal view and in night vision.
        ///    Measured before it:
        ///    - Two Reserve raids with v11 (evidence/2026-11-09-build-11-reserve; the user felt
        ///      micro-stutters at fight moments): 229 indoor plans, median 22 ms, max 33, each inside one
        ///      frame (a frame holds 16-25 ms), 7-14 a minute while the squad guarded or fought, mostly
        ///      from the player moving 4 m.
        ///    - The Frame Hitch Recorder's five record files (stutter-investigation/evidence, 2026-11-11 to
        ///      2026-11-17). Seven calls of MiyakoCarryServiceClient.Update took 40 ms or more (43-177 ms).
        ///      All came 91-1438 s into a raid, none at its start, so CommandMgr.OnRaidStarted's navmesh
        ///      triangulation is not the cause; each sat in a frame with exactly one garbage collection (the
        ///      managed heap shrank 24-738 MB). That Update is four per-frame methods of the plugin
        ///      (GameLoop, CommandMgr, FormationDataMgr, HighlightMgr), so it says a collection began
        ///      there, not that the fork's code was slow. Nine BotOwner.UpdateManual calls of 20 ms or more
        ///      on carry bots: five in load frames of 475-747 ms (bots spawning), two with a collection in
        ///      the frame (86 and 108 ms) and two in ordinary frames, 26.7 ms (Woods, 2079 s; no guard plan
        ///      in the fork's log within a minute either side, so not the planner) and 46.1 ms (Lighthouse,
        ///      198 s; the diagnostic log was off). Nothing in the records ties a carry bot's long update to
        ///      the planner; the timing below is how to find out.
        ///    Changed:
        ///    - The guard planner is made in small steps (GuardPlanner.PlanSteps) that TeamModes.Pump runs
        ///      3 ms a frame, called from GameLoop.Update (setting "Guard: planning time per frame";
        ///      Core/PlanSlicer.cs, Core/PlanScheduler.cs). Until the finished plan arrives (7-9 frames for
        ///      an indoor plan by the planner harness's cost model, not measured) the bots keep their
        ///      posts, or follow the player where there are none. A plan job keeps its own lists, so a Defend
        ///      Me plan made between two of its steps cannot disturb it. Every decision is v9-v11's: the
        ///      planner harness (harnesses/mcs_fork_planner) runs build 11's planner and this one on the same
        ///      fake worlds and random numbers and requires identical posts (158 scenarios, four ways each,
        ///      also interleaved with other plans), and its mutation runner proves the harness fails when a
        ///      decision or the isolation is broken. Defend Me plans and shifts are still made in one frame.
        ///    - The fork times its own heavy work per frame (Core/FrameCost.cs, C2Sain/ForkCost.cs): the
        ///      planner's slices, Defend Me plans and shifts, the flank spot search, the closest-reachable
        ///      fallback, follow-spot picks, the two Harmony patches that run inside SAIN every frame (bush
        ///      sight, decision filter) and the markers. Each has its own F12 switch ("Timing: ..."), off by
        ///      default, and records only while the diagnostic log is on. The log gets each frame where the
        ///      timed work reaches the threshold ("Timing: log frames over", 2 ms) and a summary when the
        ///      raid ends. A call's time excludes the timed calls inside it. The frame number is Time.frameCount,
        ///      the recorder's "frame" (give or take one).
        ///    - Carry bots wear two markers (C2Sain/StrobeMarkers.cs, Core/StrobeRules.cs), each switched in
        ///      F12 and both on by default, with no menu order (the user's choice): a thermal ID beacon over
        ///      the head whose heat pulses hot and cold every 2 s (ECOTI reads no side or team; the beacon
        ///      carries the heat value ECOTI's shader reads and is drawn only by ECOTI's thermal cameras),
        ///      and an IR strobe light over the head that blinks in a double flash every 1.5 s and shines
        ///      only with night vision on (EFT's IkLight, scaled by BorkelRNVG). ECOTI and its files are
        ///      untouched.
        ///    Diagnostics: the plan lines gain timing ("; 22 ms in 8 frame(s), worst frame 3.4 ms (scan 2.1,
        ///    routes 17.4, posts 2.5), ready 0.15 s after it began" on an indoor plan's line, a "plan timing:"
        ///    line on any other), "fork cost:" and "fork cost summary:" lines for the Timing switches that are
        ///    on, and a "markers: made for ..." line per bot. The summary tool prints these from v12.
        ///    Pooling: what bots decide pools with v9-v11, since the plans are the same. Two things differ:
        ///    a plan reaches the bots up to about 0.3 s after it was asked for, and an indoor plan's time is
        ///    now "N ms in F frame(s), worst frame W ms": N compares with the "; N ms" of v9-v11 (work), the
        ///    worst frame is what a frame felt. Frame-time figures from before and after v12 are not
        ///    comparable for the bots' own cost: the planner moved and the markers add objects.
        ///    Falsifiers (written before any v12 raid):
        ///    - a plan whose worst frame passes 6 ms in the log, or a timed planner frame of 6 ms or more
        ///      with the planner switch on, sends the step sizes down;
        ///    - bots standing on their old posts for more than half a second after the player stopped, a
        ///      median "ready after" over 0.4 s, or indoor guard places without a post at 14% or more
        ///      (v9-v11: 9-27%, 12% on Reserve) sends the budget up or the slicing back;
        ///    - a "markers: switched off ... after an error" line, or any plan job exception in the log,
        ///      is a bug to fix before anything else;
        ///    - the first raid with the thermal switch on showing no dot over a carry bot through ECOTI means
        ///      the heat-by-property route is wrong (check the "markers: made" line's layer and skin shader
        ///      first); a dot seen with the naked eye or through plain night vision means the per-camera
        ///      gating is wrong; a blink the user cannot tell from an enemy's heat means the pattern or size
        ///      changes;
        ///    - "Timing: carry bot markers" showing 1 ms or more a frame sends the per-camera step back;
        ///    - a long frame (40 ms or more) inside a carry bot's UpdateManual in the recorder, with every
        ///      Timing switch on and no "fork cost:" line at its frame number (give or take one), means the
        ///      fork's cost is in something not timed: add that kind.
        ///    Result (2026-11-18, the user's first raid with v12: Interchange, one carry bot, the user closed the
        ///    game by force about 48 s into it, so it has no raid-end lines; evidence/2026-11-18-build-12-first-raid):
        ///    - Planner: 6 guard plans, all outdoors (no indoor plan ran, so the indoor slicing and the indoor
        ///      no-post rate are untested). Work 0-17 ms (median 2; the 17 ms one was the raid's first plan), 1-8
        ///      frames, worst frame 0.4-4.6 ms (median 2.0; falsifier 6 ms), ready 0.00-0.13 s after it was asked
        ///      for (median 0.01 s; falsifier 0.4 s). No Timing switch was on, so there are no "fork cost:" lines.
        ///    - No "markers: switched off" line and no exception naming MCS or the fork in BepInEx's log, the
        ///      Unity log or the game's errors.log (689 entries, none about MCS or the fork).
        ///    - Markers, from the user's report and two screenshots (a GPNVG-18 with ECOTI, Outline mode): the
        ///      thermal beacon was drawn by ECOTI's thermal view and pulsed hot and cold, and did not show with the
        ///      ECOTI clip-ons off; the IR strobe showed through night vision. So the heat-by-property route works
        ///      (v12 falsifier not fired) and the beacon was not seen through plain night vision. A check with
        ///      night vision off was not reported. Four things were wrong, all changed in v13: the IR light lit
        ///      the scene like a ceiling lamp (the setting was 6 m, and BorkelRNVG, whose IR flashlight multipliers
        ///      are 2 and 1.5 here, made it 12 m and 2.25); its 0.12 s flashes were too long beside a fire alarm's
        ///      quick flash; it was still seen with ECOTI's thermal on the goggles; and the beacon hung above the
        ///      character instead of sitting on it (0.4 m above the head bone; a helmet's top is about 0.2 m above
        ///      it, from the screenshots).
        ///    Second result (2026-11-18, the user's raid with v13, whose planner is v12's: Interchange, 61 minutes of log
        ///    clock, 26 of them paused with the in-game pause mod, one carry bot; evidence/2026-11-18-build-13-first-raid):
        ///    the first indoor plans in the game. 219 plans with
        ///    timing, 201 indoors and 18 outdoors. Indoors: work median 33 ms (max 53), 13 frames (max 24), worst
        ///    frame median 3.2 ms (max 7.4), ready 0.26 s after it was asked for (max 0.46). All 219: worst frame p99
        ///    4.2 ms; ready median 0.25 s, p99 0.43 s.
        ///    - The first falsifier FIRED once: one plan's worst frame passed 6 ms (7.4 ms at 06:18, an indoor plan
        ///      that took 52 ms in 18 frames), 1 of 219. Not acted on in v14: v14 changes no decision or timing a
        ///      bot has, so the keep-up report from the same raid (sent to the bot behavior session) is not
        ///      confounded. The step sizes come down in a later build if that session finds the planner involved or the
        ///      6 ms frames recur.
        ///    - Not fired: the median "ready after" is 0.25 s (falsifier 0.4 s), though 10 of 219 plans (4.6%) took
        ///      longer than 0.4 s, the longest 0.46 s; indoor guard places without a post were 8 of 201 (4%; falsifier
        ///      14%). Bots standing on their old posts for more than half a second after the player stopped: not
        ///      measured. No plan job exception and no "markers: switched off" line.
        /// 13 (2026-11-18) Test build 13: the carry bot markers, after the user's first test of build 12.
        ///    Measured before it: the Result of v12 above, with ECOTI 3.5.1's code (Coti.Client.dll IL) and
        ///    BorkelRNVG's (IkLightAwakePatch), both read 2026-11-18.
        ///    Changed:
        ///    - The IR strobe is a plain red point light of the fork's own, not EFT's IkLight. BorkelRNVG's
        ///      IkLightAwakePatch multiplies an IkLight's range and brightness by its IR flashlight multipliers
        ///      (2 and 1.5 in the user's com.borkel.nvgmasks.cfg) and again whenever those settings change, so v12's
        ///      light was not the 6 m and 1.5 set. The new light is as set: reach 1 m (setting IrRadius), brightness
        ///      3 (IrBrightness). By Unity's built-in point-light fall-off, roughly 1/(1+25(d/reach)^2), that is
        ///      strong within about a quarter of a metre and gone at 1 m: the helmet and shoulders, not the
        ///      scene (an estimate, not measured). The fork switches the light on only while night vision is on, the
        ///      pattern is in a flash and the rule below allows it. Brightness and reach follow their settings
        ///      within 0.25 s (v12 remade the lights).
        ///    - The double flash is two 0.05 s flashes 0.10 s apart every 1.5 s (v12: 0.12 s flashes 0.16 s
        ///      apart). 0.05 s is three frames at 60 fps and still one at 25. A frame longer than 50 ms can skip a
        ///      flash.
        ///    - The IR strobe stays off while ECOTI's thermal view is up on the goggles (setting IrHideUnderEcoti,
        ///      default on; a thermal view cannot see an IR light). Core/EcotiProbe.cs reads the static bool
        ///      Coti.Client.CotiState.Active by reflection ten times a second; it is true while the goggles' thermal
        ///      is shown. Not used: "a camera named Coti... rendered", because ECOTI's 1x camera also renders for a
        ///      powered thermal riser on the held weapon, aimed or not (CotiCameraDuty.OneX), which would hide the
        ///      strobe all the time for a player who keeps a riser on. A riser's scope view is not covered: its lens
        ///      is heat only. If ECOTI is absent or its state cannot be read the strobe is simply not hidden.
        ///    - The beacon and the IR light sit on the helmet: 0.24 m above the head bone (setting MarkerHeight; v12
        ///      0.4), the beacon 0.15 m wide (BeaconSize; v12 0.22). The helmet top is estimated at 0.2 m above the
        ///      head bone from the screenshots, so a marker may sink a little into the helmet or hang a little over it.
        ///    - Four settings with new defaults were renamed, because a BepInEx entry keeps the value in the file
        ///      and a changed default would not have reached an install that holds v12's: StrobeHeight to
        ///      MarkerHeight, StrobeSize to BeaconSize, StrobeIrIntensity to IrBrightness, StrobeIrRange to
        ///      IrRadius. The old entries stay in the file, unread.
        ///    Diagnostics: "markers: made for ..." says "reach" where v12 said "range"; with the diagnostic log on,
        ///    "markers: ECOTI thermal state: ..." (once a raid: where the state is read from, or why it cannot be)
        ///    and "markers: ECOTI thermal view on/off; the IR strobe is hidden/shown again" at each change. The
        ///    summary tool prints these from v13.
        ///    Pooling: UNRESTRICTED for everything v12 measures. No decision a bot makes changed; the markers and
        ///    their own log lines did (the wording of "made for" aside, no record field was repurposed).
        ///    Falsifiers (written before any v13 raid):
        ///    - the IR flash still lighting the ground or walls a few metres round the bot (the user's eye), or
        ///      not visible at 30 m through night vision, sends IrRadius and IrBrightness back (down, or up);
        ///    - the IR strobe flashing through ECOTI's thermal on the goggles while the setting is on and the log
        ///      has "ECOTI thermal view on" means the hiding is wrong; no "ECOTI thermal state: read from ..."
        ///      line (the log says "not loaded" or "no class ..." instead) means ECOTI's state could not be read,
        ///      and the rule needs a different source;
        ///    - the IR strobe missing with night vision on and no ECOTI thermal on the goggles means the hiding
        ///      fires when it should not (look for "ECOTI thermal view on" with the clip-on switched off);
        ///    - the beacon still hanging clear above the helmet, or sunk so far into it that its outline is
        ///      lost (the user's eye), changes MarkerHeight; a beacon too small to see through ECOTI at 100 m
        ///      changes BeaconSize;
        ///    - a "markers: switched off ... after an error" line is a bug to fix before anything else.
        ///    Result (2026-11-18, the user's first raid with v13: Interchange, 61 minutes of log clock of which 25.9
        ///    were a pause with the in-game pause mod (07:42.6-33:38.1), one carry bot, a GPNVG-18 with ECOTI in
        ///    Outline mode; evidence/2026-11-18-build-13-first-raid):
        ///    - The probe worked in the game: "markers: ECOTI thermal state: read from Coti.Client.CotiState.Active",
        ///      and the goggles' thermal went on 6 times and off 5 times in the log, the IR strobe hidden and shown
        ///      again with it. No v13 falsifier on the probe or the hiding fired. The user: "The two markers are
        ///      correctly differentiated now."
        ///    - "Timing: carry bot markers" was on: 737,270 calls in 265,553 frames, 2.79 s in all (0.08% of the
        ///      3,693 s the log clock covers, paused time included), mean 0.00 ms a call, worst call and worst frame
        ///      0.4 ms (falsifier 1 ms a frame, not fired).
        ///      No "markers: switched off" line and no exception naming MCS or the fork (676 errors.log entries, none
        ///      about MCS or the fork).
        ///    - The IR strobe is "nearly there": the 1 m reach is fine, but it is "too dim to notice unless you're looking
        ///      very hard for it". The first v13 falsifier fired in its "up" direction (brightness 3 was too low). The
        ///      user's config also held MarkerHeight 0.18 by the end of the session (default 0.24), which put the IR
        ///      light, which rode at the same height, inside the helmet (a helmet's top is about 0.2 m above the head
        ///      bone), where a point light lights hardly anything; the cause of the dimness is therefore two things at
        ///      once and cannot be separated from this raid.
        ///    - The thermal beacon "is a bit hard to recognize due to its position above the head and its misalignment
        ///      with the skeleton", after the user had lowered MarkerHeight to 0.18. The v13 falsifier "the beacon still
        ///      hanging clear above the helmet" fired in spirit: the fix is not another height but a marker that is
        ///      visibly part of the body. Their proposal, a tall pole from the body like the flag pole on some shopping
        ///      carts with a barber's pole pattern and a choice of designs in F12, is v14.
        ///    - Also reported, for the bot behavior session (not changed here): the bot struggles to decide to keep up
        ///      with the player on the move. That session's diagnosis is evidence/2026-11-18-build-13-first-raid/
        ///      keep-up-analysis.txt. The first count passed on, "53% of the raid in Mcs:TooFar", included the
        ///      25.9-minute pause; without it TooFar was 71% of the 9.8 minutes the bot spent following. The
        ///      stop-and-go (33 entries into TooFar at 8-9 m, 28 exits at 3-8 m) is the follow rules in place since fork
        ///      v1, not builds 11-13: 34 entries per 10 minutes of following against 7.5-81 on builds 7-11. The 7 s lag
        ///      before following from TooClose, the teleports and the 12 stands far behind are in that file.
        /// 14 (2026-11-18) Test build 14: the carry bot markers again, after the user's first test of build 13.
        ///    Measured before it: the Result of v13 above and the second Result of v12 (the first indoor plans in
        ///    the game). Markers only: no decision or timing a bot has changed.
        ///    Changed:
        ///    - The thermal marker is a tall thin pole standing on the helmet (setting PoleLength, default 1 m; the foot is
        ///      MarkerHeight above the head bone, default 0.18, the user's own tuned value), so it is visibly part of the
        ///      body instead of a box floating above it. ECOTI's heat shader draws a renderer hot or not at all and its
        ///      overlay shows every hot pixel at full strength (research B2), so a design is only where the pole is hot at
        ///      each moment. The pole is at most six small hexagonal boxes (C2Sain/ThermalPole.cs), one per hot
        ///      section, switched on only for ECOTI's thermal cameras as before; a section that is not hot is not drawn.
        ///    - Seven designs, chosen in F12 (setting ThermalDesign), computed in Core/PoleDesigns.cs: BarberPole (the
        ///      default: three hot bands, each a sixth of the pole, slide up it, a stripe a cycle), RisingPulse (one band
        ///      of a quarter of the pole climbs in 70% of the cycle, then a dark pause), SeeSaw (lower and upper halves
        ///      take turns), PolePulse (the whole pole hot for half the cycle), Flag (a steady pole with a flag of 0.15
        ///      of its length, three times as wide, blinking at the top), SteadyPole, and Box (build 13's small box,
        ///      for comparison). One cycle is StrobeThermalPeriod seconds (default 1; v13's pulse was 2 s).
        ///    - The pole widens with distance (setting PoleWidenAtRange, default on) so it is never thinner than about
        ///      0.0016 rad from the player, roughly a pixel and a half of ECOTI's picture: 0.16 m at 100 m, at most
        ///      0.5 m. The width at close range is PoleWidth (0.08 m). The 0.0016 and the picture's size (about 1,000
        ///      rows over 50-75 degrees, so a row of 0.0008-0.0011 rad) are estimates from the research, not measured.
        ///    - The IR strobe is white (setting IrColor; White default, Red is v13's), with brightness 12 (v13: 3), and
        ///      its light is ForcePixel, so Unity cannot demote it to a vertex light near other lights. It has its own
        ///      height, IrHeight (default 0.32 m above the head bone, a little over a helmet's top), instead of riding at
        ///      the pole's height. Reach (1 m, the user: "the radius is fine") and the 0.05 s double flash are unchanged.
        ///      The sizes are estimates: at the same distance and reach, brightness 12 lights a surface 4 times as
        ///      strongly as 3 does, and white carries about three times the luminance of red if night vision weighs
        ///      colour channels as a luminance does (not verified for BorkelRNVG), so about 13 times v13's red 3 at
        ///      most; the light also sits 0.14 m higher, clear of the helmet.
        ///    - Defaults that changed reach existing installs by a one-time migration instead of another rename:
        ///      ForkConfig.MigrateDefaults moves IrBrightness from 3 to 12 and StrobeThermalPeriod from 2 to 1 when the
        ///      file still holds the old default, once (hidden setting SettingsVersion, 14). A value anyone changed is
        ///      left alone; a user who had set exactly 3 by choice sees it change once.
        ///    - Removed: the smooth hot-and-cold pulse model (StrobeRules.ThermalCelsius and ThermalHotShare, the cold
        ///      temperature setting). The shader and overlay make heat all or nothing, so v13's pulse was always an
        ///      on-off blink whose duty cycle changed with the air temperature (about 51% at 15 C, 41% at 30 C); the
        ///      designs now say plainly when a section is hot.
        ///    Diagnostics: the "markers: made for ..." line now reads "thermal BarberPole 1 m tall on layer 8, skin
        ///    shader ..., IR strobe (brightness 12, reach 1 m, White, 0.32 m up)" (v13: "thermal beacon on layer 8 ...").
        ///    No record field was repurposed; the summary tool prints the text after the colon unchanged.
        ///    Pooling: UNRESTRICTED for everything v12 and v13 measure. No decision a bot makes changed, and the
        ///    markers' log lines keep their shape.
        ///    Falsifiers (written before any v14 raid):
        ///    - the IR flash still too dim to notice at ordinary follow distances (10-30 m) through night vision
        ///      with the new brightness and white light (the user's eye) means the light is not the way: next is a glow
        ///      sprite on the helmet (a flare that does not depend on lit surfaces), not a bigger reach;
        ///    - the IR flash lighting the ground or walls round the bot like a lamp again sends IrBrightness down;
        ///    - any sign of the white IR light with night vision off (the naked-eye check, never reported for v12 or
        ///      v13) means the gate is wrong: back to red and tighten it;
        ///    - no pole through ECOTI at all while the Box design shows (check the "made for" line first), or a pole
        ///      that flickers or vanishes beyond about 60 m with widening on (MinPoleAngle too small), or one that does
        ///      not look attached to the head (MarkerHeight), each sends that value back;
        ///    - a design that reads like an enemy's heat, or one the user cannot follow, is dropped from the list;
        ///    - "Timing: carry bot markers" showing 1 ms or more a frame sends the per-camera step back (v13: 0.4 ms
        ///      worst); a "markers: switched off ... after an error" line is a bug to fix before anything else.
        ///    Measured: nothing yet (no raid has run v14).
        /// 15 (2026-11-18) Test build 15: a carry bot keeps up with a player who is moving. Built on build 14 (the markers
        ///    are build 14's and untouched), so one install tests both.
        ///    Measured before it (evidence/2026-11-18-build-13-first-raid/keep-up-analysis.txt: the user's raid with v13,
        ///    35.5 minutes of raid clock with the 25.9-minute pause left out, 9.8 minutes of following, one carry bot):
        ///    - 33 entries from Mcs:Default into Mcs:TooFar at 8-9 m (33.6 per 10 minutes of following; builds 7-11:
        ///      7.5-81), 28 exits back at 3-8 m, TooFar 71% of the following time, 10 TooClose and 31 Partoling entries
        ///      (10 and 32 per 10 minutes). The cause, from the code and not seen in the game: the walk's spot is picked
        ///      once, 1.5-4 m from where the player stood, and never refreshed, because BigBrain asks the layer for a new
        ///      action only when EndGoToPoint ends the walk (arrival, 6 s without a 2 m move, a threat); the bot arrives
        ///      3-8 m behind a player who has walked on and holds until the gap is 8 m again.
        ///    - A crouching or slow-walking player (the user plays both ways) was followed at their own pace within 50 m
        ///      with no sprint (GoToPointLogic's speed copy), and a prone player gave the bot target speed 0, so it
        ///      could not close any gap.
        ///    - 12 stands of 5-28 s in Mcs:TooFar 30-146 m from the player, in the open, with no mover state in the log;
        ///      most began just after a hand-over from the Guard layer or SAIN's Combat layer. Three real jumps (the
        ///      user's Force Teleport at 43:15.0 and probably 59:20.0, MCS's own 30 s teleport at 60:55.3) and, after two
        ///      of them, a 7 s stand in Mcs:TooClose at 0 m (1 s before CheckStuck runs again plus the 6 s exit).
        ///    The user's answers (2026-11-18): the jumps at 43:15 and probably 59:20 were their Force Teleport; they move
        ///    both crouched and with the walk speed turned down; sprinting to catch up is fine ("the enemy AI can't hear
        ///    the sound of other bots, only the players'").
        ///    Changed, all behind the setting "Follow: trail while you move" (McsFork/FollowTrail, default on; off keeps v14's
        ///    rules exactly), logic in Core/FollowTrail.cs:
        ///    - Trail while the player moves. A bot beyond the follow distance (8 m) starts walking and keeps trailing.
        ///      While it walks (McsBaseLayer.EndFollowWalk, once a frame) its spot is replaced, at most once a second, when
        ///      it has gone stale (more than 4.5 m from the player), and at once when the bot has reached a stale spot, by
        ///      a new C2Nav.TryPickFollowSpot pick where the player is now (the "in the player's space" rule is unchanged).
        ///      The walk ends, and the bot holds, only when the bot is within the stop distance (0.55 x the follow distance,
        ///      2.2-4.5 m: 4.4 m by default) and the player has been slower than 0.25 m/s (their velocity) for 1 s, or when
        ///      the bot has reached a good spot with the player slow. Within 2 m of the player the bot first steps back to
        ///      its spot (v14's Mcs:TooClose), so a walk is not ended and begun again every frame.
        ///    - Catch up at full speed (GoToPointLogic). Beyond the follow distance the bot sprints, the game's own rule
        ///      for a walk with no pose copy (it sprints while 5 m or more from its spot), whatever the player's pose or
        ///      speed setting, from 8 m until it is within the release distance (0.7 x the follow distance, 2.5-6.5 m:
        ///      5.6 m); only then does it copy a crouching or slow-walking player's pose and speed, or a prone player's
        ///      stillness. v14 copied them within 50 m. A prone player can no longer freeze a bot that is behind.
        ///    - Re-path after a stall. A bot walking to a spot it has not reached that has not moved 0.3 m in 2 s gets a
        ///      new spot, a lying bot is told to get up, and the mover is handed the navmesh path MCS computes itself
        ///      (BotOwner.GoToByWay, as MCS's melee logic does), which does not depend on the mover's own core-point path
        ///      finder or its start core point; with no complete navmesh path the mover's own path is forced. Again after 4 s;
        ///      after 6 s the walk ends and starts again (v14 waited 6 s and then restarted the same way). A bot copying a
        ///      prone player stands on purpose and is never re-pathed. MCS's own 30 s teleport (20 m or more away) is kept.
        ///    - After a teleport (MCS's own, or the Force Teleport command) the next walk starts on the navmesh route at
        ///      once, and the stall wait is 1 s instead of 2 for 4 s, so the bot does not stand 7 s as in the v13 raid.
        ///    Unchanged: the brain reasons Mcs:Default, Mcs:TooFar, Mcs:TooClose, Mcs:Partoling (the stats tool reads them),
        ///    the follow-distance setting's meaning as the start distance, Partoling, formation following, escorts and
        ///    every other walk (they keep EndGoToPoint's rules), and the markers.
        ///    Diagnostics, with "Debug: diagnostic log" on, in the style of the other watches (C2Sain/FollowWatch.cs):
        ///    - "follow stall:" once when a bot has stood still 3 s on its walk to you (not arrived, or at a stale spot):
        ///      its distance from you, from its spot, the spot's distance from you, whether it counts as arrived, the
        ///      navmesh path status to the spot, the mover's state (path, moving, paused, sprinting, lying, blocked, the
        ///      mover's state name, target speed, path age), the speed rule in force and your pose and speed; and once more
        ///      when it ends (moved again, teleported, stopped, interrupted) with its re-paths and give-ups.
        ///    - "teleport: MCS moved X to you after it stood still N s, M m from you" for each MCS auto-teleport, and
        ///      "teleport: Force Teleport command: X was M m from you; mover: ..." for each Force Teleport command, so a
        ///      later analysis can tell them apart. tools/mcs_follow_stats.py counts both and the stalls.
        ///    Pooling: follow-state counts from v15 do not pool with v14 and earlier. Entries from Default into TooFar,
        ///    TooFar's share of the following time, the length of TooFar stretches and the "standing in TooFar" reports mean
        ///    something else now (a trailing bot stays in TooFar while the player moves; it is not stop-and-go). Compare v15's
        ///    "follow stall:" and "teleport:" lines, which v14 and earlier do not have, only with other v15 raids. Everything
        ///    else (guard plans, hearing, the markers, the planner's timing) pools UNRESTRICTED with v12-v14: no decision
        ///    outside the follow walks changed, and no record field was repurposed or removed.
        ///    Falsifiers (written before any v15 raid):
        ///    - in a raid with 5 minutes or more of following where the player walks a lot, Default->TooFar entries above
        ///      10 per 10 minutes of following (v13: 33.6) mean trailing does not hold: check "follow stall:" lines and
        ///      whether the bot's walk keeps ending (the stats tool's TooFar -> Default exits);
        ///    - a stand of 5 s or more in Mcs:TooFar (an "open ground:" or "frozen view:" line) with no "follow stall:" line
        ///      for the same bot within 3 s of its start means the stall report misses a cause: the bot is standing in
        ///      something other than a mover stall, and the lines around it say what;
        ///    - more than a third of the "follow stall:" lines ending as "the follow ended" or with 2 or more give-ups, or
        ///      any stall over 15 s that was not a teleport, mean the re-path does not free the mover; the mover state in
        ///      the line names what it does instead;
        ///    - a "follow stall:" line within 5 s after a "teleport:" line means the bot did not start walking at once,
        ///      and the navmesh route after a teleport is not enough;
        ///    - TooClose entries above 20 per 10 minutes of following (v13: 10) or Partoling above 60 (v13: 32) mean the
        ///      trailing bot crowds the player or jitters at its stop distance: stop and release distances go up;
        ///    - the user seeing the bot run ahead of them, into them, or sprint around them, or a bot that never holds
        ///      still while they stand, means the release distance, the stop distance or the 0.25 m/s test is wrong;
        ///    - "Timing: follow spot picks" showing a mean of 1 ms or more a call, or a frame of 3 ms or more, with the
        ///      bots trailing (about one pick a second each) sends the re-aim rate down;
        ///    - any exception naming McsBaseLayer.EndFollowWalk, FollowTrail or FollowWatch is a bug to fix before anything else.
        ///    Measured (2026-11-24, seven raids with v16, which acts as v15 unless the game's velocity reads zero or the code throws;
        ///    evidence/2026-11-24-build-16-customs-factory, build-16-analysis.txt sections 2 and 3; 46.3 bot-minutes of following,
        ///    31.4 on Customs and Interchange and 14.9 on Factory):
        ///    - Following: Default->TooFar 2.6 per 10 minutes of following (morning 2.2, Factory 3.4; v13 33.6; builds 7-11 7.5-81).
        ///      The one raid with 5 minutes or more of following per bot (Customs raid 2, 7.4 and 8.2 minutes) had 2.7 and 2.4.
        ///      TooClose 6.3 per 10 minutes (v13 10.2) and Partoling 7.6 (v13 31.6).
        ///    - Far behind and teleports: no stand in Mcs:TooFar far behind (v13 had 12, 30-146 m out); of 36 TooFar stretches of 25 s
        ///      or more, 26 ended 1-5 m from the player and 10 when the Guard layer or SAIN's Combat layer took over. 0 of MCS's own
        ///      30 s teleports (v13 had one).
        ///    - Stalls: 10, of 3-5 s each; 7 ended with the bot moving again and 3 when another layer took over (SAIN's Combat layer
        ///      twice, the Guard layer once); 14 re-paths, 0 give-ups, 0 teleports.
        ///    - Falsifiers: none fired, except "a stand of 5 s or more in TooFar with no follow-stall line", by its wording only: 5
        ///      bots with no guard post stood 1-4 m beside a shuffling player, and 1 stand began in SAIN's layer. No exception named
        ///      EndFollowWalk, FollowTrail or FollowWatch. The follow-spot timing was not measured ("Timing: follow spot picks" was off).
        ///    - The user (2026-11-24): no bot ran ahead of them, bumped into them, circled them or failed to settle when they stopped.
        ///    - Still wrong, and what v17 does about it: an Aggressive bot left 239 m behind (the v11 falsifier); a bot stranded off
        ///      the navmesh for 3 minutes; places on Factory the bots cannot reach; one bot that lost ground while trailing with no
        ///      line to say why.
        /// 16 (2026-11-18) Test build 16: build 15 with two safeguards and a startup line that names its commit. The user had already
        ///    copied build 15 (commit 6d8e7b40, DLL SHA-256 27e97d0c...) into the game when they were made, so the revision is a new
        ///    version: the two builds can act differently, and a log that says v15 must mean 6d8e7b40 alone. (A Reserve raid began on
        ///    build 15 at about 16:46 local on 2026-11-18 with the diagnostic log off: it has no v15 line with a clock.)
        ///    Changed:
        ///    - "The player is moving" is the larger of the game's velocity reading (Player.Velocity, the character controller's
        ///      velocity, read from the game's IL) and the speed measured from how far their position moved over 0.2 s
        ///      (Core/FollowTrail.ObservePlayer, setting UsePositionSpeed), so a velocity that reads zero in the game cannot make a
        ///      walking player look still and turn trailing back into stop and go. The harness cannot know what the game's
        ///      velocity reads; a stall line prints both readings.
        ///    - A fault in the new rules cannot break a bot: an exception in a follow walk's end check, in the re-path, in the speed
        ///      rule or in reading the player's speed is caught and logged ("... failed: ...", at most once every 30 s, with the
        ///      diagnostic log on or off), and MCS's own v14 rules take that walk or frame (C2Sain/FollowWatch.Fault). v15 had no
        ///      such guard: its end check runs inside BigBrain's per-frame check, which has no try/catch.
        ///    - The startup line reads "loaded: SAIN fights, MCS commands (assembly 1.1.4.100+<commit>)" (ForkInfo.BuildStamp), so a
        ///      log says which commit wrote it; the summary tool lists it among the other fork lines.
        ///    Pooling: UNRESTRICTED with v15 and with everything v12-v14 measure. Only a velocity that reads zero, or a fault, makes
        ///    v16 act differently from v15, and the follow-state counts of the two have the same meaning.
        ///    Falsifiers (written before any v16 raid): v15's all stand. Also:
        ///    - any "... failed:" error line from the follow code ("the follow walk's end check", "the follow re-path", "the follow
        ///      speed rule", "player speed") is a bug to fix before anything else: the bot fell back to MCS's own rules for that walk,
        ///      and the line says where the new rules broke;
        ///    - a stall line whose speed "as the bot counted it" reads 0.0 m/s while you were walking would mean even the position
        ///      measure failed (check Core/FollowTrail.ObservePlayer); one whose "by the game's velocity" reads 0.0 while the counted
        ///      speed does not shows the game's velocity cannot be trusted and the position measure was needed.
        ///    Measured (2026-11-24, the seven raids above; build-16-analysis.txt section 3): no "... failed:" line, so the fall-back to
        ///    MCS's rules never ran. In the 9 stall lines with the player moving (1.1-5.3 m/s) the game's velocity and the position
        ///    measure agreed within 0.2 m/s, and with the player still they read 0.0 and 0.2: the game's velocity reads correctly and
        ///    the position measure was not needed in these raids. v15's falsifiers: see the Measured line of v15.
        /// 17 (2026-11-25) Test build 17: recalls that bring every bot back, an Aggressive leash that holds, and bots that cannot stay
        ///    stranded. Built on build 16 (commit 9ef8ba9c) from miyako-carry-service/PLAN-BUILD-17.md (the bot behavior session's plan,
        ///    approved by the user on 2026-11-24). The markers, the guard planner, the follow trail's rules and Defend Me are untouched.
        ///    Measured before it (evidence/2026-11-24-build-16-customs-factory/build-16-analysis.txt, seven raids with v16; the user's
        ///    report: "bots running off and/or staying in fights/re-engaging in fights despite the Regroup and Break Off commands"):
        ///    - Customs raid 1: ifdian_c0d8c (Aggressive from 23:47.6) ran a flank leg ending about 90 m beyond its last one, was 105 m out
        ///      when it ended, was recalled at 108 m (25:01.2) and 158 m (25:26.6), each recall ending after about 20 s with the bot 80-160
        ///      m away, began a NEW leg at 25:21.4 with the bot 137 m out, logged "chase cut at 222 m (Aggressive)" at 26:53.9 and finished
        ///      the raid 239 m from the player (v11's leash falsifier).
        ///    - Factory night raid 3: 梦旋 logged "reach: ... stays put ... no path from the bot" at 05:35.4 and stayed crouched in SAIN's
        ///      cover for 3 minutes, until the user's Force Teleport at 08:49.8; A64 logged the same in Factory raid 2 (01:38.4).
        ///    - Factory: 12 "no path to you" walks (Customs 5) with the player never off the navmesh for 3 s; at 15:10.9-15:24.9 three bots
        ///      fell from 10-14 m to 38-41 m behind, their guard posts unreachable, and the user teleported all four. The seven raids held
        ///      8 Force Teleport commands moving 17 bots, 3 for navmesh problems and 1 for the trail.
        ///    - Customs raid 2 (16:38-16:55): one bot fell from 16 m to 40 m behind in 17.6 s while sprinting, its squadmate closed from
        ///      11 m to 2 m, and no line fell between those moments.
        ///    The causes, read from the code at 9ef8ba9c: Break off ended 20 s after it began whatever the distance (Core/BreakOff.Update);
        ///    Regroup only set follow intents, which C2Gate never looked at while the squad was in Combat; the Break off grace vetoed chase
        ///    decisions only, and a flank leg sets the decisions to None, so neither the grace nor the range leash saw it; flank points had
        ///    no limit relative to the player; the range leash vetoed chases and nothing else; a recall that timed out cleared the leash's
        ///    return state (StartGrace), as did every decision made while the C2 layer held the bot (a dummy distance of 0); nothing looked
        ///    at a carry bot's own place on the navmesh; MCS's 30 s teleport landed at the player's feet even with the player off the navmesh.
        ///    Changed (logic in Core/BreakOff.cs, LeashRules.cs, ReachWatch.cs, TrailGate.cs; the harness drives all of it):
        ///    A. Recalls. Regroup also begins a recall, as Break off does; both run in a fight and from any distance (C2Gate.BeginRecall).
        ///    - A recall ends when the bot ARRIVES (within the larger of "Break off: arrival radius", 3 by default, and 5 m: the recall
        ///      walk's spot lies up to 4 m from the player, which a 3 m test could not reliably meet) or has NOT GOT 2 m CLOSER to the player
        ///      for "Break off: give up when stuck for" seconds (default 20; before, seconds since the start). It never ends on a fixed
        ///      clock, so a bot 150 m out that keeps coming is never cut off. Another command that gives the bot a task (any intent in
        ///      C2Gate.C2TaskIntents: Go To Point, Hold Position, an escort, a loot or proxy task, Clear Area, a Force Teleport...) cancels
        ///      it; build 16's Cancel had no caller.
        ///    - The grace after a Break off or Regroup recall, arrived or given up, is 30 s (was 10; ForkConfig.MigrateDefaults, settings
        ///      version 15, moves a file that still holds 10). It vetoes chases in every stance as before and now also blocks flank
        ///      legs; when it starts SAIN's search is stopped once (SainBridge.StopSearch); shooting an enemy in view from where the bot
        ///      stands stays allowed. Only an ARRIVAL clears the leash's return state (StartGrace no longer does), and while a recall holds
        ///      the bot under C2 the leash's chase timer is forgotten but the return state kept (ChaseLeash.EndChase; DecisionPolicy).
        ///    B. The Aggressive leash holds ("Stance: Aggressive leash", 100 m; Hyper-aggressive keeps none, Break off and Regroup still work).
        ///    - No flank leg is planned during the grace, while the leash is returning the bot, when the bot is past 0.8 of the range from
        ///      the player, or when the enemy's last known position is past the whole range (LeashRules.CanPlanFlank). A flank point lies
        ///      within 0.8 of the range of the player (C2Nav.TryPickFlankSpot, LeashRules.FlankSpotAllowed). A running leg ends as
        ///      FlankEnd.Leash once the bot is past the range, and as FlankEnd.Recall when a recall begins or its grace runs.
        ///    - An Aggressive bot that stays beyond the range for 2 s begins a recall of kind Leash in any layer (C2Gate, after the recall
        ///      block and before the flank-leg check; not for a bot on a command of its own). It arrives at half the range (50 m) and no
        ///      grace follows it; chases stay vetoed until the bot is within 50 m through the return state, as before.
        ///    C. Stranded bots (C2Sain/ReachWatch.cs, polled from McsBrainLayer.IsActive: once a second per bot, never two bots in one
        ///      frame). A bot with no walkable point within 3 m of it, or no path from it to that point (the "no path from the bot"
        ///      test), for 4 s in a row is moved to that point with the shared teleport routine, in any squad mode; with none near it
        ///      is teleported to the player when the squad is not in a fight, and retried every 4 s in a fight. New setting
        ///      "Follow: put stranded bots back on the ground" (ReachSnap, default on). Not judged: a bot on a stationary weapon, being
        ///      healed, dead, or in the BTR (or with the player in it).
        ///    D. Bots that cannot reach the player. A bot 15 m or more away checks, once a second, for a complete path to the walkable point
        ///      nearest the player (bots within 15 m cost nothing). With none for "Follow: teleport near you after" seconds (FollowCatchUp,
        ///      default 10, 0 = off), the squad not in a fight (or the bot on a Break off or Regroup recall), no command of its own, a landing
        ///      point at least 10 m closer to the player than the bot, and 30 s since its last catch-up, the bot is teleported there. One
        ///      teleport routine (C2Sain/BotTeleport.cs) now serves MCS's four 30 s teleports, Force Teleport, C and D: MCS's 30 s
        ///      teleport lands on the nearest walkable point when the player stands off the navmesh, as Force Teleport has since v10. The
        ///      reach lines gain the positions of the bot, the player and the spot.
        ///    E. A "trail:" line (FollowWatch.LogTrail, TrailGate) while a bot walks to the player 12 m or more behind.
        ///    Deviations from the plan, found while building it (the bot behavior session should look at them):
        ///    - The plan's cause 7 (a timed-out recall clears the return state) had a second path it did not name: DecisionPolicy called
        ///      ShouldVeto with a distance of 0 on every decision while C2 held the bot, which clears the return state. Fixing only
        ///      StartGrace would not have kept it through a recall, so the C2 branch calls ChaseLeash.EndChase while a recall runs.
        ///    - Cancel: the plan said to keep the existing Cancel callers; there were none, so the gate cancels a recall when the bot gains a
        ///      task intent (C2TaskIntents), which covers every command that sends the bot elsewhere.
        ///    - The leash pull and the catch-up leave a bot on a command of its own alone (the same intent list); the plan listed that for
        ///      the catch-up only.
        ///    - The reach watch's snap and catch-up use Force Teleport's mover reset, not MCS's 30 s teleport's extra steps (a recalculated
        ///      way and a paused mover): Force Teleport is what freed the stranded bot in the raid. ReachWatch also skips a bot whose player
        ///      is in the BTR.
        ///    Diagnostics (diagnostic log; tools/mcs_follow_stats.py and mcs_fork_log_summary.py read them):
        ///    - "recall: <bot> started (Break off|Regroup|leash), N m from you", "... ended after S s: arrived N m from you; no chasing or
        ///      flanking for G s", "... ended after S s: gave up N m from you, T s without getting closer (best B m); no chasing or
        ///      flanking for G s" (a Leash recall's end line has no grace clause) and "... cancelled after S s by <what>".
        ///    - "flank leg ended: Leash" and "flank leg ended: Recall" join the existing reasons.
        ///    - "reach: <bot> was off the walkable ground for N s at (x, y, z); moved M m back onto it" (or "; teleported to you, K m away")
        ///      and "teleport: catch-up: <bot> could not reach you for N s, M m away; landed K m from you".
        ///    - The two "reach:" lines of v10 end with " [bot (x, y, z), you (x, y, z), spot (x, y, z)]" (spot "none" when the bot had no
        ///      path at all); the tools accept lines with and without it.
        ///    - "trail: <bot> is N m behind you (<reason>); it moved v m/s and you w m/s over the last S s; its spot: ...; path to the
        ///      spot: ...; mover: sprinting ..., sprint refused ..., state ...; speed rule: ..." every 2 s per bot while it walks to you
        ///      12 m or more behind (a follow walk or a recall walk).
        ///    - A new "Timing: reach watch" switch (CostReachWatch, default off) times the once-a-second check.
        ///    Records: no field repurposed or removed. The setting BreakOffTimeout keeps its key and default (20) but now means seconds
        ///    without getting closer, and BreakOffGrace's default moves from 10 to 30 (not a record: the settings text says so).
        ///    Pooling:
        ///    - POOLS with v15 and v16: the follow-state counts of an ordinary follow walk (Default->TooFar, TooClose, Partoling, stalls:
        ///      the follow rules are unchanged); guard plans, hearing, the markers and the planner's timing pool UNRESTRICTED.
        ///    - Does NOT pool with earlier builds: combat distances and chase cuts in raids with any Aggressive time (flank legs and
        ///      the leash changed); teleport counts (a new kind, the catch-up, and MCS's 30 s teleport lands on walkable ground);
        ///      recall outcomes (new lines; earlier builds have none).
        ///    Falsifiers (written before any v17 raid):
        ///    Recalls
        ///    - a recall that ends "gave up" while its "trail:" lines show the bot closing on the player means the progress rule is wrong;
        ///    - a "recall: ... started" line with no end line within 90 s means a recall can run forever (a raid's end or the bot's death
        ///      excepted);
        ///    - a chase decision or a flank leg from a bot whose grace is running means the grace misses a path (look for "flanking" lines,
        ///      or a brain change into a chase).
        ///    The leash
        ///    - an Aggressive bot more than 110 m from the player for more than 10 s in a row means the leash still leaks (check its
        ///      brain, flank and trail lines);
        ///    - a flank leg's point more than 0.8 x the range + 10 m from the player.
        ///    Stranded bots and catch-ups
        ///    - the same bot moved back onto the walkable ground twice within 30 s means the snap target is no better than where it was;
        ///    - more than 3 catch-up teleports per bot in one Customs raid, or the user seeing a bot teleported while it was walking up to
        ///      them, means the catch-up is too eager.
        ///    The user
        ///    - Break off or Regroup still ignored, in their words.
        ///    Still standing from v15
        ///    - Default->TooFar above 10 per 10 minutes of following in a walking raid.
        ///    Cost
        ///    - "Timing: reach watch" at a mean of 1 ms or more a call, or 3 ms or more in a frame, means it checks too often.
        ///    Gates that cannot see the game (what the harness does not reach): the navmesh queries, the teleport's mover calls, SAIN's search
        ///    stop and the brain layer hook run only in the game; TEST-BUILD-17.md lists what to watch for.
        ///    Measured: nothing yet (no raid has run v17).
        /// 18 (2026-11-25) Test build 18: a new Passive stance that never fires past a set range, and the old Passive renamed Reactive.
        ///    Built on build 17 (commit 0977c780) from miyako-carry-service/PLAN-BUILD-18.md (the bot behavior session's plan, written from
        ///    the user's request and answers of 2026-11-24). Following, recalls, the leash, the markers, the guard planner and Defend Me are
        ///    untouched; Defensive, Aggressive and Hyper-aggressive behave as in build 17.
        ///    The user's request (2026-11-24): "There's also the need for a new Settings command to make it so that the MCS bots cannot shoot
        ///    at enemies that are more than 15m away. There are more than a handful of quests where I need to selectively kill specific
        ///    targets and sometimes leave others alone, and when the Carry Bots take measures into their own hands, it causes me to lose out
        ///    on opportunities. One of the raids that should have been recorded was one on Reserve where I was trying to snipe enemies from
        ///    afar, and one of the Carry Bots stole a kill from me. Or, sometimes I just want to avoid combat altogether for a bit such as
        ///    if the raid timer is counting down and we need to get to extract immediately or if we're contributing to a fight that's not
        ///    worth the time."
        ///    Their answers: (1) beyond the range, even when shot at: "Never beyond the limit" (bots may take cover but never shoot past
        ///    it); (2) it is a stance, chosen from Team > Combat > Stance, and "Rename the current 'Passive' to 'Reactive'"; (3) when shot
        ///    at, the new Passive never fires until the user changes stance, except as (4) says; (4) within the range, "Shoot only if it
        ///    attacks first".
        ///    Measured before it: nothing; this is a feature, not a fix. The two checks the plan asked for, read in SAIN 4.5.1 with
        ///    cecil_il.ps1 and il_dump.py on 2026-11-25:
        ///    - SAIN's SeekCover DOES fire at a visible enemy: SeekCoverAction.OnSteeringTicked calls SAINShootData.ShootAnyVisibleEnemies
        ///      (and SAINBotSuppressClass.TrySuppressAnyEnemy) on every steering tick, so the bot shoots while it runs to cover. So SeekCover
        ///      is never passed for an out-of-bounds enemy: that bot gets None and takes cover only through the Guard layer (in Combat the
        ///      guard planner picks covered posts facing the contact). More: ShootAnyVisibleEnemies tries the decision's enemy and then ANY
        ///      other enemy that has been visible for 0.33 s (CheckEnemiesForShootableTargets), and ShiftCoverAction picks its cover point
        ///      after the decision, in its own Update. A decision about one enemy therefore cannot stop a shot at another, and ShiftCover's
        ///      target cannot be read when the decision is made (the plan's "if it cannot be read, veto ShiftCover").
        ///    - No fork layer fires on its own while Passive holds, with two exceptions that are now gated. The Guard layer's two logics
        ///      (GuardMoveLogic, GuardWatchLogic) walk and look and call no firing code. McsBrainLayer's fight branch runs only for a bot SAIN
        ///      does not manage (SainBridge.GetSain is null) and fires through MCS's logics; escort walks; the C2 layer holds a bot in Combat
        ///      only for a recall (a walk). The exceptions: the fight branch for a bot without SAIN, and the stationary-weapon branch
        ///      (ShootFromStationaryLogic), which fires at the goal enemy: both now ask HoldFireGate.Allows.
        ///    Changed (logic in Core/HoldFire.cs, Stance.cs and ChaseLeash.cs, which the harness drives):
        ///    A. The stances: CarryStance is Passive (new), Reactive, Defensive, Aggressive, HyperAggressive, in that order (the settings
        ///       drop-down shows it). Reactive is exactly build 17's Passive, renamed with its gate (ReactiveGate, ReactiveEvent,
        ///       ReactiveCause, TeamModes.IsReactiveReleased); the harness drives it beside a frozen copy of v17's PassiveGate through every
        ///       sequence of four inputs and requires identical results. A new leash kind, StanceLeash.NoChase (ChaseLeashSettings.NoChase),
        ///       vetoes every chase for Passive.
        ///    B. The new Passive's rule (HoldFireRules.MayEngage): a bot may fire at an enemy only if it is HOSTILE and within the Passive
        ///       range of the bot (a distance equal to the range counts as within). An enemy becomes hostile to the squad for the rest of the
        ///       raid (a HostileSet per squad in TeamModes, filled in every stance, so one that attacked before the switch still counts)
        ///       when it hits a carry bot (ApplyDamagePatch), hits the player (McsAILeadPlayer.MarkLeadAttacker, which the player's hit
        ///       event already calls), or when its bullet lands near a carry bot (PlayHitEffectPatch, as before) or near the player (new
        ///       there: the same distance, the squad's "bullet feel close" setting, up to 30 m). The player's own shots change nothing.
        ///    C. The decisions (DecisionPolicy.ApplyPassive, HoldFireRules.Judge): an enemy that is missing, beyond the range or not hostile
        ///       makes both SAIN decisions None ("passive: beyond 15 m", "passive: not hostile", "passive: no enemy" in the overlay). An enemy
        ///       that is allowed keeps its StandAndShoot, ShootDistantEnemy, SeekCover and the evasive decisions, loses its grenade throw
        ///       (StandAndShoot or SeekCover instead), every chase (RushEnemy, Search, MoveToEngage, CreepOnEnemy; the squad's GroupSearch,
        ///       Help, PushSuppressedEnemy, Surround and Search), ShiftCover, and the squad's Suppress. The plan listed no CreepOnEnemy,
        ///       Surround or squad Search; they move the bot toward the enemy, so they are vetoed too. The rest of the policy (Hold Position,
        ///       the no-chase leash) still runs after it.
        ///    D. A per-shot backstop (SainShootGatePatch on SAINShootData.AimAndShootAtEnemy, SainManualShootGatePatch on ManualShootClass.
        ///       TryShoot; C2Sain/HoldFireGate.cs): because SAIN's shooter picks its own target (above), each shot a Passive carry bot is about
        ///       to fire is checked on its own, and a suppressive shot is never allowed. This is NOT in the plan; it is what makes "never
        ///       beyond the range" true when a hostile enemy is close and another one is far. A fault while deciding for a Passive bot blocks
        ///       the shot; every other bot and stance passes through untouched.
        ///    E. Settings: "Stance: Passive firing range (m)" (PassiveRange, default 15, range 5-100; only Passive uses it). "Stance: Reactive
        ///       fights when you shoot" is the old Passive one under the SAME key (PassiveEngagesWhenYouShoot), so a saved value carries over.
        ///       SETTINGS_VERSION 16: MigrateDefaults turns a Stance saved as Passive by build 17 or earlier into Reactive, once
        ///       (Core/StanceMigration; a Passive saved at version 16 or later stays). Its BreakOffGrace step (10 to 30) now runs only for a
        ///       file below version 15, so the new version does not move a value the user set to 10 after build 17.
        ///    F. Menus: Team > Combat > Stance and each bot's own Stance menu list Passive, Reactive, Defensive, Aggressive,
        ///       Hyper-aggressive (commands TeamStancePassive/StancePassive for the new one, TeamStanceReactive/StanceReactive for the old;
        ///       ECommandType gained the last two at the end of the stance group, so no existing value changes number). The new Passive
        ///       answers "Copy, holding fire past N metres, only firing back up close." with the range in force; Reactive answers with the
        ///       old Passive text.
        ///    Deviations from the plan (the bot behavior session should look at them): D above; CreepOnEnemy, Surround and the squad's Search
        ///    are vetoed as chases; ShiftCover is always vetoed (its target cannot be read at decision time); the stationary-weapon and
        ///    no-SAIN fight branches are gated; the BreakOffGrace migration step is guarded by version; mcs_follow_stats.py names no stance
        ///    so only the summary tool changed; mcs_fork_patch_targets.py gained the two new targets and a check that SAIN's decision-enum
        ///    names match Core's mirrors (DecisionPolicy maps them by name).
        ///    Diagnostics (diagnostic log; tools/mcs_fork_log_summary.py reads them, and reads a log of v17 or earlier with "Passive" as
        ///    "Reactive"):
        ///    - "passive: <enemy> is hostile: hit bot|hit you|shot near bot|shot near you", once per enemy per squad.
        ///    - "passive: <bot> held fire at <enemy>, N m away (beyond 15 m|not hostile)", at most once per bot and enemy every 10 s.
        ///    - "passive: <bot> engaged hostile <enemy>, N m away", the first allowed decision against each enemy per bot.
        ///    - The two lines v11-v17 wrote as "passive: squad of <player> released to fight (<why>)" and "... holding fire again (combat
        ///      over)" read "reactive: ..." from v18.
        ///    Records: no log field is repurposed except this one: the line prefix "passive:" meant the v11 stance (Reactive from v18) in
        ///    v11-v17 logs and means the new stance in v18 logs, and the stance NAME "Passive" in "stance Passive ..." lines, stance orders,
        ///    changes, "grenade: ... (Passive stance)" and "chase cut ... (Passive)" means the same: tools must read it by the log's own
        ///    version (mcs_fork_log_summary.py does). No line was removed. The Stance and PassiveEngagesWhenYouShoot setting keys are
        ///    unchanged.
        ///    Pooling:
        ///    - The stance names changed meaning: "Passive" in a v11-v17 log is v18's Reactive. Never pool a stance's counts across that
        ///      boundary by name alone; map them first (the summary tool does).
        ///    - Everything measured with Defensive, Aggressive or Hyper-aggressive pools with v17 UNRESTRICTED, as does follow, recall, leash and
        ///      marker data (those code paths are unchanged).
        ///    - Raids played in the new Passive measure something no earlier build did: do NOT pool their combat outcomes with anything.
        ///    Falsifiers (written before any v18 raid):
        ///    In the new Passive
        ///    - a carry bot fires at an enemy farther than the Passive range: a carry-bot kill or hit beyond it (Raid Review), or the user
        ///      seeing it, or a "passive: ... engaged hostile ..." line with a distance past the range;
        ///    - a carry bot kills or hits an enemy that never attacked the squad (no "is hostile" line for it);
        ///    - a carry bot chases, flanks, searches, suppresses or throws a grenade;
        ///    - bots standing in the open while shot at from beyond the range, instead of taking cover: the Guard layer's cover in combat is
        ///      not enough, and the "held fire" lines and the bots' stand lines say where.
        ///    Reactive behaving differently from build 17's Passive (the names changed; nothing else should have).
        ///    The migration: a Passive saved by build 17 that does not come up as Reactive, or a Passive saved by build 18 that turns into
        ///    Reactive.
        ///    Errors: any exception naming HoldFire, DecisionPolicy, SainShootGatePatch, SainManualShootGatePatch or the stance commands; a
        ///    Harmony patch of the two new targets failing to apply (the BepInEx log says so at start).
        ///    Gates that cannot see the game (what the harness does not reach): the mapping of SAIN's decision names (the patch-target gate
        ///    compares the names with the installed SAIN), SAIN's own shooter and both Harmony prefixes on it, the damage and bullet hooks
        ///    that mark enemies hostile, the stationary-weapon and no-SAIN gates and the menus run only in the game; TEST-BUILD-18.md lists
        ///    what to watch for.
        ///    Measured: nothing yet (no raid has run v18).
        /// 19 (2026-11-28) Test build 19: the squad fights as one, around the player.
        ///    Built on build 18 (commit ae67248e) from miyako-carry-service/PLAN-BUILD-19.md (the bot behavior session's plan, written
        ///    2026-11-24 from the user's request and the evidence of the same day; the user confirmed its defaults then). Following,
        ///    guard plans outside combat, hearing, the markers, the planner's timing and the new Passive's hold-fire are untouched.
        ///    The user's request (2026-11-24): "Aside from that, we need the Carry bots to be more coordinated. Currently, they act as if
        ///    they are multiple solo units rather than a group that can work together. In one of the Factory raids today (where I died to
        ///    an F-1 grenade unluckily), it felt like my 4 Carry Bots were fighting 3 different fights and completely abandoned me since
        ///    they had to be spread out in every which direction to fight in their engagements." Added the same day: "If the bots are in
        ///    'Defend Me' mode, then we need to rethink how they act cohesively. It would be disastrous if every Carry Bot abandoned their
        ///    patrol point to fight a single Scav. Perhaps we can make it so that if one Carry Bot witnesses/hears multiple hostiles, then
        ///    they can ask for help from one of the other Carry Bots, and if it's a whole group of enemies, then the whole group would
        ///    assist."
        ///    Evidence (build 16, evidence/2026-11-24-build-16-customs-factory, Factory night raid 2, 142 s; the player died at 02:21 to a
        ///    grenade): all four bots Aggressive; EngageTactics gave the base of fire to the first by profile id and made every other one a
        ///    flanker against its own SAIN enemy; two walked 15 flank legs against about six enemy positions and the bots heard seven
        ///    enemies between them. At the grenade the bots were 16-18 m (dodging), 18 m (in cover), 42 m (stuck off the navmesh, fixed by
        ///    build 17) and 53 m (flanking a different enemy) from the player. SAIN picks each bot's enemy itself
        ///    (SAINEnemyController.SelectEnemy); nothing shared a target.
        ///    Measured baseline (distance from the player at brain changes while the squad was in Combat; tools/mcs_cohesion_stats.py
        ///    reproduces these numbers from the saved logs): Customs and Interchange 363 samples, median 25 m, p75 45 m, p90 65 m,
        ///    max 240 m, 50% over 25 m, 33% over 40 m; Factory 722 samples, median 15 m, p75 21 m, p90 34 m, max 61 m, 16% over 25 m,
        ///    7% over 40 m.
        ///    Changed (rules in Core/SquadFocus.cs, SquadRadius.cs, FlankTurn.cs, DefendHelp.cs, Stance.cs and LeashRules.cs, which the
        ///    harness drives):
        ///    A. A shared target (C2Sain/SquadCombat.cs, chosen twice a second from the enemies any carry bot knows): the highest class with
        ///       a candidate, the nearest within it: 1 shot at the player in the last 10 s (a hit, or a bullet near them: build 18's hostile
        ///       sources, now with their times); 2 the enemy of the player's latest contact report, 20 s; 3 hit a carry bot in the last
        ///       5 s; 4 seen by a bot (now, or 1 s ago); 5 the nearest known. Kept unless a higher class than its present one appears, it
        ///       dies, no bot has known where it is for 10 s, or a same-class enemy is at most 0.7 of its distance from the player. On a
        ///       change every bot gets a squadmate sighting of it (A2). A postfix on SAIN's SAINEnemyController.SelectEnemy
        ///       (Patches/SainSelectEnemyPatch.cs) replaces SAIN's pick with it when the bot knows it, it lies within the bot's fight
        ///       radius + 20 m of the player, and SAIN's pick is no close direct threat (visible within 10 m, hit the bot in the last
        ///       3 s, or SAIN is dog-fighting). Not in the new Passive; in Defend Me only for a helper (its caller's target) and in a
        ///       group contact. Setting "Combat: fight as one" (SquadFocus, default on); off keeps v18's target choice.
        ///    B. A fight radius from the player, "Combat: fight radius" (FightRadius, default 25 m, 10-80) for Passive, Reactive and
        ///       Defensive, the Aggressive leash for Aggressive (its default moves from 100 to 40 m), none for Hyper-aggressive. B1: a bot
        ///       beyond it for 3 s while the squad is in Combat gets a Leash recall that arrives at 0.6 of it, with no grace (v17-v18: an
        ///       Aggressive bot beyond 100 m for 2 s in any mode, arriving at 50 m). B2: a chase whose enemy was last known beyond it is
        ///       vetoed (the timed leash of Reactive and Defensive still applies). B3: a SeekCover to a cover point beyond it becomes None,
        ///       and cover moves stay vetoed for 3 s (SAIN clears the point when the action stops, so without the hold the bot would
        ///       flicker); ShiftCover's point cannot be read when the decision is made (SAIN picks it inside the action), so B3 leaves it,
        ///       and B1 still holds the radius.
        ///    C. Aggressive as a team: one flanker at a time (Core/FlankTurn.cs; the turn passes in profile-id order when a leg ends, the
        ///       holder idles 5 s or finds no route; a lone bot may flank), only against the squad's target, a leg's end within 0.8 of the
        ///       radius and ending past it (build 17's rules with the new radius); a running leg is dropped when the squad takes another
        ///       target (FlankEnd.Target) or the Defend Me hold applies (FlankEnd.Hold). Every other Aggressive bot is base of fire: it
        ///       holds or suppresses while the flanker moves, keeps SAIN's decisions within the radius otherwise; one of them says
        ///       "Covering fire!" once per flank. v18: the first bot covered and every other one flanked, on alternating sides.
        ///    D. In Combat, with a target and no contact report of the player's newer than 20 s, the guard plan faces the target (the
        ///       planner's contact-report input), remade when the target changes or moves 8 m.
        ///    G. Defend Me in a fight (C2Sain/SquadDefend.cs, Core/DefendHelp.cs). Hold: a bot neither helping nor in a group contact
        ///       stands or freezes instead of chasing, flanking or moving to cover more than "Defend Me: hold radius" (default 8 m) from
        ///       its spot; once beyond it, it gets None (shooting an enemy it sees), so the Guard layer walks it back. Counting: the
        ///       distinct enemies seen or heard in 10 s within 40 m of a spot, each for the bot whose sector (the Defend plan's) its
        ///       bearing from the player lies in. One helper at "call for help at" (default 2): the nearest bot facing none, sent to a
        ///       support spot 3-8 m from the caller in its sector (GuardPlanner.PlanSupport), speaking "Need help over here!" / "On my
        ///       way!"; the help ends when the caller faces fewer for 10 s or the helper's own side is threatened. A group contact at
        ///       "whole squad at" (default 3) at one bot, or one more than that across the squad (4): every bot fights the squad's target,
        ///       the Defend plan faces the group, the hold lifts (the fight radius stays); over after 15 s with no bot at the help number.
        ///       Defend Me still ends 5 m away or on Regroup, and spots still shift.
        ///    Settings: SquadFocus, FightRadius, DefendHoldRadius (8, 3-20), DefendHelpAt (2, 1-6), DefendGroupAt (3, 2-8);
        ///    AggressiveLeash default 40; SETTINGS_VERSION 17 moves an untouched 100 to 40 once (StanceMigration.MigrateAggressiveLeash).
        ///    Beyond the plan, found while building (the bot behavior session should look at them):
        ///    - SAIN's pick also stays while SAIN's dog fight is active: SelectEnemy returns the dog-fight enemy and getDecision then
        ///      decides DogFight whatever enemy was chosen, so replacing it would aim a dog fight at the squad's target.
        ///    - Class 4 counts an enemy seen up to 1 s ago (a target stepping behind a post should not hand the squad to another enemy).
        ///    - The plan's summary names "the one the player marked or is fighting"; its class list (A1), which this follows, counts the
        ///      marked one (the contact report) only.
        ///    - A helper on its way to its support spot is held around that spot until it first arrives (the plan did not say; with SAIN
        ///      in charge a free helper would stay where it was). Then it is free.
        ///    - The hold away from a spot gives None rather than Freeze (Freeze would keep a bot away for good; the plan says the Guard
        ///      layer brings it back), and Freeze away becomes None; the squad's Surround and Search count as chases beside the plan's list.
        ///    - A new flank leg tries both sides (v18 alternated sides by the bot's place, which one flanker no longer has).
        ///    - A helper gets one squadmate sighting of its caller's target (the hook needs the bot to know it), as soon as someone
        ///      has seen or heard it in the last 10 s; with "fight as one" off it gets none.
        ///    - The squad-wide group threshold is "whole squad at" + 1 (4 with the default, as the plan's example).
        ///    - The leash recall's log name changes from "leash" to "fight radius" (the kind stays Leash).
        ///    Diagnostics (diagnostic log; tools/mcs_cohesion_stats.py, new, and mcs_fork_log_summary.py, mcs_follow_stats.py):
        ///    - "focus: squad target <enemy> (<reason>), N m from you; was <enemy|none>" and "focus: squad target none (<reason>); was
        ///      <enemy>" on each change.
        ///    - "spread: squad of <player>: N enemy(ies) fought, target <enemy|none> | <bot>: d m (radius r m|no radius), enemy <e>, on
        ///      target|knows target|target unknown|no target, fighting|not fighting, layer <l>, decision <d> | ..." every 5 s in Combat.
        ///    - "recall: <bot> started (fight radius), N m from you" ("leash" in v17-v18); "flank leg ended: Target|Hold".
        ///    - "defend: <bot> calls for help (N enemies in its sector); <helper> is coming", "defend: <helper> is no longer needed by
        ///      <bot>: <why>", "defend: <helper> is back at its spot", "defend: group contact (N enemies); the whole squad engages",
        ///      "defend: group contact over", "defend: no support spot for <helper> near <caller>".
        ///    - Plan headers may read "facing the squad target" or "facing the group".
        ///    Records: no log field removed or repurposed. The recall kind's NAME "leash" is replaced by "fight radius" for the new pull,
        ///    whose meaning also changed (every stance with a radius, in Combat, 3 s, 0.6 of the radius): the tools read both names.
        ///    The AggressiveLeash setting keeps its key but now is also the Aggressive fight radius, with default 40.
        ///    Pooling:
        ///    - Does NOT pool with v18 or earlier: combat distances (the radius and the leash default changed); target choice and kills
        ///      per bot (the squad's target); flank counts (one flanker now); Defend Me in combat (bots now hold their spots and
        ///      reinforce in steps; before v19 SAIN took each bot wherever it wanted).
        ///    - POOLS with v18 UNRESTRICTED: following outside combat, guard plans outside combat, hearing, markers, planner timing, and
        ///      the new Passive's hold-fire counts.
        ///    Falsifiers (written before any v19 raid; distances use the baseline's brain-change sampling):
        ///    Distance from the player
        ///    - on Factory, 16% or more of combat brain changes over 25 m (v16: 16%), or the median above 15 m;
        ///    - on Customs, 50% or more over 25 m (v16: 50%).
        ///    The shared target
        ///    - "spread:" lines showing 2 or more distinct enemies fought for more than 30% of combat time while the target was known to
        ///      those bots;
        ///    - more than 6 target changes per minute of combat.
        ///    Aggressive: with 3 or more Aggressive bots, two flank legs running at once.
        ///    Distance and close threats
        ///    - any bot more than its radius + 10 m from the player for more than 10 s in combat, Hyper-aggressive excepted;
        ///    - a bot killed by an enemy within 10 m that was not its target while it fought the squad's target (the death line, the user).
        ///    The user: still feeling abandoned in fights, or bots bunched so close that one grenade catches several.
        ///    Defend Me
        ///    - more than one bot leaving its spot (beyond the hold radius) while a single enemy is in contact;
        ///    - a bot facing 2 or more without a helper for more than 10 s while another faced none (the log cannot show this: it
        ///      names counts only at help calls and group contacts, so it takes the user's account);
        ///    - a group contact that leaves any bot at its own spot for more than 10 s;
        ///    - helpers not back at their spots 20 s after their help ends;
        ///    - the user's view: bots abandoning their spots for a lone Scav, or a spot overrun while others stood idle.
        ///    Errors: any exception naming SquadFocus, DefendHelp, SquadCombat, SquadDefend, the SelectEnemy postfix or EngageTactics.
        ///    Gates that cannot see the game (what the harness does not reach): reading SAIN's enemy records and cover points, the
        ///    SelectEnemy postfix applying and SAIN obeying its result, the shared sightings, the Unity side of Defend Me (support spots,
        ///    voice lines), the guard plan facing the target and the one-flanker turn driving real legs run only in the game;
        ///    TEST-BUILD-19.md lists what to watch for.
        ///    Measured: nothing yet (no raid has run v19).
        /// 20 (2026-11-29) Test build 20: attacks on the squad always count, no carry bot shoots through the squad, three build 19
        ///    gaps closed, and doorways measured.
        ///    Built on build 19 (commit eefc8048) from miyako-carry-service/PLAN-BUILD-20.md (the bot behavior session's plan, written
        ///    2026-11-28 from the first build 19 raid and the user's go the same day). Doorway behaviour is build 21 (PLAN-BUILD-21.md)
        ///    and is only measured here (H). Following, guard plans, hearing, markers, recalls, Defend Me help calls and group contacts
        ///    and the shared target's class rules are unchanged.
        ///    Revised before release (2026-11-29, the addendum at the end of PLAN-BUILD-20.md): the review of the first v20 build
        ///    (commit f2f97a27, DLL 1727f769...) found five gaps, most of them listed by the session that built it. That DLL was
        ///    staged and never installed, so no record carries it: ForkVersion stays 20, SETTINGS_VERSION stays 18 and the revised
        ///    build is the only v20. The user chose to fix them first ("Yes, fix first"). B, F and everything below describe the
        ///    revised build; I1-I6 say what changed from the first one.
        ///    Revised a second time before release (2026-11-29, part 2 of the addendum, after the review of the second commit
        ///    d3fc4fb3, whose DLL 7d0f57b8... was staged and never installed either): I8 added, I9's comments, I7 dropped. Still the
        ///    only v20; ForkVersion and SETTINGS_VERSION unchanged.
        ///    The user's request (2026-11-28): "Can you analyze the Labs raid that just completed? I don't mind the results, but I want
        ///    a second eye on it just to make sure the systems are working properly." After the findings: "Go ahead and plan one after
        ///    the other." (this build, then build 21).
        ///    Evidence (build 19, evidence/2026-11-28-build-19-labs: Labs, Defensive, 4 carry bots, 11.6 min, the player died at
        ///    11:37.4; the fork's log and Raid Review raid 153). Cohesion worked: in combat the bots were a median 8 m from the player,
        ///    over 25 m 3% of the time (v16 Factory 15 m and 16%), never fought two targets, both fight-radius recalls were back in under
        ///    5 s, and the fork logged no exception. What did not work:
        ///    1. Hits on the player stopped counting after the first carry bot died (upstream: the lead's hit handler reached the squad
        ///       through the first listed bot, dead or not). Recorded: svbtext 01:15.9, Knight 03:00-03:01. Not recorded: Knight
        ///       03:14.26 (75 HP), ragnaroks 08:16.78, Beard 11:36.63.
        ///    2. Near misses never counted (upstream: PlayHitEffectPatch's postfix tested a flag the game's method had just set). The
        ///       v18 Streets and v19 Labs logs hold 14 "hostile" lines, all hits and no "shot near"; and upstream's test was a 30 m radius.
        ///    3. Friendly fire: at 03:15.34 bot ...5945 killed 凌夏仙 from 0.75 m (AKMN, two rounds, she ran across its muzzle, SAIN's
        ///       0.2 m sphere cast ran); at 11:37.18 the last bot shot through the player at Beard 0.2 s before Beard killed the player
        ///       (SAIN skips its check for a squad of one). Raid Review since 2026-11-09: 29 friendly hits by carry bots in 23 raids
        ///       with bots (11 on the player, 18 on bots), up to 14 in one Factory raid; the first friendly kill.
        ///    4. The close-threat exception needed sight: at 03:00.1 bot ...5943, with Whitemane unseen 9.8 m away, was pointed at
        ///       Knight, turned away, and Whitemane closed to 5.5 m and killed it at 03:09.8.
        ///    5. A held Defend Me bot froze: 10:26-11:18 the last bot stood in SAIN's Freeze staring at 88 degrees for 51 s while Beard
        ///       moved through 49-140 degrees at 15-21 m.
        ///    6. A hurt bot still chased: 冉星 went to SAIN's Search toward Whitemane with 109 of 440 health at 04:49 and died at 04:51.
        ///    7. Two carry bots were both Xiaowang2026 (...5943, ...5945), so the log's per-bot figures for that name mixed them.
        ///    Changed (rules in Core/NearMiss.cs, FriendlyLine.cs, SquadFocus.cs, SquadRadius.cs, DefendHelp.cs, Stance.cs,
        ///    BotNames.cs and DoorZones.cs, which the harness drives):
        ///    A. The lead's hit handler (GameLoop) takes the squad's lead object from McsMgr, else the first living bot's BossToFollow,
        ///       never a dead bot's: hits on the player are recorded all raid (MarkLeadAttacker, the 0.25 s debounce, CalcGoalEnemy as
        ///       upstream meant). AddEnemyPatch hands enemies to living members' groups only (the dead bot's group was the squad's own
        ///       shared group, so this changes nothing in practice). McsAILeadPlayer's two walks already skip dead bots.
        ///    B. PlayHitEffectPatch is a read-only prefix (C2Sain/NearMissWatch.cs): once per hit point and frame, a bullet is near a
        ///       person when its path (from where this flight began, Shot.StartPosition: the muzzle or a ricochet's bounce point, to
        ///       the hit point) passes within 2.5 m of their chest (position + 1.2 m); a shot whose root started more than 5 m from
        ///       its shooter is skipped (I3). For a carry bot it passes, whoever it was aimed at: LastShotAtTime and near-miss
        ///       suppression. Its shooter is added to the bot's group and the squad called to it (CalcGoalEnemy) as I1, I4 and I8
        ///       allow.
        ///       The shooter is marked hostile (ShotNearBot, or ShotNearPlayer for the player; v19's "shot at you" class) only when
        ///       its game goal enemy is that squad's player or one of its bots; such a mark on the player releases Reactive (I2).
        ///    C. No shot through the squad: C1, a postfix on both overloads of SAIN's CheckFriendlyFireStatus runs SAIN's own cast for
        ///       a carry bot whose SAIN squad is one or none; C2, in both of the fork's shot gates, for every carry bot and stance, a
        ///       line from its fire port to the aim point (the enemy's ribcage, or position + 1.2 m; a manual shot's target) carried
        ///       2 m past it that passes within 0.45 m of another squad member's body (0.2 m above the feet to 0.15 m above the head
        ///       bone) refuses the shot and releases the trigger (Core/FriendlyLine.cs, C2Sain/FriendlyLineGate.cs).
        ///    D. SAIN's own pick also stays when it is known within 10 m, last seen or heard in 5 s (FocusSettings.CloseKnownWindow).
        ///    E. A held Defend Me bot (or helper) freezes, SAIN's own Freeze included, only while its enemy was seen or heard in the
        ///       last 4 s (SquadDecisionSettings.DefendFreezeWindow); then None, so the Guard layer holds the spot and scans.
        ///    F. A bot below "Combat: wounded bots stop chasing below" (WoundedShare, default 50% of all body parts together; 0 = off),
        ///       Hyper-aggressive excepted, replaces every chase: combat chases become SeekCover (vetoed to None beyond the fight radius
        ///       like any cover move), squad chases None; after the Defend hold, before the radius. Its chases never start the leash's
        ///       timer. Reason "wounded (N%)". It gets no flank leg either (I5). SETTINGS_VERSION 18 (no default moved).
        ///    G. Every fork log line that names a carry bot gives it "#" and the last 4 characters of its profile id when another carry
        ///       bot in the raid shares its nickname (Core/BotNames.cs, ForkLog.BotName); voice lines and subtitles are unchanged.
        ///    H. Measurement only: C2Sain/DoorWatch.cs, twice a second with the diagnostic log on, a zone per door near a carry bot
        ///       (the door link's closed side points; threshold 1 m deep, the opening + 0.3 m each side; funnels 1-3 m, + 0.6 m), and
        ///       "doorway:" lines for 2 or more bots in one zone for 2 s and for a bot still (under 0.3 m/s) in a threshold for 3 s.
        ///       Archways with no door object are not covered.
        ///    Addendum, revised before release (rules in Core/NearMiss.cs, SquadFocus.cs, Stance.cs and FlankTurn.cs):
        ///    I1. A stray round never makes an enemy. The first build added every shooter whose bullet passed a bot to that bot's
        ///        group and called the squad to it, and AddEnemyPatch spread the shooter's whole group to every squad group: in a Scav
        ///        raid a friendly scav firing at a PMC past a bot turned the squad on the scavs. Now AddEnemy only for a shooter that
        ///        aims at the squad and that the group does not count as an enemy (BotsGroup.IsEnemy: it compares ids in Enemies and
        ///        changes nothing, read with cecil 2026-11-29); CalcGoalEnemy only when it aims at the squad or a near bot's group
        ///        counts it; otherwise neither, and no enemy is evicted to make room. MCS's rule for scav targets in Scav raids
        ///        (PlayerDataMgr), applied to every shooter. LastShotAtTime and the suppression still count every bot passed.
        ///    I2. Reactive releases on a near miss on the player, which B3 promised: the player counts as shot at when MCS's record
        ///        of their attacker (hits only) or the squad's attack record (a hit, or a near miss aimed at the squad, from any
        ///        enemy) falls within the 1.5 s window. A near miss logs "a shot passed near you"; a hit keeps "you were hit".
        ///    I3. Explosions are not near misses. A grenade's fragments are shots fired from the blast under the thrower's profile id
        ///        with FragmentIndex 0 (ExplosionSharedMethods.Explosion and SpawnRandomFragments, read with cecil 2026-11-29), and
        ///        the first build drew each from the thrower. A shot whose Shot.MasterOrigin (where the root shot started; ricochets
        ///        and bullet fragments copy it) is more than 5 m from the shooter is skipped; 5 m is a judgment, not a measurement.
        ///        The path starts at Shot.StartPosition, so a ricochet's last leg is the line it flew (the first build used the fire
        ///        port or position + 1.4 m).
        ///    I4. Per squad and shooter, the AddEnemy and the call run at most once every 0.5 s (a ten-round burst made ten of each).
        ///        MarkHostile, LastShotAtTime and the suppression still count every bullet.
        ///    I5. A wounded Aggressive bot does not flank: no leg is planned for it, a running one ends as "Wounded", and a wounded
        ///        turn holder hands the turn on at once (the first build's wounded bots could still be sent on a flank, which is not a
        ///        SAIN chase). Hyper-aggressive is exempt; 0 turns it off. The setting's description no longer says otherwise.
        ///    I6. Falsifier B's count is a lower bound (below).
        ///    I7. Dropped before building (part 2): a call to the squad for a bullet that passes only the player, from a shooter aiming
        ///        at the squad, would add little. For a shooter aiming at the player, MCS's once-a-second check
        ///        (PlayerDataMgr.CheckLeadPlayerSeenEnemies) already takes the nearest AI within 300 m whose goal enemy is the player
        ///        and that sees them, can shoot them or is firing, marks it as the lead's aiming enemy (MarkLeadAimingEnemy: the squad
        ///        is engaged for 2 s) and calls CalcGoalEnemy, so I7 would only call up to a second earlier. For a round aimed at a
        ///        carry bot it would call the squad with no fight: CalcGoalEnemy alone starts none, since SAIN writes Enemy.Seen only
        ///        from the bot's own vision (EnemyVisionClass.UpdateVisibleState, read with cecil 2026-11-29). Marking that shooter
        ///        as aiming at the player would start one, but would feed MCS's lead-threat logic (McsBaseLayer) a false "aiming at
        ///        you". I7 came from a part-1 note that missed MCS's check (corrected below).
        ///    I8. A shooter the fork never fights (the BTR gunner, Zryachiy and his guards: Tools.IsForbiddenEnemy) is never added,
        ///        so no enemy is evicted to make room for it; AddEnemyPatch refused the add only after that room had been made, and
        ///        CalcGoalEnemy already returns at once for it.
        ///    I9. The falsifiers of I1-I5 (below) and the corrected "Seen, not changed" line.
        ///    Beyond the plan, found while building (the bot behavior session should look at them):
        ///    - SAIN's second CheckFriendlyFireStatus overload is (target, fire port, direction, bot), not (origin, target, ...) as the
        ///      plan names it; the cast starts at the fire port, as SAIN's own code does.
        ///    - The friendly line's far end is flat (a body beyond the 2 m extension is ignored, so 2.1 m behind the target is clear);
        ///      its muzzle end is round (a body within 0.45 m of the muzzle blocks).
        ///    - A door zone counts a bot only within 1.5 m above or below the opening, so other floors stay out.
        ///    - The shared-doorway line lists each bot's layer/logic separated by "; " in the order of the names.
        ///    - E covers SAIN's own Freeze decision as well as the Freeze the hold gives (the plan's falsifier E names SAIN's Freeze).
        ///    - McsBaseLayer's "reach:" lines name bots through BotName too, and carry bots are registered when their profiles load.
        ///    Seen, not changed:
        ///    - A bullet passing only the player (no carry bot within 2.5 m): for a shooter aiming at the player (one that sees them,
        ///      can shoot them or is firing), MCS's once-a-second check starts the fight within about a second (MarkLeadAimingEnemy
        ///      and CalcGoalEnemy). A round aimed at a carry bot that passes only the player releases Reactive (I2) but starts no
        ///      fight by itself: if no bot engages within the 1.5 s window, the squad holds fire again and logs "holding fire again
        ///      (combat over)".
        ///    - A stray round still counts a bot it passes as shot at (LastShotAtTime), so it can start the squad's combat and release
        ///      Reactive ("a carry bot was shot at"); it adds no enemy (I1).
        ///    - McsMgr.UpdateMcsBotPlayerConfig still applies config changes to dead bots (intents and a voice line), which neither
        ///      reaches the lead nor hands out enemies.
        ///    Diagnostics (diagnostic log; tools/mcs_cohesion_stats.py and mcs_fork_log_summary.py):
        ///    - "passive: <enemy> is hostile: shot near bot|shot near you" now appears.
        ///    - "reactive: squad of <player> released to fight (a shot passed near you)" for a near miss on the player (I2), and
        ///      "flank leg ended: Wounded" (I5).
        ///    - "near miss: <enemy> -> <bot|you>, <d> m from its path (aiming at <you|name|nobody>)", at most once per shooter per 10 s.
        ///    - "friendly fire: <bot> held fire, <name|you> in the line <d> m out (<layer>, <decision>)", at most once per bot per 2 s.
        ///    - "wounded (N%)" as the veto reason on "brain:" lines.
        ///    - "focus: the old target <enemy> died", just before the "focus:" line of the change that replaced it (not in the plan;
        ///      the tool needs it to split target changes after a death from the rest).
        ///    - "doorway: <bot> and <bot> in one doorway for <S> s (<layer>/<logic>; <layer>/<logic>)" and "doorway: <bot> stood in a
        ///      doorway for <S> s (<layer>/<logic>, <post kind|no post>)", each when the run ends.
        ///    Records: no log line removed or repurposed. A carry bot's name field gains the "#xxxx" suffix only for shared nicknames.
        ///    The "near miss" and "shot near" lines now mean a bullet path within 2.5 m (v18-v19 defined a 30 m test that never ran),
        ///    from where that flight began, explosions excluded.
        ///    Pooling:
        ///    - Does NOT pool with v19 or earlier: hostility counts and the new Passive's engagements; target choice (reasons and
        ///      changes: the first class now works all raid, and near misses count); squad mode time and combat minutes (near misses now
        ///      start fights); Reactive release times; shots fired per bot (bots now hold fire for teammates); Defend Me in combat (the
        ///      hold's Freeze changed); chase counts.
        ///    - Compare with v19, but do not pool: combat distances (fights start earlier, so the samples change).
        ///    - POOLS with v19 UNRESTRICTED: following outside combat, guard plans and their timing, hearing, markers, recalls,
        ///      Defend Me help calls and group contacts.
        ///    - New measures: friendly hits from Raid Review (history: 29 hits in 23 raids) and the doorway runs (H).
        ///    - The addendum adds no pooling boundary: the first v20 build never ran.
        ///    Falsifiers (written before any v20 raid; Raid Review data = the copied database's ballistic, kills and positions tables):
        ///    - A: an enemy hitting the player, not hostile before, with no "hostile: hit you" line for it, at any time in the raid.
        ///    - B: a raid with enemy rounds passing within 2.5 m of the player or a bot (the segment from the shooter to the hit point)
        ///      and no "shot near" line; more than 6 "shot near" marks per minute of combat (the test is too loose; the tool counts
        ///      the "near miss:" lines whose shooter aims at the squad. That count is a lower bound, since the line is written at
        ///      most once per shooter every 10 s and one shooter alone can never pass 6 a minute: a count above 6 shows a loose
        ///      test, a count below it does not show a tight one); a "shot near" line naming a shooter aiming outside the squad.
        ///    - C: any friendly kill by a carry bot; more than one friendly hit by carry bots in one raid; more than 10
        ///      "friendly fire: held fire" lines per minute of combat (too shy); the user seeing bots fail to shoot when the line was clear.
        ///    - D: a bot killed by an enemy it knew within 10 m while it fought another target (build 19's falsifier, which must now hold).
        ///    - E: a "frozen view" line of 8 s or more for a held Defend Me bot in SAIN's Freeze.
        ///    - F: a bot below 50% health in a SAIN chase decision in a stance other than Hyper-aggressive (Raid Review's positions
        ///      carry health and decision every 0.2 s).
        ///    - G: two profile ids printed under one name in a log.
        ///    - Addendum I1: in a Scav raid, a carry bot hits an AI scav that had not first hit the squad, or sent a round near it
        ///      while aiming at it (Raid Review's ballistic and kills tables, read against the "passive: ... is hostile" and
        ///      "near miss:" lines).
        ///    - Addendum I2: a "near miss: <enemy> -> you, ... (aiming at you|<bot>)" line while a Reactive squad holds fire, not
        ///      followed within 1.5 s by "released to fight". "Holds fire" means no "released to fight" since its last "holding fire
        ///      again", or since the raid began; the line is written only when the gate changes, so an already released squad writes
        ///      none.
        ///    - Addendum I3: a "near miss:" line naming a grenade's thrower in the second its blast hit near the squad, while the
        ///      thrower fired no bullet then (Raid Review). Real gunfire skipped by the 5 m test shows up as falsifier B's first item.
        ///    - Addendum I4: none a raid can show. The 0.5 s figure is not measured.
        ///    - Addendum I5: a "flanking left|right" line for a bot, not Hyper-aggressive, whose health was below the wounded share
        ///      at that moment (Raid Review positions, every 0.2 s); or a leg still running 1 s after the bot fell below it (no
        ///      "flank leg ended: Wounded").
        ///    Errors: any exception naming FriendlyLine, NearMiss, DoorZones, DoorWatch, PlayHitEffectPatch, the friendly-fire postfix
        ///    (SainFriendlyFirePatches) or the lead's hit handler (GameLoop).
        ///    Gates that cannot see the game (what the harness does not reach): the Harmony prefix on PlayHitEffect and both
        ///    friendly-fire postfixes applying, the fire ports and bones read, the shots' origins, the groups' enemy lists, the near
        ///    miss's Unity side giving the rule the forbidden test and making room only for an add (read in the source, not run), SAIN's
        ///    squad list, SAIN obeying the changed decisions, the hit handler running, and the door links (mcs_fork_patch_targets.py
        ///    checks the targets exist and that source); TEST-BUILD-20.md lists what to watch for.
        ///    Measured: nothing yet (no raid has run v20).
        /// 21 (2026-11-29) Test build 21: doorway CQB. Posts watch a doorway from farther back and off its axis, two bots on one
        ///    doorway stack on one side of it (the front crouched, the back standing over its shoulder), and doorways are kept clear.
        ///    Built on build 20 (commit bf703a20) from miyako-carry-service/PLAN-BUILD-21.md (the bot behavior session's plan of
        ///    2026-11-28, updated 2026-11-29 for the points this build raised).
        ///    The user's request (2026-11-28): "We have a notable problem with the bots clogging up the doorways. Having one in the
        ///    doorway to cover a long angle is fine, but it is an issue when one or more other bots wants to also guard the other side
        ///    of that doorway (threat of friendly fire) or want to move through it (physical blockage, threat of an enemy coming out of
        ///    nowhere for an easy double/triple kill). Knowing some CQB tactics, the best choice here would be to take an unexpected
        ///    angle watching the doorway while not hugging it, and for two or more personnel covering an entryway, the frontliners
        ///    crouch down so the backliners can shoot over them."
        ///    Why bots clogged doorways (the code at eefc8048; build 20 changed none of it):
        ///    1. An approach post could stand 1.5 m from the opening and 0.75 m inside it, and a wall within 1 m beside it (the door
        ///       frame) scored +1 against only 0.25 per metre of distance.
        ///    2. A second guard on an approach scored +1.5 on the side opposite the first: two bots facing each other across the door.
        ///    3. Detail, gap, fan, solo, Defend and helper spots had no door test, and a door frame counted as cover.
        ///    4. Follow spots (1.5-4 m from the player) had none either; in the Labs raid's 140 indoor plans a bot got no post 88 times.
        ///    5. MCS turns collision off only between each carry bot and the player, so a bot in a doorway stopped the others.
        ///    6. In a fight nothing stopped several bots taking cover in one doorway.
        ///    7. Every post used one pose, 0.3, so no bot stood to fire over a crouched one.
        ///    Baseline: build 20's "doorway:" lines (shared-doorway runs, long stands). No v20 raid existed when this was built.
        ///    Changed (rules in Core/DoorZones.cs, DoorStack.cs, DoorClear.cs, IndoorApproaches.cs, SquadRadius.cs and PassThrough.cs,
        ///    which the harness drives):
        ///    A. Every guard, Defend, shift, support and follow spot search gets the door zones within 20 m of the player: the door
        ///       links near the player and the carry bots (C2Sain/DoorZoneSource.cs) and the tracer's doorway points with their width
        ///       and inward direction (DoorZones.TryTraced; an indoor plan finds them whenever routes leave the room, and the squad
        ///       keeps them for its later plans and follow spots). Zones whose centres are within 1 m are one (a door wins), at most
        ///       12, nearest first. A zone's room side is the side the player stands on (on its plane, the side it was made toward).
        ///       Doors count open or closed.
        ///    B. Approaches of kind doorway or hallway, and any approach point in a zone, use the doorway profile
        ///       (IndoorApproaches.DoorProfile): posts from 2.5 m (was 1.5), best 4 m (3.5) at 0.5 per metre (0.25), 1.5 m inside the
        ///       opening (0.75), 30-60 deg off its axis (20-55), rings 2.5, 3.5, 4.5, 5.5 and 6 m, angles with 50 deg added; a wall
        ///       beside a post scores only when it is more than 2 m from the opening's frame. Openings and stairs elsewhere keep
        ///       build 20's numbers.
        ///    C. No post and no follow spot stands in a zone (threshold or funnel; DoorZones.Allows and AllowsFollowSpot: approach
        ///       posts, every BestSpot search and C2Nav's follow spots, which get 16 tries instead of 8 and, with the player in a zone,
        ///       go to the player's side). One long angle per doorway is allowed: a spot in the threshold or the far funnel watching
        ///       within 25 deg of straight out, with 12 m of clear view at 1.0 m, nobody else in the zone and no approach guard on it.
        ///    D. Two on one doorway (Core/DoorStack.cs): the second guard of an approach goes behind the first on the same side, never
        ///       opposite: 1.0-1.6 m farther along the front bot's sight line (the opening's centre through the front post) and
        ///       0.5-0.7 m out from it, away from the axis. Its standing line (1.45 m fire port to 1.3 m in the opening) must pass the
        ///       crouched front bot (top 1.1 m) by build 20's friendly-fire rule (0.45 m), and a spot that also passes a standing one
        ///       (1.7 m) wins. The 2.5 m spacing does not apply between the two. At most 2 guards per doorway (approaches through one
        ///       zone share the count; nothing stacks behind a long angle), so in a room with one door and four bots two stack on it
        ///       and two stay by the player (the user may want more). Poses: front 0.1, back 1.0, every other post 0.3; the Guard
        ///       layer's watch takes the post's pose.
        ///       The box: the user's choice of 2026-11-29 ("Use option C") over the plan's. The plan's first box ("0.6-0.9 m farther
        ///       from the axis") cleared a crouched front at only 29% of its spots and a standing one at 18%; 0.6-0.9 m out from the
        ///       sight line clears 100% and 88%, 0.5-0.7 m 97% and 47% (a replica of FriendlyLine.Blocked over front posts 2.5-5.5 m
        ///       out at 30-60 deg, 2026-11-29). With the standing preference either box gives 29 of 30 front spots a back spot clearing
        ///       even a standing front, but 0.5-0.7 m leaves about 7 cm of margin (median, minimum 0) against 23 cm (minimum 13), so a
        ///       bot standing off its post (it counts as there within 1.25 m) blocks more often. The other box is two constants away.
        ///    D4. Settled: SAIN sets every bot's pose itself in a fight (PoseClass.ManualUpdate, every frame while its layers run and the
        ///       bot has an enemy; StandAndShoot, Freeze and SeekCover also call SetPoseToCover; read with cecil 2026-11-29), so the
        ///       fork adds no combat pose rule: the crouch holds while the Guard layer runs.
        ///    E1. New setting "Movement: carry bots pass through each other" (on): the character colliders of every pair of carry bots
        ///       following one player ignore each other, from the moment a bot joins and again twice a second; off restores the pairs
        ///       the fork turned off (C2Sain/BotPassThrough.cs).
        ///    E2/E3. Nobody stops in a doorway. MCS's follow (McsBrainLayer, reason "Mcs:LeaveDoorway"): a bot still in a threshold for
        ///       2 s (under 0.3 m/s), or about to stop in a zone, walks on to a follow spot outside them (checked twice a second; a
        ///       hold ends for a due stand). Guard layer: a bot still in a threshold for 2 s, not on a long-angle post, walks back to
        ///       its post once when the post is clear and it is over 1.25 m short, else takes a follow spot until the plan changes.
        ///       Never a bot on a command of its own (C2Gate.C2TaskIntents) or healing; the follow also leaves a bot recalled or
        ///       kept in formation.
        ///    F. A SeekCover (SAIN's, or the wounded rule's) whose cover point lies in a zone that another carry bot stands in or is
        ///       moving to becomes None, reason "cover in a doorway another bot holds", with a latch of its own (the cover latch's 3 s).
        ///       ShiftCover is left to SAIN: its point is picked after the decision.
        ///    G. New setting "Guard: keep doorways clear" (on): off turns B, C, D, E2, E3 and F off, which is build 20's behaviour;
        ///       E1 has its own setting, and the doorway measurement runs either way. SETTINGS_VERSION 19 (no default moved).
        ///    Beyond the plan (the bot behavior session should look at them):
        ///    - D1's box is the user's choice, 0.5-0.7 m out; the plan text says 0.6-0.9 m. The standing preference is a score bonus.
        ///    - The two-per-doorway cap counts guards placed (DoorGuards), not GuardOrder's entries, so a failed first try does not
        ///      cost the doorway its second guard.
        ///    - A long angle is refused in a doorway an approach guard watches, and nothing stacks behind a long angle.
        ///    - Posts are placed around the approach point and its direction, as before, not around the zone's centre.
        ///    - E2/E3 also leave a healing bot, and the follow a recalled or formation bot (the plan names commands only).
        ///    - E3 in the Guard layer sends a bot back to its post once before giving the post up; the walk out copies no pose.
        ///    - E1 covers the character colliders only; it re-applies the pairs because Unity forgets them when a collider is
        ///      switched off and on.
        ///    - F judges SeekCover only, with its own latch, so a held doorway never reads as cover beyond the radius or the hold.
        ///    - The planner differential: the rules went into the frozen build 11 planner too, calling the same Core code; without
        ///      doors it still runs build 11's code unchanged.
        ///    Seen, not changed:
        ///    - E1's premise only half holds: the game's BotOwner.PreActivate calls ExcludeCollisions(), which already ignores
        ///      collision with the bots then in BotsController.Bots; BotsList.Add only queues a new bot, so bots spawned together can
        ///      miss each other (read with cecil 2026-11-29). The follow-stall falsifier may show little change.
        ///    - A detail, Defend or gap spot can still stand against the wall right beside a door frame: the zone's threshold reaches
        ///      only 0.3 m past each side of the opening (build 20's shape), the funnel 0.6 m.
        ///    - A long angle will be uncommon: an approach post is never one (it stands at least 1.5 m inside the room), a fan post
        ///      toward a contact report keeps 20 deg off your line to it, which a doorway toward it often lies on, and elsewhere a
        ///      covered spot in the room usually scores higher. In the planner harness's rooms, only a passage as narrow as its door
        ///      and a support spot pinned to a doorway produced one.
        ///    Diagnostics (diagnostic log; both tools print a Build 21 section; older logs print as before):
        ///    - "door zones: N (D doors, T traced)" after each plan's post lines.
        ///    - Post lines end "; watches the doorway at <d> m, <a> deg off its axis" and "(stack front|stack back|long angle,
        ///      doorway N)" where they apply.
        ///    - The indoor line's status "guarded with its doorway" (another approach's guards watch it), "N in a doorway" among a
        ///      post search's refusals, and "no stack spot: ..." reasons.
        ///    - "doorway: <bot> moved out of a doorway (follow spot|post)"; "cover: <bot> refused cover in a doorway <other> holds"
        ///      (at most once per bot every 10 s). Build 20's "doorway:" lines continue.
        ///    Records: no log line removed or repurposed; the new words are added.
        ///    Pooling:
        ///    - Does NOT pool with v20: guard plans (post positions, kinds, the cover share, unguarded approaches), doorway runs and
        ///      stands, follow stalls (bots pass through each other now), "stood still in the open", friendly-fire holds (stacks add
        ///      them), SAIN's cover choices in fights.
        ///    - Compare with v20, but do not pool: combat distances (posts move by a few metres).
        ///    - POOLS with v20 UNRESTRICTED: target choice, hostility, near misses, the wounded rules, recalls, Defend Me help calls
        ///      and group contacts.
        ///    Falsifiers (written before any v21 raid; at least 30 min indoors on v20 and on v21):
        ///    - Doorways: shared-doorway runs (2 or more bots in one zone for 2 s) per 10 min indoors not down by at least half
        ///      against v20; any "stood in a doorway" line (3 s or more) for a bot in the Guard layer or MCS's follow not on a
        ///      long-angle post, except a bot on a command of its own.
        ///    - Placement: a plan with two guards of one approach on opposite sides of its axis; a stack whose back bot's line fails
        ///      FriendlyLine; the share of unguarded indoor approaches up by more than 10 points against v20.
        ///    - Fire: more friendly hits (Raid Review) than v20; "friendly fire: held fire" lines naming a stack partner more than 5
        ///      times in one fight (the stack geometry does not work).
        ///    - Movement: follow stalls (FollowWatch) up against v20.
        ///    - The user: bots still blocking doors; bots standing in the open to keep out of doorways; stacks that look wrong; a back
        ///      bot that never fires.
        ///    Errors: any exception naming DoorZones, DoorStack, DoorZoneSource, DoorwayClear or the collision ignore
        ///    (BotPassThrough).
        ///    Gates that cannot see the game (what the harnesses do not reach): the door links and voxels read, the navmesh and
        ///    colliders around real doors (the planner harness's rooms are flat boxes), SAIN's mover destination and cover point, the
        ///    layers' walks out of doorways, SAIN obeying the cover veto, the poses taking effect and the collision ignore's effect;
        ///    TEST-BUILD-21.md lists what to watch for.
        ///    Measured: nothing yet (no raid has run v21).
        /// 21.1 (2026-11-30) Test build 21.1 (ForkVersion 21, ForkMinor 1): Defend Me spreads out to nearby doorways, and flank legs
        ///    end when they should. Built on build 21 (commit 0fbaa620) from miyako-carry-service/PLAN-BUILD-21.1.md (the bot behavior
        ///    session's plan of 2026-11-30). Build 22 (PLAN-BUILD-22.md) builds on it.
        ///    The user's request (2026-11-30): "the bots have a tendency to crowd a room when "Defend Me" is invoked. For a two-bot
        ///    service, this is fine, but with three or four Carry bots, it would be advisable to have the excess be in another room (if
        ///    the doorway is nearby) and cover the necessary ingress points."; "I have witnessed one case where one of my bots took a
        ///    massive detour in order to flank - the fight was already over by the time they achieved their goal from what I
        ///    remember."; "I am already running into performance issues, I wouldn't want it such that it has to calculate a lot every
        ///    time I stop in place."; and "Let's forego the heatmap. Go ahead and plan for 21.1." (no heatmap and no precomputed data).
        ///    Evidence (the code at 0fbaa620 and build 20's raids):
        ///    - Defend Me gave each bot one spot 3-5 m from the player, indoors on a straight navmesh line, so three or four bots shared
        ///      one room. A Defend plan was made in one frame (median 1 ms, at most 2).
        ///    - The indoor guard plan already found the room's ways in (up to 40 routes to points 12-35 m away, each cut where it left
        ///      the room, clustered into approaches with a point, direction, kind, width and route count) and threw them away when done.
        ///      281 indoor plans: median 26 ms of work over a median 10 frames, worst frame 4.3 ms; route tracing was 6.2 s of the
        ///      7.7 s total, about 0.2% of raid time.
        ///    - Flank legs (build 20 Labs, Raid Review 160, 16 legs against Raid Review's positions): 2 walked on after the target had
        ///      died ("squad target none (target dead)" does not end a leg): 44.7 m in 9.6 s and 59.4 m in 15 s; 5 timed out at 15 s,
        ///      their enemies 35-62 m away, the bots walking 20-59 m; 2 arrived. A flank point allowed a walk of the larger of 2.2 times
        ///      the distance to the enemy and that distance plus 40 m, scored length only -0.01 per metre against +2 for cover, and legs
        ///      started against enemies 12-150 m away.
        ///    Changed (rules in Core/ApproachMap.cs, DefendOverflow.cs, FlankTurn.cs and VersionStamp.cs, which the harness drives):
        ///    A. Every plan job that traced routes leaves its ways in (ApproachMap: anchor, each approach's point, direction in, kind,
        ///       width, route count and the points past it, and the doorway zones) on the squad, the newest replacing the last. A Defend
        ///       plan reuses them when they were traced within 4 m (3D) and 1.5 m of height of it. When none fit and a bot could be sent
        ///       out (indoors, more bots than the setting), the plan is made as before, every bot on the ring, and a trace starts: the
        ///       planner's route scan and tracing only (GuardPlanner.BeginAnalysis: no cover search and no posts), sliced under
        ///       "Guard: planning time per frame"; when it is done the Defend plan is made again within 0.2 s, in a later frame than the
        ///       trace's last (new serial, shifts reset). A trace that traces no route, or fails, starts no other for 5 s. Nothing new
        ///       is computed when the kept ways fit.
        ///    B. New setting "Defend Me: bots kept beside you" (2, from 1 to 4; 4 keeps every bot on the ring, build 21's behaviour).
        ///       Indoors with ways in, the bots beyond it take outer posts, one per way: doorways, hallways and openings (not stairs)
        ///       within 8 m of the player and 1 m of their floor, busiest first; a post stands 3-7 m past the approach point on its far
        ///       side, within 1.5 m of its height, on the navmesh with a path from the player of at most 15 m, in no door zone (a long
        ///       angle allowed), outside the player's space by the indoor planner's own test (no straight navmesh line from the player
        ///       and no line of sight from their eyes at chest height, at any height), where neither the player nor a ring post sees it
        ///       through the way's opening (the door zone's frame for a doorway, else the approach's width across its direction),
        ///       watching out toward the points past it, scored by cover. The ring (every other bot, spread as before) is planned
        ///       between the search and the placing; a bot with no way left joins it in the widest gap. An outer bot's shift takes
        ///       another outer spot of its way under the same rules, never a ring spot. The Defend hold applies around its post and
        ///       help calls are unchanged; its help sector is the bearing from the player to its way.
        ///       The space test was added to the plan at this build's question (2026-11-30): a way's direction is the mean of the
        ///       points past its routes, about 30 degrees off its doorway's axis in the planner harness's two-door room, so "far side"
        ///       took in part of the player's room, and the opening test refuses only what shows through the opening. In 200 plans of
        ///       4 bots there, the plan as first written put 396 of 400 outer posts inside the room, asking for the far side of the
        ///       opening's line still 200, and the space test 0, with the outer post counts unchanged.
        ///       Its cost in the planner harness's cost model (not a measurement, and it reads high: build 21's own Defend plan,
        ///       keeping every bot, at a median 4.78 and at most 5.60 ms against the game's 1-2): Defend plans with outer posts a
        ///       median 4.42 and at most 6.15 ms without the test, 4.58 and 6.32 with it (the 160 plans of its four door rooms).
        ///    C. A flank leg ends as EnemyGone once its enemy is no longer a living player (FlankRules.DropReason, after Wounded and
        ///       before Target). A flank point needs a walk of at most 1.6 times its straight distance from the bot and 30 m, loses 0.05
        ///       score per metre (was 0.01), and none is searched for an enemy farther than 40 m (was 150; the Aggressive leash's
        ///       default). Bots walked about 4 m/s on the timed-out legs, so 30 m is about 8 s, inside the 15 s timeout. The
        ///       "flanking" line ends ", <n> m walk".
        ///    D. The stamp reads v21.1: ForkMinor, the prefix "[C2/SAIN fork v21.1 mm:ss.s]" and the banner "[C2/SAIN fork v21.1]
        ///       loaded: ..." (Core/VersionStamp.cs). SETTINGS_VERSION 20 (no default moved). The log tools compare versions as (major,
        ///       minor).
        ///    Beyond the plan (the bot behavior session should look at them):
        ///    - The trace plans no posts (the plan reads "a guard plan job"; its posts would not be used), and one starts only when a bot
        ///      could be sent out; starting it drops a guard plan job in flight, whose posts Defend Me would not use.
        ///    - A ring bot's shift never takes a spot that sees an outer bot through that bot's opening, and neither does a ring spot
        ///      added for a bot with no way in.
        ///    - Outer posts: 21 spots tried per way (4.5, 3.5 and 6 m, up to 75 degrees off the way out) and at most 4 path queries per
        ///      way per plan, for the one-frame limit; 2.5 m from every other post, as everywhere; no keep-out of the player's view (the
        ///      opening test takes its place); an outer shift tries 16 random spots.
        ///    - The Defend plan is also made again when the new setting changes.
        ///    Seen, not changed:
        ///    - A flank point is not searched for an enemy beyond 40 m, but the existing code still marks that enemy position as tried
        ///      ("no flank route; pushing straight"), so a bot that closes in plans no leg until the position moves 10 m.
        ///    - A helper's support spot can lie where it sees its outer caller through the way in (help calls unchanged by the plan).
        ///    - The opening test looks at the outer post's own way only: a second way into the room, a window or a low counter could
        ///      still show it to a ring bot (not to the player at the plan: the space test).
        ///    - A player standing in or in line with a doorway can get ring spots past it (build 21's player's-space rule), and such
        ///      a ring bot may see an outer bot past the same door; build 20's friendly-fire check holds fire there (the plan's
        ///      known limit, found by this build's session).
        ///    Diagnostics (diagnostic log; both tools print a Build 21.1 section; older logs print as before):
        ///    - Defend plan headers end "; <n> beside you (kept <k>)", with ways in "; ways in near you: <q>, covered <o>, with no spot
        ///      <x>"; outer posts' lines end " (outside, <kind>, <n> routes)" before any doorway words.
        ///    - "defend: kept the guard plan's ways in (<d> m away)", "defend: no ways in known here, tracing", "defend: traced the ways
        ///      in: <n> way(s) in; <timing>", "defend: could not trace the ways in; <timing>".
        ///    - "flanking left|right to (..) against (..), <n> m walk" and "flank leg ended: EnemyGone".
        ///    Records: no log line removed or repurposed; words appended. Schema-visible: the version stamp's format gained the minor.
        ///    Pooling:
        ///    - Does NOT pool with v21 or earlier: Defend Me placement and doorway runs during Defend Me time (outer posts stand past
        ///      doorways); every flank figure (legs, endings, walk lengths).
        ///    - POOLS with v21 UNRESTRICTED: everything else, including doorway runs outside Defend Me, build 21's own comparison.
        ///    Falsifiers (written before any v21.1 raid):
        ///    - Defend Me: with more living bots than "bots kept beside you", indoors with the ways in reused, a plan keeps more bots on
        ///      the ring than the setting while a way in with a spot went without an outer bot (the header: beside you above kept, and
        ///      ways in near above covered plus with no spot); a squad member hits an outer bot (Raid Review), or a "friendly fire: held
        ///      fire" line from a ring bot or the player names an outer bot; over 20 or more minutes of Defend Me, outer bots die at
        ///      more than twice the ring bots' rate per minute; a Defend plan whose one frame takes 3 ms or more; the user sees an
        ///      outer bot that cannot see the way it should cover, or bots crowding the room as before.
        ///    - Flanks: a leg still running 3 s after its enemy died (its end line against Raid Review's kill time); more than 1 in 4
        ///      legs timing out in a raid with 8 or more legs (build 20 Labs: 5 of 16); fewer than 1 leg per combat minute with
        ///      Aggressive bots over 5 or more combat minutes (build 20 Labs: 3.7), which would mean the rules made flanking pointless.
        ///    Errors: any exception naming ApproachMap, DefendOverflow (the Defend overflow), PickFlankSpot or the flank rules.
        ///    Gates that cannot see the game (what the harnesses do not reach): the navmesh and colliders around real doors (the planner
        ///    harness's rooms are flat boxes), TeamModes' trace and reuse in the game, the alive-player lookup behind EnemyGone, how the
        ///    bots walk to outer posts and what they see from them; TEST-BUILD-21.1.md lists what to watch for.
        ///    Measured: nothing yet (no raid has run v21.1).
        /// 22 (2026-12-05) Test build 22 (ForkVersion 22, ForkMinor 0): Go To Point and Hold Position hold an area the way Defend Me
        ///    does and keep it when the player leaves, and Go To lands on the floor the player aimed at. Built on build 21.1 (commit
        ///    80f058bb) from miyako-carry-service/PLAN-BUILD-22.md (the bot behavior session's plan of 2026-11-30).
        ///    The user's request (2026-11-30): "update the "Go to" and "Hold position" commands to act as if a "Defend Me" area was
        ///    placed, except it does not get removed when the player leaves its proximity. Normal operation will resume when the
        ///    player sends a "Regroup", "Break off", "Defend Me", or a fresh "Go to" command."; "Sometimes the bots get directed to
        ///    another floor if I point the command at a wall or an object. We may need to leave it to the bots' discretion where
        ///    they think the best place patrol points/outposts will be as long as it satisfies the general area of where the player
        ///    indicated. Usually I just want them to sit at a chokepoint like the Residential Unit area in The Labs - you may have
        ///    seen it in the Raid Review already where they stood still for multiple minutes staring into space." Settled with the
        ///    user: a team Hold Position anchors where the player stands, a member command gives one bot its own area, and no
        ///    heatmap or precomputed data.
        ///    Evidence (the code at 80f058bb and the build 20 Labs raid of 2026-11-29, Raid Review 159, evidence
        ///    2026-11-29-build-20-labs):
        ///    - Go To at about 04:32, then Hold Position from 04:46 to 11:33 (until a Regroup): all four bots stood on the ground floor
        ///      in two pairs about 1 m apart, each walked 0.0-3.2 m in 6.7 minutes, and their views stayed frozen for 152-409 s
        ///      (Mcs:HoldPositionCommand turns only toward a visible goal enemy, and the Guard layer never steered them).
        ///    - A Go To gave each bot a spot of its own: a random 1-4 m offset on X and Z around the hit, a navmesh sample within 3 m
        ///      kept within 2 m of the hit's height (a wall hit mid-storey admits the floor above and the floor below) and, failing
        ///      that, a sample with no height filter at all, then 2 m toward the bot (Tools.GetPosNearTarget). Each bot rolled its own
        ///      offset, so one order could split a squad across floors.
        ///    - Go To and Hold Position were per-bot intents that any command cleared and nothing else ended (combat, a teleport and
        ///      death did not); Defend Me, a squad zone, ended 5 m from its anchor.
        ///    Changed (rules in Core/AreaHold.cs and Core/GoToResolve.cs, which the logic harness drives; the game side in
        ///    AreaOrders.cs and TeamModesAreas.cs):
        ///    A. Held areas ("Commands: Go To and Hold Position hold an area", default on; off is build 21.1's per-bot spots).
        ///       - An area (AreaBook, one per squad) has an id, an anchor on the navmesh, a facing yaw, its origin, its members and its
        ///         time; each bot's fork state names the area it holds. A team order makes ONE area for the bots that receive it (bots
        ///         excluded from commands are skipped as before; MCS runs a team order's handler bot by bot, so the bots that arrive
        ///         within 0.5 s with the same origin and aimed point join the same area). A member order makes an area for that bot
        ///         alone. A bot that joins an area leaves the one it held; a team order also ends Defend Me when no living bot is left
        ///         following.
        ///       - The anchor: a Go To's resolved point (B); a team Hold Position where the player stands; a member Hold Position
        ///         where that bot stands, snapped to the walkable ground (refused with "Can't get there." when none is near or when no
        ///         complete path leads to it from the player). The facing: a Go To from the player toward the anchor, a team Hold
        ///         Position the player's view, a member Hold Position the bot's view.
        ///       - The plan: GuardPlanner.PlanArea is PlanDefend around the anchor facing that way, in one frame: the ring 3-5 m
        ///         out, outer posts past nearby ways in, "Defend Me: bots kept beside you" meaning beside the anchor, shifts and help
        ///         calls among the area's own bots (a SquadDefend of its own), its own door zones, and the ways in from build 21.1's
        ///         kept analysis when it was traced within 4 m (3D) and 1.5 m of height of the anchor, else a trace started at the
        ///         anchor under "Guard: planning time per frame". Indoors is judged at the anchor. The plan is made again when a bot
        ///         joins or leaves, a contact report or group contact within 40 m of the anchor starts or ends, the ways in arrive or
        ///         "bots kept beside you" changes; never because the player moved.
        ///       - Steering: C2Gate steps aside for an area bot in every squad mode but Combat (reason "holding an area"; in Combat
        ///         SAIN has it as for every bot). McsGuardLayer asks TeamModes.GetAreaPost before any other post, walks there (a walk
        ///         check once a second, 30 m hops, sprinting from more than 15 m away), says "OnPosition" at its first arrival and
        ///         watches with the Guard layer's scan, never with Mcs:HoldPositionCommand. The bot keeps MCS's ShouldHoldPosition
        ///         intent so every "on a command of its own" test holds for it (C2Gate, MovePolicy, ReachWatch, the doorway rules).
        ///         The Guard layer also runs MCS's HealLogic for a hurt area bot out of combat: SAIN makes no decision without an enemy
        ///         (BotDecisionManager.getDecision, read from the game's IL), so nothing else would heal it.
        ///       - Fights: the Defend hold applies around each bot's own post ("Defend Me: hold radius", with the Freeze window and
        ///         then the watch); the hold rule that stood a holding bot still is off for an area bot.
        ///       - Every rule that measured distance to the player now measures to the anchor or is off. Fight radius: the veto on
        ///         chase destinations and cover moves measures from the anchor; the recall never applies (an order ends an area, so
        ///         an area bot is on its own job). Aggressive leash: chase and cover limits and flank legs' range and spot limit
        ///         measure from the anchor; the pull never applies. The squad's shared target ranks by the player's distance while
        ///         any living bot follows, else by the anchor nearest the enemy; the SAIN target hook's radius measures from the anchor.
        ///         Defend Me help: sectors and support spots are at the anchor. A contact report, threat, sighting or heard sound
        ///         turns an area bot, and re-plans its area, only within 40 m of the anchor. MCS's follow branch (Mcs:TooFar and
        ///         Mcs:TooClose) cannot run for an area bot, and McsBaseLayer's cover search and GetMcsLeadPlayerPos (the end of a hold)
        ///         use the anchor. ReachWatch skips the catch-up teleport (busy) and puts a stranded area bot back near its post,
        ///         never at the player. MCS's four 30 s auto-teleports (EndGoToPoint, EndFollowWalk, EndEscortToPointByWay,
        ///         EndGoToProtect) never move an area bot. MovePolicy never copies the player's pose for it.
        ///       - How an area ends: a team Regroup, Break off or Defend Me for its bots; a fresh team Go To or Hold Position; for one
        ///         bot, a member Regroup, Break off, Go To or Hold Position or any other command that clears its intents (Force
        ///         Teleport, an escort, Clear Area, the loot and proxy tasks, Drop Target Loot, the player's extraction, On Your Own),
        ///         found by an intent-reset counter read around each handler (CommandUtils.Execute); a bot that dies leaves; the last
        ///         one leaving ends it. Never by distance, by combat or by time. A refused order clears nothing, so the area stays.
        ///       - A bot with no complete path to its post (or to the anchor) on 5 checks a second apart says "Can't get there.",
        ///         leaves the area and follows the player again; an order whose anchor has no complete path from the player is
        ///         refused the same way.
        ///    B. Go To lands on the floor aimed at (Core/GoToResolve.cs; once per order, with the setting on or off). A hit on a floor
        ///       (surface normal Y at least 0.7) takes the navmesh point within 0.5 m of it and at most 0.3 m above it. Any other hit
        ///       (a wall, a door, an object, a ceiling) steps back along the ray toward the player (0.5 m, then 1-6 m, never past the
        ///       eye), casts down 3 m for the floor and takes the navmesh point within 1 m of it that is no more than 0.5 m below it
        ///       and no more than 0.3 m above the aimed point; no navmesh sample is taken outside those bands. No point, or no complete
        ///       path from the player to it, refuses the order ("Can't get there."). With the setting on the area's plan picks every
        ///       post (no per-bot random spot); off, each bot's own spot is MCS's random offset around the resolved point, kept within
        ///       1.5 m of its height (else the point itself).
        ///    C. The stamp reads v22 (ForkMinor 0, which it leaves out): "[C2/SAIN fork v22 mm:ss.s]". SETTINGS_VERSION 21 (no default
        ///       moved; it marks the build that added the setting). The texts of the settings that speak of you, Defend Me or the
        ///       stranded-bot rule now say what an area bot does.
        ///    Beyond the plan (the bot behavior session should look at them):
        ///    - Threat range: a contact report, threat, sighting or heard sound concerns an area only within 40 m of its anchor (the
        ///      range Defend Me help already counts an enemy for; not measured for areas). Without it an area 200 m away would turn
        ///      toward and re-plan for whatever the player reports.
        ///    - The squad's shared target ranks by distance to the nearest anchor when every living bot holds an area (the player is
        ///      then nobody's concern), else by distance to the player as before.
        ///    - A team order removes from their earlier areas, and from Defend Me, only the bots that receive it; a bot excluded from
        ///      commands keeps its own. Defend Me ends when no living bot is left following.
        ///    - Go To's step back is 0.5 m, then 1-6 m in 1 m steps, never past the eye (the plan said "1 m steps up to 6 m").
        ///    - "Failed paths" are walk checks once a second (MCS refreshes a Go To's path once a second), 5 in a row.
        ///    - The plan is also made again when "bots kept beside you" changes; the walk goes in 30 m hops as the Guard layer's does.
        ///    - New words: the post kind "area", the log prefixes "area shift for <bot>:" and "area help:", and the plan header's note
        ///      "; distances and views from the area's anchor" (its "from you" words mean the anchor).
        ///    Seen, not changed:
        ///    - An area bot that hears something while the rest of the squad follows can raise the follow alert at the player
        ///      (HeardWatch); a fight with one far-off area bot puts the whole squad, followers too, in Combat (the squad's mode is
        ///      the player's).
        ///    - With the setting off, McsGuardLayer still never checks ShouldHoldPosition or ShouldGoToPoint, so a holding bot could
        ///      still be walked to a guard post in a fight when SAIN has no decision for it (Reactive or Passive turning every
        ///      decision to None). Not seen in a raid; the code still allows it. An area bot holds its own post there.
        ///    Diagnostics (diagnostic log; both tools print a Build 22 section; older logs print as before):
        ///    - "area: <bots> hold an area at (x, y, z), <d> m from you (go to|hold position); area <id>", "area: <bot> left the area
        ///      (<reason>); area <id>", "area: ended (<reason>); area <id>" and "area: hold position refused: <why>"; the area's ways
        ///      in: "area: kept the ways in near area <id> (<d> m from its anchor)", "area: no ways in known at area <id>, tracing",
        ///      "area: traced the ways in at area <id>: <n> way(s) in; <timing>", "area: could not trace the ways in at area <id>".
        ///    - "go to: aimed at <floor|wall|ceiling> [<collider>] (x, y, z), resolved to (x, y, z) on the floor below it (<d> m down)"
        ///      with "; stepped back <s> m" where it did, or "..., refused: <why>".
        ///    - "area plan for <player>'s area <id>: ..." in the Defend plan's format with its "plan timing:" line, and "area shift
        ///      for <bot>: ...", "area help: ...".
        ///    - "reach: <bot> was off the walkable ground for <n> s at (...); teleported to its area post, <k> m away".
        ///    Records: no log line removed or repurposed; the new words are added. Schema-visible: area bots are steered by the Guard
        ///    layer ("holding an area" in the brain lines), so a bot's brain reason differs from a Hold Position's before.
        ///    Pooling:
        ///    - Does NOT pool with v21.1 or earlier: anything measured while bots hold a Go To or a Hold Position (placement, frozen
        ///      views, fights at the area, doorway runs, the Go To's landing floor).
        ///    - POOLS with v21.1 UNRESTRICTED: everything else (Defend Me itself is unchanged, and so are following, guarding,
        ///      recalls, the stances and the squad's fights away from an area).
        ///    Falsifiers (written before any v22 raid):
        ///    - The area holds: an "area: ended" or "left the area" line with a reason that is not one of the orders or events the
        ///      list above names; an area bot teleported to the player or found following the player without such a line; an area bot
        ///      recalled by the fight radius or the leash while the player is far away.
        ///    - Go To's floor: a resolved point more than 1 m above or below the floor found under the aimed point; an area post
        ///      whose height is more than 1.5 m from its anchor's; the user seeing the squad go to another floor.
        ///    - No staring, no piling: an area bot outside a fight with a frozen view of 8 s or more; two area bots within 1 m of each
        ///      other for 10 s or more (the raid 159 pairs).
        ///    - Cost: an area plan whose one frame takes 3 ms or more.
        ///    - The user: bots not setting up where they pointed, leaving their area, or crowding one spot.
        ///    Errors: any exception naming AreaHold, GetAreaPost, the Go To resolver or the area plan.
        ///    Gates that cannot see the game (what the harnesses do not reach): the physics casts and navmesh samples against real
        ///    walls, doors and stairs (the harness scripts its floors), whether the bots walk to and hold their posts, how SAIN
        ///    behaves around a holding bot in a fight, the Guard layer's healing of an area bot, the four auto-teleport guards, a Fika
        ///    client's order reaching the host, and the voice lines; TEST-BUILD-22.md lists what to watch for.
        ///    Measured: nothing yet (no raid has run v22).
        /// 23 (2026-12-05) Test build 23 (ForkVersion 23, ForkMinor 0): an escort finds walkable ground near its destination instead of
        ///    giving up. Built on build 22 (commit 0dce2e07) from miyako-carry-service/PLAN-BUILD-23.md (the bot behavior session's plan
        ///    of 2026-12-05).
        ///    The user's request (2026-12-05): "let's fix the escort command. There is an issue where when you send the command and the
        ///    bot cannot find a path to the destination, it simply gives up. I would rather have it try to locate the nearest valid point
        ///    on the mesh that is reasonably close to the intended destination. Or, we fix the current destination points so that they
        ///    are valid, but I think having this fallback is still necessary." The plan does both: A makes the destination walkable once,
        ///    at the order; B tries fallbacks during the walk before it gives up. No new setting.
        ///    Evidence (the code at 0dce2e07; no raid evidence was captured, the failure comes from the user's report and the code):
        ///    - The escort menus hand the order the raw position of a game object (CommandMgr.BuildWorldEscortMenu: worldData.GetPos() of
        ///      an exfil, a transit, a switch, a stationary weapon or a quest zone; BuildAirdropEscortMenu: the crate's
        ///      RootTransform.position). EscortToWorldPosCommandAction stored it unchanged in TargetPos with the ShouldEscort intent.
        ///      Such points are often in the air, inside geometry or on a wall (a switch, a trigger's centre, a crate on a shelf).
        ///    - The walk (McsBaseLayer.UpdateEscortMoveTarget, every 0.2 s) paths from the player's position 2 s ahead (a navmesh sample
        ///      within 1 m, else the player's position, projected to the ground) to TargetPos through CanGetPathToRun and walks to a point
        ///      15 m along the path. CanGetPathToRun accepts a complete or partial path whose last corner lies within max(2, sample
        ///      radius) of the target (the radius is 1.5 m, or 5 m beyond 50 m; a partial path also within 0.25 m of its height), then
        ///      tries Tools.BetterDestination (one navmesh sample, a complete path required). Every failure retries after 0.25 s; the
        ///      fifth in a row says "Can't get there.", clears the order and follows the player.
        ///    - The arrival test (EndEscortToPointByWay) is within 2 m (3D) of TargetPos, after which the intents are held 3 s and cleared:
        ///      a raw target 2 m or more off the ground can never be reached by it. The BTR escort re-sets TargetPos to the BTR's door
        ///      point (side.GoInPoints().Item1) on each refresh and uses the same path test.
        ///    So the order failed when the raw point had no navmesh within 1.5 m (5 m when far), when its nearest navmesh was a pocket
        ///    unreachable from the player, or when the player stood off the navmesh (a crate, a stair edge).
        ///    Changed (rules in Core/EscortTarget.cs, which the logic harness drives; the game side in C2Sain/EscortOrders.cs, called
        ///    from CommandMgr's escort handler and from McsBaseLayer's CanGetPathToRun and EndEscortToPointByWay):
        ///    A. The destination, chosen once at the order (EscortToWorldPosCommandAction, before the order changes anything). Paths
        ///       start from the player's navmesh point (a sample within the off-mesh rule's on-mesh radius), else from the bot's nearest
        ///       walkable ground, else the order is refused ("neither you nor the bot stands near walkable ground"). The rules, in
        ///       this order, spend at most 24 path queries (ESCORT_QUERY_CAP) together for the order and bot; a query is a complete-path
        ///       test; casts and navmesh samples are free:
        ///       1. As given: a complete path ends within 2 m (3D) of the raw point: the path's end is the destination.
        ///       2. The floor below: cast down 4 m from 0.5 m above the raw point (HighPolyWithTerrainMask); the navmesh point within 1 m
        ///          of the floor hit and no more than 0.5 m below it, when a complete path leads to it.
        ///       3. Nearby ground: a navmesh sample within 1.5 m of the raw point, then of 8 points on rings of 2, 4, 8 and 12 m around
        ///          it, each at the raw point's height and, when a floor was found elsewhere, again at the floor's. Only a candidate with
        ///          a complete path counts, and none farther than 12 m (ESCORT_MAX_FALLBACK) from the raw point seen from above. A
        ///          candidate within 1.5 m of the floor's height goes first, then the nearest to the raw point (seen from above).
        ///       4. Nothing within 12 m, or the cap spent with no candidate: refused at once, with "Can't get there." and its voice line,
        ///          before the order changes anything (the bot keeps doing what it was doing).
        ///       The result is stored as TargetPos, so the walk and the arrival test use it. The raw point, the destination, the target's
        ///       name and the order's one retry live in BotForkState.Escort. A fault in the resolver lets the order go ahead with the raw
        ///       point, as before build 23. The menus pass the target's name in the command's Extensions ("McsFork.EscortName", a string
        ///       McsValue; MCS copies Extensions into the context and serializes them for Fika); a command without one is named "the
        ///       target".
        ///    B. During the walk (inside CanGetPathToRun, for escorts only):
        ///       B1. When the path from the player's position 2 s ahead and the single better-destination sample both fail, the walk
        ///           tries the walkable ground nearest the player, then the bot's own position, as the start (the same acceptance test
        ///           as the walk's own path) before it counts a failed path.
        ///       B2. On the fifth failed path in a row a world escort runs rule A once more from the bot's walkable ground against the
        ///           order's raw point, once per order. Found: TargetPos becomes it, the count of failures restarts and the walk goes on.
        ///           Not found, or the retry already ran for this order: the walk gives up as before.
        ///       B3. A BTR escort whose door point has no accepted path is sent to the navmesh ground within 2 m, then 4 m, of the door
        ///           point that has a complete path from the bot, again on each refresh (nothing is cached: the BTR moves). Arrival counts
        ///           at that ground while it is fresh (2 s after the last refresh set it), else at the door point. The 5-failure give-up
        ///           stays.
        ///    C. Diagnostics: the "escort:" lines below, and a Build 23 section in the log tools.
        ///    D. The stamp reads v23 (ForkMinor 0, which it leaves out): "[C2/SAIN fork v23 mm:ss.s]". SETTINGS_VERSION stays 21: no
        ///       setting was added and no default moved. The 12 m, the 24-query cap, the rings (2, 4, 8 and 12 m, 8 directions), the
        ///       2 m "as given" radius, the floor cast and the BTR radii (2 m, 4 m) are tunables in Core/EscortTarget.cs, not settings;
        ///       each is a judgment, not a measurement.
        ///    Beyond the plan (the bot behavior session should look at them):
        ///    - The plan says to stop at the first ring that yields a qualifying candidate and also that a candidate on the raw point's
        ///      floor beats any on another floor even when nearer. Read literally together they stop at another floor's ground when
        ///      same-floor ground lies one ring farther. Built: the first ring that yields a same-floor candidate ends the search; a ring
        ///      that yields only another floor's candidates does not, and the nearest of those is used only when no same-floor ground
        ///      is found within 12 m.
        ///    - A ring's points are sampled at the raw point's height and, when a floor was found elsewhere, at the floor's too. A raw
        ///      point in the air (a trigger 3 m up, a switch high on a wall) has navmesh only at the floor's height, so sampling at its
        ///      own height alone would find nothing for exactly the points that need the search.
        ///    - The 12 m limit and the ranking measure distance seen from above (horizontal), as the plan's "seen from above" says for
        ///      the ranking; a point 5 m below the raw point is as near as one beside it.
        ///    - Only path queries are counted against the cap; a navmesh point already tested (within 0.1 m) is not queried twice; the
        ///      cap is per bot, since each bot's order resolves on its own.
        ///    - A BTR escort's arrival counts at the fallback ground while it is in use (B3); the plan does not say where it counts.
        ///    - "arrived" is written once per world escort order and at most once per 10 s for a BTR escort: MCS keeps the escort's intents
        ///      for 3 s after an arrival and its arrival test (and its OnPosition voice line) runs again on every tick of them.
        ///    - The "gave up" line names the target it gave up on.
        ///    Seen, not changed:
        ///    - Clear Area, the loot, quest, interaction and stationary-weapon proxy tasks and Go To share CanGetPathToRun's give-up; B1,
        ///      B3 and the retry are limited to escorts (the order's own intents decide). Clear Area's points are generated waypoints
        ///      (CommandUtils.GenerateClearAreaWaypoints) and the layer skips a stuck point itself, so it would gain little. The proxy
        ///      tasks target raw object positions (a crate's RootTransform.position, an interactable's GetPos()) as the escorts did, and
        ///      B1 does not apply to them (they path from the bot's own predicted position); the resolution of A and B2 would help to
        ///      bring a bot near the object, but their arrival is the proxy logic's own reach test (GoToExcuteProxyActionLogic), not a
        ///      2 m test, so ground within 12 m of an object is not the same as being able to use it.
        ///    - MCS's 30 s auto-teleport during an escort (EndEscortToPointByWay) lands the bot near the player, not at the target
        ///      (BotTeleport.LandingNear), and is unchanged.
        ///    - The voice-menu option API passes only a position, so an escort given from it is named "the target" in the log; it is
        ///      resolved all the same.
        ///    Diagnostics (diagnostic log; both log tools print a Build 23 section; older logs print as before):
        ///    - "escort: <bot> to <name> at (x, y, z): walkable as given, <n> path queries, <ms> ms"; or "...: <d> m away at (x, y, z)
        ///      (floor below|nearby ground, same floor|nearby ground, other floor), <n> path queries, <ms> ms"; or "...: refused, no
        ///      walkable ground within 12 m (<n> path queries), <ms> ms" ("neither you nor the bot stands near walkable ground" when
        ///      neither has a start).
        ///    - "escort: <bot> re-resolved from where it stands, <d> m from the destination at (x, y, z) (<kind>), <n> path queries,
        ///      <ms> ms" (B2); "escort: <bot> gave up after <n> failed paths (target (x, y, z))"; "escort: <bot> arrived at (x, y, z)"
        ///      with " (the BTR)" for a BTR escort; and (B3, at most one every 10 s per bot) "escort: <bot> to the BTR: no complete path
        ///      to the door point (x, y, z), walking to ground <d> m from it at (x, y, z)".
        ///    Records: no log line removed or repurposed; the "escort:" lines are new words. Schema-visible: an order that used to be
        ///    walked to the raw point and given up on after 1.25 s is now refused at once, walked to nearby ground or retried, and a
        ///    world escort now arrives within 2 m of walkable ground; its TargetPos is no longer the menu's raw point.
        ///    Pooling:
        ///    - Does NOT pool with v22 or earlier: escort outcomes (orders, refusals, arrivals, gave-up counts, where bots stood).
        ///    - POOLS with v22 UNRESTRICTED: everything else (following, guarding, areas, Go To, the stances and the squad's fights; no
        ///      other behaviour changed, and no setting or default moved).
        ///    Falsifiers (written before any v23 raid):
        ///    - A refusal that should not happen: an escort refused (an "escort: ... refused" line, or the bot saying "Can't get
        ///      there.") or given up on ("gave up after") while walkable ground with a path from the player existed within 12 m on the
        ///      target's floor, seen by the user or from a refusal line that names a target the user could walk to.
        ///    - A destination too far off: a resolved destination more than 12 m from the raw point, or on another floor ("nearby
        ///      ground, other floor") while same-floor ground was found. Read from the "escort:" lines.
        ///    - The user: a bot stopping at a spot that does not get the user to the target (the wrong side of a wall or fence).
        ///    - Too costly: an order's resolution (or the retry's) taking 10 ms or more, from the line's timing.
        ///    - One arrival, once: more than one "arrived" line for one world escort order.
        ///    Errors: any exception naming EscortTarget or the escort resolver ("(EscortTarget) failed").
        ///    Gates that cannot see the game (what the harnesses do not reach): the physics casts, navmesh samples and path queries
        ///    against real walls, doors, stairs and objects (the harness scripts its ground), how the bots walk to the chosen point, whether
        ///    that point serves the target (only the user can say), the BTR's door point and ground in a raid, the voice line, and a Fika
        ///    client's order carrying the target's name; TEST-BUILD-23.md lists what to watch for.
        ///    Measured: nothing yet (no raid has run v23).
        /// 23.1 (2026-12-07) Test build 23.1 (ForkVersion 23, ForkMinor 1): a bot holding a Go To area, or the area of its own Hold
        ///    Position, watches the way it was sent instead of back at the player, and a bot alone in an area shuffles at the squad's
        ///    rate. A bugfix build, built on build 23 (commit e4e81ec8) from miyako-carry-service/PLAN-BUILD-23.1.md (the bot behavior
        ///    session's plan of 2026-12-07). Defend Me and the team Hold Position are unchanged (build 24's subject).
        ///    The user's report (2026-12-07): "Something I've noticed is that when I use the "Go to" command, the bots do find a
        ///    position in the area they were commanded to defend at, but they seem to have a weird tendency to look in my direction,
        ///    and they've been crept up on by enemies on two occasions from what I saw."
        ///    Evidence (evidence 2026-12-07-build-23-raids: five v23 raids, Shoreline x3 and Customs x2, with the fork log and Raid
        ///    Review's positions). Facing is Raid Review's body yaw while the bot stood at its post (C2Sain:Area or AreaFromCover);
        ///    front is the area's facing, back its opposite (toward where the player stood); each quarter is 90 degrees wide, so random
        ///    facing would give 25% front, 25% back and 50% flanks.
        ///      Go To area           at the post  back  front  flanks  post on your side  walking  one shift every
        ///      one bot sent alone       2,918 s   55%     8%     37%                80%      31%            3.9 s
        ///      bots sent together       2,149 s   29%    25%     46%                47%      13%           15.3 s
        ///    .for-claude-to-reference/tools/mcs_area_facing.py reproduces it; it prints 81% for the lone bot's "post on your side"
        ///    (80.51%) and 13.5 s for the bots together with paused time left out (15.3 s counts it: raids 3 and 4 had about 73 s and
        ///    66 s paused).
        ///    The enemies who got close, all on Customs (raid 5, fork clock):
        ///    - 09:30-09:52: a Scav walked straight in from the front of 冉星's and Xiaowang #5945's areas (about 25 degrees off 冉星's
        ///      front, 20-50 degrees off #5945's). Both bots faced mostly backward (90-180 degrees off the front, usually over 150).
        ///      冉星 first heard him at 8 m, 12 s after he came within 30 m; nobody saw him until #5945 heard him at 10 m and opened
        ///      fire at about 7 m; he got within about 5 m before he died.
        ///    - 13:20-13:31: the same, a Scav from the front while both bots faced back (134-178 degrees off); 冉星 heard him at 16 m
        ///      and opened fire half a second later.
        ///    - 05:46-06:36: different. A Scav stood about 10 m from 冉星 and #5945 for about 40 s; they heard him talk twice and
        ///      turned toward him but never saw him (something solid was in the way, possibly the KAMAZ truck their posts used as
        ///      cover, or a wall); the hold kept them at their posts (SAIN's Search vetoed, "defend: holding the spot") and the
        ///      player shot him.
        ///    No carry bot lost health in any of the five raids (440 HP throughout, but for a 2-4 HP drop at 04:10 in raid 5).
        ///    The code at e4e81ec8:
        ///    - An area's plan is a Defend Me plan at the anchor (GuardPlanner.PlanArea is PlanDefend around the anchor), the area's
        ///      facing F playing the player's view. DefendSpots.PlanRing took GuardFormation.EvenYaws(N, F), which goes all the way
        ///      round: one bot F+180, two F+-90, three F+60, F+180 and F+300, four F+-45 and F+-135. It offsets the sectors from the
        ///      view so that no post stands in the player's line of fire, and a lone guard watches the player's back, leaving the
        ///      player's front to the player. Each post watches its sector wherever its spot landed (the window DefendWindow(N) is
        ///      180/N, so a lone bot's spot may be anywhere around the point and still watch F+180).
        ///    - For a Go To, F runs from the player to the anchor, so F+180 points from the point back at the player; for a member
        ///      Hold Position F is the bot's own view, so a lone holding bot watched behind itself.
        ///    - The look scan holds each look 2-4 s within 70 degrees of the watch direction (the most open of 5 tries); every 4th
        ///      look is a 1.5 s check behind within 30 degrees of the opposite direction.
        ///    - FillRing added the bots no way in took through GuardFormation.FillGaps (the widest gap all the way round), and an area
        ///      bot with no post (McsGuardLayer.PickFollowSpot) watched away from the anchor, toward the player whenever the spot was on
        ///      the player's side (3 times in these raids).
        ///    - TeamModesAreas.GetAreaPost passed the area's member count to DefendShuffle.Tick as the living bots, so a bot alone in
        ///      its area rolled SoloMoveChance (0.8 every 2-3 s), the chance meant for the last carry bot alive.
        ///    Changed (rules in Core/GuardFormation.cs, Core/AreaHold.cs and Core/DefendOverflow.cs, which the logic harness drives;
        ///    the game side in GuardPlanner.cs, TeamModes.cs, TeamModesAreas.cs and Layers/McsGuardLayer.cs):
        ///    A. A front-facing area (AreaRules.FacesFront: every Go To area and a member Hold Position; a team Hold Position is
        ///       anchored where the player stands and keeps build 22's full ring around the player):
        ///       - The ring's N sectors cover the front half, F - 90 + 180 (i + 0.5) / N (GuardFormation.FrontYaws): one bot F, two
        ///         F+-45, three F and F+-60, four F+-22.5 and F+-67.5. The windows, the spot scoring and cover, the line-of-fire
        ///         keep-out (F +- 20 degrees seen from the anchor) and the sector watch are unchanged, so bots set up beside and ahead
        ///         of the point and watch away from the player.
        ///       - Ring bots added later stay in front (GuardFormation.FillFrontGaps: the arc F-90 .. F+90 taken as a line, the new
        ///         yaw in the middle of the widest gap, between neighbours or between an end of the arc and the nearest yaw; a tie
        ///         goes to the gap nearer F-90; with nothing taken the first yaw is F).
        ///       - A way in whose point is more than 90 degrees off F, seen from the anchor, is not offered to an outer bot
        ///         (DefendOverflow.Candidates' optional facing yaw, on the area path only).
        ///       - A bot with no post watches F instead of away from the anchor.
        ///       - Unchanged: AreaRules.FacingYaw, the shifts (which keep each post's sector), the help calls (an enemy behind still
        ///         has an owner), threat turning, the look scan and its check behind, the team Hold Position, Defend Me and guarding.
        ///       - Area post lines (plans and shifts) end with ", watching the area's front" or ", watching <n> deg right|left of the
        ///         area's front"; Defend Me's lines are byte-identical.
        ///    B. GetAreaPost passes DefendShuffle.Tick the squad's living carry bots (kept by SyncAreas in Entry.LivingBots at the
        ///       last squad tick; AreaRules.ShuffleCount takes the larger of it and the area's members, so the area's own count stands
        ///       in until one is known), so only the last bot alive shuffles at SoloMoveChance. Defend Me keeps its own count, the
        ///       bots defending the player.
        ///    C. Tools: a Build 23.1 section in mcs_fork_log_summary.py and mcs_cohesion_stats.py (area plans by ring, the area posts
        ///       watching within 90 degrees of the front, area shifts per bot-minute alone and together) and the Raid Review facing
        ///       tool mcs_area_facing.py.
        ///    D. The stamp reads v23.1: "[C2/SAIN fork v23.1 mm:ss.s]". SETTINGS_VERSION stays 21: no setting was added and no default
        ///       moved.
        ///    Beyond the plan (the bot behavior session should look at them):
        ///    - An area plan's header ends "; front-facing ring" or "; full ring" (AreaRules.RingText), so the log tools can tell the
        ///      two kinds apart.
        ///    - A front-facing area's bot with no post watches F even when no spot near the anchor was found for it at all.
        ///    - A front-facing area's header counts "ways in near you" over the ways in front only.
        ///    - B's count lives in Core (AreaRules.ShuffleCount), so the harness drives it.
        ///    Diagnostics: the two notes above on area plan headers and post lines. No log line is removed or repurposed; the words
        ///    are appended, and Defend Me's, guard and follow lines read as before.
        ///    Pooling:
        ///    - Does NOT pool with v23 or earlier: anything measured while bots hold a Go To or a member Hold Position area (where the
        ///      posts are, where the bots look, shift rates, walking time and fights at an area).
        ///    - POOLS with v23 UNRESTRICTED: everything else, the team Hold Position areas and Defend Me included (their plans are
        ///      unchanged; B changes nothing for them unless a team hold has a single member while other bots live elsewhere: pool that
        ///      case with care).
        ///    Falsifiers (written before any v23.1 raid; measured with mcs_area_facing.py over at least 10 minutes of lone-bot Go To
        ///    post time):
        ///    - The facing did not take: a lone Go To bot faces its area's back quarter more than 20% of the time (it was 55%) or its
        ///      front quarter less than 30% (it was 8%); bots together: back more than 20% (it was 29%). Any of these means something
        ///      other than the plan's sector is turning them (SAIN's own looks, the scan's preference for open sightlines or the check
        ///      behind): send it back for a look.
        ///    - Still restless: a lone area bot shifting more often than once every 10 s (in these raids it shifted every 3.9 s).
        ///    - The user: a bot holding a Go To that keeps looking at the user while nothing is happening, or one set up in the user's
        ///      line of fire in front of the point aimed at. (Bots looking the right way but still missing enemies who walk in from
        ///      the front is a separate problem, vision or cover.)
        ///    - Cost: an area plan whose one frame takes 3 ms or more (build 22's rule).
        ///    Errors: any exception naming FrontYaws, FillFrontGaps, PlanArea, GetAreaPost or the overflow's facing filter.
        ///    Gates that cannot see the game (what the harnesses do not reach): where the bots really look and stand in a raid (SAIN's
        ///    own looks, the scan's choice of open sightlines), whether the front sectors put cover between the bot and the enemy,
        ///    and the walks to the posts; TEST-BUILD-23.1.md lists what to watch for.
        ///    Measured: nothing yet (no raid has run v23.1).
        /// 24 (2026-12-08) Test build 24, "Defend Me 2.0": under Defend Me the bots assume the player covers no angle, so a bot on
        ///    the ring scans the whole sector it was posted for, the player's front included. Built on build 23.1 (commit c466b3fa)
        ///    from miyako-carry-service/PLAN-BUILD-24.md (the bot behavior session's plan of 2026-12-07).
        ///    The user's rule (2026-12-07): "For "Defend Me", the bots must assume that I am not covering an angle. Usually, this
        ///    command is used for when I cannot defend myself in a meaningful capacity (typically from being locked in an animation,
        ///    like packing mags or performing surgery on a limb), but sometimes I will also use it when I want to get the bots to
        ///    strategically place themselves in an area."
        ///    The code at c466b3fa:
        ///    - The ring is built around the player's view F when the plan is made (GuardFormation.EvenYaws): one bot F+180, two
        ///      F+-90, three F+60, F+180 and F+300, four F+-45 and F+-135. The half-spacing offset keeps every post out of the
        ///      player's line of fire. Each post watches its sector direction (or the plan's threat), and its sector is 180/N wide
        ///      either side.
        ///    - The look scan (Core/LookScan.cs) was the same for every post: 2-4 s looks within +-70 degrees of the watch, the most
        ///      open of 5 tries, every 4th look a 1.5 s check behind within +-30 degrees of the opposite direction. So a lone bot,
        ///      watching the player's back, looked toward the player's front only on its checks behind, and two bots at the player's
        ///      sides never aimed a look within 20 degrees of the player's front or back. Rings of three or four were already covered
        ///      (their sectors of 60 and 45 degrees fit inside 70).
        ///    - Nothing else left an angle to the player: ThreatSectors.ShouldFace turns the closest bot to a threat no watch
        ///      covers, and DefendHelp.OwnerIndex gives every enemy an owner.
        ///    - A team Hold Position uses the same ring around its anchor; since v23.1 a Go To and a member Hold Position use
        ///      front-half sectors (90/N wide either side).
        ///    Changed (rules in Core/GuardFormation.cs and Core/LookScan.cs, which the logic harness drives; the game side in
        ///    GuardPlanner.cs, BotForkState.cs, Layers/McsGuardLayer.cs and Logics/GuardLogics.cs):
        ///    A. A ring post records its sector's half-width (GuardPost.ScanHalfWidth, GuardFormation.ScanHalfWidth): 180/N for
        ///       Defend Me and a team Hold Position, 90/N for a front-facing area; a bot added to fill a ring gap takes the width of
        ///       the whole ring's count, and a shift keeps its post's. 0 (the default arc) for a post watching a threat, an outer
        ///       post, a support spot, a guard post and a follow spot.
        ///    B. An ordinary look's arc is the larger of 70 degrees and the post's half-width, at most 180 (LookScan.OrdinaryArc);
        ///       the check behind is unchanged. McsGuardLayer carries the half-width with the watch direction (BotForkState.
        ///       GuardScanHalfWidth, 0 again at a follow spot) and GuardLook.Scan passes it to LookScan.Tick. So a lone bot on the ring
        ///       looks all the way round the player, two bots each sweep their whole half, three and four scan as before, and a lone
        ///       Go To bot sweeps its whole front half (+-90) instead of +-70.
        ///    C. Unchanged: the ring's sectors and spots, the line-of-fire keep-out, help calls, threat turning, the outer posts, the
        ///       shuffle, guarding and following.
        ///    D. A post line whose half-width is over 70 ends ", scanning N deg either side" (LookScan.ScanClause), after any doorway
        ///       and watch words. mcs_fork_log_summary.py and mcs_cohesion_stats.py gain a Build 24 section (Defend Me and team Hold
        ///       posts carrying the clause by ring size), and mcs_area_facing.py a Defend Me part (the quarters of the player's facing
        ///       at each plan, by ring size and indoors or outdoors, and the longest stretch in which neither of a ring of two faced
        ///       within 30 degrees of it).
        ///    E. The stamp reads v24: "[C2/SAIN fork v24 mm:ss.s]". SETTINGS_VERSION stays 21: no setting was added and no default
        ///       moved.
        ///    Beyond the plan (the bot behavior session should look at them):
        ///    - The ring's planned posts keep the half-width of their own count when a bot fills a gap, as the plan's A words it: a
        ///      ring of three beside the player after a way in gave no post can hold two bots at 90 degrees and one at 60.
        ///    - Indoors, Defend Me often finds fewer ring spots than bots (the 2026-12-07 v23 raids: of 15 indoor plans with two
        ///      beside the player, 8 had one ring post and 1 had none). The bot without a post takes a follow spot and scans +-70,
        ///      and the posted one sweeps only its own half (+-90), so the rule is not fully met there. Left as the plan scopes it
        ///      (follow spots carry 0).
        ///    Diagnostics: the clause above on post lines. No log line is removed or repurposed; guard, follow, support and outer
        ///    post lines read as before.
        ///    Pooling:
        ///    - Does NOT pool with v23.1 or earlier: where Defend Me's and team Hold Position's bots look while one or two bots are
        ///      on the ring, and where a lone Go To bot looks (its scan widens from +-70 to +-90).
        ///    - POOLS with v23.1 UNRESTRICTED: everything else, rings of three or more bots included (their scans do not change), and
        ///      every position measure (no spot moves).
        ///    Falsifiers (written before any v24 raid; measured with mcs_area_facing.py outdoors, over at least 5 minutes of such
        ///    watch time; indoors a wall in front of the player rightly draws no looks):
        ///    - One bot on the ring, nothing happening: it faces the player's front quarter less than 20% of its watch time
        ///      (expected: about a third).
        ///    - Two bots on the ring: neither faces within 30 degrees of the player's front for 60 s at a stretch.
        ///    - The lone Go To bot still meets 23.1's falsifiers (back quarter 20% or less, front quarter 30% or more).
        ///    - The user: under Defend Me, an enemy reaching the user while busy, from a side no bot looked at.
        ///    Errors: any exception naming LookScan, OrdinaryArc, ScanClause or ScanHalfWidth.
        ///    Gates that cannot see the game (what the harnesses do not reach): where the bots really look in a raid (SAIN's own
        ///    looks, and the scan's pick of the most open of its 5 tries, which can keep a bot off a walled side), how the turn looks
        ///    when a bot swings from one side to the other, and whether a bot that looks the right way also sees the enemy;
        ///    TEST-BUILD-24.md lists what to watch for.
        ///    Measured: nothing yet (no raid has run v24).
        /// 24.1 (2026-12-17) Test build 24.1 (ForkVersion 24, ForkMinor 1): readable F12 settings. A text and menu build; no bot
        ///    behaviour and no default changes. Built on build 24 (commit 87375725) from bepinex-config-text/PLAN.md, session A, with
        ///    the text in bepinex-config-text/TEXT-TABLES.md.
        ///    The problem: the user's settings menu is BetterBepInEx, which shows each setting's DispName, Description and Category
        ///    verbatim and never calls McsLocalized (upstream MCS translated its lookup ids only inside its patch on the old
        ///    ConfigurationManager window). So every fork setting showed as "McsFork/IdleRadius Key" and its section as "MCSFORK/
        ///    SECTION", and upstream's own as "Mcs/EnableLooting Key" and "MCS/A.BASIC".
        ///    Changed:
        ///    A. Fork settings (all 73, still ONE section, the group word in front of each name): ForkConfig hands each one its
        ///       resolved English name as ConfigurationManagerAttributes.DispName, the section text as Category and the description
        ///       as the ConfigDescription text (so the .cfg's "##" comment lines read the same). The ForkText values were rewritten
        ///       to the new text: what the setting does, its default, and what raising or lowering it changes. ForkText.TryGet now
        ///       also returns true for a string that is itself one of the table's values, so the stock window's second McsLocalized
        ///       pass leaves resolved text alone. The old wording is in git at 87375725; its history is recorded at ForkText's doc
        ///       comment.
        ///    B. Upstream's settings in the fork (21 visible entries and FormationPresets): C2Sain/UpstreamSettingText.cs holds an
        ///       English name and description per key and an English title per section ("A. Looting, formation and voice", "B.
        ///       Command menu", "C. Teammate display", "Z. Debug (not for normal use)"); Register merges it into the caller's
        ///       attributes only where a field is null, so the formation matrix's CustomDrawer and the debug rows' IsAdvanced stay.
        ///       FormationPresets became Browsable = false (it showed its JSON as an editable row). The "Looting: never pick up"
        ///       options now carry English labels (EBlockItemType's [Description] strings; the members, which are the saved values,
        ///       are untouched).
        ///    C. The stock window's patch compares config KEYS now (DrawSinglePluginPatch.KeyOf) where it compared DispName: the
        ///       preset rename/delete list under the save-preset hotkey and the hide list.
        ///    D. Section order in BetterBepInEx: ForkConfig.Bind runs after the PLAYER settings and before DEBUG, so it lists A, B, C,
        ///       D (the fork's), Z. Neither Bind nor MigrateDefaults reads an upstream entry.
        ///    E. Text found wrong against the code while this was written (the code won): "Diagnostics: diagnostic log" does not turn
        ///       the timing switches on (each of them needs it on), and a few names inside descriptions did not match the row they
        ///       pointed at.
        ///    F. The stamp reads v24.1: "[C2/SAIN fork v24.1 mm:ss.s]". SETTINGS_VERSION stays 21: no default moved, and no key or
        ///       section id changed, so every saved value survives.
        ///    Records: unaffected (the diagnostic log's lines are unchanged except for the version tag). Pooling: UNRESTRICTED with
        ///    v24 for every measure; the boundary is only a menu change.
        ///    Falsifiers (menu build, written before it was installed): in BetterBepInEx any row or section header still showing an
        ///    id (a "Mcs/" or "McsFork/" prefix, or a name ending " Key"); a saved value (for example the guard post limits, the
        ///    stance, fast doors) not carried over; FormationPresets still editable as a row; the stock window losing its preset
        ///    rename/delete list or showing a hidden row.
        ///    Not seen by any gate: whether BetterBepInEx runs the formation matrix's CustomDrawer (TEST-BUILD-24.1.md asks).
        /// </summary>
        public const int ForkVersion = 24;

        /// <summary>
        /// The minor part of the behaviour version, added for build 21.1 (the user's numbering, 2026-11-30): a build numbered under
        /// ForkVersion raises it; a new ForkVersion sets it back to 0, which the stamp leaves out. Changelog entries are at
        /// <see cref="ForkVersion"/>.
        /// </summary>
        public const int ForkMinor = 1;

        /// <summary>Short label used in logs and the overlay: "C2/SAIN fork v21.1" (Core/VersionStamp.cs).</summary>
        public static readonly string Label = VersionStamp.Label(ForkVersion, ForkMinor);

        /// <summary>
        /// The assembly's version stamp, "1.1.4.100+&lt;first 8 characters of the commit it was built from&gt;", written into the
        /// DLL by the build (InformationalVersion). Read once at startup for the "loaded" log line so a log names the commit
        /// that wrote it; "unknown" when the assembly carries none or reading it fails. Reads the assembly's metadata only.
        /// </summary>
        public static string BuildStamp()
        {
            try
            {
                var attribute = typeof(ForkInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
                var stamp = attribute?.InformationalVersion;
                if (string.IsNullOrEmpty(stamp))
                {
                    return "unknown";
                }
                var plus = stamp.IndexOf('+');
                return plus >= 0 && stamp.Length > plus + 9 ? stamp.Substring(0, plus + 9) : stamp;
            }
            catch (Exception)
            {
                return "unknown";
            }
        }
    }
}
