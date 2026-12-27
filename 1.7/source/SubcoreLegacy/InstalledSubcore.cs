using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    public enum SubcoreTier { Unknown, Basic, Standard, High }

    public enum SentientIdentityOrigin { Unknown, Generic, Chassis, Donor }

    public sealed class InstalledSubcore : IExposable
    {
        public SubcoreTier Tier;
        public SubcoreIdentity Identity;
        public string FadedDonor;
        public SentientIdentityOrigin Origin;
        public bool Defected;
        public int LastContactTick = -1;
        public int NextAttemptTick = -1;

        public void ReleaseFadedIdentity()
        {
            if (Identity != null && Identity.Project(LegacyGame.Decay) == null)
            {
                FadedDonor = Identity.Donor;
                Identity = null;
            }
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Tier, "tier");
            Scribe_Deep.Look(ref Identity, "identity");
            Scribe_Values.Look(ref FadedDonor, "fadedDonor");
            Scribe_Values.Look(ref Origin, "origin");
            Scribe_Values.Look(ref Defected, "defected");
            Scribe_Values.Look(ref LastContactTick, "lastContactTick", -1);
            Scribe_Values.Look(ref NextAttemptTick, "nextAttemptTick", -1);
        }
    }

    internal static class SubcoreRecords
    {
        private static readonly ConditionalWeakTable<Pawn, InstalledSubcore> records = new ConditionalWeakTable<Pawn, InstalledSubcore>();
        private static Dictionary<ThingDef, SubcoreTier> naturalTiers;

        public static InstalledSubcore Get(Pawn pawn) => records.TryGetValue(pawn, out var record) ? record : null;
        public static void Set(Pawn pawn, InstalledSubcore record)
        {
            records.Remove(pawn);
            if (record != null)
            {
                records.Add(pawn, record);
            }
        }

        public static SubcoreTier TierOf(ThingDef def)
        {
            return def?.defName switch
            {
                "SubcoreBasic" => SubcoreTier.Basic,
                "SubcoreRegular" => SubcoreTier.Standard,
                "SubcoreHigh" => SubcoreTier.High,
                _ => SubcoreTier.Unknown
            };
        }

        public static SubcoreTier InstalledTier(Pawn pawn)
        {
            return Get(pawn)?.Tier ?? NaturalTier(pawn.def);
        }

        private static SubcoreTier NaturalTier(ThingDef race)
        {
            race = SentientMechRegistry.OriginalRaceOf(race) ?? race;
            SubcoreTier? declared = race.GetModExtension<SubcoreChassisExtension>()?.naturalTier;
            if (declared.HasValue)
            {
                return declared.Value;
            }
            naturalTiers ??= DefDatabase<RecipeDef>.AllDefsListForReading
                .Where(recipe => recipe.gestationCycles > 0 && recipe.ProducedThingDef?.race?.IsMechanoid == true)
                .GroupBy(recipe => recipe.ProducedThingDef)
                .ToDictionary(group => group.Key, group =>
                {
                    var tiers = group.Select(RecipeTier).Distinct().ToList();
                    return tiers.Count == 1 ? tiers[0] : SubcoreTier.Unknown;
                });
            return naturalTiers.GetValueOrDefault(race);
        }

        private static SubcoreTier RecipeTier(RecipeDef recipe)
        {
            SubcoreTier tier = SubcoreTier.Unknown;
            foreach (IngredientCount slot in recipe.ingredients)
            {
                var allowed = slot.filter.AllowedThingDefs.ToList();
                if (!allowed.Any(def => TierOf(def) != SubcoreTier.Unknown))
                {
                    continue;
                }
                if (tier != SubcoreTier.Unknown || allowed.Count != 1 || slot.GetBaseCount() != 1f)
                {
                    return SubcoreTier.Unknown;
                }
                tier = TierOf(allowed[0]);
            }
            return tier;
        }

        public static void RecordGestation(Pawn pawn, Bill_ProductionMech bill)
        {
            var held = bill.Gestator.GetDirectlyHeldThings().Where(item => TierOf(item.def) != SubcoreTier.Unknown).ToList();
            int coreSlots = bill.recipe.ingredients.Count(slot =>
                slot.filter.AllowedThingDefs.Any(def => TierOf(def) != SubcoreTier.Unknown));
            if (held.Count != 1 || held[0].stackCount != 1 || coreSlots > 1)
            {
                Logger.Message("Gestation of " + pawn + " has no unambiguous core among the held ingredients (" + bill.recipe.defName + ").");
                Set(pawn, new InstalledSubcore());
                return;
            }
            Set(pawn, FromItem(held[0]));
        }

        public static InstalledSubcore FromItem(Thing item)
        {
            var comp = item.TryGetComp<CompSubcoreIdentity>();
            var record = new InstalledSubcore { Tier = TierOf(item.def), Identity = comp?.Identity, FadedDonor = comp?.FadedDonor };
            record.ReleaseFadedIdentity();
            return record;
        }

        public static string Inspect(SubcoreTier tier, SubcoreIdentity identity, string fadedDonor, bool installed = true)
        {
            string status;
            if (identity?.Project(LegacyGame.Decay) != null)
            {
                double remaining = identity.Remaining(LegacyGame.Decay);
                string condition = (remaining >= 1d ? "MS.Legacy.Intact"
                    : remaining >= 0.5d ? "MS.Legacy.Fading" : "MS.Legacy.Trace").Translate();
                status = "MS.Legacy.DonorStatus".Translate(identity.Donor, condition);
                if (identity.HostileAtCapture && identity.Faction?.HostileTo(Faction.OfPlayer) == true)
                {
                    status += " " + "MS.Legacy.Hostile".Translate(identity.Faction.Name);
                }
            }
            else if (identity != null || fadedDonor != null)
            {
                status = "MS.Legacy.Faded".Translate(identity?.Donor ?? fadedDonor);
            }
            else
            {
                status = "MS.Legacy.Ownerless".Translate();
            }
            return (installed ? "MS.Legacy.CoreStatus" : "MS.Legacy.ItemStatus").Translate(("MS.Legacy.Tier." + tier).Translate(), status);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExposeData))]
    internal static class Pawn_ExposeData_Subcore
    {
        public static void Postfix(Pawn __instance)
        {
            var record = SubcoreRecords.Get(__instance);
            if (record != null || __instance.RaceProps.IsMechanoid || SentientMechRegistry.IsSentient(__instance))
            {
                Scribe_Deep.Look(ref record, "MS_InstalledSubcore");
                if (Scribe.mode == LoadSaveMode.LoadingVars)
                {
                    SubcoreRecords.Set(__instance, record);
                }
                else if (Scribe.mode == LoadSaveMode.PostLoadInit)
                {
                    record?.ReleaseFadedIdentity();
                }
            }
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetInspectString))]
    internal static class Pawn_GetInspectString_Subcore
    {
        public static void Postfix(Pawn __instance, ref string __result)
        {
            if (LegacyGame.Active && __instance.RaceProps.IsMechanoid && !SentientMechRegistry.IsSentient(__instance))
            {
                var record = SubcoreRecords.Get(__instance);
                string line = SubcoreRecords.Inspect(SubcoreRecords.InstalledTier(__instance), record?.Identity, record?.FadedDonor);
                __result = __result.NullOrEmpty() ? line : __result + "\n" + line;
            }
        }
    }

    [HarmonyPatch(typeof(Bill_ProductionMech), nameof(Bill_ProductionMech.CreateProducts))]
    internal static class Bill_ProductionMech_CreateProducts_Subcore
    {
        public static void Postfix(Bill_ProductionMech __instance, Thing __result)
        {
            if (__result is Pawn pawn)
            {
                SubcoreRecords.RecordGestation(pawn, __instance);
            }
        }
    }

    [HarmonyPatch(typeof(Building_SubcoreScanner), "Tick")]
    internal static class Building_SubcoreScanner_Tick_Subcore
    {
        [HarmonyPrefix]
        [HarmonyInfix(typeof(Building_SubcoreScanner), nameof(Building_SubcoreScanner.EjectContents))]
        public static void Capture(Building_SubcoreScanner __instance, [HarmonyOuter] ref SubcoreIdentity __var_identity)
        {
            if (LegacyGame.Active && __instance.DestroyOccupantBrain && __instance.Occupant is Pawn { Dead: false } donor
                && SubcoreRecords.TierOf(__instance.def.building.subcoreScannerOutputDef) == SubcoreTier.High)
            {
                __var_identity = SubcoreIdentity.Capture(donor);
            }
        }

        [HarmonyPostfix]
        [HarmonyInfix(typeof(ThingMaker), nameof(ThingMaker.MakeThing), typeof(ThingDef), typeof(ThingDef))]
        public static void Attach(Thing __result, [HarmonyOuter] SubcoreIdentity __var_identity)
        {
            if (__var_identity != null && SubcoreRecords.TierOf(__result.def) == SubcoreTier.High
                && __result.TryGetComp<CompSubcoreIdentity>() is CompSubcoreIdentity comp)
            {
                comp.Identity = __var_identity;
            }
        }
    }
}
