using System.Linq;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Mechanoid_Sentience
{
    public sealed class Bill_ResurrectSentientMech : Bill_Mech
    {
        private static readonly AccessTools.FieldRef<Pawn_WorkSettings, DefMap<WorkTypeDef, int>> Priorities =
            AccessTools.FieldRefAccess<Pawn_WorkSettings, DefMap<WorkTypeDef, int>>("priorities");

        public Bill_ResurrectSentientMech()
        {
        }

        public Bill_ResurrectSentientMech(RecipeDef recipe, Precept_ThingStyle precept) : base(recipe, precept)
        {
        }

        public override float BandwidthCost => 0f;

        internal bool ValidateContentsOnTick { get; set; }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ValidateContentsOnTick = true;
            }
        }

        public override bool PawnAllowedToStartAnew(Pawn p)
        {
            if (p == null || p.Dead || !MechanitorUtility.IsMechanitor(p))
            {
                JobFailReason.Is("NotAMechanitor".Translate());
                return false;
            }
            return base.PawnAllowedToStartAnew(p);
        }

        public override bool IsFixedOrAllowedIngredient(Thing thing)
        {
            return (thing is not Corpse corpse || AcceptsCorpse(corpse)) && base.IsFixedOrAllowedIngredient(thing);
        }

        internal bool AcceptsCorpse(Corpse corpse)
        {
            return corpse is { Destroyed: false, InnerPawn: { Dead: true, Discarded: false } pawn }
                && pawn.Corpse == corpse && corpse.def == pawn.RaceProps.corpseDef && MatchesPawn(pawn)
                && recipe.fixedIngredientFilter.Allows(corpse.def);
        }

        internal bool MatchesPawn(Pawn pawn)
        {
            return SentientMechRegistry.IsSentient(pawn) && pawn.Faction == Faction.OfPlayer
                && pawn.RaceProps.mechWeightClass == recipe.GetModExtension<SentientMechResurrectionExtension>().weightClass;
        }

        public override Thing CreateProducts()
        {
            Corpse corpse = Gestator.ResurrectingMechCorpse;
            if (!AcceptsCorpse(corpse))
            {
                return null;
            }

            Pawn pawn = corpse.InnerPawn;
            var savedPriorities = pawn.workSettings?.Initialized == true ? Priorities(pawn.workSettings).ToArray() : null;
            if (!ResurrectionUtility.TryResurrect(pawn, new ResurrectionParams { dontSpawn = true }) || pawn.Dead)
            {
                return null;
            }

            if (pawn.IsWorldPawn())
            {
                Find.WorldPawns.RemovePawn(pawn);
            }
            if (savedPriorities != null)
            {
                foreach (var entry in savedPriorities)
                {
                    if (!pawn.WorkTypeIsDisabled(entry.Key))
                    {
                        pawn.workSettings.SetPriority(entry.Key, entry.Value);
                    }
                }
            }
            if (pawn.needs.energy is { } energy)
            {
                energy.CurLevel = energy.MaxLevel * 0.5f;
            }
            return pawn;
        }

        public override void AppendInspectionData(StringBuilder sb)
        {
            if (State == FormingState.Gathering)
            {
                AppendCurrentIngredientCount(sb);
            }
            else if (State == FormingState.Formed && Gestator.GestatingMech is { Dead: false } pawn)
            {
                sb.AppendLine("MS_SentientResurrectionAwaitingRelease".Translate(pawn.LabelShortCap));
            }
            else if (Gestator.ResurrectingMechCorpse?.InnerPawn is Pawn deceased)
            {
                sb.AppendLine("MS_SentientResurrectionForming".Translate(deceased.LabelShortCap));
            }
            base.AppendInspectionData(sb);
        }
    }
}
