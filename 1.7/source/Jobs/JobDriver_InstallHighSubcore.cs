using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Mechanoid_Sentience
{
    public sealed class JobDriver_InstallHighSubcore : JobDriver
    {
        private const TargetIndex MechIndex = TargetIndex.A;
        private const TargetIndex CoreIndex = TargetIndex.B;
        private const int Duration = 1200;
        private Pawn Mech => job.GetTarget(MechIndex).Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.GetTarget(MechIndex), job, 1, -1, null, errorOnFailed)
                && pawn.Reserve(job.GetTarget(CoreIndex), job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnIncapable(PawnCapacityDefOf.Manipulation);
            this.FailOn(() => !CompSubcoreIdentity.CanInstall(Mech) || Mech.Map != pawn.Map
                || pawn.WorkTypeIsDisabled(WorkTypeDefOf.Crafting));
            yield return Toils_Goto.GotoThing(CoreIndex, PathEndMode.Touch).FailOnDespawnedOrNull(CoreIndex).FailOnForbidden(CoreIndex);
            yield return Toils_Haul.StartCarryThing(CoreIndex, failIfStackCountLessThanJobCount: true);
            yield return Toils_Goto.GotoThing(MechIndex, PathEndMode.Touch);

            Toil wait = Toils_General.WaitWith(MechIndex, Duration, useProgressBar: false, maintainPosture: true);
            wait.WithProgressBarToilDelay(MechIndex);
            wait.FailOnCannotTouch(MechIndex, PathEndMode.Touch);
            yield return wait;
            yield return Toils_General.Do(Install);
        }

        private void Install()
        {
            Pawn mech = Mech;
            Thing core = pawn.carryTracker.CarriedThing;
            if (!CompSubcoreIdentity.CanInstall(mech) || mech.Map != pawn.Map
                || core == null || core != job.GetTarget(CoreIndex).Thing || core.stackCount != 1
                || SubcoreRecords.TierOf(core.def) != SubcoreTier.High
                || !pawn.Map.reservationManager.ReservedBy(mech, pawn, job)
                || !pawn.Map.reservationManager.ReservedBy(core, pawn, job)
                || !pawn.CanReachImmediate(mech, PathEndMode.Touch))
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            InstalledSubcore record = SubcoreRecords.FromItem(core);
            core.Destroy();
            SubcoreRecords.Set(mech, record);
            Messages.Message("MS.Legacy.Installed".Translate(mech.LabelShort), mech, MessageTypeDefOf.PositiveEvent, historical: false);
        }
    }
}
