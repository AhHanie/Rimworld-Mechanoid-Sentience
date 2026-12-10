using System.Reflection;
using HarmonyLib;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch]
    internal static class ConditioningUtility_SetConditioning
    {
        [HarmonyPrepare]
        private static bool Prepare() => TargetMethod() != null;

        [HarmonyTargetMethod]
        private static MethodBase TargetMethod() => TameableEntitiesCompat.SetConditioningMethod();

        [HarmonyPrefix]
        private static bool Prefix(Pawn __0)
        {
            return !SentientMechRegistry.IsSentientRace(__0?.def);
        }
    }
}
