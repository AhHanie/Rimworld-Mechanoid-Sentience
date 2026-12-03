using System.Reflection;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace Mechanoid_Sentience
{
    [HarmonyPatch]
    public static class ParadicareRepairOrderUtility_IsNativeRepair
    {
        [HarmonyPrepare]
        public static bool Prepare()
        {
            return SeneshaCompat.Has(SeneshaFeature.Service);
        }

        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            return SeneshaCompat.Member("IsNativeRepair");
        }

        [HarmonyPostfix]
        public static void Postfix(Pawn worker, ref bool __result)
        {
            if (__result && SeneshaCompat.IsClone(worker))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch]
    public static class ParadicareRepairOrderUtility_ReplanRestoredJob
    {
        [HarmonyPrepare]
        public static bool Prepare()
        {
            return SeneshaCompat.Has(SeneshaFeature.Service);
        }

        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            return SeneshaCompat.Member("ReplanRestoredJob");
        }

        [HarmonyPrefix]
        public static bool Prefix(Pawn worker, ref bool __result)
        {
            if (!SeneshaCompat.IsClone(worker))
            {
                return true;
            }
            JobDef current = worker.CurJob?.def;
            if (current == null || current.defName != "Repair")
            {
                return true;
            }
            __result = false;
            return false;
        }
    }
}
