using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch]
    public static class PowerEfficiencyUtility_IsEligibleInstaller
    {
        [HarmonyPrepare]
        public static bool Prepare()
        {
            return SeneshaCompat.Has(SeneshaFeature.EnergyModule);
        }

        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            return SeneshaCompat.Member("IsEligibleInstaller");
        }

        [HarmonyPostfix]
        public static void Postfix(Pawn worker, ref bool __result)
        {
            if (!__result && SeneshaCompat.IsClone(worker) && worker.Faction == Faction.OfPlayer && !worker.Dead)
            {
                __result = true;
            }
        }
    }
}
