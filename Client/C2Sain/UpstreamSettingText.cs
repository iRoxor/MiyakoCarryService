// UpstreamSettingText.cs -- English menu text for the settings upstream Miyako Carry Service registers (fork build 24.1).
//
// Upstream binds each setting under a lookup id such as "Mcs/EnableLooting Key" and translates it only inside its
// patch on the stock ConfigurationManager window (DrawSinglePluginPatch, through McsLocalized). The F12 menu this
// install uses, BetterBepInEx, shows a setting's DispName, Description and Category verbatim and never calls
// McsLocalized, so the ids showed raw. MiyakoCarryServicePlugin.Register calls Apply for every setting it binds;
// a setting or section that is in this table gets its English name, description text and section title, and every
// other setting (the fork's own, which ForkConfig texts itself, and third-party ones through McsConfigApi) is left
// exactly as it was. English only, like ForkText; upstream's locale files stay untouched.
// Keys and section ids are never changed here, so saved values survive. Reads and writes no files.

using System.Collections.Generic;
using MiyakoCarryService.Client.Utils;

namespace MiyakoCarryService.Client.C2Sain
{
    /// <summary>
    /// English name and description for each upstream setting, and the English title for each upstream section. Owner: this
    /// class, filled once when the class loads; read on the main thread by MiyakoCarryServicePlugin.Register at plugin
    /// start. Gate: .for-claude-to-reference/harnesses/mcs_fork_settings_text.py pairs every Register call in
    /// SetupConfig with a row here.
    /// </summary>
    internal static class UpstreamSettingText
    {
        /// <summary>One setting's menu text.</summary>
        internal readonly struct Text
        {
            public Text(string name, string description)
            {
                Name = name;
                Description = description;
            }

            /// <summary>The name the menu shows; avoids a bare single word, which the stock window would pass through the game's localization.</summary>
            public readonly string Name;

            /// <summary>The description, which becomes the setting's ConfigDescription text (also the .cfg comment).</summary>
            public readonly string Description;
        }

        /// <summary>Setting key (the id upstream binds it under) to its English text.</summary>
        private static readonly Dictionary<string, Text> _byKey = new()
        {
            [Locales.ENABLELOOTING_KEY] = new Text("Looting: pick up loot",
                "Carry bots pick up loot on their own: items worth at least the minimum value, keyword items, and bigger backpacks or rigs to wear. Default off. On, they spend time looting instead of staying with you; off, they still grab ammo and meds they urgently need."),
            [Locales.ENABLELOOTINGHOTKEY_KEY] = new Text("Looting: on/off hotkey",
                "Key that switches \"Looting: pick up loot\" on or off; a notification shows the new state. Not set by default. Also works outside a raid, where it just changes the saved setting."),
            [Locales.PRICETHRESHOLD_KEY] = new Text("Looting: minimum value (roubles)",
                "Bots pick up an item on their own only if a trader would pay at least this many roubles for it (dollar and euro prices are converted). Default 10,000; range 0 to 1,500,000. Higher means fewer, more valuable pickups and less time spent looting; lower means they grab more, including cheap items."),
            [Locales.KEYWORDITEMTEXT_KEY] = new Text("Looting: name keywords",
                "Items whose name or short name contains one of these words are picked up whatever their value, while \"Looting: keyword items\" is on. Separate words with a comma or ||, with no spaces around them (LEDX,GPU). Default empty; matching is case-sensitive and uses item names in the game's current language."),
            [Locales.LOOTINGKEYWORDITEM_KEY] = new Text("Looting: keyword items",
                "Lets the bots pick up items that match \"Looting: name keywords\" even when they are worth less than the minimum value. Default on. Does nothing while the keyword list is empty."),
            [Locales.BLOCKITEMTYPE_KEY] = new Text("Looting: never pick up",
                "Ticked item types are never looted by the bots on their own, whatever their value or keywords, including backpacks and rigs they would otherwise put on. Default none ticked. Their urgent ammo and meds pickups ignore this list."),
            [Locales.ENABLEKEEPFORMATION_KEY] = new Text("Formation: keep formation",
                "Bots take the spots set in \"Formation: layout\". The layout turns with the way you look and moves ahead of you in the direction you are moving. Default off. You get a predictable spread, but in a fight they do not run at enemies who come near you, and \"Follow: distance (m)\", \"Follow: trail while you move\" and \"Guard: keep doorways clear\" do not apply while it is on."),
            [Locales.ENABLEKEEPFORMATIONHOTKEY_KEY] = new Text("Formation: on/off hotkey",
                "Key that switches \"Formation: keep formation\" on or off; a notification shows the new state. Not set by default. Also works outside a raid, where it just changes the saved setting."),
            [Locales.FORMATIONMATRIX_KEY] = new Text("Formation: layout",
                "A 7 x 7 grid of spots around you (★). The top of the grid is the way you look, and neighbouring cells are one formation spacing apart. Click a cell and choose 5 to 8 to put that bot there (the call signs Rabbit5 to Rabbit8), 0 to clear it, or ★ to move your own spot. Default: all four bots one row ahead of you, two on each side. Used only while \"Formation: keep formation\" is on, and replaced when you pick a preset from the command menu."),
            [Locales.FORMATIONSPACING_KEY] = new Text("Formation: spacing (m)",
                "Distance between neighbouring cells of the formation layout, in metres. Default 3; range 2 to 6. Higher spreads the squad wider and covers more ground; lower keeps it tight but bunched together."),
            [Locales.FORMATIONSEQUENTIALFILL_KEY] = new Text("Formation: fill gaps when a bot dies",
                "When a bot dies, the bots numbered after it move up one spot, so the lowest-numbered spots (5 first) stay manned. Default off: each bot keeps its own spot and a dead bot's spot stays empty."),
            [Locales.SAVEFORMATIONPRESETHOTKEY_KEY] = new Text("Formation: save layout as preset hotkey",
                "Key that saves the current formation layout as a new preset named \"New Formation\"; each press adds another one, in or out of a raid. Not set by default. Pick saved presets from the command menu's formation list; only the stock configuration window can rename or delete them."),
            [Locales.PHRASESSILENT_KEY] = new Text("Voice: mute bot voice lines",
                "Carry bots say nothing out loud, including their combat callouts; subtitles still appear if \"Voice: subtitles\" is on. Default off. Quieter, but you lose the audio cues about what they are doing."),
            [Locales.ENABLESUBTITLES_KEY] = new Text("Voice: subtitles",
                "Shows on-screen text for what the carry bots say, with the bot's name. Default on. With voice lines also muted, the bots give no feedback at all."),
            ["FormationPresets"] = new Text("Formation: saved presets (data)",
                "Not intended for normal use. Stores your saved formation presets; save them with the save-preset hotkey and pick them from the command menu instead of editing this text."),
            [Locales.COMMANDHOTKEY_KEY] = new Text("Command menu hotkey",
                "Key that opens the squad command menu in a raid, for orders, stances and formation presets. Not set by default, and the menu cannot be opened until you set one."),
            [Locales.TEAMMATEHIGHLIGHT_KEY] = new Text("Highlight: show carry bots",
                "Draws a coloured glow over your carry bots that shows through walls and in scopes, so you always know where they are. Default off. Easier to keep track of them, at the cost of realism and a little extra rendering work each frame."),
            [Locales.TEAMMATEHIGHLIGHTHOTKEY_KEY] = new Text("Highlight: on/off hotkey",
                "Key that switches \"Highlight: show carry bots\" on or off; a notification shows the new state. Not set by default. Also works outside a raid, where it just changes the saved setting."),
            [Locales.TEAMMATEHIGHLIGHTCOLOR_KEY] = new Text("Highlight: colour",
                "Colour of the glow; the alpha (A) value sets how solid it is. Default light blue at 10% (66CCFF1A). Higher alpha is easier to spot but hides more of the bot and what is behind it."),
            [Locales.SHOWBREVITYCODE_KEY] = new Text("Show call signs instead of names",
                "Carry bots are called Rabbit5 to Rabbit8 in subtitles, the command menu and interaction prompts instead of their generated nicknames. Default on. The numbers match the spots in \"Formation: layout\", except that after a death with \"Formation: fill gaps when a bot dies\" on, the bots move to lower spots but keep their call signs."),
            [Locales.DRAWDEBUGINFO_KEY] = new Text("Debug: bot info overlay",
                "Not intended for normal use; for diagnosing carry bot behaviour. Shows a block of text above each carry bot (its state, orders and decisions) while you are in a raid with no menu open. Default off."),
            [Locales.DEBUGINFOTEXTSIZE_KEY] = new Text("Debug: overlay text size",
                "Not intended for normal use. Font size of the bot info overlay. Default 10; range 5 to 50; applies at once."),
            ["护航免伤"] = new Text("Debug: carry bots take no damage",
                "Not intended for normal use; developer test switch."),
            ["护航锁血"] = new Text("Debug: carry bots cannot die",
                "Not intended for normal use; developer test switch."),
            ["启用Mcs层级"] = new Text("Debug: MCS brain layers on",
                "Not intended for normal use; off hands the carry bots entirely to the game's and SAIN's own AI."),
        };

        /// <summary>Section id to the English section title the menu shows.</summary>
        private static readonly Dictionary<string, string> _categoryBySection = new()
        {
            [Locales.BASIC] = "A. Looting, formation and voice",
            [Locales.COMMAND] = "B. Command menu",
            [Locales.PLAYER] = "C. Teammate display",
            [Locales.EXPERIMENTAL] = "Y. Experimental",
            [Locales.DEBUG] = "Z. Debug (not for normal use)",
        };

        /// <summary>
        /// Fills the English text of a setting that is in the table, merging into the caller's attributes: a field the caller
        /// already set (for example the formation matrix's CustomDrawer or the debug rows' IsAdvanced) is never replaced.
        /// A setting or section not in the table changes nothing. The section title applies to every setting in a mapped
        /// section, not only to the ones with a row.
        /// </summary>
        /// <param name="section">The section id the setting is bound under.</param>
        /// <param name="key">The key the setting is bound under; null is allowed and never matches.</param>
        /// <param name="attributes">The attributes passed to ConfigDescription; DispName and Category are set here when null.</param>
        /// <param name="description">The description the caller passed.</param>
        /// <returns>The description to bind: the English text, unless the caller passed readable text of its own.</returns>
        internal static string Apply(string section, string key, ConfigurationManagerAttributes attributes, string description)
        {
            if (section != null && attributes.Category == null && _categoryBySection.TryGetValue(section, out var category))
            {
                attributes.Category = category;
            }
            if (key == null || !_byKey.TryGetValue(key, out var text))
            {
                return description;
            }
            attributes.DispName ??= text.Name;
            return string.IsNullOrEmpty(description) || description.StartsWith("Mcs/") ? text.Description : description;
        }
    }
}
