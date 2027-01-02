#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using static Mechanoid_Sentience.MechSentienceAutoTest;

namespace Mechanoid_Sentience
{
    internal static class TranshumanistAutoTest
    {
        private const string MoodDefName = "MS_ImAMechanoid";
        private const string OpinionDefName = "MS_AwakenedMechanoidAppreciation";
        private static int mechId;
        private static int colonistId;

        internal static void Run(Map map)
        {
            Pawn mech = PawnGenerator.GeneratePawn(PawnKindDef.Named("Mech_Lifter"), Faction.OfPlayer);
            GenSpawn.Spawn(mech, CellFinder.RandomClosewalkCellNear(map.Center, map, 6), map);
            bool converted = SentientMechConverter.TryConvert(mech, showMessages: false);
            Check(converted, "Transhumanist fixture awakens a lifter");
            if (!converted)
            {
                return;
            }

            Ideo controlIdeo = null;
            if (ModsConfig.IdeologyActive)
            {
                controlIdeo = IdeoGenerator.GenerateIdeo(new IdeoGenerationParms(Faction.OfPlayer.def,
                    disallowedMemes: new List<MemeDef> { MS_MemeDefOf.Transhumanist }));
                Find.IdeoManager.Add(controlIdeo);
            }
            Pawn colonist = MakeColonist(controlIdeo);
            GenSpawn.Spawn(colonist, CellFinder.RandomClosewalkCellNear(mech.Position, mech.Map, 3), mech.Map);
            mechId = mech.thingIDNumber;
            colonistId = colonist.thingIDNumber;

            TraitDef bodyModder = TraitDefOf.Transhumanist;
            Trait purist = mech.story.traits.GetTrait(TraitDefOf.BodyPurist);
            if (purist != null)
            {
                mech.story.traits.RemoveTrait(purist, unsuppressConflicts: true);
            }
            if (!mech.story.traits.HasTrait(bodyModder))
            {
                mech.story.traits.GainTrait(new Trait(bodyModder));
            }

            ThoughtDef happy = ThoughtDef.Named("ProsthophileHappy");
            ThoughtDef frustrated = ThoughtDef.Named("ProsthophileNoProsthetic");
            ThoughtState state = happy.Worker.CurrentState(mech);
            Check(state.Active && state.StageIndex == happy.stages.Count - 1 && !frustrated.Worker.CurrentState(mech).Active,
                "Body Modder mech gets the highest vanilla stage and loses frustration");
            Check(HasMood(mech, happy, 13), "Body Modder mech shows +13 machine body is complete in mood");
            Trait mechTrait = mech.story.traits.GetTrait(bodyModder);
            mech.story.traits.RemoveTrait(mechTrait);
            Check(!MoodThoughts(mech).Any(t => t.def == happy || t.def == frustrated),
                "Removing Body Modder removes both trait thoughts from the mech's mood");
            mech.story.traits.GainTrait(mechTrait);

            ThoughtDef appreciation = ThoughtDef.Named(OpinionDefName);
            int baselineOpinion = colonist.relations.OpinionOf(mech);
            Check(!appreciation.Worker.CurrentSocialState(colonist, mech).Active
                && !SocialThoughts(colonist, mech).Any(t => ((Thought)t).def == appreciation),
                "Colonist without Body Modder or the meme gets no awakened mechanoid appreciation");
            Trait colonistTrait = new Trait(bodyModder);
            colonist.story.traits.GainTrait(colonistTrait);
            Check(frustrated.Worker.CurrentState(colonist).Active && !happy.Worker.CurrentState(colonist).Active,
                "Organic Body Modder without artificial parts still feels frustrated");
            Check(Appreciates(colonist, mech) && colonist.relations.OpinionOf(mech) == baselineOpinion + 10,
                "Body Modder adds exactly +10 to the colonist's opinion of the awakened mech");

            if (!ModsConfig.IdeologyActive)
            {
                Check(DefDatabase<ThoughtDef>.GetNamedSilentFail(MoodDefName) == null,
                    "The meme mood def is absent with Ideology disabled");
                return;
            }

            colonist.story.traits.RemoveTrait(colonistTrait);
            CheckIdeology(mech, colonist);
            CheckSupercharger(mech, colonist);
        }

        internal static void AfterReload(Map map)
        {
            Pawn mech = map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.thingIDNumber == mechId);
            Pawn colonist = map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.thingIDNumber == colonistId);
            Check(mech != null && colonist != null, "Transhumanist fixtures survived save and load");
            if (mech == null || colonist == null)
            {
                return;
            }

            Check(HasMood(mech, ThoughtDef.Named("ProsthophileHappy"), 13) && Appreciates(colonist, mech),
                "Body Modder mood and awakened mechanoid appreciation recalculate after reload");
            if (ModsConfig.IdeologyActive)
            {
                Check(HasMood(mech, ThoughtDef.Named(MoodDefName), 3)
                    && !ThoughtDef.Named("NeedNeuralSupercharge").Worker.CurrentState(mech).Active,
                    "Meme mood and neural supercharge exemption recalculate after reload");
            }
        }

        private static void CheckIdeology(Pawn mech, Pawn colonist)
        {
            MemeDef meme = MS_MemeDefOf.Transhumanist;
            Ideo ideo = IdeoGenerator.GenerateIdeo(new IdeoGenerationParms(Faction.OfPlayer.def, forcedMemes: new List<MemeDef> { meme }));
            Find.IdeoManager.Add(ideo);
            Check(ideo.HasMeme(meme), "Generated ideoligion has the Transhumanist meme");

            PreceptDef approved = DefDatabase<PreceptDef>.GetNamed("BodyMod_Approved");
            Precept bodyMod = ideo.GetPrecept(approved);
            if (bodyMod != null)
            {
                ideo.RemovePrecept(bodyMod, replacing: true);
            }
            mech.ideo.SetIdeo(ideo);
            colonist.ideo.SetIdeo(ideo);
            ThoughtDef mood = ThoughtDef.Named(MoodDefName);
            Check(HasMood(mech, mood, 3) && HasMood(mech, ThoughtDef.Named("ProsthophileHappy"), 13),
                "Transhumanist meme grants +3 mood independently of Body Mod Approved and stacks with Body Modder");
            Check(!mood.Worker.CurrentState(colonist).Active, "Organic follower of the meme gets no mechanoid mood buff");

            ideo.memes.Remove(meme);
            int baselineOpinion = colonist.relations.OpinionOf(mech);
            Check(!mood.Worker.CurrentState(mech).Active && !Appreciates(colonist, mech),
                "The meme mood and opinion thoughts are absent without the meme");
            ideo.memes.Add(meme);
            Check(Appreciates(colonist, mech) && colonist.relations.OpinionOf(mech) == baselineOpinion + 10,
                "Transhumanist meme alone adds exactly +10 to the colonist's opinion of the awakened mech");

            colonist.story.traits.GainTrait(new Trait(TraitDefOf.Transhumanist));
            Check(Appreciates(colonist, mech) && colonist.relations.OpinionOf(mech) == baselineOpinion + 10,
                "Transhumanist meme and Body Modder together grant one opinion bonus");
            colonist.story.traits.RemoveTrait(colonist.story.traits.GetTrait(TraitDefOf.Transhumanist));

            ideo.AddPrecept(PreceptMaker.MakePrecept(approved), init: true);
            PreceptDef preferred = PreceptDefOf.NeuralSupercharge_Preferred;
            if (!ideo.HasPrecept(preferred))
            {
                ideo.AddPrecept(PreceptMaker.MakePrecept(preferred), init: true);
            }
            Find.ResearchManager.FinishProject(ResearchProjectDefOf.MicroelectronicsBasics, doCompletionLetter: false);
            mech.health.lastReceivedNeuralSuperchargeTick = -1;
            colonist.health.lastReceivedNeuralSuperchargeTick = -1;

            WealthWatcher wealth = mech.Map.wealthWatcher;
            _ = wealth.WealthTotal;
            ref float wealthItems = ref AccessTools.FieldRefAccess<WealthWatcher, float>(wealth, "wealthItems");
            float originalWealthItems = wealthItems;
            try
            {
                wealthItems += ExpectationDefOf.Low.maxMapWealth;
                Check(ExpectationsUtility.CurrentExpectationFor(mech.Map).order >= ExpectationDefOf.Moderate.order,
                    "Precept checks run at Moderate expectations or higher");
                ThoughtDef charge = ThoughtDef.Named("NeedNeuralSupercharge");
                Check(charge.Worker.CurrentState(colonist).Active && !charge.Worker.CurrentState(mech).Active,
                    "Neural supercharge mood penalty still applies to the colonist and exempts the mech");
                ThoughtDef penalty = ThoughtDef.Named("HasNoProsthetic_Disapproved_Social");
                Pawn otherColonist = MakeColonist();
                Check(penalty.Worker.CurrentSocialState(colonist, otherColonist).Active
                    && !penalty.Worker.CurrentSocialState(colonist, mech).Active,
                    "Body Mod Approved penalizes a prosthetic-free human and exempts the awakened mech");
                Find.WorldPawns.PassToWorld(otherColonist, RimWorld.Planet.PawnDiscardDecideMode.Discard);
            }
            finally
            {
                wealthItems = originalWealthItems;
            }
        }

        private static void CheckSupercharger(Pawn mech, Pawn colonist)
        {
            ThinkTreeDef tree = DefDatabase<ThinkTreeDef>.GetNamed("MS_SentientMech");
            Check(!tree.thinkRoot.ThisAndChildrenRecursive.OfType<JobGiver_GetNeuralSupercharge>().Any(IsOutsideLordDuty),
                "Sentient mech think tree has no dedicated neural supercharger job giver");

            Thing charger = GenSpawn.Spawn(ThingDefOf.NeuralSupercharger,
                CellFinder.RandomClosewalkCellNear(mech.Position, mech.Map, 4), mech.Map);
            CompNeuralSupercharger comp = charger.TryGetComp<CompNeuralSupercharger>();
            AccessTools.FieldRefAccess<CompRechargeable, int>(comp, "ticksUntilCharged") = 0;
            foreach (CompNeuralSupercharger.AutoUseMode mode in Enum.GetValues<CompNeuralSupercharger.AutoUseMode>())
            {
                comp.autoUseMode = mode;
                Check(!comp.CanAutoUse(mech) && comp.CanAutoUse(colonist) == (mode != CompNeuralSupercharger.AutoUseMode.NoAutoUse),
                    "Supercharger auto-use protects mechs and keeps colonist behavior in mode " + mode);
            }
            Check(comp.Charged && !comp.CompFloatMenuOptions(mech).Any()
                && comp.CompFloatMenuOptions(colonist).Any(option => !option.Disabled),
                "Charged supercharger offers a manual job to the colonist and none to the mech");
            var jobGiver = new JobGiver_GetNeuralSupercharge();
            Check(jobGiver.GetPriority(colonist) > 0f && jobGiver.GetPriority(mech) == 0f
                && !jobGiver.TryIssueJobPackage(mech, default).IsValid,
                "The shared vanilla job giver can find a charger for the colonist and skips the mech");
            Check(mech.CanReserve(charger), "Mech can reserve the charger for the direct job check");
            mech.jobs.StartJob(JobMaker.MakeJob(JobDefOf.GetNeuralSupercharge, charger), JobCondition.InterruptForced);
            Check(mech.CurJobDef != JobDefOf.GetNeuralSupercharge && comp.Charged,
                "A supercharger job started directly for a sentient mech ends without consuming the charge");
            charger.Destroy();
        }

        private static bool IsOutsideLordDuty(ThinkNode node)
        {
            for (ThinkNode parent = node.parent; parent != null; parent = parent.parent)
            {
                if (parent is ThinkNode_Duty)
                {
                    return false;
                }
            }
            return true;
        }

        private static Pawn MakeColonist(Ideo ideo = null)
        {
            return PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, fixedIdeo: ideo, forbidAnyTitle: true,
                forceBaselinerChance: 1f, fixedBiologicalAge: 25f, fixedChronologicalAge: 25f,
                prohibitedTraits: new[] { TraitDefOf.Transhumanist, TraitDefOf.BodyPurist },
                validatorPostGear: p => GeneUtility.AddedAndImplantedPartsWithXenogenesCount(p) == 0));
        }

        private static bool HasMood(Pawn pawn, ThoughtDef def, float offset)
        {
            return MoodThoughts(pawn).Any(t => t.def == def && t.MoodOffset() == offset);
        }

        private static List<Thought> MoodThoughts(Pawn pawn)
        {
            ThoughtHandler handler = pawn.needs.mood.thoughts;
            handler.situational.Notify_SituationalThoughtsDirty();
            var thoughts = new List<Thought>();
            handler.GetAllMoodThoughts(thoughts);
            return thoughts;
        }

        private static bool Appreciates(Pawn pawn, Pawn mech)
        {
            return SocialThoughts(pawn, mech).SingleOrDefault(t => ((Thought)t).def.defName == OpinionDefName)?.OpinionOffset() == 10f;
        }

        private static List<ISocialThought> SocialThoughts(Pawn pawn, Pawn other)
        {
            ThoughtHandler handler = pawn.needs.mood.thoughts;
            handler.situational.Notify_SituationalThoughtsDirty();
            var thoughts = new List<ISocialThought>();
            handler.GetSocialThoughts(other, thoughts);
            return thoughts;
        }
    }
}
#endif
