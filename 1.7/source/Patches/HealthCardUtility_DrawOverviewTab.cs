using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(HealthCardUtility), "DrawOverviewTab")]
    public static class HealthCardUtility_DrawOverviewTab
    {
        [HarmonyPrepare]
        public static bool Prepare()
        {
            if (!SeneshaCompat.Has(SeneshaFeature.Service))
            {
                return false;
            }
            var method = AccessTools.DeclaredMethod(typeof(HealthCardUtility), "DrawOverviewTab");
            int reads = method == null ? -1 : MechanoidUpgradesCompat.CountCalls(method, typeof(PawnCapacityUtility), nameof(PawnCapacityUtility.BodyCanEverDoCapacity));
            if (reads == 1)
            {
                return true;
            }
            Log.Warning("[Mechanoid Sentience] The Health tab changed (" + reads + " capacity visibility checks, expected 1). An awakened SENESHA's Talking capacity is not listed there.");
            return false;
        }

        [HarmonyInfix(typeof(PawnCapacityUtility), nameof(PawnCapacityUtility.BodyCanEverDoCapacity))]
        public static bool Postfix(bool __result, PawnCapacityDef capacity, [HarmonyOuter] Pawn pawn)
        {
            return __result || (capacity == PawnCapacityDefOf.Talking && SeneshaCompat.IsClone(pawn));
        }
    }
}
