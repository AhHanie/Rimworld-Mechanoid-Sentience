using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(CompNeuralSupercharger), nameof(CompNeuralSupercharger.CanAutoUse))]
    public static class CompNeuralSupercharger_CanAutoUse
    {
        [HarmonyPrepare]
        public static bool Prepare() => ModsConfig.IdeologyActive;

        [HarmonyPostfix]
        public static void Postfix(Pawn pawn, ref bool __result)
        {
            if (__result && SentientMechRegistry.IsSentient(pawn))
            {
                __result = false;
            }
        }
    }
}
