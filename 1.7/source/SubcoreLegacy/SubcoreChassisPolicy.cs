using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Mechanoid_Sentience
{
    public enum SubcoreChassisRole { Automatic, Combat, Utility }

    public enum SubcoreWeaponHandling { Automatic, IntegratedOnly, Handheld }

    public sealed class SubcoreChassisExtension : DefModExtension
    {
        public SubcoreChassisRole role;
        public SubcoreTier? naturalTier;
        public SubcoreWeaponHandling weapons;
        public bool? syntheticManipulation;
        public BodyPartDef manipulationTool;
        public bool firefighting = true;
        public List<WorkTypeDef> workExceptions;
    }

    internal sealed class SubcoreChassisPolicy
    {
        private static readonly Dictionary<(ThingDef, PawnKindDef), SubcoreChassisPolicy> policies =
            new Dictionary<(ThingDef, PawnKindDef), SubcoreChassisPolicy>();

        public readonly List<WorkTypeDef> DisabledWork;
        public readonly bool AllowsHandheld;
        public readonly bool SyntheticManipulation;
        public readonly BodyPartDef ManipulationTool;

        private SubcoreChassisPolicy(ThingDef race, SubcoreChassisExtension extension)
        {
            bool utility = extension?.role switch
            {
                SubcoreChassisRole.Utility => true,
                SubcoreChassisRole.Combat => false,
                _ => !race.race.mechEnabledWorkTypes.NullOrEmpty()
            };
            bool nativeManipulation = race.race.body.HasPartWithTag(BodyPartTagDefOf.ManipulationLimbCore);
            SyntheticManipulation = extension?.syntheticManipulation ?? utility;
            ManipulationTool = extension?.manipulationTool;
            AllowsHandheld = extension?.weapons switch
            {
                SubcoreWeaponHandling.Handheld => true,
                SubcoreWeaponHandling.IntegratedOnly => false,
                _ => utility && nativeManipulation
            };
            DisabledWork = utility ? new List<WorkTypeDef>() : DefDatabase<WorkTypeDef>.AllDefsListForReading
                .Where(workType => (workType != WorkTypeDefOf.Firefighter || extension?.firefighting == false)
                    && extension?.workExceptions?.Contains(workType) != true)
                .ToList();
        }

        internal static SubcoreChassisPolicy ActiveFor(Pawn pawn)
        {
            if (!LegacyGame.Active || !SentientMechRegistry.IsSentient(pawn))
            {
                return null;
            }
            var key = (pawn.def, pawn.kindDef);
            if (!policies.TryGetValue(key, out var policy))
            {
                ThingDef race = SentientMechRegistry.OriginalRaceOf(pawn.def) ?? pawn.def;
                PawnKindDef kind = SentientMechRegistry.OriginalOf(pawn.kindDef) ?? pawn.kindDef;
                var extension = kind?.GetModExtension<SubcoreChassisExtension>() ?? race.GetModExtension<SubcoreChassisExtension>();
                policy = new SubcoreChassisPolicy(race, extension);
                policies.Add(key, policy);
            }
            return policy;
        }

        internal static float SyntheticCapacity(HediffSet diffSet, SubcoreChassisPolicy policy)
        {
            Pawn pawn = diffSet.pawn;
            BodyPartRecord tool = policy.ManipulationTool == null ? pawn.RaceProps.body.corePart
                : pawn.RaceProps.body.AllParts.Find(part => part.def == policy.ManipulationTool);
            if (tool == null || diffSet.PartIsMissing(tool))
            {
                return 0f;
            }
            float integrity = diffSet.GetPartHealth(tool) / tool.def.GetMaxHealth(pawn);
            return UnityEngine.Mathf.Min(integrity, pawn.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness));
        }

        internal static bool BlocksJob(Pawn pawn, Job job)
        {
            var policy = ActiveFor(pawn);
            if (policy == null || policy.DisabledWork.Count == 0 || job == null)
            {
                return false;
            }
            if ((job.def == JobDefOf.TendPatient && job.targetA.Pawn == pawn)
                || (job.def == JobDefOf.BeatFire && job.targetA.Thing is Fire fire && fire.parent == pawn))
            {
                return false;
            }
            WorkTypeDef work = job.workGiverDef?.workType ?? (job.def.defName switch
            {
                "TendPatient" or "Rescue" => WorkTypeDefOf.Doctor,
                "Clean" => WorkTypeDefOf.Cleaning,
                "RepairMech" => WorkTypeDefOf.Smithing,
                "Repair" => WorkTypeDefOf.Construction,
                "BeatFire" => WorkTypeDefOf.Firefighter,
                "MS_InstallHighSubcore" => WorkTypeDefOf.Crafting,
                _ => null
            });
            return work != null && policy.DisabledWork.Contains(work);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetDisabledWorkTypes))]
    internal static class Pawn_GetDisabledWorkTypes_Subcore
    {
        private sealed class WorkCache
        {
            public (List<WorkTypeDef> Vanilla, List<WorkTypeDef> Merged) Current;
            public (List<WorkTypeDef> Vanilla, List<WorkTypeDef> Merged) Permanent;
        }

        private static readonly ConditionalWeakTable<Pawn, WorkCache> cache = new ConditionalWeakTable<Pawn, WorkCache>();

        public static void Invalidate(Pawn pawn) => cache.Remove(pawn);

        public static void Postfix(Pawn __instance, bool permanentOnly, ref List<WorkTypeDef> __result)
        {
            var policy = SubcoreChassisPolicy.ActiveFor(__instance);
            if (policy == null || policy.DisabledWork.Count == 0)
            {
                return;
            }
            WorkCache pawnCache = cache.GetOrCreateValue(__instance);
            ref var entry = ref (permanentOnly ? ref pawnCache.Permanent : ref pawnCache.Current);
            if (entry.Vanilla != __result)
            {
                entry = (__result, __result.Union(policy.DisabledWork).ToList());
            }
            __result = entry.Merged;
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Notify_DisabledWorkTypesChanged))]
    internal static class Pawn_Notify_DisabledWorkTypesChanged_Subcore
    {
        public static void Prefix(Pawn __instance) => Pawn_GetDisabledWorkTypes_Subcore.Invalidate(__instance);
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetReasonsForDisabledWorkType))]
    internal static class Pawn_GetReasonsForDisabledWorkType_Subcore
    {
        public static void Postfix(Pawn __instance, WorkTypeDef workType, ref List<string> __result)
        {
            if (SubcoreChassisPolicy.ActiveFor(__instance)?.DisabledWork.Contains(workType) == true)
            {
                __result = new List<string>(__result) { "MS.Legacy.ChassisWork".Translate() };
            }
        }
    }

    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.TryTakeOrderedJob))]
    internal static class Pawn_JobTracker_TryTakeOrderedJob_Subcore
    {
        public static bool Prefix(Pawn ___pawn, Job job, ref bool __result)
        {
            if (!SubcoreChassisPolicy.BlocksJob(___pawn, job))
            {
                return true;
            }
            if (___pawn.IsColonistPlayerControlled)
            {
                Messages.Message("MS.Legacy.ChassisWork".Translate(), ___pawn, MessageTypeDefOf.RejectInput, historical: false);
            }
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob))]
    internal static class Pawn_JobTracker_StartJob_Subcore
    {
        public static bool Prefix(Pawn ___pawn, Job newJob)
        {
            if (!SubcoreChassisPolicy.BlocksJob(___pawn, newJob))
            {
                return true;
            }
            ___pawn.ClearReservationsForJob(newJob);
            return false;
        }
    }
}
