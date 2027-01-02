using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(CompNeuralSupercharger), nameof(CompNeuralSupercharger.CompFloatMenuOptions))]
    public static class CompNeuralSupercharger_CompFloatMenuOptions
    {
        [HarmonyPrepare]
        public static bool Prepare() => ModsConfig.IdeologyActive;

        [HarmonyPostfix]
        public static void Postfix(Pawn selPawn, ref IEnumerable<FloatMenuOption> __result)
        {
            if (SentientMechRegistry.IsSentient(selPawn))
            {
                __result = Enumerable.Empty<FloatMenuOption>();
            }
        }
    }
}
