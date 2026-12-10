using System.Reflection;
using HarmonyLib;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch]
    internal static class ConditioningUtility_GetConditioning
    {
        [HarmonyPrepare]
        private static bool Prepare() => TargetMethod() != null;

        [HarmonyTargetMethod]
        private static MethodBase TargetMethod() => TameableEntitiesCompat.GetConditioningMethod();

        [HarmonyPrefix]
        private static bool Prefix(Pawn __0, ref float __result)
        {
            if (!SentientMechRegistry.IsSentientRace(__0?.def))
            {
                return true;
            }

            __result = 0f;
            return false;
        }
    }
}
