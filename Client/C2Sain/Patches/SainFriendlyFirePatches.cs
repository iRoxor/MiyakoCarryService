// SainFriendlyFirePatches.cs -- fork v20: SAIN's own friendly-fire check for a carry bot alone in its SAIN squad.
//
// Enabled by MiyakoCarryServicePlugin.EnableAllPatches (SainFriendlyFireDistancePatch and SainFriendlyFireTargetPatch). Read in SAIN
// 4.5.1 with cecil_il.ps1 and Mono.Cecil (2026-11-28/29): both overloads of the static SAINFriendlyFireClass.CheckFriendlyFireStatus
// return None ("no check") without casting when the bot's SAIN squad is null or has one member or fewer, and SAIN removes dead
// members, so the last living carry bot had no check at all (it shot through the player on Labs, 2026-11-28). Their parameters are
//   CheckFriendlyFireStatus(float distance, Vector3 weaponFirePort, Vector3 weaponPointDirection, BotComponent bot)
//   CheckFriendlyFireStatus(Vector3 target, Vector3 weaponFirePort, Vector3 weaponPointDirection, BotComponent bot)
// (the plan named the second one origin, target; SAIN's own call passes the target first), and SAIN's private static
// CheckFriendlyFire(Vector3 weaponFirePort, float distance, Vector3 weaponPointDirection, BotComponent bot) does the cast, with the
// distance from the fire port to the target for the second. These postfixes run that cast for a carry bot the squad test skipped.
// The fork's own line check (C2Sain/FriendlyLineGate.cs, in the shot gates) is separate and covers every carry bot. Reads SAIN's
// squad list; writes nothing but the check's result and one error line for a fault.

using System;
using System.Reflection;
using HarmonyLib;
using MiyakoCarryService.Client.Extensions;
using MiyakoCarryService.Client.Utils;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes;
using SPT.Reflection.Patching;
using UnityEngine;

namespace MiyakoCarryService.Client.C2Sain.Patches
{
    /// <summary>The shared half of the two postfixes: runs SAIN's cast for a lone carry bot.</summary>
    internal static class SainLoneBotFriendlyFire
    {
        /// <summary>SAIN's private static CheckFriendlyFire, bound on first use.</summary>
        private static Func<Vector3, float, Vector3, BotComponent, FriendlyFireStatus> _check;

        private static bool _loggedError;

        /// <summary>
        /// Replaces <paramref name="result"/> with SAIN's own cast when the bot is a carry bot whose SAIN squad is null or has one
        /// member or fewer; leaves it otherwise. A fault leaves SAIN's answer and is logged once.
        /// </summary>
        /// <param name="bot">SAIN's component for the shooting bot.</param>
        /// <param name="weaponFirePort">Where the cast starts.</param>
        /// <param name="distance">How far it goes (m).</param>
        /// <param name="weaponPointDirection">Its direction.</param>
        /// <param name="result">The status SAIN's method returns.</param>
        internal static void Apply(BotComponent bot, Vector3 weaponFirePort, float distance, Vector3 weaponPointDirection, ref FriendlyFireStatus result)
        {
            try
            {
                if (bot?.BotOwner == null || !bot.BotOwner.IsMcsBotPlayer)
                {
                    return;
                }
                var members = bot.Squad?.Members;
                if (members != null && members.Count > 1)
                {
                    return;
                }
                _check ??= AccessTools.MethodDelegate<Func<Vector3, float, Vector3, BotComponent, FriendlyFireStatus>>(
                    AccessTools.Method(typeof(SAINFriendlyFireClass), "CheckFriendlyFire"));
                result = _check(weaponFirePort, distance, weaponPointDirection, bot);
            }
            catch (Exception e)
            {
                if (!_loggedError)
                {
                    _loggedError = true;
                    McsLogger.LogError($"[{ForkLog.Tag}] SainFriendlyFirePatches (friendly-fire postfix) failed: {e}");
                }
            }
        }
    }

    /// <summary>The overload SAIN's aim check calls, with a distance (AimClass.AimAtTarget).</summary>
    public sealed class SainFriendlyFireDistancePatch : ModulePatch
    {
        /// <summary>Target: SAINFriendlyFireClass.CheckFriendlyFireStatus(float, Vector3, Vector3, BotComponent).</summary>
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(SAINFriendlyFireClass), "CheckFriendlyFireStatus",
            new[] { typeof(float), typeof(Vector3), typeof(Vector3), typeof(BotComponent) });

        /// <summary>Runs the cast for a lone carry bot (SainLoneBotFriendlyFire.Apply).</summary>
        /// <param name="__0">The distance to check.</param>
        /// <param name="__1">The weapon's fire port.</param>
        /// <param name="__2">The weapon's pointing direction.</param>
        /// <param name="__3">The bot.</param>
        /// <param name="__result">SAIN's status, replaced for a lone carry bot.</param>
        [PatchPostfix]
        public static void Postfix(float __0, Vector3 __1, Vector3 __2, BotComponent __3, ref FriendlyFireStatus __result)
        {
            SainLoneBotFriendlyFire.Apply(__3, __1, __0, __2, ref __result);
        }
    }

    /// <summary>The overload SAIN's manual shooting calls, with a target point (ManualShootClass.TryShoot).</summary>
    public sealed class SainFriendlyFireTargetPatch : ModulePatch
    {
        /// <summary>Target: SAINFriendlyFireClass.CheckFriendlyFireStatus(Vector3, Vector3, Vector3, BotComponent).</summary>
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(SAINFriendlyFireClass), "CheckFriendlyFireStatus",
            new[] { typeof(Vector3), typeof(Vector3), typeof(Vector3), typeof(BotComponent) });

        /// <summary>Runs the cast for a lone carry bot (SainLoneBotFriendlyFire.Apply), from the fire port to the target as SAIN does.</summary>
        /// <param name="__0">The target point.</param>
        /// <param name="__1">The weapon's fire port.</param>
        /// <param name="__2">The weapon's pointing direction.</param>
        /// <param name="__3">The bot.</param>
        /// <param name="__result">SAIN's status, replaced for a lone carry bot.</param>
        [PatchPostfix]
        public static void Postfix(Vector3 __0, Vector3 __1, Vector3 __2, BotComponent __3, ref FriendlyFireStatus __result)
        {
            SainLoneBotFriendlyFire.Apply(__3, __1, (__1 - __0).magnitude, __2, ref __result);
        }
    }
}
