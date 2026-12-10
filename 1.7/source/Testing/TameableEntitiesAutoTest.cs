#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    internal static class TameableEntitiesAutoTest
    {
        private const float SeededAmount = 80f;
        private const int ReleasedTick = 123;
        private static int sentientId;
        private static int ordinaryId;
        private static int decayFrom;

        internal static bool IsActive => ModsConfig.IsActive(TameableEntitiesCompat.PackageId);

        internal static void Run(Func<string, Pawn> spawn)
        {
            MethodInfo get = TameableEntitiesCompat.GetConditioningMethod();
            MethodInfo set = TameableEntitiesCompat.SetConditioningMethod();
            bool patched = new[] { get, set }.All(method => method != null
                && Harmony.GetPatchInfo(method)?.Prefixes.Any(p => p.owner == Mod.HarmonyId) == true);
            Check(patched, "both utility prefixes are installed");
            if (!patched)
            {
                return;
            }

            Pawn mech = spawn("Mech_Militor");
            ThingDef original = mech.def;
            PawnKindDef originalKind = mech.kindDef;
            Faction faction = mech.Faction;
            ThingComp conditioning = ConditioningComps(mech).SingleOrDefault();
            Check(conditioning != null && original.comps.Count(IsConditioningProps) == 1, "ordinary Militor race and pawn each have one conditioning comp");
            if (conditioning == null)
            {
                return;
            }
            List<ThingComp> originalComps = mech.AllComps.ToList();
            decayFrom = Find.TickManager.TicksGame;
            SeedFields(conditioning);
            StoreAmount(mech, SeededAmount);
            Check(ReadAmount(mech) == SeededAmount, "ordinary pawn reads the seeded world amount");

            Log.Message("AUTOTEST info the next error line from SentientMechConverter (forced failure) is expected");
            bool failed;
            try
            {
                SentientMechConverter.ForceFailureForTesting = true;
                failed = !SentientMechConverter.TryConvert(mech, showMessages: false);
            }
            finally
            {
                SentientMechConverter.ForceFailureForTesting = false;
            }
            Check(failed && mech.Spawned && mech.def == original && mech.kindDef == originalKind && mech.Faction == faction,
                "forced rollback restores the race, kind, faction and spawn");
            Check(mech.AllComps.SequenceEqual(originalComps) && FieldsMatch(conditioning),
                "forced rollback restores the same conditioning comp and fields in the original sequence");
            Check(ReadAmount(mech) == SeededAmount, "forced rollback preserves the conditioning amount");

            bool converted = SentientMechConverter.TryConvert(mech, showMessages: false);
            Check(converted, "retry converts the same pawn");
            if (!converted)
            {
                return;
            }
            sentientId = mech.thingIDNumber;
            CheckLayout(mech, "converted Militor");
            Check(originalComps.Where(c => c != conditioning && !(c is CompOverseerSubject)).All(mech.AllComps.Contains),
                "successful conversion retains unrelated comp instances");
            Check(mech.drafter?.ShowDraftGizmo == true && MechanitorUtility.CanDraftMech(mech).Accepted,
                "converted Militor can be drafted");
            CheckSentientConditioning(mech, "before save");

            PawnKindDef sentientKind = mech.kindDef;
            GameInitData initData = Current.Game.InitData;
            Pawn starter = null;
            try
            {
                Current.Game.InitData = new GameInitData();
                if (SentientMechStartingPawnFactory.TryCreate(sentientKind, out starter))
                {
                    CheckLayout(starter, "prepared starter");
                }
                else
                {
                    Check(false, "ordinary Militor can be prepared as a sentient starter");
                }
            }
            finally
            {
                Current.Game.InitData = initData;
                if (starter != null)
                {
                    Find.WorldPawns.PassToWorld(starter, RimWorld.Planet.PawnDiscardDecideMode.Discard);
                }
            }
            Pawn direct = PawnGenerator.GeneratePawn(new PawnGenerationRequest(sentientKind, Faction.OfPlayer, forceGenerateNewPawn: true));
            CheckLayout(direct, "directly generated sentient Militor");
            Find.WorldPawns.PassToWorld(direct, RimWorld.Planet.PawnDiscardDecideMode.Discard);

            Pawn ordinary = spawn("Mech_Militor");
            ordinaryId = ordinary.thingIDNumber;
            ThingComp fresh = ConditioningComps(ordinary).SingleOrDefault();
            Check(fresh != null && original.comps.Count(IsConditioningProps) == 1, "the source race and fresh ordinary pawn still have one comp");
            if (fresh != null)
            {
                SeedFields(fresh);
                StoreAmount(ordinary, 0.25f);
            }
            CheckEntity(mech);
        }

        internal static void VerifyAfterLoad(Map map)
        {
            Pawn sentient = map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.thingIDNumber == sentientId);
            Check(sentient != null, "found the previously conditioned sentient pawn after reload");
            if (sentient != null)
            {
                CheckLayout(sentient, "reloaded sentient Militor");
                CheckSentientConditioning(sentient, "after reload");
            }
            Pawn ordinary = map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.thingIDNumber == ordinaryId);
            ThingComp comp = ordinary == null ? null : ConditioningComps(ordinary).SingleOrDefault();
            Check(comp != null && FieldsMatch(comp) && ReadAmount(ordinary) == 0.25f, "ordinary pawn reloads its comp fields and world record");
        }

        private static void CheckEntity(Pawn nearby)
        {
            Pawn warden = nearby.Map.mapPawns.FreeColonists.First(p => !SentientMechRegistry.IsSentient(p));
            IntVec3 cell = CellFinder.RandomClosewalkCellNear(nearby.Position, nearby.Map, 8);
            var platform = (Building_HoldingPlatform)GenSpawn.Spawn(ThingDef.Named("HoldingPlatform"), cell, nearby.Map);
            Pawn entity = PawnGenerator.GeneratePawn(PawnKindDef.Named("Fingerspike"), Faction.OfEntities);
            var holder = platform.GetDirectlyHeldThings();
            Check(holder.TryAdd(entity) && entity.IsOnHoldingPlatform, "Fingerspike can be held");
            entity.GetComp<CompHoldingPlatformTarget>().Notify_HeldOnPlatform(holder);
            Check(Utility<bool>("CanBeConditioned", entity), "held Fingerspike remains eligible for conditioning");

            warden.skills.GetSkill(SkillDefOf.Animals).Level = 10;
            warden.skills.GetSkill(SkillDefOf.Intellectual).Level = 10;
            float gained = Utility<float>("ApplyConditioning", warden, entity);
            Check(gained > 0f && ReadAmount(entity) == gained, "warden conditioning increases the held entity's amount");
            for (int i = 0; i < 25 && !Utility<bool>("IsFullyConditioned", entity); i++)
            {
                Utility<float>("ApplyConditioning", warden, entity);
            }
            bool released = Utility<bool>("ReleaseAsAlly", entity);
            platform.EjectContents();
            Check(released && entity.Spawned && entity.Faction == Faction.OfPlayer && EntityTabPawns().Contains(entity),
                "conditioned Fingerspike can be released as an ally and appears in the Entities tab");
        }

        private static void CheckSentientConditioning(Pawn pawn, string when)
        {
            Check(ReadAmount(pawn) == 0f && !EntityTabPawns().Contains(pawn), when + ": no effective conditioning or Entities entry");
            Check(pawn.thinker.MainThinkTree == pawn.RaceProps.thinkTreeMain, when + ": uses the sentient think tree");
            TameableEntitiesCompat.SetConditioningMethod().Invoke(null, new object[] { pawn, 0f });
            object world = WorldComponent();
            float stored = (float)AccessTools.Method(world.GetType(), "GetConditioning").Invoke(world, new object[] { pawn });
            Check(stored == SeededAmount && pawn.Faction == Faction.OfPlayer, when + ": setter preserves the world record and player faction");
        }

        private static void CheckLayout(Pawn pawn, string label)
        {
            Check(SentientMechRegistry.IsSentient(pawn) && !ConditioningComps(pawn).Any() && !pawn.def.comps.Any(IsConditioningProps)
                && pawn.AllComps.OfType<CompSentientRecharge>().Count() == 1, label + " has no conditioning comp and one recharge comp");
        }

        private static bool IsConditioningProps(CompProperties props) => TameableEntitiesCompat.IsConditioningComp(CompSignature.Of(props));
        private static IEnumerable<ThingComp> ConditioningComps(Pawn pawn) => pawn.AllComps.Where(c => IsConditioningProps(c.props));
        private static float ReadAmount(Pawn pawn) => (float)TameableEntitiesCompat.GetConditioningMethod().Invoke(null, new object[] { pawn });
        private static Type UtilityType => TameableEntitiesCompat.GetConditioningMethod().DeclaringType;
        private static T Utility<T>(string method, params object[] args) => (T)AccessTools.Method(UtilityType, method).Invoke(null, args);
        private static object WorldComponent() => AccessTools.PropertyGetter(UtilityType, "Component").Invoke(null, null);

        private static void StoreAmount(Pawn pawn, float amount)
        {
            object world = WorldComponent();
            AccessTools.Method(world.GetType(), "SetConditioning").Invoke(world, new object[] { pawn, amount });
        }

        private static IEnumerable<Pawn> EntityTabPawns()
        {
            Type tab = UtilityType.Assembly.GetType("TameableAnomalies.MainTabs.MainTabWindow_Entities", throwOnError: true);
            return (IEnumerable<Pawn>)AccessTools.PropertyGetter(tab, "Pawns").Invoke(Activator.CreateInstance(tab), null);
        }

        private static void SeedFields(ThingComp comp)
        {
            Type type = comp.GetType();
            AccessTools.Field(type, "LastReleasedTick").SetValue(comp, ReleasedTick);
            AccessTools.Field(type, "ConditionMode").SetValue(comp, true);
            AccessTools.Field(type, "ConditionDecayFrom").SetValue(comp, decayFrom);
        }

        private static bool FieldsMatch(ThingComp comp)
        {
            Type type = comp.GetType();
            return (int)AccessTools.Field(type, "LastReleasedTick").GetValue(comp) == ReleasedTick
                && (bool)AccessTools.Field(type, "ConditionMode").GetValue(comp)
                && (int)AccessTools.Field(type, "ConditionDecayFrom").GetValue(comp) == decayFrom;
        }

        private static void Check(bool condition, string what) => MechSentienceAutoTest.Check(condition, "Tameable Entities: " + what);
    }
}
#endif
