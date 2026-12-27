using HarmonyLib;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExposeData))]
    public static class Pawn_ExposeData_Needs
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn __instance)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                SentientMechNeeds.MigrateLoadedPawn(__instance);
                SentientMechWeaponRules.Disarm(__instance, allowDrop: false);
                if (SentientMechRegistry.IsSentient(__instance))
                {
                    Pawn_GetDisabledWorkTypes_Subcore.Invalidate(__instance);
                    __instance.health.capacities.Notify_CapacityLevelsDirty();
                }
            }
        }
    }
}
