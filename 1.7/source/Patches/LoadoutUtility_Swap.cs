using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch]
    internal static class LoadoutUtility_Swap
    {
        [HarmonyPrepare]
        public static bool Prepare() => VanillaCombatOverhaulCompat.SwapMethod != null;

        [HarmonyTargetMethod]
        public static MethodBase TargetMethod() => VanillaCombatOverhaulCompat.SwapMethod;

        [HarmonyPrefix]
        public static bool Prefix(Pawn __0, ThingWithComps __1, ref bool __result)
        {
            if (!SentientMechRegistry.IsSentient(__0) || __1 == null || __0.equipment == null
                || __0.inventory?.innerContainer?.Contains(__1) != true)
            {
                return true;
            }

            if (__1.def.IsWeapon && EquipmentUtility.CanEquip(__1, __0, out _, checkBonded: false)
                && SentientMechUtility.LockedPrimary(__0) == null)
            {
                return true;
            }
            __result = false;
            return false;
        }
    }
}
