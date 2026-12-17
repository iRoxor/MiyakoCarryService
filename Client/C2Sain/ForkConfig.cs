// ForkConfig.cs -- the fork's BepInEx settings.
//
// Bound once by MiyakoCarryServicePlugin.SetupConfig (plugin start) into MCS's
// own config file, BepInEx/config/top.himesamanoyume.miyakocarryservice.cfg,
// under the section key "McsFork/Section" (shown as "D. C2 / SAIN brains (fork)").
// Display names and descriptions come from ForkText. Since build 24.1 each entry
// carries its resolved English name (ConfigurationManagerAttributes.DispName),
// the resolved section text (Category) and the description as its
// ConfigDescription text, because the F12 menu BetterBepInEx shows those three
// verbatim and never calls McsLocalized; the keys and the section key never
// change, so saved values survive. Read every tick by the
// C2/SAIN classes, so changes apply live. Each entry's default and practical
// effect are described in ForkText.

using BepInEx.Configuration;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>Which aggressive SAIN personality the Hyper-aggressive stance lends a bot.</summary>
    public enum ERecklessStyle
    {
        Random,
        GigaChad,
        Wreckless,
    }

    /// <summary>Owner of the fork's settings. Entries are null until <see cref="Bind"/> runs.</summary>
    internal static class ForkConfig
    {
        private const string SECTION = "McsFork/Section";
        private const int SECTION_ORDER = 400;

        public static ConfigEntry<float> IdleRadius;
        public static ConfigEntry<float> IdleSeconds;
        public static ConfigEntry<float> GuardRadius;
        public static ConfigEntry<float> GuardPostMin;
        public static ConfigEntry<float> GuardPostMax;
        public static ConfigEntry<float> CombatEndDelay;
        public static ConfigEntry<float> ChaseMinSeconds;
        public static ConfigEntry<float> ChaseMaxSeconds;
        public static ConfigEntry<float> ReturnRadius;
        public static ConfigEntry<float> FollowDistance;
        public static ConfigEntry<bool> FollowTrail;
        public static ConfigEntry<float> FollowCatchUp;
        public static ConfigEntry<bool> ReachSnap;
        public static ConfigEntry<bool> KeepDoorsClear;
        public static ConfigEntry<bool> BotPassThrough;
        public static ConfigEntry<float> BreakOffArriveRadius;
        public static ConfigEntry<float> BreakOffTimeout;
        public static ConfigEntry<float> BreakOffGrace;
        public static ConfigEntry<Core.CarryStance> Stance;
        public static ConfigEntry<bool> PassiveEngagesWhenYouShoot;
        public static ConfigEntry<float> PassiveRange;
        public static ConfigEntry<float> AggressiveLeash;
        public static ConfigEntry<bool> SquadFocus;
        public static ConfigEntry<float> FightRadius;
        public static ConfigEntry<int> WoundedShare;
        public static ConfigEntry<float> DefendHoldRadius;
        public static ConfigEntry<int> DefendHelpAt;
        public static ConfigEntry<int> DefendGroupAt;
        public static ConfigEntry<int> DefendKeepBeside;
        public static ConfigEntry<bool> AreaHold;
        public static ConfigEntry<bool> EngageFlanking;
        public static ConfigEntry<ERecklessStyle> RecklessStyle;
        public static ConfigEntry<float> FoliageSightRadius;
        public static ConfigEntry<float> EscortSprintSeconds;
        public static ConfigEntry<float> EscortWalkMinSeconds;
        public static ConfigEntry<float> EscortWalkMaxSeconds;
        public static ConfigEntry<float> EscortWaitDistance;
        public static ConfigEntry<bool> OutOfCombatStims;
        public static ConfigEntry<bool> GapCrossing;
        public static ConfigEntry<bool> McsFastDoors;
        public static ConfigEntry<bool> HearFootsteps;
        public static ConfigEntry<float> GunshotHearingRange;
        public static ConfigEntry<float> FollowFootstepRange;
        public static ConfigEntry<bool> SayIHearSomething;
        public static ConfigEntry<float> PlannerBudgetMs;
        public static ConfigEntry<bool> StrobeThermal;
        public static ConfigEntry<Core.ThermalDesign> ThermalDesign;
        public static ConfigEntry<float> StrobeThermalPeriod;
        public static ConfigEntry<float> StrobeThermalHeat;
        public static ConfigEntry<float> PoleLength;
        public static ConfigEntry<float> PoleWidth;
        public static ConfigEntry<bool> PoleWidenAtRange;
        public static ConfigEntry<float> MarkerHeight;
        public static ConfigEntry<float> BeaconSize;
        public static ConfigEntry<bool> StrobeIr;
        public static ConfigEntry<bool> IrHideUnderEcoti;
        public static ConfigEntry<Core.IrPattern> StrobeIrPattern;
        public static ConfigEntry<float> IrBrightness;
        public static ConfigEntry<float> IrRadius;
        public static ConfigEntry<Core.IrColor> IrLightColor;
        public static ConfigEntry<float> IrHeight;
        public static ConfigEntry<int> SettingsVersion;
        public static ConfigEntry<bool> CostPlanner;
        public static ConfigEntry<bool> CostDefend;
        public static ConfigEntry<bool> CostFlank;
        public static ConfigEntry<bool> CostReach;
        public static ConfigEntry<bool> CostFollowSpot;
        public static ConfigEntry<bool> CostFoliageSight;
        public static ConfigEntry<bool> CostDecisions;
        public static ConfigEntry<bool> CostStrobe;
        public static ConfigEntry<bool> CostReachWatch;
        public static ConfigEntry<float> CostThresholdMs;
        /// <summary>
        /// The "Diagnostics: diagnostic log" switch: writes what the carry bots decide to BepInEx\LogOutput.log, each line
        /// stamped with the raid clock (minutes:seconds since the raid started, the clock Raid Review uses). Several hundred
        /// lines a raid; off by default. The lines (the v24.1 menu text no longer lists them; this is their catalogue):
        /// every change of each bot's brain layer and SAIN's decision, squad mode changes, cut chases, contact reports,
        /// stance changes, Reactive holding and releasing fire, the Passive stance's hostile enemies and the fire it held or
        /// opened, held grenade throws, every guard, Defend and area plan with each bot's spot, its cover and how long the plan
        /// took, each Go To Point (what you aimed at and the floor it was set on) and each Go To Point or Hold Position area
        /// made, left and ended (and why), bots stopping short of their spot, any bot that has stood still in the open for 5 s
        /// or kept looking the same way for 8 s, each enemy a bot heard but could not see, deaths, each item a bot goes to loot
        /// by itself, each time a bot stands still for 3 s on its walk to you (with what its mover was doing and which speed
        /// rule it was under), each teleport of a bot (MCS's own after 30 s, each Force Teleport command and each catch-up
        /// teleport), each Break off, Regroup or fight-radius recall (started, finished, given up on or cancelled), each change
        /// of the squad's target, a line about the squad's spread every 5 s in a fight, Defend Me help calls and whole-squad
        /// fights, each stranded bot put back on the walkable ground, and a line every 2 s for a bot more than 12 m behind you
        /// on its walk to you. Also the frames where the fork's own work was heavy, for whichever "Diagnostics: time ..."
        /// switches are on (each of them also needs this one), with a summary when the raid ends.
        /// </summary>
        public static ConfigEntry<bool> DebugLog;

        /// <summary>The switch that turns timing of a kind of work on (fork v12; each needs "Diagnostics: diagnostic log" on too).</summary>
        internal static ConfigEntry<bool> CostSwitch(Core.CostKind kind)
        {
            return kind switch
            {
                Core.CostKind.Planner => CostPlanner,
                Core.CostKind.Defend => CostDefend,
                Core.CostKind.Flank => CostFlank,
                Core.CostKind.Reach => CostReach,
                Core.CostKind.FollowSpot => CostFollowSpot,
                Core.CostKind.FoliageSight => CostFoliageSight,
                Core.CostKind.Strobe => CostStrobe,
                Core.CostKind.ReachWatch => CostReachWatch,
                _ => CostDecisions,
            };
        }

        /// <summary>
        /// Registers every fork setting with MCS's config helper.
        /// Side effect: BepInEx creates any missing entries in the config file.
        /// </summary>
        /// <param name="plugin">The MCS plugin instance that owns the config file.</param>
        internal static void Bind(MiyakoCarryServicePlugin plugin)
        {
            IdleRadius = Float(plugin, "IdleRadius", 3f, 1f, 10f);
            IdleSeconds = Float(plugin, "IdleSeconds", 3f, 1f, 30f);
            GuardRadius = Float(plugin, "GuardRadius", 15f, 5f, 50f);
            GuardPostMin = Float(plugin, "GuardPostMin", 3f, 1.5f, 8f);
            GuardPostMax = Float(plugin, "GuardPostMax", 12f, 5f, 25f);
            // Fork v21: posts and follow spots stay out of doorways, two guards of a doorway stack on one side, and a fight's cover
            // moves into a doorway another bot holds are refused (Core/DoorZones.cs, DoorStack.cs, DoorClear.cs). Off is build 20.
            KeepDoorsClear = Bool(plugin, "KeepDoorsClear", true);
            CombatEndDelay = Float(plugin, "CombatEndDelay", 10f, 3f, 60f);
            ChaseMinSeconds = Float(plugin, "ChaseMin", 3f, 0f, 30f);
            ChaseMaxSeconds = Float(plugin, "ChaseMax", 5f, 0f, 60f);
            ReturnRadius = Float(plugin, "ReturnRadius", 6f, 2f, 30f);
            FollowDistance = Float(plugin, "FollowDistance", 8f, 3f, 20f);
            // Fork v15: trailing, the catch-up pace and the stall re-path (Core/FollowTrail.cs). Off keeps v14's follow rules.
            FollowTrail = Bool(plugin, "FollowTrail", true);
            // Fork v17: a bot with no complete path to you for this long is teleported near you (0 = off); a bot off the walkable
            // ground is put back on it (ReachSnap). Core/ReachWatch.cs, C2Sain/ReachWatch.cs.
            FollowCatchUp = Float(plugin, "FollowCatchUp", 10f, 0f, 120f);
            ReachSnap = Bool(plugin, "ReachSnap", true);
            // Fork v21: the carry bots of one player stop colliding with each other, as with the player (C2Sain/BotPassThrough.cs).
            BotPassThrough = Bool(plugin, "BotPassThrough", true);
            BreakOffArriveRadius = Float(plugin, "BreakOffArrive", 3f, 1.5f, 10f);
            // Fork v17: BreakOffTimeout now means seconds WITHOUT GETTING CLOSER (it was seconds since the start), and
            // BreakOffGrace's default is 30 (it was 10; MigrateDefaults moves a file that still holds 10).
            BreakOffTimeout = Float(plugin, "BreakOffTimeout", 20f, 5f, 60f);
            BreakOffGrace = Float(plugin, "BreakOffGrace", 30f, 0f, 60f);
            // Fork v11: the stances replace AllowedPersonalities, EngageMax and ReportEngages (their old
            // entries stay in the file, unread). The Team stance commands write Stance, so it carries over.
            Stance = Enum(plugin, "Stance", Core.CarryStance.Defensive);
            // Fork v18: the v11 Passive is now called Reactive, and PassiveEngagesWhenYouShoot keeps its key so a saved value carries
            // over (it is Reactive's setting; its text says so). PassiveRange belongs to the new Passive stance. MigrateDefaults moves
            // a Passive saved by fork v17 or earlier to Reactive.
            PassiveEngagesWhenYouShoot = Bool(plugin, "PassiveEngagesWhenYouShoot", true);
            PassiveRange = Float(plugin, "PassiveRange", 15f, 5f, 100f);
            // Fork v19: the squad fights as one. AggressiveLeash is now also the Aggressive fight radius and its default moved from 100
            // to 40 (MigrateDefaults moves a file that still holds 100). Core/SquadFocus.cs, SquadRadius.cs, DefendHelp.cs.
            AggressiveLeash = Float(plugin, "AggressiveLeash", 40f, 20f, 300f);
            SquadFocus = Bool(plugin, "SquadFocus", true);
            FightRadius = Float(plugin, "FightRadius", 25f, 10f, 80f);
            // Fork v20: a bot below this share of its health (percent) takes cover instead of chasing; 0 = off. Hyper-aggressive bots
            // are exempt (Core/SquadRadius.cs, SquadDecisionRules). Default 50 is the plan's (PLAN-BUILD-20.md F); not measured.
            WoundedShare = Int(plugin, "WoundedShare", 50, 0, 90);
            DefendHoldRadius = Float(plugin, "DefendHoldRadius", 8f, 3f, 20f);
            DefendHelpAt = Int(plugin, "DefendHelpAt", 2, 1, 6);
            DefendGroupAt = Int(plugin, "DefendGroupAt", 3, 2, 8);
            // Fork v21.1: indoors, bots beyond this many take posts outside nearby ways in (Core/DefendOverflow.cs); at 4 every bot
            // stays beside the player, as in build 21. Default 2 and the range are the plan's (PLAN-BUILD-21.1.md B1); not measured.
            DefendKeepBeside = Int(plugin, "DefendKeepBeside", 2, 1, 4);
            // Fork v22: Go To and Hold Position make the bots hold an area the way Defend Me does, and stay when you leave
            // (C2Sain/AreaOrders.cs, TeamModesAreas.cs, Core/AreaHold.cs). Off is build 21.1's per-bot spot, with the floor-aware
            // aim of Core/GoToResolve.cs kept. Default on is the user's 2026-11-30 request (PLAN-BUILD-22.md A9).
            AreaHold = Bool(plugin, "AreaHold", true);
            EngageFlanking = Bool(plugin, "EngageFlanking", true);
            RecklessStyle = Enum(plugin, "RecklessStyle", ERecklessStyle.Random);
            FoliageSightRadius = Float(plugin, "FoliageSight", 2f, 0f, 4f);
            EscortSprintSeconds = Float(plugin, "EscortSprint", 3f, 0.5f, 10f);
            EscortWalkMinSeconds = Float(plugin, "EscortWalkMin", 3f, 0f, 20f);
            EscortWalkMaxSeconds = Float(plugin, "EscortWalkMax", 5f, 0f, 20f);
            EscortWaitDistance = Float(plugin, "EscortWait", 20f, 10f, 60f);
            OutOfCombatStims = Bool(plugin, "OutOfCombatStims", false);
            GapCrossing = Bool(plugin, "GapCrossing", false);
            McsFastDoors = Bool(plugin, "McsFastDoors", false);
            HearFootsteps = Bool(plugin, "HearFootsteps", true);
            GunshotHearingRange = Float(plugin, "GunshotRange", 25f, 0f, 300f);
            FollowFootstepRange = Float(plugin, "FollowFootstepRange", 30f, 0f, 70f);
            SayIHearSomething = Bool(plugin, "SayIHearSomething", true);
            PlannerBudgetMs = Float(plugin, "PlannerBudget", 3f, 0.5f, 30f);
            // The thermal marker's settings, then the IR strobe's. Fork v13 renamed four of them (MarkerHeight was
            // StrobeHeight, BeaconSize was StrobeSize, IrBrightness was StrobeIrIntensity, IrRadius was StrobeIrRange;
            // the old entries stay in the file, unread). Fork v14 keeps every v13 key and moves changed defaults with
            // MigrateDefaults instead of renaming again.
            StrobeThermal = Bool(plugin, "StrobeThermal", true);
            ThermalDesign = Enum(plugin, "ThermalDesign", Core.ThermalDesign.BarberPole);
            StrobeThermalPeriod = Float(plugin, "StrobeThermalPeriod", 1f, 0.5f, 10f);
            StrobeThermalHeat = Float(plugin, "StrobeThermalHeat", 65f, 30f, 120f);
            PoleLength = Float(plugin, "PoleLength", 1f, 0.2f, 3f);
            PoleWidth = Float(plugin, "PoleWidth", 0.08f, 0.02f, 0.5f);
            PoleWidenAtRange = Bool(plugin, "PoleWidenAtRange", true);
            MarkerHeight = Float(plugin, "MarkerHeight", 0.18f, 0.05f, 1.5f);
            BeaconSize = Float(plugin, "BeaconSize", 0.15f, 0.05f, 0.8f);
            StrobeIr = Bool(plugin, "StrobeIr", true);
            IrHideUnderEcoti = Bool(plugin, "IrHideUnderEcoti", true);
            StrobeIrPattern = Enum(plugin, "StrobeIrPattern", Core.IrPattern.DoubleFlash);
            IrBrightness = Float(plugin, "IrBrightness", 12f, 0.1f, 50f);
            IrRadius = Float(plugin, "IrRadius", 1f, 0.2f, 20f);
            IrLightColor = Enum(plugin, "IrColor", Core.IrColor.White);
            IrHeight = Float(plugin, "IrHeight", 0.32f, 0.05f, 1.5f);
            SettingsVersion = plugin.Register(SECTION, SECTION_ORDER, "McsFork/SettingsVersion Key", 0, ForkText.Get("McsFork/SettingsVersion Description"),
                new AcceptableValueRange<int>(0, 1000), Attributes("McsFork/SettingsVersion Key", browsable: false), needNotify: false);
            CostPlanner = Bool(plugin, "CostPlanner", false);
            CostDefend = Bool(plugin, "CostDefend", false);
            CostFlank = Bool(plugin, "CostFlank", false);
            CostReach = Bool(plugin, "CostReach", false);
            CostFollowSpot = Bool(plugin, "CostFollowSpot", false);
            CostFoliageSight = Bool(plugin, "CostFoliageSight", false);
            CostDecisions = Bool(plugin, "CostDecisions", false);
            CostStrobe = Bool(plugin, "CostStrobe", false);
            CostReachWatch = Bool(plugin, "CostReachWatch", false);
            CostThresholdMs = Float(plugin, "CostThreshold", 2f, 0.5f, 50f);
            DebugLog = Bool(plugin, "DebugLog", false);
            MigrateDefaults();
        }

        /// <summary>
        /// The settings version this build writes into the hidden SettingsVersion entry; raise it when a default changes. Never
        /// below Core.StanceMigration.PassiveSplitVersion (16): the move of a saved Passive to Reactive runs when the file's version
        /// is below that.
        /// </summary>
        private const int SETTINGS_VERSION = 21;

        /// <summary>
        /// BepInEx keeps the value already in the config file when a build changes a setting's default, so a new default
        /// never reaches an install that holds the old one, and a rename (what fork v13 did) leaves the old entry behind
        /// in the file. Instead, once per settings version, a setting whose file value still equals its OLD default (the
        /// user never moved it) is set to the NEW default; a value the user changed is never touched. Fork v14: IrBrightness
        /// 3 to 12 (the strobe was too dim) and StrobeThermalPeriod 2 to 1 (the pole's patterns read better quicker).
        /// Fork v17 (version 15): BreakOffGrace 10 to 30 (a recall's no-chase and no-flank time; the user's 2026-11-24 report was
        /// that bots went straight back into the fight after Break off and Regroup). The steps run in order, so a file still at
        /// version 13 or lower gets all of them. A user who had set exactly the old value by choice sees it change once.
        /// Fork v18 (version 16): a saved Stance of Passive becomes Reactive (Core.StanceMigration), because the name Passive now
        /// belongs to a new stance and the v17 Passive is Reactive; a Passive saved at version 16 or later stays.
        /// Fork v19 (version 17): AggressiveLeash 100 to 40 (Core.StanceMigration.MigrateAggressiveLeash): the leash became the
        /// Aggressive fight radius, which the user confirmed at 40 m on 2026-11-24 after dying while their Aggressive bots fought
        /// far away. Only a file that still holds exactly 100 moves.
        /// Fork v20 (version 18): no default moved; the version marks the build that added WoundedShare, so a later change of its
        /// default can tell a file that has never seen it from one that kept it.
        /// Fork v21 (version 19): no default moved; it marks the build that added KeepDoorsClear and BotPassThrough.
        /// Fork v21.1 (version 20): no default moved; it marks the build that added DefendKeepBeside.
        /// Fork v22 (version 21): no default moved; it marks the build that added AreaHold.
        /// Side effect: writes the config file when it moves a value, and records the version in the hidden SettingsVersion entry.
        /// Called at the end of <see cref="Bind"/>.
        /// </summary>
        private static void MigrateDefaults()
        {
            if (SettingsVersion.Value >= SETTINGS_VERSION)
            {
                return;
            }
            if (SettingsVersion.Value < 14)
            {
                MoveDefault(IrBrightness, 3f, 12f);
                MoveDefault(StrobeThermalPeriod, 2f, 1f);
            }
            if (SettingsVersion.Value < 15)
            {
                MoveDefault(BreakOffGrace, 10f, 30f);
            }
            if (SettingsVersion.Value < Core.StanceMigration.PassiveSplitVersion)
            {
                Stance.Value = Core.StanceMigration.Migrate(Stance.Value, SettingsVersion.Value);
            }
            if (SettingsVersion.Value < Core.StanceMigration.FightRadiusVersion)
            {
                AggressiveLeash.Value = Core.StanceMigration.MigrateAggressiveLeash(AggressiveLeash.Value, SettingsVersion.Value);
            }
            SettingsVersion.Value = SETTINGS_VERSION;
        }

        /// <summary>Sets <paramref name="entry"/> to <paramref name="newDefault"/> when it still holds <paramref name="oldDefault"/>.</summary>
        private static void MoveDefault(ConfigEntry<float> entry, float oldDefault, float newDefault)
        {
            if (System.Math.Abs(entry.Value - oldDefault) < 0.0001f)
            {
                entry.Value = newDefault;
            }
        }

        /// <summary>
        /// The menu text of one fork setting for the F12 windows: the resolved English name as DispName and the resolved section
        /// text as Category (BetterBepInEx shows both verbatim; the stock window passes them through McsLocalized, which
        /// ForkText.TryGet answers with the text itself). The description goes in the ConfigDescription text instead.
        /// Pure apart from reading ForkText.
        /// </summary>
        /// <param name="keyId">The setting's "McsFork/&lt;name&gt; Key" id, which is also the config key.</param>
        /// <param name="browsable">False hides the entry (the settings version).</param>
        private static ConfigurationManagerAttributes Attributes(string keyId, bool? browsable = null)
        {
            return new ConfigurationManagerAttributes
            {
                DispName = ForkText.Get(keyId),
                Category = ForkText.Get(SECTION),
                Browsable = browsable,
            };
        }

        /// <summary>Registers one float setting named McsFork/&lt;name&gt; Key.</summary>
        private static ConfigEntry<float> Float(MiyakoCarryServicePlugin plugin, string name, float def, float min, float max)
        {
            return plugin.Register(SECTION, SECTION_ORDER, $"McsFork/{name} Key", def, ForkText.Get($"McsFork/{name} Description"),
                new AcceptableValueRange<float>(min, max), Attributes($"McsFork/{name} Key"), needNotify: false);
        }

        /// <summary>Registers one whole-number setting (fork v19) named McsFork/&lt;name&gt; Key.</summary>
        private static ConfigEntry<int> Int(MiyakoCarryServicePlugin plugin, string name, int def, int min, int max)
        {
            return plugin.Register(SECTION, SECTION_ORDER, $"McsFork/{name} Key", def, ForkText.Get($"McsFork/{name} Description"),
                new AcceptableValueRange<int>(min, max), Attributes($"McsFork/{name} Key"), needNotify: false);
        }

        /// <summary>Registers one on/off setting named McsFork/&lt;name&gt; Key.</summary>
        private static ConfigEntry<bool> Bool(MiyakoCarryServicePlugin plugin, string name, bool def)
        {
            return plugin.Register(SECTION, SECTION_ORDER, $"McsFork/{name} Key", def, ForkText.Get($"McsFork/{name} Description"),
                customAttributes: Attributes($"McsFork/{name} Key"));
        }

        /// <summary>Registers one choice setting (drawn as a drop-down) named McsFork/&lt;name&gt; Key.</summary>
        private static ConfigEntry<T> Enum<T>(MiyakoCarryServicePlugin plugin, string name, T def) where T : struct, System.Enum
        {
            return plugin.Register(SECTION, SECTION_ORDER, $"McsFork/{name} Key", def, ForkText.Get($"McsFork/{name} Description"),
                customAttributes: Attributes($"McsFork/{name} Key"), needNotify: false);
        }
    }
}
