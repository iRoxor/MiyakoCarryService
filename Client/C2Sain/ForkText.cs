// ForkText.cs -- English text for everything the C2/SAIN fork adds or renames.
//
// Upstream MCS keeps its strings in the server mod's locale files
// (Server/Assets/database/locales/global/*.json). The fork leaves the server
// untouched, so its own strings live here. StringExtensions.McsLocalized checks
// this table first, which covers setting names and descriptions, command
// descriptions and subtitle keys. Menu entry names are passed already resolved
// (ForkText.Get) because the game's action panel localizes those itself.
// Reads and writes no files.

using System.Collections.Generic;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>Fork string table (English only; every language sees English).</summary>
    internal static class ForkText
    {
        private static readonly Dictionary<string, string> _text = new()
        {
            // Settings section and entries (drawn by MCS's settings drawer through McsLocalized).
            ["McsFork/Section"] = "D. C2 / SAIN brains (fork)",
            ["McsFork/IdleRadius Key"] = "Guard: idle radius (m)",
            ["McsFork/IdleRadius Description"] = "How far you may drift and still count as standing still. Default 3. When you stay inside it for the idle time, the bots switch from following to guarding.",
            ["McsFork/IdleSeconds Key"] = "Guard: idle time (s)",
            ["McsFork/IdleSeconds Description"] = "Seconds you must stay inside the idle radius before the bots start guarding. Default 3. Lower reacts sooner but switches modes more often.",
            ["McsFork/GuardRadius Key"] = "Guard: zone radius (m)",
            ["McsFork/GuardRadius Description"] = "Once guarding starts, the zone grows to this radius around where you stopped. Leaving it sends the bots back to following. Default 15.",
            ["McsFork/GuardPostMin Key"] = "Guard: nearest post (m)",
            ["McsFork/GuardPostMin Description"] = "Outdoors, guard posts are at least this far from you. Default 3.",
            ["McsFork/GuardPostMax Key"] = "Guard: farthest post (m)",
            ["McsFork/GuardPostMax Description"] = "Outdoors, guard posts are at most this far from you; a bot takes the best cover (tree, rock, wall, bush) it can find out to this distance. Default 12. Higher spreads the bots wider and finds more cover, but they cover each other less. Indoors posts stay within 8 m. Keep it below the zone radius.",
            ["McsFork/KeepDoorsClear Key"] = "Guard: keep doorways clear",
            ["McsFork/KeepDoorsClear Description"] = "Stops carry bots clogging doorways. Default on. A guard watches a doorway from a few metres back and off to one side; two on one doorway stack on the same side, the front one crouched and the back one standing to fire past it, and never a third. No bot is posted or sent to follow you into a doorway, except one watching a long view (12 m or more) out through it. A bot that stops in a doorway moves on, and in a fight no bot takes cover in a doorway another bot holds. Bots holding a Go To Point or Hold Position area take their posts out of doorways the same way. Bots on any other command of yours (a task, or Go To Point or Hold Position with \"Commands: Go To and Hold Position hold an area\" off) are not moved. Fewer jams and shots into each other, but a cramped room may leave a doorway unguarded. Off keeps the previous build's behaviour.",
            ["McsFork/CombatEndDelay Key"] = "Combat: end delay (s)",
            ["McsFork/CombatEndDelay Description"] = "Seconds without any engagement before the squad leaves combat. Default 10. Higher keeps SAIN in charge longer after the last shot.",
            ["McsFork/ChaseMin Key"] = "Leash: shortest chase (s)",
            ["McsFork/ChaseMin Description"] = "Each chase after an enemy lasts a random time between the shortest and longest chase. Default 3.",
            ["McsFork/ChaseMax Key"] = "Leash: longest chase (s)",
            ["McsFork/ChaseMax Description"] = "Upper end of the random chase time. Default 5. Higher lets bots pursue further from you.",
            ["McsFork/ReturnRadius Key"] = "Leash: back-with-you radius (m)",
            ["McsFork/ReturnRadius Description"] = "After a chase is cut off, the bot must come back this close to you before it may chase again (to the anchor of its area, for a bot holding a Go To Point or Hold Position area). Default 6.",
            ["McsFork/FollowDistance Key"] = "Follow: distance (m)",
            ["McsFork/FollowDistance Description"] = "While following, a bot starts to follow once it is this far away from you. Default 8. With \"Follow: trail while you move\" on, it then keeps trailing you for as long as you keep moving, and sprints while it is still beyond this distance; with that setting off it walks to one spot near you and holds there. Lower keeps them tighter but moving more.",
            ["McsFork/FollowTrail Key"] = "Follow: trail while you move",
            ["McsFork/FollowTrail Description"] = "How the carry bots keep up with you. On (default): a bot beyond the follow distance sprints to you whatever your pose or walk speed, whether you are prone, crouched or slow-walking, then trails you at your own pace while you keep moving, re-aiming at where you are about once a second. It stops only when it is close and you have slowed or stopped. A bot that stands still for 2 s while walking to you gets a new path, and a bot just teleported starts walking at once. Off: the previous build's rules, where a bot walks to one spot near you, then stands until you are the follow distance away again, and copies a crouching or prone player's pace even when far behind.",
            ["McsFork/FollowCatchUp Key"] = "Follow: teleport near you after (s)",
            ["McsFork/FollowCatchUp Description"] = "Seconds a bot may go without a walkable route to you before it is teleported next to you. Default 10; 0 turns it off. Only for a bot 15 m or more away, when your squad is not in a fight (or the bot is on a Break off or Regroup), and not for a bot on a command of its own (Go To Point, Hold Position, an escort, a task). Higher waits longer for a bot that is taking a long way round; lower rescues a stuck bot sooner but may teleport one that was nearly there. A bot is teleported this way at most once every 30 s.",
            ["McsFork/ReachSnap Key"] = "Follow: put stranded bots back on the ground",
            ["McsFork/ReachSnap Description"] = "A bot that has slipped off the walkable ground and stayed off it for 4 s is moved to the nearest walkable ground within 3 m, or to you when there is none near and your squad is not in a fight (a bot holding a Go To Point or Hold Position area goes back near its post instead, never to you). Default on. Off leaves it stuck where it is until you use Teleport. Bots on a stationary weapon, being healed or in the BTR are left alone.",
            ["McsFork/BotPassThrough Key"] = "Movement: carry bots pass through each other",
            ["McsFork/BotPassThrough Description"] = "Your carry bots do not collide with one another, as they already pass through you. Default on. A bot standing in a doorway or corridor then no longer stops the others; the price is that two bots can briefly stand in the same place. Off makes them solid to each other again, as before.",
            ["McsFork/BreakOffArrive Key"] = "Break off: arrival radius (m)",
            ["McsFork/BreakOffArrive Description"] = "A Break off or Regroup counts as finished once the bot is this close to you, or within 5 m, whichever is larger. Default 3, so 5 m applies; raise it above 5 to end recalls sooner and farther from you.",
            ["McsFork/BreakOffTimeout Key"] = "Break off: give up when stuck for (s)",
            ["McsFork/BreakOffTimeout Description"] = "A Break off or Regroup gives up on a bot that has not got 2 m closer to you for this long, and never while it keeps getting closer, however far away it is. Default 20. Higher is more patient with a bot that is slowed or stuck; lower gives up on it sooner.",
            ["McsFork/BreakOffGrace Key"] = "Break off: no-chase time (s)",
            ["McsFork/BreakOffGrace Description"] = "After a Break off or Regroup brings a bot back, or gives up on it, it may not chase or flank for this long, so it does not run straight back out; it still shoots from where it stands. Default 30 (it was 10 before build 17). Higher keeps it out of the fight longer; 0 lets it go straight back.",
            ["McsFork/Stance Key"] = "Stance: squad stance",
            ["McsFork/Stance Description"] = "How the carry bots fight. Default Defensive. Choosing a stance from the Team ▸ Combat ▸ Stance menu changes this setting, so the squad keeps it next raid; a stance given to one bot from its own menu lasts only for that raid.\n- Passive: never fire at an enemy farther away than the Passive range, even when it shoots at you; within the range, fire only at an enemy that has already attacked you or them (hit one of you, or shot near one of you while aiming at your squad). Never chase, flank, suppress or throw grenades. Good for picking your own targets, or avoiding fights.\n- Reactive: hold fire and let enemies pass until a bot or you is shot at (or you fire, see below); then fight as Defensive until the fight ends. This is what Passive was before build 18.\n- Defensive: stay within the fight radius of you, prefer cover, fight at range, chase only briefly (the Leash settings). No grenades.\n- Aggressive: push, one bot flanking at a time with covering fire, within the Aggressive leash of you; use grenades.\n- Hyper-aggressive: charge the enemy with no leash, use grenades. Expect them to leave you behind.",
            ["McsFork/PassiveEngagesWhenYouShoot Key"] = "Stance: Reactive fights when you shoot",
            ["McsFork/PassiveEngagesWhenYouShoot Description"] = "In the Reactive stance, whether you firing at an enemy releases the squad to fight, as well as a bot or you being shot at. Default on. Off keeps them quiet even after you open fire, until someone is shot at. The Passive stance ignores your own shots. (The setting keeps its old name so your saved value carries over.)",
            ["McsFork/PassiveRange Key"] = "Stance: Passive firing range (m)",
            ["McsFork/PassiveRange Description"] = "In the Passive stance, carry bots never fire at an enemy farther from them than this, even when that enemy is shooting at you. Within it they fire only at an enemy that has already attacked you or them. Default 15; from 5 to 100. Higher lets them answer an attacker from farther away, so they are more likely to take a kill you wanted; lower keeps them quiet until an attacker is close. Only the Passive stance uses it.",
            ["McsFork/AggressiveLeash Key"] = "Stance: Aggressive leash (m)",
            ["McsFork/AggressiveLeash Description"] = "How far from you Aggressive bots fight, chase and flank. In a fight, one that stays past it for 3 s is called back to within 0.6 of it, and chases and cover moves that would end beyond it are refused; flank legs are planned only within 0.8 of it. A bot holding a Go To Point or Hold Position area measures from the anchor of its area, is never called back, and still has chases, cover moves and flank legs refused beyond it. Default 40 (it was 100 before build 19). Higher lets them pursue farther and leaves you more alone; lower keeps them closer but lets enemies slip away. Passive, Reactive and Defensive use the fight radius below; Hyper-aggressive has no limit.",
            ["McsFork/SquadFocus Key"] = "Combat: fight as one",
            ["McsFork/SquadFocus Description"] = "In a fight, the carry bots go after the same enemy, chosen by the threat to you: one shooting at you, else the one you marked with \"I see the enemy\", else one that hit a bot, else the nearest one a bot sees, else the nearest one they know of. A bot still answers a close threat (an enemy within 10 m that it sees, or saw or heard in the last 5 s, or one that just hit it) and ignores a target too far from you to reach. Passive bots and bots holding a Defend Me spot or a Go To Point or Hold Position area choose for themselves. Default on. Off lets every bot pick its own enemy.",
            ["McsFork/FightRadius Key"] = "Combat: fight radius (m)",
            ["McsFork/FightRadius Description"] = "How far from you Passive, Reactive and Defensive bots fight. In a fight, one that stays past it for 3 s is called back to within 0.6 of it, and chases and cover moves that would end beyond it are refused. A bot holding a Go To Point or Hold Position area measures from the anchor of its area, is never called back, and still has chases and cover moves refused beyond it. Default 25; from 10 to 80. Higher lets them fight farther out and leaves you more alone; lower keeps them near you but gives them less cover to choose from and calls them back more often. Aggressive bots use the Aggressive leash; Hyper-aggressive has no limit.",
            ["McsFork/WoundedShare Key"] = "Combat: wounded bots stop chasing below (%)",
            ["McsFork/WoundedShare Description"] = "A carry bot whose health, all body parts together, is below this share of full stops chasing: instead of rushing, searching for or going to help against an enemy, it takes cover, where it still shoots an enemy it sees and can heal. Default 50; from 0 to 90; 0 turns it off. Higher pulls hurt bots out of the attack sooner, so fewer of them press it; lower lets hurt bots keep chasing. Hyper-aggressive bots ignore it.",
            ["McsFork/DefendHoldRadius Key"] = "Defend Me: hold radius (m)",
            ["McsFork/DefendHoldRadius Description"] = "In a fight under Defend Me, or at a Go To Point or Hold Position area, each bot holds its spot: rather than chase, flank or move to cover farther than this from it, the bot stands and shoots, or freezes for a few seconds after losing its enemy and then watches its side, and one already farther away walks back. A bot sent to help another is held the same way until it reaches its help spot. Default 8; from 3 to 20. Higher lets them use cover farther off; lower keeps them tight but often in worse cover. A whole-squad fight lifts the hold.",
            ["McsFork/DefendHelpAt Key"] = "Defend Me: call for help at (enemies)",
            ["McsFork/DefendHelpAt Description"] = "Under Defend Me, and among the bots of a Go To Point or Hold Position area, an enemy is the job of the bot whose side it is on. A bot with this many enemies on its side, seen or heard in the last 10 s, calls the nearest bot that has none to come and help. Default 2; from 1 to 6. 1 sends a second bot after every lone enemy; higher keeps more bots on their spots but lets each face more alone. The helper goes back once the caller has faced fewer for 10 s, or its own side is threatened.",
            ["McsFork/DefendGroupAt Key"] = "Defend Me: whole squad at (enemies)",
            ["McsFork/DefendGroupAt Description"] = "Under Defend Me, and among the bots of a Go To Point or Hold Position area, one bot facing this many enemies, or the squad facing one more than this across all sides, brings every bot in: they fight the same enemy within the fight radius and their spots turn toward the group. It ends after 15 s with no bot facing the call-for-help number. Default 3; from 2 to 8. Lower brings everyone in sooner; higher keeps the spots held against bigger groups. Keep it above the call-for-help number.",
            ["McsFork/DefendKeepBeside Key"] = "Defend Me: bots kept beside you",
            ["McsFork/DefendKeepBeside Description"] = "With Defend Me indoors, how many carry bots stay beside you, 3-5 m out (at a Go To Point or Hold Position area indoors, beside the point of the area instead). The others take posts just outside the ways into your room (doorways, hallways and openings within 8 m of you), one way each, watching along it from where you cannot see them and the bots beside you cannot see them through it. Default 2; from 1 to 4. Higher keeps more bots with you but crowds the room; lower covers more ways in but puts bots farther from you. 4 keeps every bot beside you, as before. All of them also stay beside you with that many bots or fewer, outdoors, where no way in near you has such a spot, and for a moment while ways in not yet known are traced.",
            ["McsFork/AreaHold Key"] = "Commands: Go To and Hold Position hold an area",
            ["McsFork/AreaHold Description"] = "Makes Go To Point and Hold Position work like a Defend Me that stays where it was ordered. The bots take posts with cover around the point you sent them to (Go To Point) or where you stand (Hold Position), watch from them, and stay there when you walk away, however far, until you give another order: Regroup, Break off, Defend Me, a new Go To Point or Hold Position, or a task. An order to one bot from its own menu gives only that bot an area; the rest keep following you. A bot that cannot reach its area says so and goes back to following. Default on. Off sends each bot to a spot of its own and has it stand there (Hold Position: where it is), as before. Either way Go To Point aims at the floor under the point you aimed at, so a point on a wall or an object does not send them to another storey.",
            ["McsFork/EngageFlanking Key"] = "Stance: Aggressive flanking",
            ["McsFork/EngageFlanking Description"] = "In the Aggressive stance, one bot at a time goes around the side of the squad's enemy's last known position before it searches there, while the others give covering fire; they take turns. A lone Aggressive bot flanks with you covering. Default on. Off makes them push straight in.",
            ["McsFork/RecklessStyle Key"] = "Stance: Hyper-aggressive personality",
            ["McsFork/RecklessStyle Description"] = "The SAIN personality the Hyper-aggressive stance lends: GigaChad (aggressive, still uses cover) or Wreckless (charges, sprints corners). Default Random picks one per bot each time it enters the stance.",
            ["McsFork/FoliageSight Key"] = "Bushes: see-out radius (m)",
            ["McsFork/FoliageSight Description"] = "Carry bots see and shoot through bushes and grass this close to their own eyes, so a bot hiding in a bush is not blind. Enemies still cannot see through it. Default 2; 0 turns it off. Larger values start to let them shoot through bushes in front of them.",
            ["McsFork/EscortSprint Key"] = "Escort: sprint burst (s)",
            ["McsFork/EscortSprint Description"] = "An escorting bot sprints in bursts of this length, then walks and looks around. Default 3. Higher gets there sooner but is harder to keep up with.",
            ["McsFork/EscortWalkMin Key"] = "Escort: shortest walk (s)",
            ["McsFork/EscortWalkMin Description"] = "Shortest walk between sprint bursts. Default 3.",
            ["McsFork/EscortWalkMax Key"] = "Escort: longest walk (s)",
            ["McsFork/EscortWalkMax Description"] = "Longest walk between sprint bursts. Default 5.",
            ["McsFork/EscortWait Key"] = "Escort: wait for you beyond (m)",
            ["McsFork/EscortWait Description"] = "When you fall this far behind an escorting bot, it stops and watches until you are within 8 m. Default 20.",
            ["McsFork/OutOfCombatStims Key"] = "Stims outside combat",
            ["McsFork/OutOfCombatStims Description"] = "Upstream MCS made carry bots inject any stim they carry, every 30 s, even out of combat (an SJ6 makes an escort hard to keep up with). Default off: SAIN still uses stims in a fight.",
            ["McsFork/GapCrossing Key"] = "Movement: vault and drop shortcuts",
            ["McsFork/GapCrossing Description"] = "Upstream MCS's shortcuts: vaulting through windows and over walls, dropping off ledges, and warping onto the navmesh. Default off. This is what made bots clip into walls and unreachable spots.",
            ["McsFork/McsFastDoors Key"] = "Movement: MCS fast doors",
            ["McsFork/McsFastDoors Description"] = "Upstream MCS's own door handling, which opens doors instantly and ignores the game's rule on which doors may be opened. Default off: the game's and SAIN's door handling are used instead.",
            ["McsFork/HearFootsteps Key"] = "Hearing: AI footsteps",
            ["McsFork/HearFootsteps Description"] = "Let carry bots hear AI enemies walking and sprinting. SAIN makes footstep sounds only for human players, so without this no carry bot hears an AI enemy move. SAIN still decides each time whether a step is heard: walls, distance, headphones. Only carry bots hear the steps; other bots are unchanged. Default on.",
            ["McsFork/GunshotRange Key"] = "Hearing: gunshot range (m)",
            ["McsFork/GunshotRange Description"] = "Carry bots ignore gunshots farther away than this, so a distant fight does not pull them off you. Bullets passing or hitting near them still count as being shot at. Default 25. 0 = hear gunshots as far as SAIN allows.",
            ["McsFork/FollowFootstepRange Key"] = "Hearing: footsteps while following (m)",
            ["McsFork/FollowFootstepRange Description"] = "While the bots follow you, they react only to footsteps within this distance. A heard enemy makes the squad stop, take cover facing the sound, and say \"I hear something.\" Default 30. Higher alerts on farther footsteps but stops the squad more often; 0 = no limit.",
            ["McsFork/SayIHearSomething Key"] = "Hearing: say \"I hear something.\"",
            ["McsFork/SayIHearSomething Description"] = "A carry bot that hears an enemy it has not seen says so, at most once every 20 s per squad, and not during a fight. Default on.",
            ["McsFork/IHearSomething"] = "I hear something.",
            ["McsFork/PlannerBudget Key"] = "Guard: planning time per frame (ms)",
            ["McsFork/PlannerBudget Description"] = "Working out where each bot should stand can take 20-30 ms of computing in rooms and buildings, and the game cannot draw a frame meanwhile. The bots now do it a few milliseconds per frame instead, and keep their current spots until the new ones are ready, a fraction of a second later. The tracing of the ways into your room, under Defend Me or at a Go To Point or Hold Position area, is spread the same way. Default 3. Higher finishes sooner but holds each frame longer; lower is gentler on the frame rate but the new spots arrive later. 30 does it all in one frame, as before.",
            ["McsFork/StrobeThermal Key"] = "Markers: thermal ID marker",
            ["McsFork/StrobeThermal Description"] = "Stands a tall, thin pole on top of each carry bot's helmet that ECOTI's thermal view draws hot in a moving pattern (the design is chosen below), so your bots stand out from enemies through the clip-on. Enemies have none. Only ECOTI's thermal camera draws it: the plain view and night vision never show it. Default on. Off removes it.",
            ["McsFork/ThermalDesign Key"] = "Markers: thermal design",
            ["McsFork/ThermalDesign Description"] = "How the thermal marker looks. ECOTI draws only the hot parts of the pole (in Outline mode, as outlined blocks), so each design is a pattern of where the pole is hot. Barber pole (default): hot bands slide up the pole, like the stripes of a barber's pole. Rising pulse: one hot band climbs the pole, then it is dark for a moment. See-saw: the lower and upper halves of the pole take turns being hot. Pole pulse: the whole pole blinks hot and dark. Flag: a steady hot pole with a wider flag at its top that blinks. Steady pole: a hot pole that does not move. Box: build 13's small blinking box on the helmet, with no pole. Applies at once.",
            ["McsFork/StrobeThermalPeriod Key"] = "Markers: thermal pattern period (s)",
            ["McsFork/StrobeThermalPeriod Description"] = "Seconds one cycle of the thermal design takes: how long the barber pole's bands take to slide up by one stripe, or one full hot-and-dark run of the other designs. Default 1. Shorter is livelier and easier to notice but starts to look like a flicker; longer is calmer and easier to follow. Applies at once.",
            ["McsFork/StrobeThermalHeat Key"] = "Markers: thermal marker heat (C)",
            ["McsFork/StrobeThermalHeat Description"] = "How hot the hot parts of the thermal marker are, in degrees Celsius. Default 65. ECOTI draws anything 20 degrees or more above the air at full brightness, so values above about 55 change nothing; a value within a degree of the air or colder makes the marker vanish. Applies within a quarter of a second.",
            ["McsFork/PoleLength Key"] = "Markers: thermal pole length (m)",
            ["McsFork/PoleLength Description"] = "How tall the thermal pole is above the helmet. Default 1. Taller stands out more and shows above low cover, but looks less like part of the bot; shorter hugs the helmet. Applies at once. Not used by the Box design.",
            ["McsFork/PoleWidth Key"] = "Markers: thermal pole width (m)",
            ["McsFork/PoleWidth Description"] = "How thick the thermal pole is. Default 0.08. ECOTI's picture is about a thousand rows tall, so a thin pole fades from view far away: thicker is easier to see but looks heavier close up (see the next setting for range). Applies at once. Not used by the Box design.",
            ["McsFork/PoleWidenAtRange Key"] = "Markers: widen the thermal pole at range",
            ["McsFork/PoleWidenAtRange Description"] = "Makes the pole thicker the farther away the bot is, so it stays about a pixel and a half wide in ECOTI's picture (about 0.16 m at 100 m, never more than 0.5 m). Default on. Off keeps the width above at every distance, which can make the pole flicker or vanish beyond about 60 m. Applies at once.",
            ["McsFork/MarkerHeight Key"] = "Markers: height above the head (m)",
            ["McsFork/MarkerHeight Description"] = "How far above each bot's head bone the foot of the thermal pole sits (the middle of the Box design's box). Default 0.18, which stands the pole on the helmet, its foot a little inside the top. Higher lifts the pole off the helmet; lower sinks it into the head and hides more of its foot. The IR strobe has its own height. Applies at once.",
            ["McsFork/BeaconSize Key"] = "Markers: thermal box size (m)",
            ["McsFork/BeaconSize Description"] = "Width of the small box of the Box thermal design. Default 0.15. Used only while the thermal design is Box. Applies at once.",
            ["McsFork/StrobeIr Key"] = "Markers: night vision IR strobe",
            ["McsFork/StrobeIr Description"] = "Puts a small IR light above each carry bot's helmet that flashes quickly in the pattern below and shines only while night vision is on, so your bots stand out from enemies through night vision. It lights the helmet and shoulders, not the surroundings. Default on. Off removes it.",
            ["McsFork/IrHideUnderEcoti Key"] = "Markers: hide IR strobe while ECOTI thermal is on",
            ["McsFork/IrHideUnderEcoti Description"] = "A thermal view cannot see an IR light, so while the thermal view on your night vision goggles is on (ECOTI's Outline or Full mode) the IR strobe stays off and only the thermal marker marks your bots. Only the thermal on your goggles counts, not a thermal riser's scope. Default on. Off keeps the IR strobe flashing under ECOTI's Outline view too. Does nothing without ECOTI.",
            ["McsFork/StrobeIrPattern Key"] = "Markers: IR strobe pattern",
            ["McsFork/StrobeIrPattern Description"] = "How the IR strobe flashes. Double flash (default): two quick flashes, then a pause, every 1.5 s. Slow blink: 1 s on, 1 s off. Fast blink: four times a second. Steady: always lit.",
            ["McsFork/IrBrightness Key"] = "Markers: IR strobe brightness",
            ["McsFork/IrBrightness Description"] = "Brightness of the IR flash. Default 12 (build 13's 3 was too dim to notice). Higher is a stronger flash on the helmet through night vision and easier to see from far away; lower is subtler. BorkelRNVG's IR flashlight multipliers do not apply to it. Takes effect within a quarter of a second.",
            ["McsFork/IrColor Key"] = "Markers: IR strobe color",
            ["McsFork/IrColor Description"] = "Color of the IR flash's light. White (default) is the brighter choice: it carries all three color channels where red carries one. Red is build 13's color. Only seen through night vision. Takes effect within a quarter of a second.",
            ["McsFork/IrHeight Key"] = "Markers: IR strobe height above the head (m)",
            ["McsFork/IrHeight Description"] = "How far above each bot's head bone the IR light sits. Default 0.32, a little over the top of a helmet, so the light shines down on the helmet and shoulders. Lower sinks it into the helmet, where it lights hardly anything; higher lights less of the bot. Applies at once.",
            ["McsFork/SettingsVersion Key"] = "Settings version (internal)",
            ["McsFork/SettingsVersion Description"] = "Used by the fork to move settings you never changed to a new default once; hidden from the menu. Leave it alone.",
            ["McsFork/IrRadius Key"] = "Markers: IR strobe reach (m)",
            ["McsFork/IrRadius Description"] = "How far the IR light reaches, in metres. Default 1, which lights the bot's helmet and shoulders only. Higher lights more around the bot and is easier to see from far away but looks more like a lamp over it; lower keeps the flash a tight spark on the helmet. BorkelRNVG's IR flashlight multipliers do not apply to it. Takes effect within a quarter of a second.",
            ["McsFork/CostPlanner Key"] = "Timing: guard planning",
            ["McsFork/CostPlanner Description"] = "For finding what costs frame time; not needed in normal play. Measures how long the guard planner's work takes in each frame (it works in small slices) and writes the frames where it was heavy to the log, with a summary when the raid ends. Default off. Does nothing unless \"Debug: diagnostic log\" is on. Each Timing setting is separate, so you can measure any combination.",
            ["McsFork/CostDefend Key"] = "Timing: Defend Me plans and shifts",
            ["McsFork/CostDefend Description"] = "Measures how long Defend Me, and a Go To Point or Hold Position area, take to pick spots: a whole plan, or one bot's shift to a new spot, each done in a single frame. Default off. Does nothing unless \"Debug: diagnostic log\" is on.",
            ["McsFork/CostFlank Key"] = "Timing: flank spot search",
            ["McsFork/CostFlank Description"] = "Measures the search for a flank point that the Aggressive stances run before a bot goes around an enemy. Default off. Does nothing unless \"Debug: diagnostic log\" is on.",
            ["McsFork/CostReach Key"] = "Timing: closest-reachable fallback",
            ["McsFork/CostReach Description"] = "Measures the search for the closest spot a bot can walk to when it has no path to you. Default off. Does nothing unless \"Debug: diagnostic log\" is on.",
            ["McsFork/CostFollowSpot Key"] = "Timing: follow spot picks",
            ["McsFork/CostFollowSpot Description"] = "Measures the search for a spot near you for a bot to stand on (up to 8 path checks each time). Default off. Does nothing unless \"Debug: diagnostic log\" is on.",
            ["McsFork/CostFoliageSight Key"] = "Timing: bush sight patch",
            ["McsFork/CostFoliageSight Description"] = "Measures the fork's patch that lets bots see out of a bush. SAIN runs it about 30 times a second for every bot and enemy; each call is tiny, so this shows the steady cost, and it puts a timer around every call while it is on. Default off. Does nothing unless \"Debug: diagnostic log\" is on.",
            ["McsFork/CostDecisions Key"] = "Timing: decision filter",
            ["McsFork/CostDecisions Description"] = "Measures the fork's filter on SAIN's decisions for carry bots (stances, chase leash, holding fire, grenades). Time spent in the flank search inside it is counted under the flank search, not here. Default off. Does nothing unless \"Debug: diagnostic log\" is on.",
            ["McsFork/CostStrobe Key"] = "Timing: carry bot markers",
            ["McsFork/CostStrobe Description"] = "Measures the upkeep of the thermal marker and IR strobe, including the small step they run before each camera draws (several times a frame). Default off. Does nothing unless \"Debug: diagnostic log\" is on.",
            ["McsFork/CostReachWatch Key"] = "Timing: reach watch",
            ["McsFork/CostReachWatch Description"] = "Measures the once-a-second check of each bot for being off the walkable ground or unable to reach you (a few navmesh queries). Default off. Does nothing unless \"Debug: diagnostic log\" is on.",
            ["McsFork/CostThreshold Key"] = "Timing: log frames over (ms)",
            ["McsFork/CostThreshold Description"] = "A frame is written to the log when the timed fork work in it adds up to this many milliseconds or more. Default 2. Lower logs more frames and makes a longer log; the summary at raid end counts every timed frame whatever this is.",
            ["McsFork/DebugLog Key"] = "Debug: diagnostic log",
            ["McsFork/DebugLog Description"] = "Write what the carry bots decide to BepInEx\\LogOutput.log, each line stamped with the raid clock (minutes:seconds since the raid started, the same clock Raid Review uses): every change of each bot's brain layer and SAIN's decision, squad mode changes, cut chases, contact reports, stance changes, Reactive holding and releasing fire, the Passive stance's hostile enemies and the fire it held or opened, held grenade throws, every guard, Defend and area plan with each bot's spot, its cover and how long the plan took, each Go To Point (what you aimed at and the floor it was set on) and each Go To Point or Hold Position area made, left and ended (and why), bots stopping short of their spot, any bot that has stood still in the open for 5 s or kept looking the same way for 8 s, each enemy a bot heard but could not see, deaths, each item a bot goes to loot by itself, each time a bot stands still for 3 s on its walk to you (with what its mover was doing and which speed rule it was under), each teleport of a bot (MCS's own after 30 s, each Force Teleport command and each catch-up teleport), each Break off, Regroup or fight-radius recall (started, finished, given up on or cancelled), each change of the squad's target, a line about the squad's spread every 5 s in a fight, Defend Me help calls and whole-squad fights, each stranded bot put back on the walkable ground, and a line every 2 s for a bot more than 12 m behind you on its walk to you. Also the frames where the fork's own work was heavy, for whichever \"Timing:\" settings are on, with a summary when the raid ends. Several hundred lines a raid. Turn it on when you want to report a problem. Default off.",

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

        /// <summary>
        /// Fork v18: replaces the text of a fork string at run time, for a reply that carries a setting's value (the Passive stance's
        /// acknowledgement names its range). The new text stays until the next call; main thread only.
        /// </summary>
        /// <param name="id">The key to change.</param>
        /// <param name="text">The English text.</param>
        public static void Override(string id, string text)
        {
            _text[id] = text;
        }

        /// <summary>Looks up a fork string.</summary>
        /// <param name="id">The key; null is allowed and never matches.</param>
        /// <param name="text">The English text when found.</param>
        /// <returns>True when the key belongs to the fork.</returns>
        public static bool TryGet(string id, out string text)
        {
            if (id == null)
            {
                text = null;
                return false;
            }
            return _text.TryGetValue(id, out text);
        }

        /// <summary>Returns the English text for a key, or the key itself when unknown.</summary>
        public static string Get(string id)
        {
            return TryGet(id, out var text) ? text : id;
        }
    }
}
