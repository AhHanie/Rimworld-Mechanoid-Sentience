#if DEBUG
using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Mechanoid_Sentience
{
    internal static class CombatCompatibilityAutoTest
    {
        private const string Vco = "VanillaCombatOverhaul.";
        private const string MeleeMode = "VMM_VanillaMeleeModes.Comps.VMM_PawnCompMeleeMode";
        private const string HandDrawer = "ShowMeYourHands.HandDrawer";
        private const string VefAbilities = "VEF.Abilities.CompAbilities";
        private const string LoadoutJob = Vco + "JobGiver_Loadout";
        private static readonly (string Comp, string Member, string Setter, string Value)[] modes =
        {
            (Vco + "CompFireMode", "Mode", "SetMode", "Precision"),
            (Vco + "CompHeightTarget", "TargetingMode", "SetTargetingMode", "Bottom"),
            (MeleeMode, "curMode", null, "Guard")
        };

        private static Type[] sharedTypes = Array.Empty<Type>();
        private static Type[] cloneOnlyTypes = Array.Empty<Type>();
        private static int convertedId;
        private static int weaponId;
        private static object loadoutId;
        private static float suppressionApplied;
        private static bool wasDraftedForHandsCheck;

        internal static void CheckSubcoreChassis(Func<string, Pawn> spawn)
        {
            Pawn lancer = spawn("Mech_Lancer");
            ThingWithComps primary = lancer.equipment.Primary;
            SubcoreRecords.Set(lancer, new InstalledSubcore { Tier = SubcoreTier.High });
            Check(SentientMechConverter.TryConvert(lancer, showMessages: false)
                && primary != null && lancer.equipment.Primary == primary, "Subcore Legacy keeps the Lancer's integrated primary");

            var handheld = (ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("Gun_Autopistol"));
            var taggedCopy = (ThingWithComps)ThingMaker.MakeThing(primary.def);
            Check(!SentientMechWeaponRules.MayEquip(lancer, handheld) && !SentientMechWeaponRules.MayEquip(lancer, taggedCopy),
                "Subcore Legacy rejects handheld gear and a matching tagged weapon from outside generation");
            lancer.equipment.AddEquipment(taggedCopy);
            Check(lancer.equipment.Primary == primary && !lancer.equipment.Contains(taggedCopy),
                "Subcore Legacy rejects tagged gear at the equipment tracker");
            taggedCopy.Destroy();

            var request = new PawnGenerationRequest(lancer.kindDef, Faction.OfPlayer, forceGenerateNewPawn: true);
            Pawn generated = PawnGenerator.GeneratePawn(request);
            Check(generated.equipment.Primary != null && SentientMechUtility.IsLockedWeapon(generated, generated.equipment.Primary),
                "Subcore Legacy directly generates a Lancer with its integrated gun");
            Find.WorldPawns.PassToWorld(generated, RimWorld.Planet.PawnDiscardDecideMode.Discard);

            Pawn fabricor = spawn("Mech_Fabricor");
            Pawn paramedic = spawn("Mech_Paramedic");
            Check(SentientMechConverter.TryConvert(fabricor, showMessages: false)
                && SentientMechConverter.TryConvert(paramedic, showMessages: false), "Subcore Legacy awakens naturally high-tier utility mechs");
            Check(!fabricor.WorkTypeIsDisabled(WorkTypeDefOf.Crafting) && SentientMechWeaponRules.MayEquip(fabricor, handheld),
                "Subcore Legacy gives the Fabricor crafting work and a handheld grip");
            Check(!paramedic.WorkTypeIsDisabled(WorkTypeDefOf.Doctor)
                && paramedic.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                && !SentientMechWeaponRules.MayEquip(paramedic, handheld),
                "Subcore Legacy lets the Paramedic use medical tools and reserves its weapon mount for built-in gear");
            handheld.Destroy();
        }

        internal static void Run(Func<string, Pawn> spawn)
        {
            bool hands = ModsConfig.IsActive("Mlie.ShowMeYourHands");
            bool vco = ModsConfig.IsActive(VanillaCombatOverhaulCompat.PackageId);
            bool melee = ModsConfig.IsActive("Aliza.VanillaMeleeModes");
            bool vef = ModsConfig.IsActive("OskarPotocki.VanillaFactionsExpanded.Core");
            Log.Message("AUTOTEST info combat mods Show Me Your Hands=" + hands + ", Vanilla Combat Overhaul=" + vco
                + ", Vanilla Melee Modes=" + melee + ", Vanilla Expanded Framework=" + vef);
            ThinkNode loadout = CheckThinkTrees(vco);
            if (!hands && !vco && !melee && !vef)
            {
                return;
            }

            foreach (string defName in new[] { "Mech_CentipedeBlaster", "Mech_Pikeman" })
            {
                ThingDef source = ThingDef.Named(defName);
                ThingDef clone = SentientMechRegistry.SentientOf(source);
                CompProperties[] sourceBefore = source.comps.ToArray();
                CompProperties[] cloneBefore = clone.comps.ToArray();
                var problems = CompListComparer.FindProblems(source.comps, clone.comps,
                    signature => SentientCompRules.IsRemovedFromSentient(DeadMansSwitchCompat.KindOfSentient(clone), signature));
                Check(problems.Count == 0, defName + " comp coverage and constraints pass validation. " + string.Join(" ", problems));
                Check(sourceBefore.Zip(source.comps, ReferenceEquals).All(same => same)
                    && cloneBefore.Zip(clone.comps, ReferenceEquals).All(same => same)
                    && source.comps.Count == sourceBefore.Length && clone.comps.Count == cloneBefore.Length,
                    defName + " comparison preserves comp property instances and order");
            }

            sharedTypes = new[] { hands ? HandDrawer : null, vco ? Vco + "CompFireMode" : null,
                vco ? Vco + "CompHeightTarget" : null, melee ? MeleeMode : null }.Where(name => name != null)
                .Select(AccessTools.TypeByName).ToArray();
            cloneOnlyTypes = new[] { vco ? Vco + "CompSuppression" : null, vco ? Vco + "CompLoadout" : null, vef ? VefAbilities : null }
                .Where(name => name != null).Select(AccessTools.TypeByName).ToArray();
            bool resolved = sharedTypes.Concat(cloneOnlyTypes).All(type => type != null);
            Check(resolved, "active combat comp types resolve from the installed mods");
            if (!resolved)
            {
                return;
            }

            Pawn pawn = spawn("Mech_CentipedeBlaster");
            ThingComp[] shared = sharedTypes.Select(type => Comp(pawn, type)).ToArray();
            Check(shared.All(comp => comp != null) && cloneOnlyTypes.All(type => Comp(pawn, type) == null),
                "original Centipede has the shared comps");
            SetModes(pawn);
            ThingWithComps primary = pawn.equipment.Primary;
            if (!SentientMechConverter.TryConvert(pawn, showMessages: false))
            {
                Check(false, "Centipede conversion succeeded");
                return;
            }
            Check(shared.SequenceEqual(sharedTypes.Select(type => Comp(pawn, type))), "conversion reused every shared combat comp instance");
            Check(primary != null && ReferenceEquals(primary, pawn.equipment.Primary), "conversion preserved the built-in primary");
            CheckModes(pawn, "conversion");
            CheckLiveComps(pawn, "converted Centipede");
            convertedId = pawn.thingIDNumber;
            weaponId = primary?.thingIDNumber ?? 0;

            Pawn rolledBack = spawn("Mech_Pikeman");
            ThingDef originalDef = rolledBack.def;
            ThingWithComps originalWeapon = rolledBack.equipment.Primary;
            ThingComp[] originalComps = rolledBack.AllComps.ToArray();
            Log.Message("AUTOTEST info the next error line from SentientMechConverter (forced failure) is expected");
            SentientMechConverter.ForceFailureForTesting = true;
            try
            {
                Check(!SentientMechConverter.TryConvert(rolledBack, showMessages: false) && rolledBack.def == originalDef
                    && originalComps.SequenceEqual(rolledBack.AllComps) && ReferenceEquals(originalWeapon, rolledBack.equipment.Primary),
                    "forced rollback restored the Pikeman's original comp instances and equipment");
            }
            finally
            {
                SentientMechConverter.ForceFailureForTesting = false;
            }

            PawnKindDef kind = PawnKindDef.Named("Mech_Pikeman");
            SentientMechRegistry.TryGetSentient(kind.race, kind, out _, out PawnKindDef sentientKind);
            Pawn generated = PawnGenerator.GeneratePawn(new PawnGenerationRequest(sentientKind, Faction.OfPlayer, forceGenerateNewPawn: true));
            CheckLiveComps(generated, "directly generated sentient Pikeman");
            Find.WorldPawns.PassToWorld(generated, RimWorld.Planet.PawnDiscardDecideMode.Discard);

            CheckGizmos(pawn);
            SetModes(pawn);
            if (vco)
            {
                AssignLoadoutAndCheckJob(pawn, loadout);
                CheckSwaps(pawn, spawn);
                ThingComp suppression = Comp(pawn, Vco + "CompSuppression");
                float threshold = (float)AccessTools.Property(suppression.GetType(), "Threshold").GetValue(suppression);
                AccessTools.Method(suppression.GetType(), "AddSuppression").Invoke(suppression, new object[] { threshold * 1.25f, pawn.Position });
                suppressionApplied = (float)AccessTools.Property(suppression.GetType(), "Level").GetValue(suppression);
                Check(suppressionApplied > threshold, "native VCO suppression builds on the sentient pawn");
            }
        }

        private static ThinkNode CheckThinkTrees(bool vco)
        {
            ThinkTreeDef sentient = DefDatabase<ThinkTreeDef>.GetNamed(SentientDefGenerator.MainThinkTreeName);
            ThinkNode[] jobs = sentient.thinkRoot.subNodes.OfType<ThinkNode_ConditionalColonist>()
                .SelectMany(node => node.subNodes.OfType<ThinkNode_Tagger>())
                .SelectMany(node => node.subNodes.OfType<ThinkNode_PrioritySorter>())
                .SelectMany(node => node.subNodes).Where(IsLoadoutNode).ToArray();
            Check(jobs.Length == (vco ? 1 : 0), "sentient think tree has the expected loadout job giver count (found " + jobs.Length + ")");
            ThinkTreeDef vanilla = DefDatabase<ThinkTreeDef>.GetNamed("MainColonistBehaviorCore");
            Check(vanilla.thinkRoot.ThisAndChildrenRecursive.Count(IsLoadoutNode) == (vco ? 1 : 0),
                "vanilla colonist subtree has the expected VCO loadout job giver count");
            if (!vco || jobs.Length != 1)
            {
                return null;
            }
            ThinkNode job = jobs[0];
            int index = job.parent.subNodes.IndexOf(job);
            Check(job.parent is ThinkNode_PrioritySorter && job.parent.subNodes.ElementAtOrDefault(index + 1) is JobGiver_Work,
                "sentient loadout job giver is directly before regular work in the priority sorter");
            return job;
        }

        private static bool IsLoadoutNode(ThinkNode node) => node.GetType().FullName == LoadoutJob;

        private static void AssignLoadoutAndCheckJob(Pawn pawn, ThinkNode node)
        {
            ThingComp comp = Comp(pawn, Vco + "CompLoadout");
            Type componentType = AccessTools.TypeByName(Vco + "AutoEquipPolicyComponent");
            object component = AccessTools.Property(componentType, "Current").GetValue(null);
            object policy = AccessTools.Method(componentType, "MakeNewLoadout").Invoke(component, null);
            Type policyType = policy.GetType();
            loadoutId = AccessTools.Field(policyType, "id").GetValue(policy);
            AccessTools.Field(policyType, "autoPrimary").SetValue(policy, false);
            var items = (IList)AccessTools.Field(policyType, "items").GetValue(policy);
            ThingDef gold = ThingDef.Named("Gold");
            items.Add(Activator.CreateInstance(AccessTools.TypeByName(Vco + "LoadoutItem"), gold, 2));
            AccessTools.Property(comp.GetType(), "Loadout").SetValue(comp, policy);

            Thing pickup = GenSpawn.Spawn(ThingMaker.MakeThing(gold), pawn.Position, pawn.Map);
            pickup.stackCount = 2;
            object settings = AccessTools.Property(AccessTools.TypeByName(Vco + "VCOMod"), "Settings").GetValue(null);
            var autoEquip = AccessTools.Field(settings.GetType(), "enableAutoEquip");
            var autoPrimary = AccessTools.Field(settings.GetType(), "enableAutoPrimary");
            object savedEquip = autoEquip.GetValue(settings);
            object savedPrimary = autoPrimary.GetValue(settings);
            try
            {
                autoEquip.SetValue(settings, false);
                autoPrimary.SetValue(settings, false);
                Check(node != null && node.GetPriority(pawn) == 0f && !node.TryIssueJobPackage(pawn, default).IsValid,
                    "loadout node obeys disabled loadout and auto-primary settings");
                autoEquip.SetValue(settings, true);
                Job job = node?.TryIssueJobPackage(pawn, default).Job;
                Check(job?.def == JobDefOf.TakeCountToInventory && job.targetA.Thing == pickup,
                    "inserted VCO job giver finds a reachable inventory item on the assigned sentient loadout");
                if (job?.def == JobDefOf.TakeCountToInventory)
                {
                    pawn.jobs.StartJob(job, JobCondition.InterruptForced);
                }
            }
            finally
            {
                autoEquip.SetValue(settings, savedEquip);
                autoPrimary.SetValue(settings, savedPrimary);
            }
        }

        private static void CheckSwaps(Pawn lockedPawn, Func<string, Pawn> spawn)
        {
            Pawn scyther = spawn("Mech_Scyther");
            Pawn lifter = spawn("Mech_Lifter");
            if (!SentientMechConverter.TryConvert(scyther, showMessages: false) || !SentientMechConverter.TryConvert(lifter, showMessages: false))
            {
                Check(false, "generated swap fixtures converted");
                return;
            }
            VerifySwap(scyther, "MeleeWeapon_Knife", false, "blacklisted chassis");
            VerifySwap(lockedPawn, "MeleeWeapon_Knife", false, "locked primary");
            VerifySwap(lifter, "Apparel_Duster", false, "non-weapon");
            VerifySwap(lifter, "Gun_Autopistol", true, "unlocked sentient chassis");
            Pawn human = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, mustBeCapableOfViolence: true, dontGiveWeapon: true));
            VerifySwap(human, "MeleeWeapon_Knife", true, "human colonist");
            if (sharedTypes.Any(type => type.FullName == MeleeMode))
            {
                VerifySwap(lifter, "MeleeWeapon_Knife", true, "unlocked sentient primary replacement");
                GenSpawn.Spawn(human, lifter.Position, lifter.Map);
                CheckParry(lifter, human, lockedPawn);
                human.DeSpawn();
            }
            Find.WorldPawns.PassToWorld(human, RimWorld.Planet.PawnDiscardDecideMode.Discard);
        }

        private static void CheckParry(Pawn sentient, Pawn human, Pawn attacker)
        {
            var vcoChance = AccessTools.Method(AccessTools.TypeByName(Vco + "ParryUtility"), "ParryChanceAgainst");
            Type vmmPatch = AccessTools.TypeByName("VMM_VanillaMeleeModes.Patches.Patch_Pawn_PreApplyDamage");
            var vmmCanParry = AccessTools.Method(vmmPatch, "CanParry");
            StatDef vmmChanceStat = DefDatabase<StatDef>.GetNamed("VMM_MeleeParryChance");
            foreach (Pawn defender in new[] { sentient, human })
            {
                defender.skills.GetSkill(SkillDefOf.Melee).Level = 12;
                SetModes(defender);
                float vco = (float)vcoChance.Invoke(null, new object[] { defender, attacker, 1f });
                float vmm = defender.GetStatValue(vmmChanceStat);
                Check(defender.equipment.Primary?.def.defName == "MeleeWeapon_Knife" && vco > 0f && vmm > 0f
                    && (bool)vmmCanParry.Invoke(null, new object[] { defender }),
                    (defender == human ? "human control" : "sentient mech") + " passes both native parry checks in Guard mode "
                    + "(VCO chance " + vco.ToString("P1") + ", VMM chance " + vmm.ToString("P1") + ")");
            }
        }

        private static void VerifySwap(Pawn pawn, string itemDefName, bool allowed, string label)
        {
            ThingDef def = ThingDef.Named(itemDefName);
            var candidate = (ThingWithComps)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
            ThingWithComps oldPrimary = pawn.equipment.Primary;
            Check(pawn.inventory.innerContainer.TryAdd(candidate, canMergeWithExistingStacks: false), "carried test item for " + label);
            var swap = VanillaCombatOverhaulCompat.SwapMethod;
            Check(swap != null && (bool)swap.Invoke(null, new object[] { pawn, candidate }) == allowed
                && (allowed ? pawn.equipment.Primary == candidate && !pawn.inventory.innerContainer.Contains(candidate)
                        && (oldPrimary == null || pawn.inventory.innerContainer.Contains(oldPrimary))
                    : pawn.equipment.Primary == oldPrimary && pawn.inventory.innerContainer.Contains(candidate)),
                "VCO Swap " + label + " has the expected result and item owners");
        }

        private static void CheckGizmos(Pawn pawn)
        {
            if (MechSentienceAutoTest.Headless)
            {
                return;
            }
            pawn.drafter.Drafted = true;
            try
            {
                pawn.skills.GetSkill(SkillDefOf.Shooting).Level = 20;
                pawn.skills.GetSkill(SkillDefOf.Melee).Level = 20;
                foreach (Type type in sharedTypes.Where(type => type.FullName != HandDrawer))
                {
                    Check(Comp(pawn, type).CompGetGizmosExtra().Any(), type.Name + " offers its native gizmo on a drafted sentient mech");
                }
            }
            finally
            {
                pawn.drafter.Drafted = false;
            }
        }

        internal static void PrepareHandsCheck(Pawn pawn)
        {
            ThingComp hands = Comp(pawn, HandDrawer);
            if (hands == null)
            {
                return;
            }
            Type menuPatch = AccessTools.TypeByName("ShowMeYourHands.RimWorld_MainMenuDrawer_MainMenuOnGUI");
            AccessTools.Method(menuPatch, "Postfix").Invoke(null, null);
            AccessTools.Field(hands.GetType(), "LastDrawn").SetValue(hands, -1);
            wasDraftedForHandsCheck = pawn.Drafted;
            pawn.drafter.Drafted = true;
        }

        internal static void FinishHandsCheck(Pawn pawn)
        {
            ThingComp hands = Comp(pawn, HandDrawer);
            if (hands == null)
            {
                return;
            }
            Check((int)AccessTools.Field(hands.GetType(), "LastDrawn").GetValue(hands) >= 0,
                "Show Me Your Hands drew hands on the drafted sentient mech");
            pawn.drafter.Drafted = wasDraftedForHandsCheck;
        }

        internal static void CheckBeforeSave(Map map)
        {
            if (suppressionApplied <= 0f)
            {
                return;
            }
            Pawn pawn = FindConverted(map);
            ThingComp suppression = Comp(pawn, Vco + "CompSuppression");
            Check(suppression != null && (float)AccessTools.Property(suppression.GetType(), "Level").GetValue(suppression) < suppressionApplied,
                "native VCO suppression decays during ordinary ticks");
            Check(pawn?.inventory?.Count(ThingDef.Named("Gold")) >= 2, "sentient pawn completed the VCO loadout pickup job");
        }

        internal static void CheckAfterLoad(Map map)
        {
            if (convertedId == 0)
            {
                return;
            }
            Pawn pawn = FindConverted(map);
            Check(pawn != null && pawn.equipment.Primary?.thingIDNumber == weaponId, "converted combat pawn and its weapon survived reload");
            if (pawn == null)
            {
                return;
            }
            CheckLiveComps(pawn, "reloaded Centipede");
            CheckModes(pawn, "reload");
            if (loadoutId != null)
            {
                ThingComp comp = Comp(pawn, Vco + "CompLoadout");
                object policy = AccessTools.Property(comp.GetType(), "Loadout").GetValue(comp);
                Check(policy != null && Equals(AccessTools.Field(policy.GetType(), "id").GetValue(policy), loadoutId)
                    && (int)AccessTools.Method(policy.GetType(), "CountFor").Invoke(policy, new object[] { ThingDef.Named("Gold") }) == 2,
                    "reload restores the assigned VCO loadout and its inventory target");
            }
        }

        private static Pawn FindConverted(Map map) => map.mapPawns.AllPawnsSpawned.FirstOrDefault(pawn => pawn.thingIDNumber == convertedId);

        private static void CheckLiveComps(Pawn pawn, string label)
        {
            Check(SentientMechRegistry.IsSentient(pawn) && pawn.AllComps.OfType<CompSentientRecharge>().Count() == 1
                && sharedTypes.Concat(cloneOnlyTypes).All(type => pawn.AllComps.Count(comp => comp.GetType() == type) == 1),
                label + " has one of each expected mod comp and one recharge comp");
        }

        private static void SetModes(Pawn pawn)
        {
            foreach (var mode in modes)
            {
                ThingComp comp = Comp(pawn, mode.Comp);
                if (comp == null) continue;
                var member = AccessTools.Property(comp.GetType(), mode.Member);
                object value = Enum.Parse(member.PropertyType, mode.Value);
                if (mode.Setter == null) member.SetValue(comp, value);
                else AccessTools.Method(comp.GetType(), mode.Setter).Invoke(comp, new[] { value });
            }
        }

        private static void CheckModes(Pawn pawn, string context)
        {
            foreach (var mode in modes.Where(mode => sharedTypes.Any(type => type.FullName == mode.Comp)))
            {
                ThingComp comp = Comp(pawn, mode.Comp);
                Check(comp != null && AccessTools.Property(comp.GetType(), mode.Member).GetValue(comp).ToString() == mode.Value,
                    mode.Member + " retained its nondefault value after " + context);
            }
        }

        private static ThingComp Comp(Pawn pawn, Type type) => pawn?.AllComps.FirstOrDefault(comp => comp.GetType() == type);

        private static ThingComp Comp(Pawn pawn, string name) => pawn?.AllComps.FirstOrDefault(comp => comp.GetType().FullName == name);

        private static void Check(bool ok, string test) => MechSentienceAutoTest.Check(ok, "Combat compatibility: " + test);
    }
}
#endif
