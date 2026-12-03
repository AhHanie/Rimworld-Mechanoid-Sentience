using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    internal static class SeneshaIdeologySites
    {
        private static readonly MethodInfo IdeoGetter = AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.Ideo));

        public static bool Usable(MethodBase target, string label)
        {
            if (!SeneshaCompat.Has(SeneshaFeature.Ideology))
            {
                return false;
            }
            if (target != null && MechanoidUpgradesCompat.CountCalls(target, typeof(Pawn), IdeoGetter.Name) > 0)
            {
                return true;
            }
            Log.Warning("[Mechanoid Sentience] " + label + " no longer reads Pawn.Ideo where expected; an awakened SENESHA's warden conversion uses its own ideology.");
            return false;
        }

        public static MethodBase LocalFunction(Type declaring, string namePart)
        {
            return AccessTools.GetDeclaredMethods(declaring).FirstOrDefault(m => m.Name.Contains(namePart));
        }
    }

    [HarmonyPatch]
    public static class InteractionWorker_ConvertIdeoAttempt_Interacted
    {
        private static MethodBase Target => AccessTools.DeclaredMethod(typeof(InteractionWorker_ConvertIdeoAttempt), nameof(InteractionWorker_ConvertIdeoAttempt.Interacted));

        [HarmonyPrepare]
        public static bool Prepare()
        {
            return SeneshaIdeologySites.Usable(Target, "InteractionWorker_ConvertIdeoAttempt.Interacted");
        }

        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            return Target;
        }

        [HarmonyPostfix]
        [HarmonyInfix(typeof(Pawn), nameof(Pawn.Ideo), InnerTargetKind.Getter)]
        public static Ideo ReadIdeo(Ideo __result, Pawn __instance)
        {
            return SeneshaCompat.ConversionIdeo(__instance, __result);
        }
    }

    [HarmonyPatch]
    public static class ConversionUtility_OffsetFromIdeo
    {
        private static MethodBase Target => SeneshaIdeologySites.LocalFunction(typeof(ConversionUtility), "OffsetFromIdeo");

        [HarmonyPrepare]
        public static bool Prepare()
        {
            return SeneshaIdeologySites.Usable(Target, "ConversionUtility.ConversionPowerFactor_MemesVsTraits");
        }

        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            return Target;
        }

        [HarmonyPostfix]
        [HarmonyInfix(typeof(Pawn), nameof(Pawn.Ideo), InnerTargetKind.Getter)]
        public static Ideo ReadIdeo(Ideo __result, Pawn __instance)
        {
            return SeneshaCompat.ConversionIdeo(__instance, __result);
        }
    }

    [HarmonyPatch]
    public static class ReliquaryUtility_GetRelicConvertPowerFactorForPawn
    {
        private static MethodBase Target => AccessTools.DeclaredMethod(typeof(ReliquaryUtility), nameof(ReliquaryUtility.GetRelicConvertPowerFactorForPawn));

        [HarmonyPrepare]
        public static bool Prepare()
        {
            return SeneshaIdeologySites.Usable(Target, "ReliquaryUtility.GetRelicConvertPowerFactorForPawn");
        }

        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            return Target;
        }

        [HarmonyPostfix]
        [HarmonyInfix(typeof(Pawn), nameof(Pawn.Ideo), InnerTargetKind.Getter)]
        public static Ideo ReadIdeo(Ideo __result, Pawn __instance)
        {
            return SeneshaCompat.ConversionIdeo(__instance, __result);
        }
    }

    [HarmonyPatch]
    public static class Difficulty_CertaintyReductionFactor
    {
        private static MethodBase Target => AccessTools.DeclaredMethod(typeof(Difficulty), nameof(Difficulty.CertaintyReductionFactor));

        [HarmonyPrepare]
        public static bool Prepare()
        {
            return SeneshaIdeologySites.Usable(Target, "Difficulty.CertaintyReductionFactor");
        }

        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            return Target;
        }

        [HarmonyPostfix]
        [HarmonyInfix(typeof(Pawn), nameof(Pawn.Ideo), InnerTargetKind.Getter)]
        public static Ideo ReadIdeo(Ideo __result, Pawn __instance)
        {
            return SeneshaCompat.ConversionIdeo(__instance, __result);
        }
    }
}
