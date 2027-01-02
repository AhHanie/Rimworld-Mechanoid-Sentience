using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(ThoughtWorker_Precept_HasNoProsthetic_Social), "ShouldHaveThought")]
    public static class ThoughtWorker_Precept_HasNoProsthetic_Social_ShouldHaveThought
    {
        [HarmonyPrepare]
        public static bool Prepare() => ModsConfig.IdeologyActive;

        [HarmonyPostfix]
        public static void Postfix(Pawn otherPawn, ref ThoughtState __result)
        {
            if (__result.Active && SentientMechRegistry.IsSentient(otherPawn))
            {
                __result = ThoughtState.Inactive;
            }
        }
    }
}
