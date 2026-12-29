using System.Collections.Generic;
using HarmonyLib;
using RimWorld.BaseGen;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(SymbolResolver_RandomMechanoidGroup), nameof(SymbolResolver_RandomMechanoidGroup.Resolve))]
    public static class SymbolResolver_RandomMechanoidGroup_Resolve
    {
        [HarmonyInfix(typeof(DefDatabase<PawnKindDef>), nameof(DefDatabase<PawnKindDef>.AllDefsListForReading),
            InnerTargetKind.Getter)]
        public static List<PawnKindDef> Postfix(List<PawnKindDef> __result)
        {
            return __result.FindAll(kind => !SentientMechRegistry.IsSentientKind(kind));
        }
    }
}
