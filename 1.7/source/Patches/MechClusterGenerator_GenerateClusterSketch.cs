using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(MechClusterGenerator), nameof(MechClusterGenerator.GenerateClusterSketch),
        typeof(float), typeof(Map), typeof(bool), typeof(bool))]
    public static class MechClusterGenerator_GenerateClusterSketch
    {
        [HarmonyInfix(typeof(DefDatabase<PawnKindDef>), nameof(DefDatabase<PawnKindDef>.AllDefsListForReading),
            InnerTargetKind.Getter)]
        public static List<PawnKindDef> Postfix(List<PawnKindDef> __result)
        {
            if (ModSettings.AllowSentientMechsInClusters)
            {
                return __result;
            }

            List<PawnKindDef> ordinaryKinds = __result.FindAll(kind => !SentientMechRegistry.IsSentientKind(kind));
            return ordinaryKinds.Exists(MechClusterGenerator.MechKindSuitableForCluster) ? ordinaryKinds : __result;
        }
    }
}
