using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(RoyalTitleDef), nameof(RoyalTitleDef.GetBedroomRequirements))]
    public static class RoyalTitleDef_GetBedroomRequirements
    {
        [HarmonyPrefix]
        public static bool Prefix(Pawn p, ref IEnumerable<RoomRequirement> __result)
        {
            if (!SentientMechRegistry.IsSentient(p))
            {
                return true;
            }
            __result = Array.Empty<RoomRequirement>();
            return false;
        }
    }
}
