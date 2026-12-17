// ForkText.cs -- English text for everything the C2/SAIN fork adds or renames.
//
// Upstream MCS keeps its strings in the server mod's locale files
// (Server/Assets/database/locales/global/*.json). The fork leaves the server
// untouched, so its own strings live here. StringExtensions.McsLocalized checks
// this table first, which covers setting names and descriptions, command
// descriptions and subtitle keys. Menu entry names are passed already resolved
// (ForkText.Get) because the game's action panel localizes those itself.
// Setting text (build 24.1): the F12 menu BetterBepInEx never calls McsLocalized,
// so ForkConfig hands each setting its resolved English name (ForkText.Get of
// "McsFork/<name> Key") as DispName, the section text as Category and the
// description text as the ConfigDescription. The stock configuration window
// still runs those through McsLocalized, which TryGet answers with the text
// itself.
// Reads and writes no files.

using System.Collections.Generic;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>
    /// Fork string table (English only; every language sees English). Owner: this class; written by <see cref="Override"/> on
    /// the main thread, read by StringExtensions.McsLocalized, ForkConfig.Bind and the command code.
    /// Provenance of the setting texts (fork v24.1 rewrote all 73 "McsFork/... Key" and "Description" values in plain
    /// English, the group word in front of each name, with TEXT-TABLES.md in bepinex-config-text as the source): the earlier
    /// wording is in git at commit 87375725. The history the old descriptions carried is recorded where it is justified:
    /// BreakOffGrace 10 to 30, AggressiveLeash 100 to 40 and the IrBrightness and StrobeThermalPeriod moves at
    /// ForkConfig.MigrateDefaults; the 20-30 ms planning cost at Core/PlanSlicer; Reactive having been Passive before v18 at
    /// ForkCommands and Core/StanceMigration; the 0.6 and 0.8 leash factors at ForkInfo (v19) and EngageTactics; the
    /// Box design and the red IR light of build 13 at Core/PoleDesigns and ForkInfo (13, 14); the log lines that
    /// "Diagnostics: diagnostic log" writes at ForkConfig.DebugLog.
    /// </summary>
    internal static class ForkText
    {
        private static readonly Dictionary<string, string> _text = new()
        {
            // Settings section and entries (read by ForkConfig for DispName, Category and the description; the stock window's
            // drawer runs them through McsLocalized).
            ["McsFork/Section"] = "D. C2 / SAIN brains (fork)",
            ["McsFork/IdleRadius Key"] = "Guard: standing-still radius (m)",
            ["McsFork/IdleRadius Description"] = "How far you can drift and still count as standing still. Stay inside it for the standing-still time and the bots stop following and spread out to guard you. Default 3. Larger starts guarding while you shuffle about; smaller needs you to really stop.",
            ["McsFork/IdleSeconds Key"] = "Guard: standing-still time (s)",
            ["McsFork/IdleSeconds Description"] = "Seconds you must stay inside the standing-still radius before the bots spread out to guard you. Default 3. Lower starts guarding sooner but flips between following and guarding more often when you pause briefly.",
            ["McsFork/GuardRadius Key"] = "Guard: zone radius (m)",
            ["McsFork/GuardRadius Description"] = "Once the bots are guarding, moving farther than this from where you stopped sends them back to following. Default 15. Larger lets you move around without breaking up the guard; smaller makes them follow again sooner. Applies from the next time they start guarding.",
            ["McsFork/GuardPostMin Key"] = "Guard: nearest post (m)",
            ["McsFork/GuardPostMin Description"] = "When the bots guard you, their posts are at least this far from you. Default 3. Indoors it is cut to fit within the 8 m indoor limit. If it is not below the farthest post, the farthest is raised to 1 m beyond it.",
            ["McsFork/GuardPostMax Key"] = "Guard: farthest post (m)",
            ["McsFork/GuardPostMax Description"] = "When the bots guard you, their posts are at most this far away; each takes the best cover it finds within it. Default 12. Higher spreads them wider and finds more cover, but they cover each other less. Indoors posts stay within 8 m whatever this is.",
            ["McsFork/KeepDoorsClear Key"] = "Guard: keep doorways clear",
            ["McsFork/KeepDoorsClear Description"] = "Stops carry bots blocking doorways: guards watch a doorway from beside it instead of standing in it, at most two share one, and in a fight no bot takes cover in a doorway another bot holds. Default on. On means fewer jams and fewer shots into each other, but a cramped room may leave a doorway unguarded. Off lets bots stand in doorways.",
            ["McsFork/CombatEndDelay Key"] = "Combat: ends after (s)",
            ["McsFork/CombatEndDelay Description"] = "Seconds with nobody in your squad fighting before the bots leave combat and go back to following or guarding. Default 10. Higher keeps them in fight mode longer after the last shot; lower brings them back to you sooner but can pull them out of a fight that only paused.",
            ["McsFork/ChaseMin Key"] = "Combat: shortest chase (s)",
            ["McsFork/ChaseMin Description"] = "Reactive and Defensive stances only: each chase after an enemy lasts a random time between the shortest and longest chase, and ends at once if another enemy shows up. Default 3.",
            ["McsFork/ChaseMax Key"] = "Combat: longest chase (s)",
            ["McsFork/ChaseMax Description"] = "Reactive and Defensive stances only: the upper end of the random chase time. Default 5. Higher lets bots pursue farther from you; lower keeps them closer. Below the shortest chase, the shortest is used.",
            ["McsFork/ReturnRadius Key"] = "Combat: back-with-you radius (m)",
            ["McsFork/ReturnRadius Description"] = "Reactive and Defensive stances only: after a chase is cut off, the bot may not chase again until it is back within this distance of you (of its area's centre if it holds a Go To Point or Hold Position area). Default 6. Larger lets it re-engage sooner; smaller keeps it out of chases until it is right beside you.",
            ["McsFork/FollowDistance Key"] = "Follow: distance (m)",
            ["McsFork/FollowDistance Description"] = "A bot starts walking after you once it is this far away. Default 8. Lower keeps the bots tighter but they move more and bunch up; higher lets them hang back. Not used while Keep Formation is on.",
            ["McsFork/FollowTrail Key"] = "Follow: trail you while you move",
            ["McsFork/FollowTrail Description"] = "On (default): a bot that falls behind sprints to catch up whatever your pose or speed, then keeps pace while you move and stops only when you slow down near it; a bot stuck on the way finds a new path after 2 s. Off: each bot walks to one spot near you and waits, copying your pace even when far behind, so it falls back when you crouch or walk slowly.",
            ["McsFork/FollowCatchUp Key"] = "Follow: teleport stuck bots after (s)",
            ["McsFork/FollowCatchUp Description"] = "Seconds a bot 15 m or more away may go without a walkable route to you before it is teleported near you. Default 10; 0 turns it off. Never in a fight (except during Break off or Regroup), never for a bot on its own order, and at most once every 30 s per bot. Higher waits longer for a bot taking the long way; lower rescues a stuck bot sooner but may teleport one that was nearly there.",
            ["McsFork/ReachSnap Key"] = "Follow: rescue bots stuck off the ground",
            ["McsFork/ReachSnap Description"] = "A bot stuck off walkable ground for 4 s is moved onto walkable ground within 3 m, or teleported to you if there is none and you are not in a fight (a bot holding an area goes back near its post instead). Default on. Off leaves it stuck until you use Teleport. Bots on a mounted weapon, being healed or in the BTR are left alone.",
            ["McsFork/BotPassThrough Key"] = "Movement: bots pass through each other",
            ["McsFork/BotPassThrough Description"] = "Your carry bots do not collide with each other, as they already pass through you, so one standing in a doorway or corridor no longer blocks the rest. Default on. The cost: two bots can briefly overlap. Off makes them solid to each other.",
            ["McsFork/BreakOffArrive Key"] = "Break off: arrival radius (m)",
            ["McsFork/BreakOffArrive Description"] = "A Break off or Regroup ends once the bot is this close to you, but never closer than 5 m, so values of 5 or less change nothing. Default 3. Raise it above 5 to end recalls sooner and farther from you.",
            ["McsFork/BreakOffTimeout Key"] = "Break off: give up after (s)",
            ["McsFork/BreakOffTimeout Description"] = "A Break off or Regroup gives up on a bot that has not got 2 m closer to you for this long; a bot that keeps closing in is never given up on. Default 20. Higher is more patient with a slowed or stuck bot; lower gives up sooner.",
            ["McsFork/BreakOffGrace Key"] = "Break off: no-chase time (s)",
            ["McsFork/BreakOffGrace Description"] = "After a Break off or Regroup brings a bot back or gives up on it, the bot may not chase or flank for this long, so it does not run straight back out; it still shoots from where it stands. Default 30. Higher keeps it out of the fight longer; 0 lets it go straight back.",
            ["McsFork/Stance Key"] = "Stance: squad stance",
            ["McsFork/Stance Description"] = "How the carry bots fight. Default Defensive. The Team > Combat > Stance menu changes this setting too.\n- Passive: fires only at enemies within the Passive range that attacked first; never chases or throws grenades.\n- Reactive: holds fire until one of you is shot at, then fights as Defensive.\n- Defensive: stays within the fight radius, prefers cover, chases briefly, no grenades.\n- Aggressive: pushes and flanks within the Aggressive leash, uses grenades.\n- HyperAggressive: charges with no leash and uses grenades; expect to be left behind.",
            ["McsFork/PassiveEngagesWhenYouShoot Key"] = "Stance: Reactive fights when you shoot",
            ["McsFork/PassiveEngagesWhenYouShoot Description"] = "In the Reactive stance, your own shot at an enemy releases the squad to fight, as well as a bot or you being shot at. Default on. Off keeps them holding fire after you open up, until someone is shot at.",
            ["McsFork/PassiveRange Key"] = "Stance: Passive firing range (m)",
            ["McsFork/PassiveRange Description"] = "In the Passive stance, bots never fire at an enemy farther than this from them, even one shooting at you; closer in, they fire only at an enemy that already attacked you or them. Default 15. Higher answers attackers from farther away but may take kills you wanted; lower keeps them quiet until an attacker is close.",
            ["McsFork/AggressiveLeash Key"] = "Stance: Aggressive leash (m)",
            ["McsFork/AggressiveLeash Description"] = "How far from you Aggressive bots may fight, chase and flank. A bot past it for 3 s in a fight is called back, and moves that would end beyond it are refused (bots holding an area measure from its centre). Default 40. Higher lets them pursue farther but leaves you more alone; lower keeps them close but lets enemies slip away.",
            ["McsFork/SquadFocus Key"] = "Combat: fight as one",
            ["McsFork/SquadFocus Description"] = "In a fight, the bots go after the same enemy, picked by the threat to you: one shooting at you first, then the one you marked with \"I see the enemy\", then one that hit a bot, then the nearest. A bot still answers a close threat itself, and Passive, Defend Me and area bots pick their own. Default on. Off lets every bot pick its own enemy.",
            ["McsFork/FightRadius Key"] = "Combat: fight radius (m)",
            ["McsFork/FightRadius Description"] = "How far from you Passive, Reactive and Defensive bots may fight. A bot past it for 3 s in a fight is called back, and chases and cover moves beyond it are refused. Default 25. Higher gives them more room and cover but leaves you more alone; lower keeps them near you but calls them back more often. Aggressive bots use the Aggressive leash instead.",
            ["McsFork/WoundedShare Key"] = "Combat: wounded bots stop chasing below (%)",
            ["McsFork/WoundedShare Description"] = "A bot whose total health is below this share stops chasing and takes cover, where it still shoots what it sees and can heal. Default 50; 0 turns it off. Higher pulls hurt bots back sooner; lower lets them keep pushing. Hyper-aggressive bots ignore it.",
            ["McsFork/DefendHoldRadius Key"] = "Defend Me: hold radius (m)",
            ["McsFork/DefendHoldRadius Description"] = "Under Defend Me or at a Go To Point / Hold Position area, each bot fights from its spot: it will not chase, flank or move to cover farther than this from it, and walks back if it is beyond. Default 8. Higher lets them use cover farther off; lower keeps them tight but often in worse cover. A whole-squad fight lifts it.",
            ["McsFork/DefendHelpAt Key"] = "Defend Me: call for help at (enemies)",
            ["McsFork/DefendHelpAt Description"] = "Under Defend Me or in an area, each bot handles the enemies on its own side. A bot with this many enemies on its side (seen or heard in the last 10 s) calls the nearest idle bot to help. Default 2. 1 sends help against every lone enemy; higher keeps more bots on their spots but leaves each to face more alone.",
            ["McsFork/DefendGroupAt Key"] = "Defend Me: whole squad joins at (enemies)",
            ["McsFork/DefendGroupAt Description"] = "Under Defend Me or in an area, one bot facing this many enemies, or the squad facing one more than this in total, brings every bot into one fight. It ends after 15 s with no bot facing the call-for-help number. Default 3. Lower pulls everyone in sooner; higher holds the spots against bigger groups. Keep it above the call-for-help number.",
            ["McsFork/DefendKeepBeside Key"] = "Defend Me: bots kept beside you indoors",
            ["McsFork/DefendKeepBeside Description"] = "With Defend Me indoors (or a Go To Point or Hold Position area indoors), this many bots stay close by, 3-5 m out; the rest take posts just outside the doorways and halls into the room. Default 2; 4 keeps every bot close. Higher keeps more bots with you but crowds the room; lower covers more ways in but puts bots farther away.",
            ["McsFork/AreaHold Key"] = "Orders: Go To and Hold Position hold an area",
            ["McsFork/AreaHold Description"] = "On (default): Go To Point and Hold Position make the bots take covered posts around a spot (Go To: where you aimed; team Hold: where you stand; one bot's Hold: where that bot stands) and stay there when you leave, until you give another order. Off: each bot goes to one spot and just stands there.",
            ["McsFork/EngageFlanking Key"] = "Stance: Aggressive flanking",
            ["McsFork/EngageFlanking Description"] = "In the Aggressive stance, one bot at a time circles round to the side of the enemy's last known position while the others give covering fire. Default on. Off makes them push straight in.",
            ["McsFork/RecklessStyle Key"] = "Stance: Hyper-aggressive style",
            ["McsFork/RecklessStyle Description"] = "How Hyper-aggressive bots fight: GigaChad (aggressive but still uses cover) or Wreckless (charges and sprints round corners). Default Random, picked per bot each time it enters the stance.",
            ["McsFork/FoliageSight Key"] = "Combat: see out of bushes (m)",
            ["McsFork/FoliageSight Description"] = "Carry bots see and shoot through bushes and grass this close to their own eyes, so a bot hiding in a bush is not blind; enemies still cannot see in. Default 2; 0 turns it off. Larger values start to let them shoot through bushes in front of them.",
            ["McsFork/EscortSprint Key"] = "Escort: sprint burst (s)",
            ["McsFork/EscortSprint Description"] = "On an Escort task, the leading bot sprints for this long, then walks and looks around. Default 3. Higher gets there sooner but is harder to keep up with.",
            ["McsFork/EscortWalkMin Key"] = "Escort: shortest walk (s)",
            ["McsFork/EscortWalkMin Description"] = "Shortest walk between an escorting bot's sprint bursts. Default 3.",
            ["McsFork/EscortWalkMax Key"] = "Escort: longest walk (s)",
            ["McsFork/EscortWalkMax Description"] = "Longest walk between sprint bursts; each walk is a random length between the shortest and this. Default 5. Below the shortest walk, the shortest is used.",
            ["McsFork/EscortWait Key"] = "Escort: wait for you beyond (m)",
            ["McsFork/EscortWait Description"] = "If you fall this far behind an escorting bot, it stops and watches until you are within 8 m; if you get this far ahead, it sprints to catch up. Default 20. Lower keeps it closer to you either way; higher gives it more room.",
            ["McsFork/OutOfCombatStims Key"] = "Movement: use stims outside combat",
            ["McsFork/OutOfCombatStims Description"] = "On: bots inject any stim they carry every 30 s, even out of combat (the original mod's behaviour; an SJ6 makes an escort hard to keep up with). Default off: bots still use stims in a fight.",
            ["McsFork/GapCrossing Key"] = "Movement: vault and drop shortcuts",
            ["McsFork/GapCrossing Description"] = "On: bots take the original mod's shortcuts, vaulting through windows and over walls and dropping off ledges. Default off, because these made bots clip into walls and end up in spots nobody can reach.",
            ["McsFork/McsFastDoors Key"] = "Movement: instant door opening",
            ["McsFork/McsFastDoors Description"] = "On: bots use the original mod's door handling, which opens doors instantly and ignores the game's rules on which doors may be opened. Default off: the game's and SAIN's door handling are used.",
            ["McsFork/HearFootsteps Key"] = "Hearing: hear AI footsteps",
            ["McsFork/HearFootsteps Description"] = "Lets carry bots hear AI enemies walking and sprinting; without it they hear only human players' footsteps. Walls, distance and headsets still decide whether a step is heard. Default on.",
            ["McsFork/GunshotRange Key"] = "Hearing: gunshot range (m)",
            ["McsFork/GunshotRange Description"] = "Carry bots ignore gunshots farther away than this, so a distant fight does not pull them off you; bullets passing near them still count. Default 25; 0 = no limit. Higher makes them react to more distant fights.",
            ["McsFork/FollowFootstepRange Key"] = "Hearing: alert range while following (m)",
            ["McsFork/FollowFootstepRange Description"] = "While following you, the squad reacts only to enemies heard within this distance, footsteps or shots: it stops and takes cover facing the sound. Default 30; 0 = no limit. Higher warns of farther sounds but stops the squad more often.",
            ["McsFork/SayIHearSomething Key"] = "Hearing: say \"I hear something\"",
            ["McsFork/SayIHearSomething Description"] = "A bot that hears an enemy it has not seen says so, at most once every 20 s per squad and not during a fight. Default on.",
            ["McsFork/IHearSomething"] = "I hear something.",
            ["McsFork/PlannerBudget Key"] = "Guard: planning time per frame (ms)",
            ["McsFork/PlannerBudget Description"] = "How many milliseconds per frame the bots may spend working out where to stand (guarding, Defend Me and areas). Default 3. Higher finds new spots sooner but can make frames hitch, mostly indoors; lower is smoother but new spots arrive later. 30 does all the work in one frame.",
            ["McsFork/StrobeThermal Key"] = "Markers: thermal ID marker",
            ["McsFork/StrobeThermal Description"] = "Puts a thin pole on each carry bot's helmet that shows hot, in a moving pattern, through ECOTI's thermal view, so you can tell your bots from enemies. Only ECOTI's thermal shows it. Default on.",
            ["McsFork/ThermalDesign Key"] = "Markers: thermal design",
            ["McsFork/ThermalDesign Description"] = "How the thermal marker looks. BarberPole (default): hot bands slide up the pole. RisingPulse: one band climbs, then a pause. SeeSaw: the two halves take turns. PolePulse: the whole pole blinks. Flag: steady pole with a blinking flag on top. SteadyPole: no movement. Box: a small blinking box on the helmet, no pole.",
            ["McsFork/StrobeThermalPeriod Key"] = "Markers: thermal pattern cycle (s)",
            ["McsFork/StrobeThermalPeriod Description"] = "Seconds one cycle of the thermal pattern takes. Default 1. Shorter is livelier and easier to spot but can look like flicker; longer is calmer and easier to follow.",
            ["McsFork/StrobeThermalHeat Key"] = "Markers: thermal heat (C)",
            ["McsFork/StrobeThermalHeat Description"] = "How hot the marker's hot parts are, in degrees Celsius. Default 65. Above about 55 nothing changes (ECOTI already shows it at full brightness); at or below the air temperature it vanishes.",
            ["McsFork/PoleLength Key"] = "Markers: thermal pole length (m)",
            ["McsFork/PoleLength Description"] = "How tall the thermal pole stands above the helmet. Default 1. Taller stands out more and shows above low cover; shorter hugs the helmet. Not used by the Box design.",
            ["McsFork/PoleWidth Key"] = "Markers: thermal pole width (m)",
            ["McsFork/PoleWidth Description"] = "How thick the thermal pole is up close. Default 0.08. Thicker is easier to see far away but looks heavier up close. Not used by the Box design.",
            ["McsFork/PoleWidenAtRange Key"] = "Markers: widen thermal pole at range",
            ["McsFork/PoleWidenAtRange Description"] = "Makes the pole thicker the farther away the bot is, so it stays visible in ECOTI's view (never more than 0.5 m wide). Default on. Off keeps the set width at every distance; the pole may then flicker or vanish beyond about 60 m.",
            ["McsFork/MarkerHeight Key"] = "Markers: thermal marker height (m)",
            ["McsFork/MarkerHeight Description"] = "How far above the bot's head the foot of the thermal pole (or the Box) sits. Default 0.18, which stands it on the helmet. Higher lifts it off the helmet; lower sinks it in.",
            ["McsFork/BeaconSize Key"] = "Markers: thermal box size (m)",
            ["McsFork/BeaconSize Description"] = "Width of the Box design's box. Default 0.15. Used only by the Box design.",
            ["McsFork/StrobeIr Key"] = "Markers: night vision IR strobe",
            ["McsFork/StrobeIr Description"] = "Puts a small IR light on each carry bot's helmet that flashes in the chosen pattern and shows only through night vision, so you can tell your bots from enemies. Default on.",
            ["McsFork/IrHideUnderEcoti Key"] = "Markers: hide IR strobe under ECOTI thermal",
            ["McsFork/IrHideUnderEcoti Description"] = "While your ECOTI goggles' thermal mode is on, the IR strobe is switched off and only the thermal marker shows. Default on. Off keeps it flashing under ECOTI's Outline mode. Does nothing without ECOTI.",
            ["McsFork/StrobeIrPattern Key"] = "Markers: IR strobe pattern",
            ["McsFork/StrobeIrPattern Description"] = "How the IR strobe flashes. DoubleFlash (default): two quick flashes every 1.5 s. SlowBlink: 1 s on, 1 s off. FastBlink: four times a second. Steady: always lit.",
            ["McsFork/IrBrightness Key"] = "Markers: IR strobe brightness",
            ["McsFork/IrBrightness Description"] = "How bright the IR flash is. Default 12. Higher is easier to see from far away; lower is subtler. BorkelRNVG's IR multipliers do not apply to it.",
            ["McsFork/IrColor Key"] = "Markers: IR strobe color",
            ["McsFork/IrColor Description"] = "Color of the IR light. White (default) is the brighter; Red is dimmer. Only seen through night vision.",
            ["McsFork/IrHeight Key"] = "Markers: IR strobe height (m)",
            ["McsFork/IrHeight Description"] = "How far above the bot's head the IR light sits. Default 0.32, just over the helmet, so it lights the helmet and shoulders. Lower sinks it into the helmet; higher lights less of the bot.",
            ["McsFork/SettingsVersion Key"] = "Settings version (internal)",
            ["McsFork/SettingsVersion Description"] = "Bookkeeping that lets a new build move settings you never changed to a new default, once. Do not change it.",
            ["McsFork/IrRadius Key"] = "Markers: IR strobe reach (m)",
            ["McsFork/IrRadius Description"] = "How far the IR light reaches. Default 1, which lights only the helmet and shoulders. Higher is easier to see from afar but lights up the area round the bot like a lamp.",
            ["McsFork/CostPlanner Key"] = "Diagnostics: time guard planning",
            ["McsFork/CostPlanner Description"] = "Not intended for normal use (performance debugging). Logs frames where working out guard spots was heavy, with a summary at raid end. Needs \"Diagnostics: diagnostic log\" on. Default off.",
            ["McsFork/CostDefend Key"] = "Diagnostics: time Defend Me planning",
            ["McsFork/CostDefend Description"] = "Not intended for normal use (performance debugging). Logs how long Defend Me and Go To / Hold areas take to pick spots. Needs \"Diagnostics: diagnostic log\" on. Default off.",
            ["McsFork/CostFlank Key"] = "Diagnostics: time flank search",
            ["McsFork/CostFlank Description"] = "Not intended for normal use (performance debugging). Logs how long Aggressive bots take to find a flanking point. Needs \"Diagnostics: diagnostic log\" on. Default off.",
            ["McsFork/CostReach Key"] = "Diagnostics: time no-path fallback",
            ["McsFork/CostReach Description"] = "Not intended for normal use (performance debugging). Logs how long a bot with no path to you takes to find the closest spot it can reach. Needs \"Diagnostics: diagnostic log\" on. Default off.",
            ["McsFork/CostFollowSpot Key"] = "Diagnostics: time follow spot picks",
            ["McsFork/CostFollowSpot Description"] = "Not intended for normal use (performance debugging). Logs how long picking a spot near you takes. Needs \"Diagnostics: diagnostic log\" on. Default off.",
            ["McsFork/CostFoliageSight Key"] = "Diagnostics: time bush sight",
            ["McsFork/CostFoliageSight Description"] = "Not intended for normal use (performance debugging). Times the see-out-of-bushes check, which runs many times per second for every bot, so the timing itself adds a small cost. Needs \"Diagnostics: diagnostic log\" on. Default off.",
            ["McsFork/CostDecisions Key"] = "Diagnostics: time fight decisions",
            ["McsFork/CostDecisions Description"] = "Not intended for normal use (performance debugging). Times the fork's checks on each bot's fight decisions (stances, chase limits, holding fire, grenades). Needs \"Diagnostics: diagnostic log\" on. Default off.",
            ["McsFork/CostStrobe Key"] = "Diagnostics: time ID markers",
            ["McsFork/CostStrobe Description"] = "Not intended for normal use (performance debugging). Times the upkeep of the thermal marker and IR strobe. Needs \"Diagnostics: diagnostic log\" on. Default off.",
            ["McsFork/CostReachWatch Key"] = "Diagnostics: time stuck-bot check",
            ["McsFork/CostReachWatch Description"] = "Not intended for normal use (performance debugging). Times the once-a-second check for bots that are stuck or cannot reach you. Needs \"Diagnostics: diagnostic log\" on. Default off.",
            ["McsFork/CostThreshold Key"] = "Diagnostics: log frames over (ms)",
            ["McsFork/CostThreshold Description"] = "Not intended for normal use. With any timing switch on, a frame is logged when the timed work in it adds up to this many milliseconds. Default 2. Lower logs more frames; the raid-end summary counts every timed frame regardless.",
            ["McsFork/DebugLog Key"] = "Diagnostics: diagnostic log",
            ["McsFork/DebugLog Description"] = "Not intended for normal use (troubleshooting). Writes what the carry bots decide (orders, plans, fights, teleports, stuck bots) to BepInEx\\LogOutput.log. The \"Diagnostics: time ...\" switches record nothing unless this is on. Turn it on when you want to report a problem. Default off.",

            // Commands.
            ["McsFork/BreakOff Name"] = "Break off from combat",
            ["McsFork/BreakOff TargetName"] = "Command carry service player to stop fighting and run back to you, from any distance. Once it is back (or cannot get closer) it does not chase or flank for a while, then fights normally again.",
            ["McsFork/TeamBreakOff Name"] = "Team Break off from combat",
            ["McsFork/TeamBreakOff TargetName"] = "All carry service players stop fighting and run back to you, from any distance. Each one, once back (or if it cannot get closer), does not chase or flank for a while, then fights normally again.",

            ["McsFork/SpotEnemy Name"] = "I see the enemy",
            ["McsFork/SpotEnemy TargetName"] = "Mark the enemy under your crosshair for the whole squad. They take cover facing it and shoot if they see it; how far they push depends on their stance.",
            ["McsFork/ClearTargetArea Name"] = "Clear Target Area",
            ["McsFork/ClearTargetArea TargetName"] = "Command carry service player to search the area under your crosshair. Refused while in contact.",
            ["McsFork/TeamClearTargetArea Name"] = "Team Clear Target Area",
            ["McsFork/TeamClearTargetArea TargetName"] = "All carry service players split up and search the area under your crosshair. Refused while in contact.",
            ["McsFork/TeamStance Name"] = "Team Stance",
            ["McsFork/TeamStance TargetName"] = "How the whole squad fights. The choice is kept for the next raid.",
            ["McsFork/Stance Name"] = "Stance",
            ["McsFork/Stance TargetName"] = "How this carry service player fights, for this raid only.",
            ["McsFork/StancePassive Name"] = "Passive",
            ["McsFork/StanceReactive Name"] = "Reactive",
            ["McsFork/StanceDefensive Name"] = "Defensive",
            ["McsFork/StanceAggressive Name"] = "Aggressive",
            ["McsFork/StanceHyperAggressive Name"] = "Hyper-aggressive",
            ["McsFork/TeamStancePassive TargetName"] = "Never fire past the Passive range (15 m unless you changed it), even when shot at. Within it, fire only at an enemy that attacked first. Never chase or throw grenades.",
            ["McsFork/TeamStanceReactive TargetName"] = "Hold fire and let enemies pass until one of you is shot at.",
            ["McsFork/TeamStanceDefensive TargetName"] = "Stay close, prefer cover, fight at range. No grenades. The default.",
            ["McsFork/TeamStanceAggressive TargetName"] = "Push, one bot flanking at a time with covering fire, within the Aggressive leash of you; use grenades.",
            ["McsFork/TeamStanceHyperAggressive TargetName"] = "Charge the enemy with no leash and use grenades. They will leave you behind.",
            ["McsFork/StancePassive TargetName"] = "This carry service player never fires past the Passive range (15 m unless you changed it), even when shot at. Within it, it fires only at an enemy that attacked first. It never chases or throws grenades.",
            ["McsFork/StanceReactive TargetName"] = "This carry service player holds fire and lets enemies pass until one of you is shot at.",
            ["McsFork/StanceDefensive TargetName"] = "This carry service player stays close, prefers cover and fights at range. No grenades.",
            ["McsFork/StanceAggressive TargetName"] = "This carry service player pushes and flanks (one bot at a time) within the Aggressive leash of you, and uses grenades.",
            ["McsFork/StanceHyperAggressive TargetName"] = "This carry service player charges the enemy with no leash and uses grenades.",
            ["McsFork/DefendMe Name"] = "Defend Me",
            ["McsFork/DefendMe TargetName"] = "All carry service players stay 3-5 m from you, each covering its own side from cover where there is any; indoors, those beyond the setting \"Defend Me: bots kept beside you\" take posts just outside nearby ways in instead. They shift position now and then. In a fight they fight from their spots, send help by the number of enemies, then come back. Ends when you move 5 m away or order Regroup.",

            // Command menu groups (CommandMgr.BuildTeamMenu and BuildMemberMenu).
            ["McsFork/MenuCombat Name"] = "Combat",
            ["McsFork/TeamMenuCombat TargetName"] = "Squad combat orders: set how they fight, or break off and come back to you",
            ["McsFork/MemberMenuCombat TargetName"] = "Combat orders: set how it fights, or break off and come back to you",
            ["McsFork/MenuPositions Name"] = "Positions",
            ["McsFork/TeamMenuPositions TargetName"] = "Where the squad stays: defend you up close, hold, regroup, go to a spot, or teleport to you",
            ["McsFork/MemberMenuPositions TargetName"] = "Where this carry service player stays: hold, regroup, go to a spot, or teleport to you",
            ["McsFork/MenuTasks Name"] = "Tasks",
            ["McsFork/TeamMenuTasks TargetName"] = "Squad jobs: clear an area, escort you somewhere, or drop the loot they picked up for you",
            ["McsFork/MemberMenuTasks TargetName"] = "Jobs: clear an area, escort you somewhere, proxy actions, or drop the loot it picked up for you",
            ["McsFork/MenuReports Name"] = "Reports",
            ["McsFork/TeamMenuReports TargetName"] = "Ask the squad for enemy positions or their status",
            ["McsFork/MemberMenuReports TargetName"] = "Ask for enemy positions or its status",
            ["McsFork/MenuSettings Name"] = "Settings",
            ["McsFork/TeamMenuSettings TargetName"] = "Squad aiming and formation",
            ["McsFork/MenuGear Name"] = "Gear and aiming",
            ["McsFork/MemberMenuGear TargetName"] = "Open its inventory or change where it aims",

            // Replies. Talk keys are the subtitle for a voice trigger; the others are appended keys.
            ["McsFork/CantGetThere"] = "Can't get there.",
            ["McsFork/FallingBack"] = "Falling back to you!",
            ["McsFork/Talk Gogogo"] = "Moving!",
            ["McsFork/Talk Covering"] = "Covering!",
            ["McsFork/Talk LostVisual"] = "Lost them.",
            ["McsFork/InContact"] = " We're in contact.",
            ["McsFork/FlankLeft"] = "Flanking left!",
            ["McsFork/FlankRight"] = "Flanking right!",
            ["McsFork/CoveringFire"] = "Covering fire!",
            ["McsFork/Talk NeedHelp"] = "Need help!",
            ["McsFork/NeedHelp"] = "Need help over here!",
            ["McsFork/ComingToHelp"] = "On my way!",
            ["McsFork/StancePassiveAck"] = "Copy, holding fire past 15 metres, only firing back up close.", // Fork v18: ForkCommands.SetStance overrides it with the real range.
            ["McsFork/StanceReactiveAck"] = "Copy, holding fire unless engaged.",
            ["McsFork/StanceDefensiveAck"] = "Copy, staying defensive.",
            ["McsFork/StanceAggressiveAck"] = "Copy, going aggressive.",
            ["McsFork/StanceHyperAggressiveAck"] = "Copy, all-out attack!",
            ["McsFork/ContactMarked"] = "Copy, eyes on.",
            ["McsFork/WatchingSpot"] = "Copy, watching that spot.",
            ["McsFork/DefendingYou"] = "Copy, staying on you.",
        };

        /// <summary>Every value of <see cref="_text"/> (and of each <see cref="Override"/>), so resolved text resolves to itself.</summary>
        private static readonly HashSet<string> _values = new(_text.Values);

        /// <summary>
        /// Fork v18: replaces the text of a fork string at run time, for a reply that carries a setting's value (the Passive stance's
        /// acknowledgement names its range). The new text stays until the next call; main thread only. Fork v24.1: the new text
        /// is also recorded as a value, as <see cref="TryGet"/> expects.
        /// </summary>
        /// <param name="id">The key to change.</param>
        /// <param name="text">The English text.</param>
        public static void Override(string id, string text)
        {
            _text[id] = text;
            _values.Add(text);
        }

        /// <summary>
        /// Looks up a fork string. Fork v24.1: a string that is itself one of the table's values also counts as found and comes
        /// back unchanged, because the settings now carry resolved text and the stock window passes that text through
        /// McsLocalized again; without this it would fall through to the game's own localization.
        /// </summary>
        /// <param name="id">The key, or already resolved fork text; null is allowed and never matches.</param>
        /// <param name="text">The English text when found.</param>
        /// <returns>True when the key or the text belongs to the fork.</returns>
        public static bool TryGet(string id, out string text)
        {
            if (id == null)
            {
                text = null;
                return false;
            }
            if (_text.TryGetValue(id, out text))
            {
                return true;
            }
            if (_values.Contains(id))
            {
                text = id;
                return true;
            }
            return false;
        }

        /// <summary>Returns the English text for a key, or the key itself when unknown.</summary>
        public static string Get(string id)
        {
            return TryGet(id, out var text) ? text : id;
        }
    }
}
