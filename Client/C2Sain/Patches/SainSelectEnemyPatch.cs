// SainSelectEnemyPatch.cs -- fork v19: a Harmony postfix on SAIN 4.5.1's SAINEnemyController.SelectEnemy that points a carry
// bot at its squad's target (the plan's A3).
//
// Enabled by MiyakoCarryServicePlugin.EnableAllPatches. Read in SAIN 4.5.1 with cecil_il.ps1 (2026-11-28):
//   - BotDecisionManager.getDecision (every 0.1 s per bot) calls ChooseEnemy, its only caller of SelectEnemy;
//   - ChooseEnemy, when KnownEnemies is not empty, assigns SelectEnemy's result to GoalEnemy (set_GoalEnemy ignores an enemy
//     without a last known position) and hands its EnemyInfo to the game's goal enemy; the decision is then made about it;
//   - SelectEnemy returns, in order: the dog-fight enemy (DogFightDecisionClass.CheckShallDogFight), the goal enemy while valid
//     and being searched or in some combat decisions, a visible enemy (SelectVisibleEnemy(0.75, 0.33) or melee), the enemy that
//     shot the bot in the last 2 s, and so on. getDecision picks DogFight whenever the dog fight is active, whatever enemy was
//     chosen, so the dog-fight enemy is never replaced.
// So replacing the result here changes the enemy the whole decision is about. The rules (SquadCombat.ForcedEnemy, Core/SquadFocus.cs
// SquadHookRules): only a carry bot, only with "Combat: fight as one" on, never in the Passive stance, never a Defend Me bot
// holding its spot; the caller's target for a helper, the squad's target otherwise; SAIN's pick stays when it is a close direct
// threat (dog fight, visible within 10 m, or it hit the bot in the last 3 s), when the bot does not know the target, or when the
// target is beyond the bot's fight radius plus 20 m of the player. A fault keeps SAIN's pick and is logged once.

using System;
using System.Reflection;
using HarmonyLib;
using MiyakoCarryService.Client.Utils;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SPT.Reflection.Patching;

namespace MiyakoCarryService.Client.C2Sain.Patches
{
    /// <summary>Points carry bots at their squad's target after SAIN picked an enemy.</summary>
    public sealed class SainSelectEnemyPatch : ModulePatch
    {
        private static bool _loggedError;

        /// <summary>Target: SAIN's SAINEnemyController.SelectEnemy().</summary>
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(SAINEnemyController), "SelectEnemy");

        /// <summary>Replaces SAIN's pick with the enemy SquadCombat.ForcedEnemy names, when it names one.</summary>
        /// <param name="__instance">SAIN's enemy controller of the bot.</param>
        /// <param name="__result">SAIN's pick; replaced when the squad's rules say so.</param>
        [PatchPostfix]
        public static void Postfix(SAINEnemyController __instance, ref Enemy __result)
        {
            try
            {
                var forced = SquadCombat.ForcedEnemy(__instance?.Bot, __result);
                if (forced != null)
                {
                    __result = forced;
                }
            }
            catch (Exception e)
            {
                if (!_loggedError)
                {
                    _loggedError = true;
                    McsLogger.LogError($"[{ForkLog.Tag}] the SelectEnemy postfix (SainSelectEnemyPatch) failed; SAIN's own pick stands: {e}");
                }
            }
        }
    }
}
