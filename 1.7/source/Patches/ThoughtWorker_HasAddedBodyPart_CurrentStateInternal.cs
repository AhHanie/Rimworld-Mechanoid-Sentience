using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(ThoughtWorker_HasAddedBodyPart), "CurrentStateInternal")]
    public static class ThoughtWorker_HasAddedBodyPart_CurrentStateInternal
    {
        [HarmonyPrefix]
        public static bool Prefix(ThoughtWorker __instance, Pawn p, ref ThoughtState __result)
        {
            if (!SentientMechRegistry.IsSentient(p))
            {
                return true;
            }

            switch (__instance.def.defName)
            {
                case "ProsthophileHappy":
                    __result = ThoughtState.ActiveAtStage(__instance.def.stages.Count - 1);
                    return false;
                case "ProsthophileNoProsthetic":
                    __result = ThoughtState.ActiveDefault;
                    return false;
                default:
                    return true;
            }
        }
    }
}
