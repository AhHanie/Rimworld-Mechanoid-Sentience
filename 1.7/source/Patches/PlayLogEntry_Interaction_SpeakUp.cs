using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.Grammar;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(PlayLogEntry_Interaction), "ToGameStringFromPOV_Worker", typeof(Thing), typeof(bool))]
    [HarmonyPatchCategory(PatchCategory)]
    internal static class PlayLogEntry_Interaction_SpeakUp
    {
        internal const string PackageId = "JPT.speakup";
        internal const string PatchCategory = "SpeakUp";
        internal const string ChildPackageId = "speakup.child";

        private const int AdultDialogueAge = 13;
        private static readonly string AdultDialogueAgeText = AdultDialogueAge.ToString(CultureInfo.InvariantCulture);
        private const string DialogueRoot = "r_logentry";
        private const string ChildReplyFallbackKey = "MechanoidSentience.SpeakUpChildReplyFallback";

        [HarmonyPrefix]
        [HarmonyInfix(typeof(GrammarResolver), nameof(GrammarResolver.Resolve), typeof(string), typeof(GrammarRequest),
            typeof(string), typeof(bool), typeof(string), typeof(List<string>), typeof(List<string>), typeof(bool))]
        public static void Prefix(string rootKeyword, GrammarRequest request, [HarmonyOuter] Pawn ___initiator,
            [HarmonyOuter] Pawn ___recipient, [HarmonyOuter] InteractionDef ___intDef)
        {
            List<Rule> rules = request.RulesAllowNull;
            if (rootKeyword != DialogueRoot || rules.NullOrEmpty())
            {
                return;
            }

            bool adjustInitiator = NeedsAdultDialogueAge(___initiator);
            bool adjustRecipient = NeedsAdultDialogueAge(___recipient);
            if (!adjustInitiator && !adjustRecipient)
            {
                return;
            }

            bool replacedAge = false;
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i] is Rule_String rule &&
                    ((adjustInitiator && rule.keyword == "INITIATOR_age") || (adjustRecipient && rule.keyword == "RECIPIENT_age")))
                {
                    rules[i] = new Rule_String(rule.keyword, AdultDialogueAgeText);
                    replacedAge = true;
                }
            }

            if (replacedAge && string.Equals(___intDef?.modContentPack?.PackageIdPlayerFacing, ChildPackageId, StringComparison.OrdinalIgnoreCase))
            {
                rules.Add(new Rule_String($"{DialogueRoot}(priority=-1000)->{ChildReplyFallbackKey.Translate()}"));
            }
        }

        private static bool NeedsAdultDialogueAge(Pawn pawn)
        {
            return pawn?.ageTracker != null && pawn.ageTracker.AgeBiologicalYears < AdultDialogueAge &&
                SentientMechRegistry.IsSentient(pawn) && pawn.DevelopmentalStage.Adult();
        }
    }
}
