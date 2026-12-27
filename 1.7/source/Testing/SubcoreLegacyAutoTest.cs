#if DEBUG
using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Mechanoid_Sentience
{
    internal static class SubcoreLegacyAutoTest
    {
        private static int looseCoreId;
        private static int installedCorePawnId;
        private static int affectedPawnId;
        private static int opinionTargetId;
        private static int retrofitTargetId;
        private static int retrofitCoreId;
        private static int cooldownMechId;
        private static int nextAttemptTick;
        private static int cleanupMechId;
        private static int cleanupWeaponId;
        private static double savedDecay;

        internal static void Run(Func<string, Pawn> spawn)
        {
            LegacyGame game = LegacyGame.CurrentGame;
            bool previous = game.Enabled;
            int chance = game.DefectionChance;
            game.SetTestRules(true, chance: 0);
            try
            {
                Pawn low = spawn("Mech_Lancer");
                Check(SubcoreRecords.InstalledTier(low) == SubcoreTier.Standard && !SentientMechConverter.CanConvert(low).Accepted,
                    "standard-tier Lancer needs a retrofit");
                CheckHighTiers(spawn);
                Pawn fabricor = spawn("Mech_Fabricor");
                SubcoreRecords.Set(fabricor, new InstalledSubcore { Tier = SubcoreTier.Basic });
                Check(!SentientMechConverter.CanConvert(fabricor).Accepted, "explicit basic tier overrides the Fabricor recipe");
                Check(CompSubcoreIdentity.CanInstall(fabricor), "explicit lower-tier mech can be retrofitted");

                Map map = low.Map;
                Pawn worker = map.mapPawns.FreeColonistsSpawned.First(pawn => !SentientMechRegistry.IsSentient(pawn));
                Thing ownerless = ThingMaker.MakeThing(ThingDef.Named("SubcoreHigh"));
                Thing anotherOwnerless = ThingMaker.MakeThing(ownerless.def);
                ownerless.TryAbsorbStack(anotherOwnerless, respectStackLimit: true);
                Check(ownerless.stackCount == 2, "ownerless high cores stack");
                Thing loose = CheckRipscan(map, worker, ownerless, out Thing second);
                if (loose != null && second != null)
                {
                    GenSpawn.Spawn(loose, CellFinder.RandomClosewalkCellNear(worker.Position, map, 3), map);
                    looseCoreId = loose.thingIDNumber;
                    CheckGestation(second, worker);
                    var payload = loose.TryGetComp<CompSubcoreIdentity>().Identity;
                    var fresh = payload.Project(LegacyGame.Decay);
                    var faded = payload.Project(LegacyGame.Decay + 7d / 12d);
                    Check(fresh.Skills.Find(skill => skill.Def == SkillDefOf.Shooting).Level == 18
                        && faded.Skills.Find(skill => skill.Def == SkillDefOf.Shooting).Level == 9
                        && payload.Project(LegacyGame.Decay + 1d) == null, "projection preserves raw skills, halves them after the grace period and fully fades");
                    CheckDonorConversion(spawn, worker, payload);

                    Pawn fadedMech = spawn("Mech_Fabricor");
                    var fadedCore = new InstalledSubcore { Tier = SubcoreTier.High, Identity = SubcoreIdentity.CreateTestIdentity(null) };
                    SubcoreRecords.Set(fadedMech, fadedCore);
                    double previousCounter = LegacyGame.Decay;
                    game.AdvanceTestDecay(1d);
                    Check(SentientMechConverter.TryConvert(fadedMech, showMessages: false)
                        && SubcoreRecords.Get(fadedMech).Origin == SentientIdentityOrigin.Chassis, "faded identity falls back to the chassis profile");
                    game.AdvanceTestDecay(previousCounter - LegacyGame.Decay);

                    Pawn dormant = spawn("Mech_Paramedic");
                    SubcoreRecords.Set(dormant, new InstalledSubcore { Tier = SubcoreTier.High, Identity = SubcoreIdentity.CreateTestIdentity(null) });
                    installedCorePawnId = dormant.thingIDNumber;
                }

                CheckEncounter(spawn, low);
                WeaponlessAutoTest.CheckSubcoreChassis(spawn);
                CombatCompatibilityAutoTest.CheckSubcoreChassis(spawn);
                Pawn installer = map.mapPawns.FreeColonistsSpawned.Last(pawn => pawn != worker && !SentientMechRegistry.IsSentient(pawn));
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(installer.Position, map, 2);
                Pawn retrofit = spawn("Mech_Constructoid");
                retrofit.Position = CellFinder.RandomClosewalkCellNear(cell, map, 3);
                GenSpawn.Spawn(ownerless, cell, map);
                Job job = JobMaker.MakeJob(MS_JobDefOf.MS_InstallHighSubcore, retrofit, ownerless);
                job.count = 1;
                job.playerForced = true;
                Check(installer.jobs.TryTakeOrderedJob(job), "retrofit job reserves its target and an ownerless stack");
                retrofitTargetId = retrofit.thingIDNumber;
                retrofitCoreId = ownerless.thingIDNumber;
            }
            finally
            {
                game.SetTestRules(previous, chance);
            }
        }

        private static void CheckHighTiers(Func<string, Pawn> spawn)
        {
            foreach (string kind in new[] { "Mech_Fabricor", "Mech_Paramedic", "Mech_CentipedeBlaster", "Mech_CentipedeGunner",
                "Mech_CentipedeBurner", "Mech_Legionary", "Mech_Tesseron", "Mech_Centurion", "Mech_Warqueen", "Mech_Diabolus", "Mech_Apocriton" })
            {
                Pawn pawn = spawn(kind);
                Check(SubcoreRecords.InstalledTier(pawn) == SubcoreTier.High, kind + " has a natural high core");
                pawn.Destroy();
            }
        }

        private static Thing CheckRipscan(Map map, Pawn target, Thing ownerless, out Thing second)
        {
            ThingDef def = ThingDef.Named("SubcoreRipscanner");
            var scanner = (Building_SubcoreScanner)ThingMaker.MakeThing(def);
            IntVec3 cell = GenRadial.RadialCellsAround(target.Position, 26f, true)
                .First(position => GenAdj.OccupiedRect(position, Rot4.North, def.size)
                    .ExpandedBy(1).All(square => square.InBounds(map) && square.Standable(map) && square.GetEdifice(map) == null));
            GenSpawn.Spawn(scanner, cell, map);
            Thing Scan(int level)
            {
                Pawn donor = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                    forceGenerateNewPawn: true, canGeneratePawnRelations: false));
                donor.skills.GetSkill(SkillDefOf.Shooting).levelInt = level;
                var memory = (Thought_MemorySocial)ThoughtMaker.MakeThought(DefDatabase<ThoughtDef>.GetNamed("MS_SubcoreLegacyOpinion"));
                memory.opinionOffset = 30;
                donor.needs.mood.thoughts.memories.TryGainMemory(memory, target);
                scanner.GetDirectlyHeldThings().TryAdd(donor);
                scanner.TryGetComp<CompPowerTrader>().PowerOn = true;
                AccessTools.Field(typeof(Building_SubcoreScanner), "initScanner").SetValue(scanner, true);
                AccessTools.Field(typeof(Building_SubcoreScanner), "debugDisableNeedForIngredients").SetValue(scanner, true);
                AccessTools.Field(typeof(Building_SubcoreScanner), "fabricationTicksLeft").SetValue(scanner, 1);
                AccessTools.Method(typeof(Building_SubcoreScanner), "Tick").Invoke(scanner, null);
                Thing output = map.listerThings.ThingsOfDef(ownerless.def).LastOrDefault();
                Check(donor.Dead && output?.TryGetComp<CompSubcoreIdentity>()?.Identity?.Donor == donor.LabelShort,
                    "ripscanner output carries the donor captured before ejection");
                donor.Corpse?.Destroy();
                output?.DeSpawn();
                return output;
            }

            Thing first = Scan(18);
            second = Scan(9);
            Check(first != null && second != null && first.stackCount == 1 && second.stackCount == 1
                && !first.CanStackWith(second) && !ownerless.CanStackWith(first) && !first.CanStackWith(ownerless),
                "two donor cores remain distinct and reject ownerless merges in both directions");
            if (first != null)
            {
                Check(first.SplitOff(1) == first && first.TryGetComp<CompSubcoreIdentity>().Identity != null,
                    "whole-stack splits move the original donor core");
            }
            scanner.Destroy();
            return first;
        }

        private static void CheckGestation(Thing core, Pawn worker)
        {
            var gestator = (Building_MechGestator)ThingMaker.MakeThing(ThingDef.Named("MechGestator"));
            var bill = new Bill_ProductionMech(DefDatabase<RecipeDef>.GetNamed("Fabricor"));
            gestator.BillStack.AddBill(bill);
            AccessTools.Field(typeof(Bill_Mech), "boundPawn").SetValue(bill, worker);
            var identity = core.TryGetComp<CompSubcoreIdentity>().Identity;
            gestator.GetDirectlyHeldThings().TryAdd(core);
            Pawn produced = (Pawn)bill.CreateProducts();
            Check(SubcoreRecords.Get(produced) is { Tier: SubcoreTier.High } record && record.Identity == identity,
                "production bill transfers the actual held core and donor");
            gestator.GetDirectlyHeldThings().ClearAndDestroyContents();
            Check(SubcoreRecords.Get(produced).Identity == identity, "ingredient consumption leaves the identity on the finished mech");
            Find.WorldPawns.PassToWorld(produced, RimWorld.Planet.PawnDiscardDecideMode.Discard);
            gestator.Destroy();
        }

        private static void CheckDonorConversion(Func<string, Pawn> spawn, Pawn worker, SubcoreIdentity source)
        {
            Pawn mech = spawn("Mech_Fabricor");
            SubcoreRecords.Set(mech, new InstalledSubcore { Tier = SubcoreTier.High, Identity = source });
            int expectedOpinion = source.Project(LegacyGame.Decay).Opinions.Find(opinion => opinion.Target == worker)?.Offset ?? 0;
            Check(SentientMechConverter.TryConvert(mech, showMessages: false)
                && SubcoreRecords.Get(mech) is { Origin: SentientIdentityOrigin.Donor, Identity: null }
                && mech.skills.GetSkill(SkillDefOf.Shooting).levelInt == 18 && !SentientMechGenerator.TryRegenerateSkills(mech),
                "donor conversion imports and fixes raw skills and consumes the installed snapshot");
            Check(expectedOpinion != 0 && mech.needs.mood.thoughts.memories.Memories.OfType<Thought_MemorySocial>()
                .Any(memory => memory.def.defName == "MS_SubcoreLegacyOpinion" && memory.otherPawn == worker && memory.opinionOffset == expectedOpinion),
                "the new mood tracker receives the donor's one-way opinion");
            affectedPawnId = mech.thingIDNumber;
            opinionTargetId = worker.thingIDNumber;
        }

        private static void CheckEncounter(Func<string, Pawn> spawn, Pawn mech)
        {
            var game = LegacyGame.CurrentGame;
            var encounters = mech.Map.GetComponent<SubcoreEncounters>();
            var identity = SubcoreIdentity.CreateTestIdentity(Faction.OfMechanoids);
            var core = new InstalledSubcore { Tier = SubcoreTier.High, Identity = identity };
            SubcoreRecords.Set(mech, core);
            Pawn witness = spawn("Mech_Militor");
            witness.SetFaction(Faction.OfMechanoids);
            encounters.RecordHit(mech, witness);
            encounters.MapComponentTick();
            Check(mech.Faction == Faction.OfPlayer && core.NextAttemptTick == -1 && !encounters.HasPriority(mech), "0% leaves encounters disabled");
            game.SetTestRules(true, chance: 100);
            Log.Message("AUTOTEST info the next error line from SentientMechConverter (forced failure) is expected");
            SentientMechConverter.ForceFailureAfterProgressionForTesting = true;
            try
            {
                encounters.RecordHit(mech, witness);
                encounters.MapComponentTick();
            }
            finally
            {
                SentientMechConverter.ForceFailureAfterProgressionForTesting = false;
            }
            Check(!SentientMechRegistry.IsSentient(mech) && mech.Faction == Faction.OfPlayer
                && core.NextAttemptTick > Find.TickManager.TicksGame && SubcoreRecords.Get(mech) == core,
                "failed defection keeps the pawn, faction, snapshot and spent cooldown");
            encounters.RecordHit(mech, witness);
            encounters.MapComponentTick();
            Check(!SentientMechRegistry.IsSentient(mech), "continuing contact cannot roll again");
            cooldownMechId = mech.thingIDNumber;
            nextAttemptTick = core.NextAttemptTick;

            Pawn second = spawn("Mech_Fabricor");
            SubcoreRecords.Set(second, new InstalledSubcore { Tier = SubcoreTier.High, Identity = SubcoreIdentity.CreateTestIdentity(Faction.OfMechanoids) });
            Job previousAttack = JobMaker.MakeJob(JobDefOf.AttackMelee, second);
            witness.jobs.StartJob(previousAttack, JobCondition.InterruptForced);
            witness.mindState.enemyTarget = second;
            witness.mindState.meleeThreat = second;
            Job queuedAttack = JobMaker.MakeJob(JobDefOf.AttackStatic, second);
            witness.jobs.jobQueue.EnqueueLast(queuedAttack);
            Job attackAgainstColony = JobMaker.MakeJob(JobDefOf.AttackMelee, mech);
            witness.jobs.jobQueue.EnqueueLast(attackAgainstColony);
            encounters.RecordHit(second, witness);
            encounters.MapComponentTick();
            Check(SentientMechRegistry.IsSentient(second) && second.Faction == Faction.OfMechanoids
                && second.GetLord()?.faction == Faction.OfMechanoids, "100% fresh contact defects to the exact faction and receives a lord");
            Check(witness.CurJob != previousAttack && !witness.jobs.jobQueue.Contains(queuedAttack)
                && witness.mindState.enemyTarget == null && witness.mindState.meleeThreat == null,
                "the witness stops attacking and drops its threat references to the defector");
            Check(witness.jobs.jobQueue.Contains(attackAgainstColony), "defection keeps the witness's queued attack on the colony");
            second.Destroy();
            witness.Destroy();
            game.SetTestRules(true, chance: 0);
        }

        internal static void AfterJobs(Map map)
        {
            Pawn target = map.mapPawns.AllPawnsSpawned.FirstOrDefault(pawn => pawn.thingIDNumber == retrofitTargetId);
            Thing stack = map.listerThings.ThingsOfDef(ThingDef.Named("SubcoreHigh")).FirstOrDefault(item => item.thingIDNumber == retrofitCoreId);
            Check(target != null && SubcoreRecords.Get(target)?.Tier == SubcoreTier.High
                && target.Faction == Faction.OfPlayer && !SentientMechRegistry.IsSentient(target) && stack?.stackCount == 1,
                "retrofit consumes one core, preserves faction and leaves the mech ordinary");
        }

        internal static void BeforeSave(Map map)
        {
            Pawn sentient = map.mapPawns.AllPawnsSpawned.First(pawn => SentientMechRegistry.IsSentient(pawn)
                && SentientMechRegistry.OriginalRaceOf(pawn.def).defName == "Mech_Lancer" && pawn.equipment.Primary != null);
            var extra = (ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("Gun_Autopistol"));
            sentient.equipment.GetDirectlyHeldThings().TryAdd(extra);
            cleanupMechId = sentient.thingIDNumber;
            cleanupWeaponId = extra.thingIDNumber;
            savedDecay = LegacyGame.Decay;
            ModSettings.EnableSubcoreLegacy = true;
            Check(!LegacyGame.Active, "a settings edit during play waits for reload");
        }

        internal static void AfterReload(Map map)
        {
            Pawn cleanup = map.mapPawns.AllPawnsSpawned.FirstOrDefault(pawn => pawn.thingIDNumber == cleanupMechId);
            Check(LegacyGame.Active && LegacyGame.Decay >= savedDecay, "reload latches the new mode and restores the decay counter");
            Check(cleanup?.equipment.Primary != null && SentientMechUtility.IsLockedWeapon(cleanup, cleanup.equipment.Primary)
                && cleanup.inventory.innerContainer.Any(item => item.thingIDNumber == cleanupWeaponId),
                "load cleanup preserves the integrated primary and stows prohibited handheld gear");
            ModSettings.EnableSubcoreLegacy = false;
            LegacyGame.CurrentGame.SetTestRules(false);
            Thing loose = map.listerThings.ThingsOfDef(ThingDef.Named("SubcoreHigh")).FirstOrDefault(item => item.thingIDNumber == looseCoreId);
            Pawn dormant = map.mapPawns.AllPawnsSpawned.FirstOrDefault(pawn => pawn.thingIDNumber == installedCorePawnId);
            Pawn inherited = map.mapPawns.AllPawnsSpawned.FirstOrDefault(pawn => pawn.thingIDNumber == affectedPawnId);
            Check(loose?.TryGetComp<CompSubcoreIdentity>()?.Identity?.Project(LegacyGame.Decay)?.Opinions
                .Any(opinion => opinion.Target.thingIDNumber == opinionTargetId) == true, "loose core and opinion reference survive save and reload");
            Check(dormant != null && SubcoreRecords.Get(dormant)?.Identity != null, "installed core payload survives save and reload");
            Pawn waiting = map.mapPawns.AllPawnsSpawned.FirstOrDefault(pawn => pawn.thingIDNumber == cooldownMechId);
            Check(waiting != null && SubcoreRecords.Get(waiting)?.NextAttemptTick == nextAttemptTick,
                "the attempted encounter cooldown survives save and reload");
            Check(inherited != null && SubcoreRecords.Get(inherited)?.Origin == SentientIdentityOrigin.Donor
                && inherited.needs.mood.thoughts.memories.Memories.Any(memory =>
                    memory.def.defName == "MS_SubcoreLegacyOpinion" && memory.otherPawn?.thingIDNumber == opinionTargetId),
                "resolved donor origin and inherited opinion survive save and reload");
        }

        private static void Check(bool condition, string message) => MechSentienceAutoTest.Check(condition, "Subcore Legacy: " + message);
    }
}
#endif
