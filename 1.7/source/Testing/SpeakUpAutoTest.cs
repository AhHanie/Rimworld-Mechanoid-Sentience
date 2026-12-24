#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.Grammar;

namespace Mechanoid_Sentience
{
    internal static class SpeakUpAutoTest
    {
        private const string AgeOutput = "[INITIATOR_age] / [RECIPIENT_age] / [INITIATOR_chronologicalAge] / [RECIPIENT_chronologicalAge]";
        private static int lifterId;
        private static int adultId;
        private static bool SpeakUpActive => ModLister.GetActiveModWithIdentifier(PlayLogEntry_Interaction_SpeakUp.PackageId, ignorePostfix: true) != null;

        internal static void Run()
        {
            bool active = SpeakUpActive;
            var target = AccessTools.DeclaredMethod(typeof(PlayLogEntry_Interaction), "ToGameStringFromPOV_Worker");
            var patches = Harmony.GetPatchInfo(target);
            int count = patches?.InnerPrefixes.Count(patch => patch.owner == Mod.HarmonyId) ?? 0;
            Check(count == (active ? 1 : 0), $"{count} Mechanoid Sentience infix registrations, SpeakUp active={active}");
            if (active)
            {
                Check(patches?.Prefixes.Any(patch => patch.owner == "jpt.speakup") == true, "SpeakUp's own play-log prefix is registered");
            }

            Pawn adult = Find.CurrentMap.mapPawns.FreeColonists.First(p => !SentientMechRegistry.IsSentient(p) && p.DevelopmentalStage.Adult());
            Pawn lifter = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDef.Named("Mech_Lifter"), Faction.OfPlayer,
                developmentalStages: DevelopmentalStage.Newborn, forceGenerateNewPawn: true, allowDowned: true));
            GenSpawn.Spawn(lifter, CellFinder.RandomClosewalkCellNear(adult.Position, adult.Map, 3), adult.Map);
            if (active)
            {
                CheckAges(lifter, adult, 0, adult.ageTracker.AgeBiologicalYears, active);
            }
            bool converted = SentientMechConverter.TryConvert(lifter, showMessages: false);
            Check(converted && lifter.DevelopmentalStage.Adult() && lifter.ageTracker.AgeBiologicalTicks == 0, "converted newborn Lifter is fully formed at zero ticks");
            if (!converted)
            {
                return;
            }
            lifterId = lifter.thingIDNumber;
            adultId = adult.thingIDNumber;

            string before = MoodSnapshot(lifter);
            Log.Message($"AUTOTEST info SpeakUp Lifter mood before rendering: {before}");
            if (!active)
            {
                CheckAges(lifter, adult, 0, adult.ageTracker.AgeBiologicalYears, active, trace: true);
                Check(before == MoodSnapshot(lifter), "vanilla rendering preserves the Lifter's age, stage and mood thoughts");
                return;
            }

            Pawn child = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                fixedBiologicalAge: 4, fixedChronologicalAge: 4, developmentalStages: DevelopmentalStage.Child, canGeneratePawnRelations: false));
            GenSpawn.Spawn(child, CellFinder.RandomClosewalkCellNear(lifter.Position, lifter.Map, 2), lifter.Map);
            Check(child.DevelopmentalStage.Child(), "organic test pawn is a child");
            CheckAges(lifter, adult, 13, adult.ageTracker.AgeBiologicalYears, active, trace: true);
            CheckAges(adult, lifter, adult.ageTracker.AgeBiologicalYears, 13, active);
            CheckAges(lifter, child, 13, 4, active);
            CheckAges(child, lifter, 4, 13, active);
            CheckAges(child, adult, 4, adult.ageTracker.AgeBiologicalYears, active);
            Check(before == MoodSnapshot(lifter), "SpeakUp rendering preserves the Lifter's age, stage and mood thoughts");
            CheckUntranslated(lifter, adult);

            foreach (int age in new[] { 3, 4, 10, 11, 13, 60 })
            {
                lifter.ageTracker.AgeBiologicalTicks = (long)age * GenDate.TicksPerYear;
                Log.Message($"AUTOTEST info SpeakUp Lifter age={age} years, biological ticks={lifter.ageTracker.AgeBiologicalTicks}");
                CheckAges(lifter, child, System.Math.Max(age, 13), 4, active);
                CheckAges(child, lifter, 4, System.Math.Max(age, 13), active);
            }
            lifter.ageTracker.AgeBiologicalTicks = 0;

            LifeStageAge stage = lifter.ageTracker.CurLifeStageRace;
            LifeStageDef originalStage = stage.def;
            try
            {
                stage.def = LifeStageDefOf.HumanlikeChild;
                CheckAges(lifter, adult, 0, adult.ageTracker.AgeBiologicalYears, active);
            }
            finally
            {
                stage.def = originalStage;
            }

            Pawn toddler = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                fixedBiologicalAge: 2, fixedChronologicalAge: 2, developmentalStages: DevelopmentalStage.Baby,
                allowDowned: true, canGeneratePawnRelations: false));
            try
            {
                PawnComponentsUtility.AddComponentsForSpawn(toddler);
                Check(toddler.DevelopmentalStage.Baby(), "two-year-old organic control is still in the baby stage");
                CheckAges(lifter, toddler, 13, 2, active);
                CheckAges(toddler, lifter, 2, 13, active);
            }
            finally
            {
                Find.WorldPawns.PassToWorld(toddler, PawnDiscardDecideMode.Discard);
            }

            if (ModLister.GetActiveModWithIdentifier(PlayLogEntry_Interaction_SpeakUp.ChildPackageId, ignorePostfix: true) != null)
            {
                CheckChildReply(lifter, child);
            }
            foreach (InteractionDef def in new[] { InteractionDefOf.Chitchat, InteractionDefOf.DeepTalk })
            {
                string line = new PlayLogEntry_Interaction(def, lifter, adult, null).ToGameStringFromPOV(lifter);
                Check(!line.NullOrEmpty() && !line.StartsWith("ERR"), $"{def.defName} renders for the zero-year Lifter");
            }
        }

        internal static void CheckStarter(Pawn starter)
        {
            if (SpeakUpActive && lifterId != 0)
            {
                Pawn lifter = Find.CurrentMap.mapPawns.AllPawnsSpawned.First(p => p.thingIDNumber == lifterId);
                long starterTicks = starter.ageTracker.AgeBiologicalTicks;
                try
                {
                    PawnComponentsUtility.AddComponentsForSpawn(starter);
                    CheckAges(lifter, starter, 13, System.Math.Max(starter.ageTracker.AgeBiologicalYears, 13), active: true);
                    starter.ageTracker.AgeBiologicalTicks = 3L * GenDate.TicksPerYear;
                    CheckAges(lifter, starter, 13, 13, active: true);
                }
                finally
                {
                    starter.ageTracker.AgeBiologicalTicks = starterTicks;
                }
            }
        }

        internal static void VerifyAfterLoad()
        {
            if (lifterId == 0)
            {
                return;
            }
            var pawns = Find.CurrentMap.mapPawns.AllPawnsSpawned;
            Pawn lifter = pawns.FirstOrDefault(p => p.thingIDNumber == lifterId);
            Pawn adult = pawns.FirstOrDefault(p => p.thingIDNumber == adultId);
            Check(lifter != null && adult != null && lifter.ageTracker.AgeBiologicalYears == 0, "low-age Lifter survived save/reload");
            if (lifter != null && adult != null)
            {
                bool active = SpeakUpActive;
                CheckAges(lifter, adult, active ? 13 : 0, adult.ageTracker.AgeBiologicalYears, active);
            }
        }

        private static void CheckUntranslated(Pawn lifter, Pawn adult)
        {
            var language = LanguageDatabase.activeLanguage;
            var settings = AccessTools.TypeByName("SpeakUp.SpeakUpSettings");
            bool forceNoTranslate = (bool)AccessTools.Field(settings, "forceNoTranslate").GetValue(null);
            Log.Message($"AUTOTEST info SpeakUp language={language.folderName}, forceNoTranslate={forceNoTranslate}");
            if (language != LanguageDatabase.defaultLanguage && forceNoTranslate)
            {
                var def = InteractionWithRules("MS_SpeakUpUntranslatedTest", "r_logentry->[INITIATOR_age]");
                def.logRulesInitiator.Rules[0] = new Rule_String("r_logentry", "Translated test line");
                string line = new PlayLogEntry_Interaction(def, lifter, adult, null).ToGameStringFromPOV(lifter);
                Check(line == "13", $"{def.defName} takes the forced-untranslated path with the adult age: {line}");
            }
        }

        private static void CheckAges(Pawn initiator, Pawn recipient, int initiatorAge, int recipientAge, bool active, bool trace = false)
        {
            string[] rules = { $"r_logentry->{AgeOutput}" };
            string expected = $"{initiatorAge} / {recipientAge} / {initiator.ageTracker.AgeChronologicalYears} / {recipient.ageTracker.AgeChronologicalYears}";
            if (active)
            {
                rules = new[]
                {
                    $"r_logentry->[ms_initiator_age_branch] / [ms_recipient_age_branch] / {AgeOutput}",
                    "ms_initiator_age_branch(INITIATOR_age<=11,priority=2)->young",
                    "ms_initiator_age_branch(INITIATOR_age>=13,priority=1)->adult",
                    "ms_initiator_age_branch->other",
                    "ms_recipient_age_branch(RECIPIENT_age<=11,priority=2)->young",
                    "ms_recipient_age_branch(RECIPIENT_age>=60,priority=2)->elder",
                    "ms_recipient_age_branch(RECIPIENT_age>=13,priority=1)->adult",
                    "ms_recipient_age_branch->other"
                };
                string initiatorBranch = initiatorAge <= 11 ? "Young" : initiatorAge >= 13 ? "Adult" : "Other";
                string recipientBranch = recipientAge <= 11 ? "young" : recipientAge >= 60 ? "elder" : recipientAge >= 13 ? "adult" : "other";
                expected = $"{initiatorBranch} / {recipientBranch} / {expected}";
            }
            var def = InteractionWithRules("MS_SpeakUpAgeTest", rules);
            foreach (Pawn pov in new[] { initiator, recipient })
            {
                string text = new PlayLogEntry_Interaction(def, initiator, recipient, null).ToGameStringFromPOV(pov, trace);
                Check(text == expected, $"{def.defName} {initiator.DevelopmentalStage}/{recipient.DevelopmentalStage}, POV={pov.def.defName}: {text} (expected {expected})");
            }
        }

        private static void CheckChildReply(Pawn lifter, Pawn child)
        {
            var thankful = DefDatabase<InteractionDef>.GetNamed("Child_ThankfulReply");
            var coward = DefDatabase<InteractionDef>.GetNamed("Child_Coward");
            var manager = AccessTools.TypeByName("SpeakUp.DialogManager");
            var scheduled = (IList)AccessTools.Field(manager, "Scheduled").GetValue(null);
            int before = scheduled.Count;
            string fallback = new PlayLogEntry_Interaction(thankful, lifter, child, null).ToGameStringFromPOV(lifter, forceLog: true);
            Check(fallback.Contains(" responded to ") && scheduled.Count == before, $"{thankful.defName} gives the mech an untagged fallback: {fallback}");

            var tagged = InteractionWithRules("MS_SpeakUpReplyTest", "r_logentry(tag=Child_ThankfulReply)->Test reply trigger.");
            new PlayLogEntry_Interaction(tagged, child, lifter, null).ToGameStringFromPOV(child);
            object reply = scheduled.Cast<object>().FirstOrDefault(statement =>
                (Pawn)AccessTools.Field(statement.GetType(), "Emitter").GetValue(statement) == lifter &&
                (Pawn)AccessTools.Field(statement.GetType(), "Reciever").GetValue(statement) == child &&
                (InteractionDef)AccessTools.Field(statement.GetType(), "IntDef").GetValue(statement) == thankful);
            Check(reply != null, "SpeakUp schedules the tagged reply and swaps the roles");
            if (reply != null)
            {
                LogEntry previous = Find.PlayLog.AllEntries.FirstOrDefault();
                AccessTools.Method(manager, "FireStatement").Invoke(null, new[] { reply });
                LogEntry entry = Find.PlayLog.AllEntries.FirstOrDefault();
                Check(entry != null && entry != previous && entry.Concerns(lifter) && entry.Concerns(child) &&
                    entry.ToGameStringFromPOV(lifter) == fallback && scheduled.Count == before,
                    "the scheduled reply reaches the play log with the same untagged fallback");
            }

            string childText = new PlayLogEntry_Interaction(thankful, child, lifter, null).ToGameStringFromPOV(child);
            Check(!childText.Contains(" responded to ") && !childText.StartsWith("ERR"), $"{thankful.defName} keeps the child's authored reply");
            string adultText = new PlayLogEntry_Interaction(coward, lifter, child, null).ToGameStringFromPOV(lifter);
            Check(!adultText.Contains(" responded to ") && !adultText.StartsWith("ERR"), $"{coward.defName} prefers the authored adult line");
        }

        private static InteractionDef InteractionWithRules(string defName, params string[] lines)
        {
            var pack = new RulePack();
            AccessTools.Field(typeof(RulePack), "rulesStrings").SetValue(pack, lines.ToList());
            pack.PostLoad();
            return new InteractionDef { defName = defName, logRulesInitiator = pack };
        }

        private static string MoodSnapshot(Pawn pawn)
        {
            var thoughts = new List<Thought>();
            pawn.needs.mood.thoughts.GetAllMoodThoughts(thoughts);
            return $"{pawn.ageTracker.AgeBiologicalTicks} biological ticks, {pawn.ageTracker.AgeChronologicalTicks} chronological ticks, {pawn.ageTracker.CurLifeStage.defName}: " +
                string.Join(", ", thoughts.Select(thought => $"{thought.def.defName}[{thought.CurStageIndex}]={thought.MoodOffset():R} ({thought.def.modContentPack?.PackageIdPlayerFacing})").OrderBy(value => value));
        }

        private static void Check(bool condition, string message)
        {
            MechSentienceAutoTest.Check(condition, "SpeakUp: " + message);
        }
    }
}
#endif
