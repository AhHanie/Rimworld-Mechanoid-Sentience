using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.Sound;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(Building_MechGestator), nameof(Building_MechGestator.Notify_FormingCompleted))]
    internal static class Building_MechGestator_SentientResurrection
    {
        private static bool Prefix(Building_MechGestator __instance)
        {
            if (__instance.ActiveMechBill is not Bill_ResurrectSentientMech bill)
            {
                return true;
            }

            ThingOwner contents = __instance.innerContainer;
            if (HasRevivedPawn(__instance, bill))
            {
                return false;
            }

            Corpse corpse = __instance.ResurrectingMechCorpse;
            Pawn pawn = corpse?.InnerPawn;
            bool heldSafely = false;
            if (!contents.Any(thing => thing is Pawn || (thing is Corpse && thing != corpse)))
            {
                try
                {
                    heldSafely = bill.CreateProducts() is Pawn revived && contents.TryAdd(revived);
                }
                catch (Exception exception)
                {
                    Log.Error($"[Mechanoid Sentience] Error reviving {pawn.ToStringSafe()}: {exception}");
                }
            }
            if (!heldSafely)
            {
                if (pawn is { Dead: false, Destroyed: false } && !contents.Contains(pawn))
                {
                    Building_MechGestator_SentientEjection.ReleasePawn(__instance, pawn);
                }
                AbortAttempt(__instance);
                return false;
            }

            for (int i = contents.Count - 1; i >= 0; i--)
            {
                if (contents[i] != pawn)
                {
                    contents[i].Destroy();
                }
            }
            Messages.Message("MS_SentientResurrectionComplete".Translate(pawn.LabelShortCap), __instance, MessageTypeDefOf.PositiveEvent);
            __instance.WasteProducer.ProduceWaste((int)pawn.GetStatValue(StatDefOf.WastepacksPerRecharge));
            SoundDefOf.MechGestatorBill_Completed.PlayOneShot(__instance);
            return false;
        }

        internal static void AbortAttempt(Building_MechGestator gestator)
        {
            gestator.EjectContents();
            if (gestator.innerContainer.Count > 0 && gestator.Map is Map map)
            {
                IntVec3 cell = map.AllCells.FirstOrDefault(c => c.Standable(map), IntVec3.Invalid);
                if (cell.IsValid)
                {
                    gestator.innerContainer.TryDropAll(cell, map, ThingPlaceMode.Near);
                }
            }
            Messages.Message("MS_SentientResurrectionFailed".Translate(), gestator, MessageTypeDefOf.NegativeEvent);
        }

        internal static bool HasRevivedPawn(Building_MechGestator gestator, Bill_ResurrectSentientMech bill)
        {
            return gestator.GestatingMech is { Dead: false, Destroyed: false } pawn && bill.MatchesPawn(pawn)
                && gestator.innerContainer.All(thing => thing == pawn || thing.def == ThingDefOf.Wastepack);
        }
    }

    [HarmonyPatch(typeof(Building_MechGestator), nameof(Building_MechGestator.EjectContents))]
    internal static class Building_MechGestator_SentientEjection
    {
        private static void Prefix(Building_MechGestator __instance)
        {
            ThingOwner contents = __instance.innerContainer;
            for (int i = contents.Count - 1; i >= 0; i--)
            {
                if (contents[i] is Pawn { Dead: false } pawn && SentientMechRegistry.IsSentient(pawn))
                {
                    ReleasePawn(__instance, pawn);
                }
            }
        }

        internal static void ReleasePawn(Building_MechGestator gestator, Pawn pawn)
        {
            if (pawn.Spawned)
            {
                return;
            }
            Map map = gestator.MapHeld;
            if (map != null)
            {
                IntVec3 cell = gestator.Spawned ? gestator.InteractionCell : gestator.PositionHeld;
                if (GenPlace.TryPlaceThing(pawn, cell, map, ThingPlaceMode.Near, extraValidator: c => c.Standable(map)))
                {
                    return;
                }
                cell = map.AllCells.FirstOrDefault(c => c.Standable(map), IntVec3.Invalid);
                if (cell.IsValid && GenSpawn.Spawn(pawn, cell, map) != null)
                {
                    return;
                }
            }
            pawn.holdingOwner?.Remove(pawn);
            if (!pawn.IsWorldPawn())
            {
                Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
            }
        }
    }

    [HarmonyPatch(typeof(Building_MechGestator), "Tick")]
    internal static class Building_MechGestator_SentientResurrectionTick
    {
        private static void Prefix(Building_MechGestator __instance)
        {
            if (__instance.ActiveMechBill is not Bill_ResurrectSentientMech { ValidateContentsOnTick: true } bill)
            {
                return;
            }

            bill.ValidateContentsOnTick = false;
            ThingOwner contents = __instance.innerContainer;
            bool valid = bill.State switch
            {
                FormingState.Gathering => !contents.Any(t => t is Pawn || (t is Corpse corpse && !bill.AcceptsCorpse(corpse))),
                FormingState.Formed => bill.BoundPawn != null
                    && Building_MechGestator_SentientResurrection.HasRevivedPawn(__instance, bill),
                _ => bill.BoundPawn != null && bill.AcceptsCorpse(__instance.ResurrectingMechCorpse)
                    && !contents.Any(t => t is Pawn)
            };
            if (!valid)
            {
                Building_MechGestator_SentientResurrection.AbortAttempt(__instance);
            }
        }

        private static void Postfix(Building_MechGestator __instance)
        {
            if (__instance.ActiveMechBill is Bill_ResurrectSentientMech { State: FormingState.Gathering, BoundPawn: null }
                && __instance.innerContainer.Count == 0)
            {
                __instance.ActiveBill = null;
            }
        }
    }
}
