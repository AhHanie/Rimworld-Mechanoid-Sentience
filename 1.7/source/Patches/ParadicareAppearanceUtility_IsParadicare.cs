using System.Reflection;
using HarmonyLib;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch]
    public static class ParadicareAppearanceUtility_IsParadicare
    {
        [HarmonyPrepare]
        public static bool Prepare()
        {
            return SeneshaCompat.Has(SeneshaFeature.Appearance);
        }

        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            return SeneshaCompat.Member("AppearancePredicate");
        }

        [HarmonyPostfix]
        public static void Postfix(Pawn pawn, ref bool __result)
        {
            if (!__result && SeneshaCompat.IsClone(pawn))
            {
                __result = true;
            }
        }
    }
}
