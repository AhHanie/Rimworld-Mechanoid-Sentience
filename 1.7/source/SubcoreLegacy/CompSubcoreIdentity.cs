using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace Mechanoid_Sentience
{
    public sealed class CompSubcoreIdentity : ThingComp
    {
        public SubcoreIdentity Identity;
        public string FadedDonor;

        private bool HasDonor => Identity != null || FadedDonor != null;

        public override bool AllowStackWith(Thing other)
        {
            return !HasDonor && other.TryGetComp<CompSubcoreIdentity>()?.HasDonor != true;
        }

        public override void PostExposeData()
        {
            Scribe_Deep.Look(ref Identity, "MS_DonorIdentity");
            Scribe_Values.Look(ref FadedDonor, "MS_FadedDonor");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && Identity != null && Identity.Project(LegacyGame.Decay) == null)
            {
                FadedDonor = Identity.Donor;
                Identity = null;
            }
        }

        public override string CompInspectStringExtra()
        {
            return LegacyGame.Active ? SubcoreRecords.Inspect(SubcoreTier.High, Identity, FadedDonor, installed: false) : null;
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (LegacyGame.Active && parent.Spawned && parent.Map == Find.CurrentMap)
            {
                yield return new Command_Action
                {
                    defaultLabel = "MS.Legacy.Install".Translate(),
                    defaultDesc = "MS.Legacy.InstallTooltip".Translate(),
                    icon = parent.def.uiIcon,
                    action = BeginInstallation
                };
            }
        }

        private void BeginInstallation()
        {
            var targeting = new TargetingParameters
            {
                canTargetBuildings = false,
                canTargetHumans = false,
                validator = target => target.Thing is Pawn pawn && pawn.RaceProps.IsMechanoid
            };
            Find.Targeter.BeginTargeting(targeting, target =>
            {
                if (!parent.Spawned || target.Thing is not Pawn mech || mech.Map != parent.Map || !CanInstall(mech))
                {
                    Messages.Message("MS.Legacy.InvalidInstallTarget".Translate(), MessageTypeDefOf.RejectInput, historical: false);
                    return;
                }

                Pawn worker = parent.Map.mapPawns.FreeColonistsSpawned
                    .Where(pawn => pawn.IsColonistPlayerControlled && !pawn.Drafted && !pawn.Downed && !pawn.InMentalState
                        && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation) && !parent.IsForbidden(pawn)
                        && !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Crafting)
                        && pawn.CanReserveAndReach(parent, PathEndMode.Touch, Danger.Some, stackCount: 1)
                        && pawn.CanReserveAndReach(mech, PathEndMode.Touch, Danger.Some))
                    .OrderBy(pawn => pawn.Position.DistanceToSquared(parent.Position))
                    .ThenBy(pawn => pawn.thingIDNumber)
                    .FirstOrDefault();
                if (worker == null)
                {
                    Messages.Message("MS.Legacy.NoInstaller".Translate(), MessageTypeDefOf.RejectInput, historical: false);
                    return;
                }
                Job job = JobMaker.MakeJob(MS_JobDefOf.MS_InstallHighSubcore, mech, parent);
                job.count = 1;
                worker.jobs.TryTakeOrderedJob(job);
            });
        }

        internal static bool CanInstall(Pawn mech)
        {
            return LegacyGame.Active && mech is { Spawned: true, Dead: false } && mech.RaceProps.IsMechanoid
                && !SentientMechRegistry.IsSentient(mech)
                && (mech.Faction == Faction.OfPlayer || mech.Downed)
                && !mech.IsGestating() && mech.health.hediffSet.GetBrain() != null
                && !DeadMansSwitchCompat.IsPlatformDrone(mech) && !DeadMansSwitchCompat.IsLeaving(mech)
                && SentientMechRegistry.TryGetSentient(mech.def, mech.kindDef, out _, out _)
                && SubcoreRecords.InstalledTier(mech) != SubcoreTier.High;
        }
    }
}
