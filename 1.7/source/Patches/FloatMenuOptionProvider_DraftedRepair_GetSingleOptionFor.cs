using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedRepair), "GetSingleOptionFor", new[] { typeof(Thing), typeof(FloatMenuContext) })]
    public static class FloatMenuOptionProvider_DraftedRepair_GetSingleOptionFor
    {
        [HarmonyPrepare]
        public static bool Prepare()
        {
            return SeneshaCompat.Has(SeneshaFeature.Service);
        }

        [HarmonyPrefix]
        public static bool Prefix(Thing __0, FloatMenuContext __1, ref FloatMenuOption __result)
        {
            Pawn worker = __1?.FirstSelectedPawn;
            if (!SeneshaCompat.IsClone(worker) || !worker.Spawned || worker.Dead || worker.Downed || worker.Faction != Faction.OfPlayer)
            {
                return true;
            }
            FloatMenuOption option = SeneshaCompat.DraftedRepairOption(worker, __0);
            if (option == null)
            {
                return true;
            }
            __result = option;
            return false;
        }
    }
}
