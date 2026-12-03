#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Mechanoid_Sentience
{
    internal static class SeneshaAutoTest
    {
        private const string Ns = "ColonyServiceMechs.";
        private const int MaxFramesPerWait = 3000;

        private static readonly Stack<IEnumerator> routines = new Stack<IEnumerator>();
        private static bool started;
        private static int cloneId;
        private static string cloneLabel;
        private static int constructionLevel;
        private static int socialLevel;
        private static Passion[] passions;
        private static Dictionary<string, int> priorities;
        private static int appearanceIndex;
        private static int batonId;

        public static bool IsActive => ModsConfig.IsActive(SeneshaCompat.PackageId);

        public static bool Tick()
        {
            if (!started)
            {
                started = true;
                routines.Push(Run());
            }
            try
            {
                while (routines.Count > 0)
                {
                    IEnumerator top = routines.Peek();
                    if (!top.MoveNext())
                    {
                        routines.Pop();
                        continue;
                    }
                    if (top.Current is IEnumerator nested)
                    {
                        routines.Push(nested);
                        continue;
                    }
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                MechSentienceAutoTest.Fail("SENESHA test threw " + e);
                routines.Clear();
                return true;
            }
        }

        private static void Check(bool condition, string what)
        {
            MechSentienceAutoTest.Check(condition, "SENESHA: " + what);
        }

        private static void Info(string what)
        {
            Log.Message("AUTOTEST info SENESHA: " + what);
        }

        private static MethodInfo Method(string type, string name)
        {
            Type t = AccessTools.TypeByName(Ns + type);
            MethodInfo m = t == null ? null : AccessTools.DeclaredMethod(t, name);
            Check(m != null, type + "." + name + " exists");
            return m;
        }

        private static T Call<T>(string type, string name, params object[] args)
        {
            MethodInfo m = Method(type, name);
            return m == null ? default(T) : (T)m.Invoke(null, args);
        }

        private static bool IsParadicare(Pawn pawn)
        {
            return Call<bool>("ParadicareWorkUtility", "IsParadicare", pawn);
        }

        private static bool CanWork(Pawn pawn)
        {
            return Call<bool>("ParadicareWorkUtility", "CanWork", pawn);
        }

        private static bool AllowsJob(Pawn pawn, Job job)
        {
            return Call<bool>("SeneshaWorkPolicy", "AllowsJob", pawn, job);
        }

        private static void SetBuildingRepair(bool value)
        {
            Type t = AccessTools.TypeByName(Ns + "ServiceMechSettings");
            PropertyInfo property = t == null ? null : AccessTools.Property(t, "EnableBuildingRepair");
            Check(property != null && property.CanWrite, "the building repair setting can be written");
            property?.SetValue(null, value);
        }

        private static bool BuildingRepairEnabled()
        {
            Type t = AccessTools.TypeByName(Ns + "ServiceMechSettings");
            PropertyInfo property = t == null ? null : AccessTools.Property(t, "EnableBuildingRepair");
            return property != null && (bool)property.GetValue(null);
        }

        private static IEnumerator Run()
        {
            Map map = Find.CurrentMap;
            IntVec3 anchor = map.mapPawns.FreeColonists.First().Position;
            Pawn Spawn()
            {
                Pawn mech = PawnGenerator.GeneratePawn(PawnKindDef.Named(SeneshaCompat.OriginalRaceDefName), Faction.OfPlayer);
                GenSpawn.Spawn(mech, CellFinder.RandomClosewalkCellNear(anchor, map, 8), map);
                return mech;
            }

            foreach (KeyValuePair<SeneshaFeature, string> failure in SeneshaCompat.BindFailures)
            {
                Check(false, "binding " + failure.Key + " failed: " + failure.Value);
            }
            foreach (SeneshaFeature feature in Enum.GetValues(typeof(SeneshaFeature)))
            {
                bool expectedWithoutWash = feature != SeneshaFeature.Wash;
                Check(SeneshaCompat.Has(feature) || !expectedWithoutWash, "the " + feature + " group is bound");
            }
            Check(SeneshaCompat.OriginalRace != null && SeneshaCompat.CloneRace != null, "the SENESHA race pair is registered");
            Check(SeneshaCompat.CloneRace != null && SentientMechRegistry.OriginalRaceOf(SeneshaCompat.CloneRace) == SeneshaCompat.OriginalRace, "the registered clone is the registry's clone of the original");
            PawnKindDef originalKind = DefDatabase<PawnKindDef>.GetNamed(SeneshaCompat.OriginalRaceDefName);
            PawnKindDef cloneKind = SentientMechRegistry.TryGetSentient(SeneshaCompat.OriginalRace, originalKind, out ThingDef _, out PawnKindDef sentientKind) ? sentientKind : null;
            Check(cloneKind != null, "the SENESHA kind has a clone");
            Check(cloneKind != null && ReferenceEquals(cloneKind.lifeStages[0].bodyGraphicData, originalKind.lifeStages[0].bodyGraphicData), "the clone kind shares the original's body graphic data (one variant graphics cache)");
            Info("the work giver order of Construction: " + string.Join(", ", WorkTypeDefOf.Construction.workGiversByPriority.Select(g => g.defName + ":" + g.priorityInType)));

            Pawn original = Spawn();
            Check(IsParadicare(original) && CanWork(original), "an ordinary SENESHA is SENESHA and can work");
            Check(original.equipment?.Primary?.def.defName == "CSM_ParadicareElectricBaton", "an ordinary SENESHA was issued the baton");
            Check(original.skills != null && original.skills.GetSkill(SkillDefOf.Construction).Level == 11, "an ordinary SENESHA has its fixed Construction level");
            int learnedBefore = TotalXp(original, SkillDefOf.Construction);
            original.skills.Learn(SkillDefOf.Construction, 500f, direct: true);
            Check(TotalXp(original, SkillDefOf.Construction) == learnedBefore, "an ordinary SENESHA gains no experience");

            ThingWithComps batonBefore = original.equipment.Primary;
            Pawn clone = Spawn();
            bool converted = SentientMechConverter.TryConvert(clone, showMessages: false);
            Check(converted, "a SENESHA converts");
            if (!converted)
            {
                yield break;
            }
            Check(clone.def == SeneshaCompat.CloneRace, "the converted SENESHA is the registered clone");
            Check(!IsParadicare(clone), "SENESHA's original only predicate does not match the clone");
            Check(CanWork(clone), "the clone passes SENESHA's work check");
            Check(!SeneshaCompat.CanWorkOriginalOnly(clone) && SeneshaCompat.CanWorkOriginalOnly(original), "the original only work check still means the original only");
            Check(clone.equipment?.Primary?.def.defName == "CSM_ParadicareElectricBaton", "the clone keeps the baton through awakening");
            Check(clone.GetOverseer() == null, "the clone has no overseer");
            CompProperties baton = clone.def.comps.FirstOrDefault(c => c.compClass?.Name == "CompParadicareEquipment");
            Check(baton != null, "the clone keeps SENESHA's equipment comp");
            Check(clone.workSettings != null && clone.workSettings.EverWork, "the clone has work settings");
            Check(clone.health.capacities.CapableOf(PawnCapacityDefOf.Talking), "the clone can talk (Talking level " + clone.health.capacities.GetLevel(PawnCapacityDefOf.Talking).ToString("F2") + ")");
            Check(!PawnCapacityUtility.BodyCanEverDoCapacity(clone.RaceProps.body, PawnCapacityDefOf.Talking), "the body itself has no talking source (it is left alone)");

            Check(clone.skills.GetSkill(SkillDefOf.Construction).Level == 11, "the clone starts at Construction 11 (" + clone.skills.GetSkill(SkillDefOf.Construction).Level + ")");
            Check(clone.skills.GetSkill(SkillDefOf.Social).Level == 14, "the clone starts at Social 14 (" + clone.skills.GetSkill(SkillDefOf.Social).Level + ")");
            Check(clone.skills.GetSkill(SkillDefOf.Animals).Level == 13, "the clone starts at Animals 13 (" + clone.skills.GetSkill(SkillDefOf.Animals).Level + ")");
            Check(clone.skills.GetSkill(SkillDefOf.Crafting).Level == 10 && clone.skills.GetSkill(SkillDefOf.Melee).Level == 10, "the clone starts at Crafting 10 and Melee 10");
            Check(clone.skills.GetSkill(SkillDefOf.Construction).passion == Passion.Major, "Construction, the primary specialty, has the major passion");
            int xpBefore = TotalXp(clone, SkillDefOf.Construction);
            clone.skills.Learn(SkillDefOf.Construction, 500f, direct: true);
            Check(TotalXp(clone, SkillDefOf.Construction) > xpBefore, "the clone gains experience");
            SkillRecord social = clone.skills.GetSkill(SkillDefOf.Social);
            clone.skills.GetSkill(SkillDefOf.Social).Level = 9;
            clone.skills.SkillsTickInterval(1);
            Check(social.Level == 9, "SENESHA's fixed skill setup does not overwrite the clone's learned level");

            Check(original.skills.GetSkill(SkillDefOf.Social).Level == 14, "the ordinary SENESHA keeps Social 14");
            clone.skills.GetSkill(SkillDefOf.Social).Level = 14;

            Check(Call<bool>("ParadicareAppearanceUtility", "IsParadicare", clone), "the appearance predicate accepts the clone");
            Check(Call<bool>("PowerEfficiencyUtility", "IsEligibleInstaller", clone), "the clone is an eligible power module installer");
            ThingDef batonDef = DefDatabase<ThingDef>.GetNamedSilentFail("CSM_ParadicareElectricBaton");
            Thing spareBaton = batonDef == null ? null : ThingMaker.MakeThing(batonDef);
            Check(spareBaton != null && Call<bool>("ParadicareEquipmentUtility", "MayEquip", spareBaton, clone), "the clone may equip the baton");
            Pawn colonist = map.mapPawns.FreeColonists.First(p => p.RaceProps.Humanlike && !SentientMechRegistry.IsSentient(p));
            Check(spareBaton != null && !Call<bool>("ParadicareEquipmentUtility", "MayEquip", spareBaton, colonist), "an ordinary colonist may not equip the baton");
            yield return Appearance(clone);

            Building wall = (Building)ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel);
            wall.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(wall, FreeCell(map, anchor, 12), map);
            WorkGiverDef nativeRepair = DefDatabase<WorkGiverDef>.GetNamed("Repair");
            WorkGiverDef serviceRepair = DefDatabase<WorkGiverDef>.GetNamed("CSM_ParadicareRepair");
            Check(SeneshaCompat.IsServiceGiver(serviceRepair) && !SeneshaCompat.IsServiceGiver(nativeRepair), "the service repair giver is recognized and the native one is not");
            bool repairSetting = BuildingRepairEnabled();
            SetBuildingRepair(false);
            try
            {
                Job nativeJob = JobMaker.MakeJob(JobDefOf.Repair, wall);
                nativeJob.workGiverDef = nativeRepair;
                Job taggedJob = JobMaker.MakeJob(JobDefOf.Repair, wall);
                taggedJob.workGiverDef = serviceRepair;
                Job rangedJob = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("CSM_ParadicareRepairBuilding"), wall, wall.Position);
                Check(!SeneshaCompat.IsServiceJob(nativeJob) && SeneshaCompat.IsServiceJob(taggedJob) && SeneshaCompat.IsServiceJob(rangedJob), "a native repair is told apart from a service tagged one and the ranged repair");
                Check(AllowsJob(clone, nativeJob), "with ranged repair off, the clone's native hands-on repair is still allowed");
                Check(!AllowsJob(clone, taggedJob), "with ranged repair off, a service tagged repair job is refused");
                Check(!AllowsJob(clone, rangedJob), "with ranged repair off, the ranged repair job is refused");
                Check(!AllowsJob(original, nativeJob), "with ranged repair off, the ordinary SENESHA's native repair is refused (original rule unchanged)");
                Check(SeneshaCompat.DraftedRepairOption(clone, wall) == null, "with ranged repair off, SENESHA offers the clone no drafted repair (the vanilla option stays)");
                SetBuildingRepair(true);
                Check(AllowsJob(clone, taggedJob) && AllowsJob(clone, rangedJob) && AllowsJob(clone, nativeJob), "with ranged repair on, all three are allowed");
                wall.TakeDamage(new DamageInfo(DamageDefOf.Blunt, 60f));
                Check(SeneshaCompat.DraftedRepairOption(clone, wall) != null, "with ranged repair on, the clone gets SENESHA's drafted repair option for a damaged wall");
                SetBuildingRepair(false);
            }
            finally
            {
                SetBuildingRepair(repairSetting);
            }

            yield return ServiceRepair(clone, wall, map);
            yield return NativeRepairFallback(clone, wall, map);
            yield return Cleaning(clone, map, anchor);

            if (ModsConfig.IdeologyActive)
            {
                yield return WardenIdeology(clone, map, anchor);
            }
            else
            {
                Info("Ideology is not active, the warden ideology scenario is skipped");
            }

            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            RememberForReload(clone);
        }

        private static int TotalXp(Pawn pawn, SkillDef skill)
        {
            SkillRecord record = pawn.skills.GetSkill(skill);
            return record.Level * 100000 + (int)record.xpSinceLastLevel;
        }

        private static IEnumerator Appearance(Pawn clone)
        {
            ThingComp comp = clone.AllComps.FirstOrDefault(c => c.GetType().Name == "CompParadicareAppearance");
            Check(comp != null, "the clone carries SENESHA's appearance comp");
            if (comp == null)
            {
                yield break;
            }
            MethodInfo set = AccessTools.Method(comp.GetType(), "SetAppearance");
            PropertyInfo effective = AccessTools.Property(comp.GetType(), "EffectiveIndex");
            for (int index = 1; index < 6; index++)
            {
                set.Invoke(comp, new object[] { index });
                Check((int)effective.GetValue(comp) == index, "variant " + index + " is selected");
                if (!MechSentienceAutoTest.Headless)
                {
                    clone.Drawer.renderer.EnsureGraphicsInitialized();
                    string graphic = BodyGraphicDescription(clone);
                    Check(index == 0 || graphic.Contains("Variants"), "variant " + index + " renders its own graphic (" + graphic + ")");
                }
                yield return null;
            }
            set.Invoke(comp, new object[] { 3 });
            appearanceIndex = 3;
        }

        private static string BodyGraphicDescription(Pawn pawn)
        {
            PawnRenderNode body = Descendants(pawn.Drawer.renderer.renderTree.rootNode).FirstOrDefault(n => n is PawnRenderNode_AnimalPart && n.Props.tagDef?.defName == "Body");
            if (body == null)
            {
                return "";
            }
            Graphic graphic = body.PrimaryGraphic;
            return graphic == null ? "" : graphic.ToString();
        }

        private static IEnumerable<PawnRenderNode> Descendants(PawnRenderNode node)
        {
            if (node == null)
            {
                yield break;
            }
            yield return node;
            if (node.children == null)
            {
                yield break;
            }
            foreach (PawnRenderNode child in node.children)
            {
                foreach (PawnRenderNode descendant in Descendants(child))
                {
                    yield return descendant;
                }
            }
        }

        private static IntVec3 FreeCell(Map map, IntVec3 near, int radius = 10)
        {
            return CellFinder.RandomClosewalkCellNear(near, map, radius, c => c.GetFirstThing<Thing>(map) == null && c.GetEdifice(map) == null && c.GetZone(map) == null && map.areaManager.Home[c]);
        }

        private static void Isolate(Pawn worker, WorkTypeDef work)
        {
            foreach (Pawn other in worker.Map.mapPawns.FreeColonistsSpawned.ToList())
            {
                if (other != worker && other.workSettings != null && !other.WorkTypeIsDisabled(work))
                {
                    other.workSettings.SetPriority(work, 0);
                }
            }
            foreach (WorkTypeDef def in DefDatabase<WorkTypeDef>.AllDefsListForReading)
            {
                if (!worker.WorkTypeIsDisabled(def))
                {
                    worker.workSettings.SetPriority(def, def == work ? 1 : 0);
                }
            }
            worker.drafter.Drafted = false;
            worker.jobs.StopAll();
        }

        private static Job Offer(Pawn pawn)
        {
            ThinkResult result = pawn.thinker.MainThinkNodeRoot.TryIssueJobPackage(pawn, default);
            return result.IsValid ? result.Job : null;
        }

        private static string Name(Job job)
        {
            return job?.def.defName ?? "none";
        }

        private static IEnumerator Work(string label, Pawn pawn, WorkTypeDef work, Func<bool> done, Func<Job, bool> acceptable, string expectedText)
        {
            Isolate(pawn, work);
            Job offered = Offer(pawn);
            bool offeredOk = offered != null && acceptable(offered);
            Check(offeredOk, label + ": the think tree offers " + expectedText + " (offered " + Name(offered) + ", giver " + (offered?.workGiverDef?.defName ?? "none") + ")");
            if (!offeredOk)
            {
                yield break;
            }
            Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
            bool saw = false;
            int frames = 0;
            while (!done() && ++frames < MaxFramesPerWait)
            {
                if (pawn.CurJob != null && acceptable(pawn.CurJob))
                {
                    saw = true;
                }
                yield return null;
            }
            Check(done(), label + ": finished (" + frames + " frames, last job " + Name(pawn.CurJob) + ")");
            Check(saw, label + ": the pawn itself ran " + expectedText);
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
        }

        private static readonly List<KeyValuePair<Pawn, Faction>> HiddenMechs = new List<KeyValuePair<Pawn, Faction>>();

        private static void RepairAllMechs(Map map)
        {
            foreach (Pawn mech in map.mapPawns.AllPawnsSpawned.Where(p => p.RaceProps.IsMechanoid || SentientMechRegistry.IsSentient(p)).ToList())
            {
                if (mech.Downed)
                {
                    if (mech.Faction != null && !HiddenMechs.Any(entry => entry.Key == mech))
                    {
                        HiddenMechs.Add(new KeyValuePair<Pawn, Faction>(mech, mech.Faction));
                        mech.SetFactionDirect(null);
                    }
                    continue;
                }
                foreach (Hediff hediff in mech.health.hediffSet.hediffs.Where(h => h is Hediff_Injury || h is Hediff_MissingPart).ToList())
                {
                    mech.health.RemoveHediff(hediff);
                }
            }
        }

        private static void RestoreHiddenMechs()
        {
            foreach (KeyValuePair<Pawn, Faction> entry in HiddenMechs)
            {
                entry.Key.SetFactionDirect(entry.Value);
            }
            HiddenMechs.Clear();
        }
        private static IEnumerator ServiceRepair(Pawn clone, Building wall, Map map)
        {
            RepairAllMechs(map);
            bool repairSetting = BuildingRepairEnabled();
            SetBuildingRepair(true);
            wall.HitPoints = Math.Max(1, wall.MaxHitPoints / 2);
            map.listerBuildingsRepairable.Notify_BuildingRepaired(wall);
            wall.TakeDamage(new DamageInfo(DamageDefOf.Blunt, 5f));
            Func<Job, bool> service = job => job.def.defName == "CSM_ParadicareRepairBuilding";
            yield return Work("service repair", clone, WorkTypeDefOf.Construction, () => wall.HitPoints >= wall.MaxHitPoints, service, "the ranged building repair job of SENESHA's giver");
            SetBuildingRepair(repairSetting);
            RestoreHiddenMechs();
        }

        private static IEnumerator NativeRepairFallback(Pawn clone, Building wall, Map map)
        {
            RepairAllMechs(map);
            bool repairSetting = BuildingRepairEnabled();
            SetBuildingRepair(false);
            wall.TakeDamage(new DamageInfo(DamageDefOf.Blunt, 60f));
            Func<Job, bool> native = job => job.def == JobDefOf.Repair && (job.workGiverDef == null || !SeneshaCompat.IsServiceGiver(job.workGiverDef));
            yield return Work("hands-on repair", clone, WorkTypeDefOf.Construction, () => wall.HitPoints >= wall.MaxHitPoints, native, "the native Repair job of the vanilla giver (ranged repair is off)");
            SetBuildingRepair(repairSetting);
            RestoreHiddenMechs();
        }

        private static IEnumerator Cleaning(Pawn clone, Map map, IntVec3 anchor)
        {
            IntVec3 cell = FreeCell(map, anchor, 10);
            FilthMaker.TryMakeFilth(cell, map, DefDatabase<ThingDef>.GetNamed("Filth_Blood"), out Filth filth);
            if (filth == null)
            {
                Check(false, "cleaning: filth could not be made");
                yield break;
            }
            AccessTools.Field(typeof(Filth), "growTick").SetValue(filth, Find.TickManager.TicksGame - 1000);
            yield return Work("ordinary work (cleaning)", clone, WorkTypeDefOf.Cleaning, () => filth.Destroyed || !filth.Spawned, job => job.def == JobDefOf.Clean, "Clean");
        }

        private static IEnumerator WardenIdeology(Pawn clone, Map map, IntVec3 anchor)
        {
            Ideo own = clone.Ideo;
            Ideo other = Find.IdeoManager.IdeosListForReading.FirstOrDefault(i => i != own);
            if (own == null || other == null)
            {
                Info("warden ideology: the game has fewer than two ideologies or the clone has none, skipped");
                yield break;
            }
            Pawn prisoner = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Villager, null, PawnGenerationContext.NonPlayer, -1, forceGenerateNewPawn: true));
            GenSpawn.Spawn(prisoner, FreeCell(map, clone.Position, 3), map);
            prisoner.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
            prisoner.guest.ideoForConversion = other;
            Ideo start = Find.IdeoManager.IdeosListForReading.FirstOrDefault(i => i != own && i != other) ?? own;
            prisoner.ideo.SetIdeo(start);
            AccessTools.Field(typeof(Pawn_IdeoTracker), "certaintyInt").SetValue(prisoner.ideo, 0.0001f);

            AccessTools.Field(typeof(Pawn_InteractionsTracker), "lastInteractionTime").SetValue(clone.interactions, -10000);
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(SeneshaCompat.WardenJobName), prisoner);
            FieldInfo current = AccessTools.Field(typeof(Pawn_JobTracker), "curJob");
            object previous = current.GetValue(clone.jobs);
            try
            {
                current.SetValue(clone.jobs, job);
                Check(clone.Ideo == own, "the clone's own ideology is reported during its warden job");
                InteractionDef def = InteractionDefOf.ConvertIdeoAttempt;
                Check(SocialInteractionUtility.CanInitiateInteraction(clone, def), "the clone can initiate a conversion attempt (talking " + clone.health.capacities.CapableOf(PawnCapacityDefOf.Talking) + ", hearing " + clone.health.capacities.CapableOf(PawnCapacityDefOf.Hearing) + ", mental " + clone.MentalStateDef?.defName + ")");
                Check(SocialInteractionUtility.CanReceiveInteraction(prisoner, def), "the prisoner can receive a conversion attempt");
                bool interacted = clone.interactions.TryInteractWith(prisoner, def);
                Check(interacted, "the clone's conversion attempt runs");
                if (!interacted)
                {
                    def.Worker.Interacted(clone, prisoner, null, out _, out _, out _, out _);
                }
                Check(prisoner.Ideo == other, "the prisoner is converted to the ideology it was assigned, not the clone's own (" + prisoner.Ideo?.name + " vs " + other.name + ")");
            }
            finally
            {
                current.SetValue(clone.jobs, previous);
            }
            Check(SeneshaCompat.ConversionIdeo(clone, own) == own, "outside the warden job the conversion ideology is the clone's own");
            yield return null;
        }

        private static void RememberForReload(Pawn clone)
        {
            cloneId = clone.thingIDNumber;
            cloneLabel = clone.LabelShort;
            constructionLevel = clone.skills.GetSkill(SkillDefOf.Construction).Level;
            socialLevel = clone.skills.GetSkill(SkillDefOf.Social).Level;
            passions = clone.skills.skills.Select(s => s.passion).ToArray();
            priorities = DefDatabase<WorkTypeDef>.AllDefsListForReading.ToDictionary(w => w.defName, w => clone.workSettings.GetPriority(w));
            batonId = clone.equipment?.Primary?.thingIDNumber ?? -1;
        }

        public static void CheckAfterLoad(Map map)
        {
            Pawn clone = map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.thingIDNumber == cloneId);
            Check(clone != null && clone.def == SeneshaCompat.CloneRace, cloneLabel + " is still the awakened SENESHA after reload");
            if (clone == null)
            {
                return;
            }
            Check(CanWork(clone) && !IsParadicare(clone), "after reload the clone still passes the work check and is still not the original");
            Check(clone.skills.GetSkill(SkillDefOf.Construction).Level == constructionLevel && clone.skills.GetSkill(SkillDefOf.Social).Level == socialLevel, "after reload the clone keeps its skill levels");
            Check(clone.skills.skills.Select(s => s.passion).SequenceEqual(passions), "after reload the clone keeps its passions");
            Check(priorities.All(kv => clone.workSettings.GetPriority(DefDatabase<WorkTypeDef>.GetNamed(kv.Key)) == kv.Value), "after reload the clone keeps its work priorities");
            ThingComp comp = clone.AllComps.FirstOrDefault(c => c.GetType().Name == "CompParadicareAppearance");
            int selected = comp == null ? -1 : (int)AccessTools.Property(comp.GetType(), "SelectedIndex").GetValue(comp);
            Check(selected == appearanceIndex, "after reload the clone keeps its appearance variant (" + selected + ")");
            Check(clone.equipment?.Primary?.thingIDNumber == batonId, "after reload the clone keeps the same baton");
        }
    }
}
#endif
