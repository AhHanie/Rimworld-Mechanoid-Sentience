using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(DefGenerator), nameof(DefGenerator.GenerateImpliedDefs_PostResolve))]
    internal static class DefGenerator_SentientMechResurrection
    {
        private static void Postfix()
        {
            var sharedWithOrdinaryRaces = DefDatabase<ThingDef>.AllDefsListForReading
                .Where(def => def.category == ThingCategory.Pawn && def.race?.corpseDef != null
                    && !SentientMechRegistry.IsSentientRace(def))
                .Select(def => def.race.corpseDef).ToHashSet();

            foreach (RecipeDef recipe in DefDatabase<RecipeDef>.AllDefsListForReading)
            {
                MechWeightClassDef weightClass = recipe.GetModExtension<SentientMechResurrectionExtension>()?.weightClass;
                if (weightClass == null)
                {
                    continue;
                }

                foreach (ThingDef race in SentientMechRegistry.SentientRaces)
                {
                    ThingDef corpse = race.race.corpseDef;
                    if (race.race.mechWeightClass == weightClass && corpse?.ingestible?.sourceDef == race
                        && !sharedWithOrdinaryRaces.Contains(corpse))
                    {
                        recipe.fixedIngredientFilter.SetAllow(corpse, true);
                        recipe.defaultIngredientFilter.SetAllow(corpse, true);
                    }
                }
            }
        }
    }

    [HarmonyPatch(typeof(BillUtility), nameof(BillUtility.MakeNewBill), typeof(RecipeDef), typeof(Precept_ThingStyle))]
    internal static class BillUtility_SentientMechResurrection
    {
        private static bool Prefix(RecipeDef recipe, Precept_ThingStyle precept, ref Bill __result)
        {
            if (recipe.GetModExtension<SentientMechResurrectionExtension>()?.weightClass == null)
            {
                return true;
            }
            __result = new Bill_ResurrectSentientMech(recipe, precept);
            return false;
        }
    }

    [HarmonyPatch(typeof(PawnComponentsUtility), nameof(PawnComponentsUtility.RemoveComponentsOnKilled))]
    internal static class PawnComponentsUtility_SentientResurrectionWorkSettings
    {
        private static void Prefix(Pawn pawn, out Pawn_WorkSettings __state)
        {
            __state = pawn.workSettings?.Initialized == true && SentientMechRegistry.IsSentient(pawn)
                ? pawn.workSettings : null;
        }

        private static void Postfix(Pawn pawn, Pawn_WorkSettings __state)
        {
            if (__state != null)
            {
                pawn.workSettings ??= __state;
            }
        }
    }

    [HarmonyPatch(typeof(Pawn_MechanitorTracker), nameof(Pawn_MechanitorTracker.HasBandwidthForBill))]
    internal static class Pawn_MechanitorTracker_SentientResurrectionBandwidth
    {
        private static bool Prefix(Bill_Mech bill, ref bool __result)
        {
            if (bill is not Bill_ResurrectSentientMech)
            {
                return true;
            }
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_MechanitorTracker), nameof(Pawn_MechanitorTracker.ActiveMechBills), MethodType.Getter)]
    internal static class Pawn_MechanitorTracker_SentientResurrectionActiveBills
    {
        [HarmonyPrepare]
        private static bool Prepare(MethodBase original)
        {
            var add = AccessTools.Method(typeof(List<Bill_Mech>), nameof(List<Bill_Mech>.Add), new[] { typeof(Bill_Mech) });
            return SentientResurrectionInfix.HasSingleCall(original, add);
        }

        [HarmonyInfix(typeof(List<Bill_Mech>), nameof(List<Bill_Mech>.Add), typeof(Bill_Mech))]
        public static bool Prefix(Bill_Mech __0)
        {
            return __0 is not Bill_ResurrectSentientMech;
        }
    }

    [HarmonyPatch(typeof(Dialog_BillConfig), nameof(Dialog_BillConfig.DoWindowContents))]
    internal static class Dialog_BillConfig_SentientResurrectionBandwidth
    {
        private static readonly AccessTools.FieldRef<Dialog_BillConfig, Bill_Production> BillOf =
            AccessTools.FieldRefAccess<Dialog_BillConfig, Bill_Production>("bill");

        [HarmonyPrepare]
        private static bool Prepare(MethodBase original)
        {
            var getter = AccessTools.PropertyGetter(typeof(Building_MechGestator), nameof(Building_MechGestator.GestatingMech));
            return SentientResurrectionInfix.HasSingleCall(original, getter);
        }

        [HarmonyInfix(typeof(Building_MechGestator), nameof(Building_MechGestator.GestatingMech), InnerTargetKind.Getter)]
        public static Pawn Postfix(Pawn __result, [HarmonyOuter] Dialog_BillConfig __instance)
        {
            return BillOf(__instance) is Bill_ResurrectSentientMech ? null : __result;
        }
    }

    internal static class SentientResurrectionInfix
    {
        internal static bool HasSingleCall(MethodBase outer, MethodInfo inner)
        {
            if (outer == null)
            {
                return true;
            }
            if (inner != null && PatchProcessor.GetOriginalInstructions(outer).Count(i => i.Calls(inner)) == 1)
            {
                return true;
            }
            Log.Warning($"[Mechanoid Sentience] Expected one call to {inner} in {outer}. Skipping the sentient resurrection infix.");
            return false;
        }
    }
}
