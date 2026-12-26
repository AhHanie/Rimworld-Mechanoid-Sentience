#if DEBUG
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using static Mechanoid_Sentience.MechSentienceAutoTest;

namespace Mechanoid_Sentience
{
    internal static class OutlandGeneticsAutoTest
    {
        private const string PackageId = "neronix17.outland.genetics";
        private const string DarklightAffinity = "Outland_DarklightAffinity";
        private const string WorkerName = "OutlandGenes.ThoughtWorker_DarklightAffinity";

        internal static void Run(Pawn converted, Pawn generated)
        {
            ThoughtDef thought = GetActiveThought();
            if (thought == null)
            {
                return;
            }

            CheckSentient(converted, thought, "converted");
            Map map = converted.Map;
            if (generated != null)
            {
                GenSpawn.Spawn(generated, CellFinder.RandomClosewalkCellNear(converted.Position, map, 6), map);
                try
                {
                    CheckSentient(generated, thought, "directly generated");
                }
                finally
                {
                    generated.DeSpawn();
                }
            }
            CheckHuman(converted, thought);
        }

        internal static void VerifyAfterLoad(Pawn pawn)
        {
            ThoughtDef thought = GetActiveThought();
            if (thought != null)
            {
                CheckSentient(pawn, thought, "reloaded");
            }
        }

        private static ThoughtDef GetActiveThought()
        {
            if (!ModsConfig.IsActive(PackageId))
            {
                return null;
            }

            ThoughtDef thought = DefDatabase<ThoughtDef>.GetNamedSilentFail(DarklightAffinity);
            bool valid = thought?.workerClass?.FullName == WorkerName;
            Check(valid, "Outland Darklight Affinity def resolves to its worker");
            return valid ? thought : null;
        }

        private static void CheckSentient(Pawn pawn, ThoughtDef thought, string phase)
        {
            Check(pawn.Spawned && pawn.IsColonist && pawn.Awake() && !PawnUtility.IsBiologicallyOrArtificiallyBlind(pawn),
                "Outland " + phase + " sentient mech is a spawned, awake, sighted colonist");
            Check(pawn.genes == null && SentientMechNeeds.HasExactlyAllowedNeeds(pawn.needs),
                "Outland " + phase + " sentient mech is gene-free and has all four needs");
            Check(!ThoughtUtility.CanGetThought(pawn, thought), "Outland " + phase + " sentient mech fails thought eligibility");

            List<Thought> mood = new List<Thought>();
            ThoughtHandler handler = pawn.needs?.mood?.thoughts;
            if (handler == null)
            {
                return;
            }
            handler.situational.Notify_SituationalThoughtsDirty();
            handler.GetAllMoodThoughts(mood);
            Check(mood.All(entry => entry.def != thought), "Outland " + phase + " sentient mech has no Darklight Affinity mood thought");
            Check(mood.Any(entry => entry.def.defName == "Expectations"), "Outland " + phase + " sentient mech still evaluates expectations");
            Check(!thought.Worker.CurrentState(pawn).Active, "Outland " + phase + " sentient mech gets an inactive worker state");
        }

        private static void CheckHuman(Pawn converted, ThoughtDef thought)
        {
            GeneDef gene = DefDatabase<GeneDef>.GetNamedSilentFail(DarklightAffinity);
            Check(gene != null, "Outland Darklight Affinity gene is loaded");
            if (gene == null)
            {
                return;
            }

            Map map = converted.Map;
            GlowGrid glow = map.glowGrid;
            bool found = CellFinder.TryFindRandomCellNear(converted.Position, map, 20,
                c => c.Standable(map) && !c.Fogged(map) && glow.GroundGlowAt(c, ignoreSky: true) == 0f, out IntVec3 cell);
            Check(found, "Outland human control has a cell without artificial light");
            if (!found)
            {
                return;
            }

            Pawn human = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, forcedXenotype: XenotypeDefOf.Baseliner));
            RoofDef originalRoof = map.roofGrid.RoofAt(cell);
            map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
            GenSpawn.Spawn(human, cell, map);
            try
            {
                Check(human.IsColonist && human.Awake() && !PawnUtility.IsBiologicallyOrArtificiallyBlind(human),
                    "Outland human control is an awake, sighted colonist");
                Check(!human.genes.HasActiveGene(gene) && ThoughtUtility.CanGetThought(human, thought),
                    "Outland human control is eligible without the gene");

                int light = glow.RegisterCustomGlower(cell, 4f, new ColorInt(255, 255, 255, 0));
                try
                {
                    glow.GlowGridUpdate_First();
                    CheckHumanMood(human, thought, "ordinary light without the gene", false, 0.45f, 0.9f);
                    human.genes.AddGene(gene, xenogene: true);
                    Check(human.genes.HasActiveGene(gene), "Outland human control has the active gene");
                    CheckHumanMood(human, thought, "ordinary light", false, 0.45f, 0.9f, stage: 0, moodOffset: -3f);
                }
                finally
                {
                    glow.DeregisterCustomGlower(light);
                    glow.GlowGridUpdate_First();
                }

                CheckHumanMood(human, thought, "darkness", false, -1f, 0.45f);
                CheckOverlitHuman(human, thought, "very bright light", new ColorInt(255, 255, 255, 0), false, stage: 1, moodOffset: -6f);
                CheckOverlitHuman(human, thought, "darklight", new ColorInt(78, 226, 229, 0), true);
            }
            finally
            {
                human.DeSpawn();
                map.roofGrid.SetRoof(cell, originalRoof);
                Find.WorldPawns.PassToWorld(human, RimWorld.Planet.PawnDiscardDecideMode.Discard);
            }
        }

        private static void CheckOverlitHuman(Pawn human, ThoughtDef thought, string lighting, ColorInt color, bool darklight,
            int stage = -1, float moodOffset = 0f)
        {
            GlowGrid glow = human.Map.glowGrid;
            int light = glow.RegisterCustomGlower(human.Position, 4f, color, overlightRadius: 2f);
            try
            {
                glow.GlowGridUpdate_First();
                CheckHumanMood(human, thought, lighting, darklight, 0.9f, 1f, stage, moodOffset);
            }
            finally
            {
                glow.DeregisterCustomGlower(light);
                glow.GlowGridUpdate_First();
            }
        }

        private static void CheckHumanMood(Pawn human, ThoughtDef thought, string lighting, bool darklight, float minGlow,
            float maxGlow, int stage = -1, float moodOffset = 0f)
        {
            GlowGrid glow = human.Map.glowGrid;
            float groundGlow = glow.GroundGlowAt(human.Position);
            bool isDarklight = DarklightUtility.IsDarklight(glow.VisualGlowAt(human.Position));
            Check(groundGlow > minGlow && groundGlow <= maxGlow && isDarklight == darklight,
                "Outland human control lighting for " + lighting + " (ground glow=" + groundGlow + ", darklight=" + isDarklight + ")");

            ThoughtState state = thought.Worker.CurrentState(human);
            var mood = new List<Thought>();
            ThoughtHandler handler = human.needs.mood.thoughts;
            handler.situational.Notify_SituationalThoughtsDirty();
            handler.GetAllMoodThoughts(mood);
            Thought active = mood.FirstOrDefault(entry => entry.def == thought);
            if (stage < 0)
            {
                Check(!state.Active && active == null, "Outland human control has no Darklight Affinity mood thought in " + lighting);
            }
            else
            {
                Check(state.Active && state.StageIndex == stage && active?.MoodOffset() == moodOffset,
                    "Outland human control in " + lighting + " gets stage " + stage + " (" + moodOffset + " mood)");
            }
        }
    }
}
#endif
