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
    internal static class SentientResurrectionAutoTest
    {
        private static readonly FloatRange RechargeRange = SentientRechargeUtility.Sanitize(new FloatRange(0.22f, 0.79f));
        private static readonly HediffDef Implant = HediffDef.Named("Painstopper");
        private static Building_MechGestator gestator;
        private static Pawn worker;
        private static Pawn originalPawn;
        private static Corpse intendedCorpse;
        private static int gestatorId;
        private static int formingGestatorId;
        private static int formingPawnId;
        private static int invalidGestatorId;
        private static int workerId;
        private static int pawnId;
        private static Name pawnName;
        private static int skill;
        private static BodyPartRecord missingPart;
        private static int releaseStartTick;
        private static bool releaseQueued;
        private static bool preparedForSave;

        internal static bool ReleaseSettled => !releaseQueued || gestator.ActiveBill == null
            || Find.TickManager.TicksGame - releaseStartTick >= 1500;

        private static WorkGiver_DoBill WorkGiver => (WorkGiver_DoBill)DefDatabase<WorkGiverDef>.GetNamed("DoBillsMechGestator").Worker;
        private static RecipeDef Recipe(string weight) => DefDatabase<RecipeDef>.GetNamed("MS_Resurrect" + weight + "SentientMech");

        internal static bool TickBeforeSave(Map map, bool first)
        {
            if (first)
            {
                SetUp(map);
                Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
                return false;
            }

            if (gestator.ActiveMechBill is not Bill_ResurrectSentientMech { State: FormingState.Forming } bill)
            {
                return false;
            }

            Check(gestator.ResurrectingMechCorpse == intendedCorpse
                && gestator.innerContainer.TotalStackCountOfDef(ThingDefOf.Steel) == 25,
                "sentient gestator work job delivered the selected corpse and 25 steel");
            CompleteCycle(bill);
            Check(bill.State == FormingState.Formed && gestator.GestatingMech == originalPawn
                && gestator.innerContainer.Count(t => t is Pawn) == 1
                && !gestator.innerContainer.Any(t => t is Corpse || t.def == ThingDefOf.Steel),
                "sentient gestator holds exactly one original revived pawn and consumes the ingredients");
            CheckIdentity(originalPawn, worker);
            Check(originalPawn.needs.energy.CurLevelPercentage == 0.5f && !originalPawn.Spawned,
                "revived pawn is held at half energy before release");
            Check(!worker.mechanitor.ActiveMechBills.Contains(bill) && worker.mechanitor.HasBandwidthForBill(bill),
                "formed sentient bill stays outside the bandwidth list");
            CheckEjection(map);
            preparedForSave = true;
            return true;
        }

        private static void SetUp(Map map)
        {
            worker = map.mapPawns.FreeColonistsSpawned.First(p => !p.RaceProps.IsMechanoid);
            worker.health.AddHediff(HediffDefOf.MechlinkImplant, worker.health.hediffSet.GetBrain());
            workerId = worker.thingIDNumber;

            gestator = SpawnGestator(map, "MechGestator");
            gestatorId = gestator.thingIDNumber;
            Building_MechGestator large = SpawnGestator(map, "LargeMechGestator");
            CheckRecipes(map, large);

            originalPawn = SpawnMech(map, "Mech_Lifter", sentient: true, cell: IngredientCells(gestator).Skip(8).First());
            pawnId = originalPawn.thingIDNumber;
            pawnName = originalPawn.Name;
            skill = originalPawn.skills.GetSkill(SkillDefOf.Crafting).Level;
            originalPawn.health.AddHediff(Implant, originalPawn.health.hediffSet.GetBrain());
            originalPawn.workSettings.SetPriority(WorkTypeDefOf.Hauling, 1);
            originalPawn.GetComp<CompSentientRecharge>().SetThresholds(RechargeRange);
            originalPawn.relations.AddDirectRelation(PawnRelationDefOf.Parent, worker);
            missingPart = originalPawn.health.hediffSet.GetNotMissingParts().First(p => p.def.defName == "SmallMechanicalFoot");
            originalPawn.health.AddHediff(HediffDefOf.MissingBodyPart, missingPart);
            if (!originalPawn.Dead)
            {
                originalPawn.Kill(null);
            }
            intendedCorpse = originalPawn.Corpse;
            intendedCorpse.SetForbidden(false);

            Bill_ResurrectSentientMech bill = AddFromBillsTab(gestator, Recipe("Light"));
            ThingDef excluded = SentientMechRegistry.SentientOf(ThingDef.Named("Mech_Militor")).race.corpseDef;
            bill.ingredientFilter.SetAllow(excluded, false);
            Pawn nonMechanitor = map.mapPawns.FreeColonistsSpawned.First(p => p != worker && p.mechanitor == null);
            bill.SetPawnRestriction(nonMechanitor);
            Check(!bill.PawnAllowedToStartAnew(nonMechanitor), "sentient bill rejects an assigned non-mechanitor");
            bill.SetPawnRestriction(worker);

            SpawnMech(map, "Mech_Lifter", sentient: false, cell: IngredientCells(gestator).First()).Kill(null);
            Pawn hostile = SpawnMech(map, "Mech_Lifter", sentient: true, cell: IngredientCells(gestator).First());
            hostile.SetFaction(Faction.OfMechanoids);
            hostile.Kill(null);
            Pawn factionless = SpawnMech(map, "Mech_Lifter", sentient: true);
            factionless.SetFaction(null);
            factionless.Kill(null);
            Pawn forbidden = SpawnMech(map, "Mech_Lifter", sentient: true, cell: IngredientCells(gestator).First());
            forbidden.Kill(null);
            forbidden.Corpse.SetForbidden(true);
            Pawn disabled = SpawnMech(map, "Mech_Militor", sentient: true, cell: IngredientCells(gestator).First());
            disabled.Kill(null);
            disabled.Corpse.SetForbidden(false);

            int freeBandwidth = worker.mechanitor.TotalBandwidth - worker.mechanitor.UsedBandwidthFromSubjects;
            for (int i = 0; i < freeBandwidth; i++)
            {
                Pawn subject = SpawnMech(map, "Mech_Lifter", sentient: false);
                worker.relations.AddDirectRelation(PawnRelationDefOf.Overseer, subject);
            }
            Bill_Mech ordinary = (Bill_Mech)large.def.AllRecipes.First(r => r.ProducedThingDef == ThingDef.Named("Mech_Scyther")).MakeNewBill();
            large.BillStack.AddBill(ordinary);
            ordinary.Notify_DoBillStarted(worker);
            worker.mechanitor.CheckAvailableBandwidthForBills();
            Check(ordinary is Bill_ProductionMech && ordinary.suspended
                && worker.mechanitor.UsedBandwidthFromSubjects == worker.mechanitor.TotalBandwidth,
                "ordinary gestation stays bandwidth-limited at full capacity");
            Check(!bill.IsFixedOrAllowedIngredient(hostile.Corpse) && !bill.IsFixedOrAllowedIngredient(factionless.Corpse)
                && !bill.IsFixedOrAllowedIngredient(disabled.Corpse), "sentient bill rejects hostile, factionless and disabled corpses");
            foreach (Corpse other in map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>())
            {
                if (other != intendedCorpse && bill.IsFixedOrAllowedIngredient(other))
                {
                    other.SetForbidden(true);
                }
            }

            Thing steel = ThingMaker.MakeThing(ThingDefOf.Steel);
            steel.stackCount = 25;
            GenSpawn.Spawn(steel, IngredientCells(gestator).First(), map);
            gestator.Power.PowerOn = true;
            Find.PlaySettings.useWorkPriorities = false;
            Job job = WorkGiver.JobOnThing(worker, gestator);
            if (job?.bill != bill || !job.targetQueueB.Any(target => target.Thing == intendedCorpse))
            {
                throw new InvalidOperationException("The work giver did not choose the eligible corpse for the Bills tab's bill. Job: " + job);
            }
            Check(worker.jobs.TryTakeOrderedJob(job), "mechanitor at full bandwidth takes the sentient bill through the work giver");
        }

        private static void CheckRecipes(Map map, Building_MechGestator large)
        {
            var cases = new List<(string kind, string weight, int steel)>
            {
                ("Mech_Lifter", "Light", 25),
                ("Mech_Scyther", "Medium", 50),
                ("Mech_CentipedeBlaster", "Heavy", 100),
                ("Mech_Diabolus", "UltraHeavy", 150),
                ("Mech_Apocriton", "UltraHeavy", 150)
            };
            PawnKindDef modded = DefDatabase<PawnKindDef>.AllDefsListForReading.FirstOrDefault(k =>
                SentientMechRegistry.OriginalOf(k)?.modContentPack is { IsOfficialMod: false }
                && SentientMechRegistry.IsSentientKind(k) && k.race.race.corpseDef?.ingestible?.sourceDef == k.race
                && cases.Any(c => c.weight == k.race.race.mechWeightClass?.defName));
            if (modded != null)
            {
                var sample = cases.First(c => c.weight == modded.race.race.mechWeightClass.defName);
                cases.Add((SentientMechRegistry.OriginalOf(modded).defName, sample.weight, sample.steel));
            }
            foreach (var (kind, weight, steel) in cases)
            {
                Pawn pawn = SpawnMech(map, kind, sentient: true);
                pawn.Kill(null);
                RecipeDef recipe = Recipe(weight);
                Building_MechGestator correct = weight == "Light" ? gestator : large;
                Building_MechGestator wrong = correct == gestator ? large : gestator;
                var bill = (Bill_ResurrectSentientMech)recipe.MakeNewBill();
                Check(correct.def.AllRecipes.Count(r => r == recipe) == 1 && !wrong.def.AllRecipes.Contains(recipe)
                    && recipe.ingredients.Single(i => i.IsFixedIngredient && i.FixedIngredient == ThingDefOf.Steel).GetBaseCount() == steel
                    && bill.IsFixedOrAllowedIngredient(pawn.Corpse)
                    && !Recipe(weight == "Light" ? "Medium" : "Light").MakeNewBill().IsFixedOrAllowedIngredient(pawn.Corpse),
                    kind + " matches exactly the sentient recipe, gestator and steel cost for " + weight);
                pawn.Corpse.Destroy();
            }
        }

        private static void CheckEjection(Map map)
        {
            Building_MechGestator extra = SpawnGestator(map, "MechGestator");
            Bill_Mech bill = StageCorpse(extra, map, sentient: true, out Corpse corpse);
            extra.BillStack.Delete(bill);
            Check(corpse.Spawned && !corpse.Destroyed && corpse.InnerPawn.Dead, "cancelling before forming ejects the intact sentient corpse");
            corpse.Destroy();

            bill = StageCorpse(extra, map, sentient: true, out corpse);
            Pawn rejected = corpse.InnerPawn;
            int steelOnMap = map.listerThings.ThingsOfDef(ThingDefOf.Steel).Sum(t => t.stackCount);
            Thing returnedSteel = ThingMaker.MakeThing(ThingDefOf.Steel);
            returnedSteel.stackCount = 25;
            extra.innerContainer.TryAdd(returnedSteel);
            var utility = AccessTools.Method(typeof(ResurrectionUtility), nameof(ResurrectionUtility.TryResurrect));
            var prefix = AccessTools.Method(typeof(SentientResurrectionAutoTest), nameof(RejectResurrection));
            var harmony = new Harmony("sk.mechanoidsentience.resurrectiontest");
            rejectPawn = rejected;
            harmony.Patch(utility, prefix: new HarmonyMethod(prefix));
            try
            {
                CompleteCycle(bill);
            }
            finally
            {
                harmony.Unpatch(utility, prefix);
                rejectPawn = null;
            }
            Check(rejectCalls == 1 && corpse.Spawned && corpse.InnerPawn == rejected && rejected.Dead
                && map.listerThings.ThingsOfDef(ThingDefOf.Steel).Sum(t => t.stackCount) == steelOnMap + 25
                && extra.WasteProducer.Waste == null
                && bill.State == FormingState.Gathering && extra.innerContainer.Count == 0,
                "a rejected resurrection returns the corpse and steel without producing waste");
            extra.BillStack.Delete(bill);
            corpse.Destroy();

            bill = StageCorpse(extra, map, sentient: true, out corpse);
            Pawn survivor = corpse.InnerPawn;
            CompleteCycle(bill);
            Building obstruction = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), extra.InteractionCell, map);
            extra.Destroy();
            Check(survivor.Spawned && !survivor.Dead && survivor.Position != obstruction.Position,
                "destroying the formed gestator releases the original pawn with its interaction cell blocked");
            obstruction.Destroy();

            var forming = SpawnGestator(map, "MechGestator");
            StageCorpse(forming, map, sentient: true, out corpse);
            formingGestatorId = forming.thingIDNumber;
            formingPawnId = corpse.InnerPawn.thingIDNumber;

            Building_MechGestator invalid = SpawnGestator(map, "MechGestator");
            StageCorpse(invalid, map, sentient: true, out Corpse missingCorpse);
            missingCorpse.Destroy();
            invalidGestatorId = invalid.thingIDNumber;
        }

        private static Pawn rejectPawn;
        private static int rejectCalls;

        private static bool RejectResurrection(Pawn pawn, ref bool __result)
        {
            if (pawn != rejectPawn)
            {
                return true;
            }
            rejectCalls++;
            __result = false;
            return false;
        }

        internal static void AfterLoad(Map map)
        {
            if (!preparedForSave)
            {
                return;
            }
            var tanks = map.listerThings.ThingsInGroup(ThingRequestGroup.MechGestator).OfType<Building_MechGestator>();
            gestator = tanks.Single(t => t.thingIDNumber == gestatorId);
            worker = map.mapPawns.AllPawnsSpawned.Single(p => p.thingIDNumber == workerId);
            var bill = (Bill_ResurrectSentientMech)gestator.ActiveMechBill;
            ThingDef excluded = SentientMechRegistry.SentientOf(ThingDef.Named("Mech_Militor")).race.corpseDef;
            Check(bill.State == FormingState.Formed && bill.BoundPawn == worker && bill.PawnRestriction == worker
                && bill.recipe == Recipe("Light") && !bill.ingredientFilter.Allows(excluded),
                "formed custom bill keeps its type, phase, worker, recipe and corpse exclusion after reload");
            CheckIdentity(gestator.GestatingMech, worker);

            Building_MechGestator forming = tanks.Single(t => t.thingIDNumber == formingGestatorId);
            var formingBill = (Bill_ResurrectSentientMech)forming.ActiveMechBill;
            Pawn pending = forming.ResurrectingMechCorpse.InnerPawn;
            Check(formingBill.BoundPawn == worker && formingBill.State == FormingState.Forming && pending.Dead
                && pending.thingIDNumber == formingPawnId, "forming custom bill keeps the same corpse and operator after reload");
            CompleteCycle(formingBill);
            forming.BillStack.Delete(formingBill);
            Check(pending.Spawned && !pending.Dead, "cancelling a formed bill safely releases the same revived pawn");
            bool manualPriorities = Find.PlaySettings.useWorkPriorities;
            Find.PlaySettings.useWorkPriorities = true;
            Check(pending.workSettings.GetPriority(WorkTypeDefOf.Hauling) == 1,
                "work priorities survive a save and reload while the pawn is still dead");
            Find.PlaySettings.useWorkPriorities = manualPriorities;

            gestator.Power.PowerOn = true;
            Job release = WorkGiver.JobOnThing(worker, gestator);
            releaseStartTick = Find.TickManager.TicksGame;
            releaseQueued = release?.bill == bill && worker.jobs.TryTakeOrderedJob(release);
            Check(releaseQueued, "full-bandwidth mechanitor gets the normal release job after reload");
        }

        internal static void CheckRelease(Map map)
        {
            if (!preparedForSave)
            {
                return;
            }
            Pawn[] matching = map.mapPawns.AllPawnsSpawned.Where(p => p.thingIDNumber == pawnId).ToArray();
            Check(matching.Length == 1 && gestator.ActiveBill == null && !gestator.innerContainer.Any(t => t is Pawn or Corpse),
                $"release job finishes the bill and spawns exactly one original pawn (found {matching.Length}, active phase {gestator.ActiveBill?.State}, worker job {worker.CurJobDef})");
            Check(map.listerThings.ThingsInGroup(ThingRequestGroup.MechGestator).OfType<Building_MechGestator>()
                .Single(t => t.thingIDNumber == invalidGestatorId).ActiveBill == null, "a loaded forming bill with a missing corpse resets safely");
            if (matching.Length == 1)
            {
                CheckIdentity(matching[0], worker);
                Check(map.mapPawns.FreeColonists.Contains(matching[0]), "released sentient mech is an independent colonist");
            }

            Building_MechGestator ordinaryTank = SpawnGestator(map, "MechGestator");
            Bill_Mech ordinary = StageCorpse(ordinaryTank, map, sentient: false, out Corpse ordinaryCorpse);
            Pawn ordinaryPawn = ordinaryCorpse.InnerPawn;
            Check(ordinary is Bill_ResurrectMech && ordinary.IsFixedOrAllowedIngredient(ordinaryCorpse)
                && !worker.mechanitor.HasBandwidthForBill(ordinary),
                "ordinary resurrection accepts ordinary corpses and still checks bandwidth");
            CompleteCycle(ordinary);
            Check(ordinaryTank.GestatingMech == ordinaryPawn && ordinaryPawn.GetOverseer() == worker,
                "ordinary resurrection still assigns the operator as overseer");
            ordinaryTank.Destroy();
        }

        private static void CheckIdentity(Pawn pawn, Pawn operatorPawn)
        {
            bool manualPriorities = Find.PlaySettings.useWorkPriorities;
            Find.PlaySettings.useWorkPriorities = true;
            Check(pawn is { Dead: false } && pawn.thingIDNumber == pawnId && pawn.Name.ToStringFull == pawnName.ToStringFull
                && SentientMechRegistry.IsSentient(pawn) && pawn.Faction == Faction.OfPlayer
                && pawn.skills.GetSkill(SkillDefOf.Crafting).Level == skill
                && pawn.relations.DirectRelationExists(PawnRelationDefOf.Parent, operatorPawn)
                && pawn.health.hediffSet.HasHediff(Implant) && !pawn.health.hediffSet.PartIsMissing(missingPart)
                && pawn.workSettings.GetPriority(WorkTypeDefOf.Hauling) == 1
                && pawn.GetComp<CompSentientRecharge>().Thresholds == RechargeRange
                && pawn.OverseerSubject == null && !operatorPawn.relations.DirectRelationExists(PawnRelationDefOf.Overseer, pawn),
                "revival preserves identity, relation, implant, work and recharge settings, restores parts, and adds no overseer");
            Find.PlaySettings.useWorkPriorities = manualPriorities;
        }

        private static Bill_ResurrectSentientMech AddFromBillsTab(Building_MechGestator tank, RecipeDef recipe)
        {
            Find.Selector.ClearSelection();
            Find.Selector.Select(tank, playSound: false);
            var tab = tank.GetInspectTabs().OfType<ITab_Bills>().Single();
            var optionsMaker = AccessTools.GetDeclaredMethods(typeof(ITab_Bills)).Single(m => m.Name.Contains("g__OptionsMaker|"));
            var options = (List<FloatMenuOption>)optionsMaker.Invoke(tab, null);
            options.Single(option => option.Label == recipe.LabelCap).action();
            Find.Selector.ClearSelection();
            return (Bill_ResurrectSentientMech)tank.BillStack.Bills.Last();
        }

        private static Bill_Mech StageCorpse(Building_MechGestator tank, Map map, bool sentient, out Corpse corpse)
        {
            Pawn pawn = SpawnMech(map, "Mech_Lifter", sentient);
            if (sentient)
            {
                pawn.workSettings.SetPriority(WorkTypeDefOf.Hauling, 1);
            }
            pawn.Kill(null);
            corpse = pawn.Corpse;
            corpse.DeSpawn();
            var bill = (Bill_Mech)(sentient ? Recipe("Light") : DefDatabase<RecipeDef>.GetNamed("ResurrectLightMech")).MakeNewBill();
            tank.BillStack.AddBill(bill);
            bill.Notify_DoBillStarted(worker);
            tank.innerContainer.TryAdd(corpse);
            bill.Notify_BillWorkFinished(worker);
            return bill;
        }

        private static void CompleteCycle(Bill_Mech bill)
        {
            bill.ForceCompleteAllCycles();
            bill.BillTick();
        }

        private static Building_MechGestator SpawnGestator(Map map, string defName)
        {
            ThingDef def = ThingDef.Named(defName);
            IntVec3 cell = GenRadial.RadialCellsAround(worker.Position, 20, true).First(c =>
                GenAdj.OccupiedRect(c, Rot4.North, def.Size).Cells
                    .Append(ThingUtility.InteractionCellWhenAt(def, c, Rot4.North, map))
                    .All(p => IsEmptyCell(p, map))
                && worker.CanReach(ThingUtility.InteractionCellWhenAt(def, c, Rot4.North, map), PathEndMode.OnCell, Danger.Some));
            var tank = (Building_MechGestator)GenSpawn.Spawn(def, cell, map);
            tank.SetFaction(Faction.OfPlayer);
            return tank;
        }

        private static IEnumerable<IntVec3> IngredientCells(Building_MechGestator tank)
        {
            return GenRadial.RadialCellsAround(tank.InteractionCell, 12, true)
                .Where(cell => IsEmptyCell(cell, tank.Map) && worker.CanReach(cell, PathEndMode.Touch, Danger.Some));
        }

        private static bool IsEmptyCell(IntVec3 cell, Map map)
        {
            return cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null
                && cell.GetFirstPawn(map) == null && cell.GetThingList(map).All(t => t.def.category != ThingCategory.Item);
        }

        private static Pawn SpawnMech(Map map, string kind, bool sentient, IntVec3? cell = null)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(PawnKindDef.Named(kind), Faction.OfPlayer);
            GenSpawn.Spawn(pawn, cell ?? CellFinder.RandomClosewalkCellNear(worker.Position, map, 7), map);
            if (sentient && !SentientMechConverter.TryConvert(pawn, showMessages: false))
            {
                throw new InvalidOperationException("Could not awaken " + kind + " for the resurrection test.");
            }
            return pawn;
        }
    }
}
#endif
