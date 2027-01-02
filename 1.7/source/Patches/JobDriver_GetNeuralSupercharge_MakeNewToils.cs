using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(JobDriver_GetNeuralSupercharge), "MakeNewToils")]
    public static class JobDriver_GetNeuralSupercharge_MakeNewToils
    {
        [HarmonyPrepare]
        public static bool Prepare() => ModsConfig.IdeologyActive;

        [HarmonyPostfix]
        public static void Postfix(JobDriver_GetNeuralSupercharge __instance)
        {
            if (SentientMechRegistry.IsSentient(__instance.pawn))
            {
                __instance.AddFailCondition(static () => true);
            }
        }
    }
}
