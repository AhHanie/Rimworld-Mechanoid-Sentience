using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(PawnWeaponGenerator), nameof(PawnWeaponGenerator.TryGenerateWeaponFor))]
    internal static class PawnWeaponGenerator_Subcore
    {
        [ThreadStatic]
        private static ThingWithComps generatedWeapon;

        internal static bool IsGenerating(Thing weapon) => weapon != null && weapon == generatedWeapon;

        [HarmonyPostfix]
        [HarmonyInfix(typeof(PawnCapacitiesHandler), nameof(PawnCapacitiesHandler.CapableOf))]
        public static bool AllowIntegratedGeneration(bool __result, [HarmonyOuter] Pawn pawn)
        {
            return __result || (SubcoreChassisPolicy.ActiveFor(pawn) != null
                && !SentientMechWeaponRules.CannotEquipWeapons(pawn) && !pawn.kindDef.weaponTags.NullOrEmpty());
        }

        [HarmonyPrefix]
        [HarmonyInfix(typeof(Pawn_EquipmentTracker), nameof(Pawn_EquipmentTracker.AddEquipment))]
        public static bool EquipGenerated(Pawn_EquipmentTracker __instance, ThingWithComps newEq)
        {
            if (SubcoreChassisPolicy.ActiveFor(__instance.pawn) == null)
            {
                return true;
            }
            var previous = generatedWeapon;
            generatedWeapon = newEq;
            try
            {
                __instance.AddEquipment(newEq);
            }
            finally
            {
                generatedWeapon = previous;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.CheckForStateChange))]
    internal static class Pawn_HealthTracker_CheckForStateChange_Subcore
    {
        [HarmonyInfix(typeof(Pawn_EquipmentTracker), nameof(Pawn_EquipmentTracker.Primary), InnerTargetKind.Getter, Positions = new[] { 1 })]
        public static ThingWithComps Postfix(ThingWithComps __result, Pawn_EquipmentTracker __instance)
        {
            Pawn pawn = __instance.pawn;
            return SubcoreChassisPolicy.ActiveFor(pawn) != null && SentientMechUtility.IsLockedWeapon(pawn, __result)
                ? null : __result;
        }
    }
}
