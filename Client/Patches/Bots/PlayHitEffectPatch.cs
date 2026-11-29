using System;
using System.Reflection;
using HarmonyLib;
using MiyakoCarryService.Client.C2Sain;
using MiyakoCarryService.Client.Mgrs;
using MiyakoCarryService.Client.Utils;
using SPT.Reflection.Patching;
using EFT.Ballistics;
using Systems.Effects;

namespace MiyakoCarryService.Client.Patches.Bots
{
    /// <summary>
    /// 借鉴friendlyPmc
    /// Bullets passing near the squad, seen where they hit. Fork v20: a prefix that only reads (it always lets the game's method
    /// run). MCS's postfix never ran its body: it tested !IsHitPointAlreadyProcessed(info.HitPoint), which PlayHitEffect had just
    /// made true by adding the point (build 19 Labs raid, 2026-11-28: no near miss was ever recorded). The rule itself is
    /// C2Sain/NearMissWatch.cs.
    /// </summary>
    public sealed class PlayHitEffectPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(EffectsCommutator), nameof(EffectsCommutator.PlayHitEffect));

        private static McsMgr McsMgr => field ??= MgrAccessor.Get<McsMgr>();

        /// <summary>True once a fault in the prefix was logged (the first only).</summary>
        private static bool _loggedError;

        /// <summary>
        /// Hands a bullet fired from outside the squads (a grenade's fragments too; the rule skips those) to the near-miss rule, once
        /// per hit point and frame: a point the game has already processed this frame (ClientGameWorld.ShotDelegate can call
        /// PlayHitEffect from two places) is skipped; the game's method adds it right after this prefix. Never throws into the game
        /// and never skips its method.
        /// </summary>
        /// <param name="__instance">The game's effects commutator.</param>
        /// <param name="info">The bullet at its hit point.</param>
        /// <returns>Always true: the game's PlayHitEffect runs.</returns>
        [PatchPrefix]
        public static bool Prefix(EffectsCommutator __instance, Shot info)
        {
            try
            {
                if (!Tools.IsHost)
                {
                    return true;
                }

                var shooter = info?.Player?.iPlayer;
                if (shooter == null)
                {
                    return true;
                }

                if (shooter.Profile.Info.GroupId is "Fika" or "Mcs" || McsMgr.IsMcsLeadPlayer(shooter.ProfileId) || McsMgr.IsMcsBotPlayer(shooter.ProfileId))
                {
                    return true;
                }

                if (!__instance.IsHitPointAlreadyProcessed(info.HitPoint))
                {
                    NearMissWatch.Handle(shooter, info);
                }
            }
            catch (Exception e)
            {
                if (!_loggedError)
                {
                    _loggedError = true;
                    McsLogger.LogError($"[{ForkLog.Tag}] PlayHitEffectPatch failed: {e}");
                }
            }
            return true;
        }
    }
}
