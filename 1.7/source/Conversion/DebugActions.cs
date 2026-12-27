using System.Linq;
using LudeonTK;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    public static class DebugActions
    {
        [DebugAction("Pawns", "Make mechanoid sentient", requiresBiotech: true, actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void MakeMechanoidSentient(Pawn pawn)
        {
            SentientMechConverter.TryConvert(pawn);
        }

        [DebugAction("Pawns", "Re-roll sentient mech skills", requiresBiotech: true, actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void RerollSentientMechSkills(Pawn pawn)
        {
            if (!SentientMechRegistry.IsSentient(pawn))
            {
                Messages.Message(pawn.LabelShort + " is not a sentient mechanoid.", MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            if (!SentientMechGenerator.TryRegenerateSkills(pawn))
            {
                Messages.Message("MS.Legacy.CannotReroll".Translate(), pawn, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            Messages.Message(pawn.LabelShort + " skills rerolled.", pawn, MessageTypeDefOf.NeutralEvent, historical: false);
        }

        [DebugAction("Pawns", "Seed test high subcore", requiresBiotech: true, actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void SeedHighSubcore(Pawn pawn)
        {
            if (!LegacyGame.Active || !pawn.RaceProps.IsMechanoid || SentientMechRegistry.IsSentient(pawn))
            {
                return;
            }
            Faction faction = pawn.Map.mapPawns.AllPawnsSpawned
                .Where(witness => !witness.Downed && witness.Faction?.HostileTo(Faction.OfPlayer) == true && !witness.Faction.defeated)
                .OrderBy(witness => witness.Position.DistanceToSquared(pawn.Position))
                .Select(witness => witness.Faction).FirstOrDefault()
                ?? Find.FactionManager.AllFactions.FirstOrDefault(candidate => !candidate.defeated && candidate.HostileTo(Faction.OfPlayer));
            SubcoreRecords.Set(pawn, new InstalledSubcore { Tier = SubcoreTier.High, Identity = SubcoreIdentity.CreateTestIdentity(faction) });
            Messages.Message("MS.Legacy.DebugSeeded".Translate(pawn.LabelShort), pawn, MessageTypeDefOf.NeutralEvent, historical: false);
        }

        [DebugAction("Pawns", "Trigger donor-faction encounter", requiresBiotech: true, actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void TriggerDonorEncounter(Pawn pawn)
        {
            if (pawn.Map?.GetComponent<SubcoreEncounters>()?.TriggerDebugEncounter(pawn) != true)
            {
                Messages.Message("MS.Legacy.DebugNoEncounter".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            }
        }

        [DebugAction("Pawns", "Make mechanoid sentient (force rollback)", requiresBiotech: true, actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap, hideInSubMenu = true)]
        private static void MakeMechanoidSentientForceRollback(Pawn pawn)
        {
            SentientMechConverter.ForceFailureForTesting = true;
            try
            {
                SentientMechConverter.TryConvert(pawn);
            }
            finally
            {
                SentientMechConverter.ForceFailureForTesting = false;
            }
        }
    }
}
