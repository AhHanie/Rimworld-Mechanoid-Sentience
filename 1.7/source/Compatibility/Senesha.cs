using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Mechanoid_Sentience
{
    public enum SeneshaFeature
    {
        Service,
        TrainingVoice,
        Wash,
        Equipment,
        Cleanup,
        Appearance,
        EnergyModule,
        Ideology
    }

    public enum SeneshaSiteKind
    {
        Identity,
        JobArgument,
        JobOfDriver,
        CanWorkOriginal
    }

    public static class SeneshaCompat
    {
        public const string PackageId = "colony.steward";
        public const string OriginalRaceDefName = "CSM_Paradicare";
        public const string WardenJobName = "CSM_ParadicareWardenTalk";
        private const string Namespace = "ColonyServiceMechs.";

        private const int FallbackConstruction = 11;
        private const int FallbackSocial = 14;
        private const int FallbackAnimals = 13;
        private const int FallbackCrafting = 10;
        private const int FallbackMelee = 10;

        private struct Site
        {
            public MethodBase Method;
            public SeneshaSiteKind Kind;
            public MethodInfo Callee;
            public int ExpectedCalls;
            public SeneshaFeature Feature;
            public string Label;
        }

        private static bool? active;
        private static bool bound;
        private static ThingDef originalRace;
        private static ThingDef cloneRace;
        private static Assembly seneshaAssembly;
        private static Type serviceGiverInterface;
        private static MethodInfo isParadicare;
        private static MethodInfo canWork;
        private static readonly Dictionary<MethodBase, Site> sites = new Dictionary<MethodBase, Site>();
        private static readonly HashSet<SeneshaFeature> boundFeatures = new HashSet<SeneshaFeature>();
        private static readonly Dictionary<string, MethodBase> members = new Dictionary<string, MethodBase>();
        private static Func<Pawn, Thing, FloatMenuOption> draftedOption;
        private static Func<Pawn, Ideo> desiredIdeology;

        public static readonly Dictionary<SeneshaFeature, string> BindFailures = new Dictionary<SeneshaFeature, string>();

        public static bool IsActive
        {
            get
            {
                if (active == null)
                {
                    active = ModsConfig.IsActive(PackageId);
                    if (active.Value)
                    {
                        Bind();
                    }
                }
                return active.Value;
            }
        }

        public static bool Has(SeneshaFeature feature)
        {
            return IsActive && boundFeatures.Contains(feature);
        }

        internal static IEnumerable<MethodBase> SiteMethods
        {
            get
            {
                return IsActive ? sites.Keys.ToList() : new List<MethodBase>();
            }
        }

        internal static MethodBase Member(string key)
        {
            return IsActive && members.TryGetValue(key, out MethodBase method) ? method : null;
        }

        public static void Bind()
        {
            if (bound)
            {
                return;
            }
            bound = true;
            sites.Clear();
            boundFeatures.Clear();
            members.Clear();
            BindFailures.Clear();
            try
            {
                BindCore();
            }
            catch (Exception ex)
            {
                BindFailures[SeneshaFeature.Service] = "unexpected " + ex.GetType().Name + ": " + ex.Message;
                sites.Clear();
                boundFeatures.Clear();
            }
            foreach (KeyValuePair<SeneshaFeature, string> failure in BindFailures)
            {
                Log.Warning("[Mechanoid Sentience] SENESHA is active but part of its API changed (" + failure.Value + "). "
                    + DisabledText(failure.Key) + " The rest of the mod, and awakened mechanoids in general, are not affected.");
            }
        }

        private static string DisabledText(SeneshaFeature feature)
        {
            switch (feature)
            {
                case SeneshaFeature.Service: return "An awakened SENESHA is an ordinary colonist and does not use SENESHA's service jobs.";
                case SeneshaFeature.TrainingVoice: return "An awakened SENESHA speaks to animals through the vanilla rules.";
                case SeneshaFeature.Wash: return "An awakened SENESHA does not wash prisoners.";
                case SeneshaFeature.Equipment: return "An awakened SENESHA is not issued the baton and cannot equip it.";
                case SeneshaFeature.Cleanup: return "The prisoner care cleanup check does not cover an awakened SENESHA.";
                case SeneshaFeature.Appearance: return "An awakened SENESHA has no appearance variants.";
                case SeneshaFeature.EnergyModule: return "An awakened SENESHA cannot install the power module.";
                default: return "Warden conversion by an awakened SENESHA uses its own ideology.";
            }
        }

        private static Type SeneshaType(string name)
        {
            return AccessTools.TypeByName(Namespace + name);
        }

        private static MethodInfo SeneshaMethod(string type, string method, params Type[] parameters)
        {
            Type t = SeneshaType(type);
            return t == null ? null : AccessTools.DeclaredMethod(t, method, parameters);
        }

        private static void BindCore()
        {
            bool service = BindServiceGroup();
            if (isParadicare != null && canWork != null)
            {
                BindIdentitySites(service);
            }
            BindOptionalPostfixes();
            BindStartingSkills();
        }

        private static bool BindServiceGroup()
        {
            Type utility = SeneshaType("ParadicareWorkUtility");
            seneshaAssembly = utility?.Assembly;
            isParadicare = SeneshaMethod("ParadicareWorkUtility", "IsParadicare", typeof(Pawn));
            canWork = SeneshaMethod("ParadicareWorkUtility", "CanWork", typeof(Pawn));
            serviceGiverInterface = SeneshaType("IParadicareWorkGiver");
            if (seneshaAssembly == null || isParadicare == null || canWork == null || serviceGiverInterface == null
                || isParadicare.ReturnType != typeof(bool) || canWork.ReturnType != typeof(bool))
            {
                BindFailures[SeneshaFeature.Service] = "ParadicareWorkUtility.IsParadicare/CanWork or IParadicareWorkGiver is missing";
                return false;
            }

            var service = new List<Site>
            {
                MakeSite(SeneshaFeature.Service, "ParadicareWorkUtility", "CanWork", null, SeneshaSiteKind.Identity, isParadicare, 1),
                MakeSite(SeneshaFeature.Service, "ServiceMechPolicy", "FreeDraftControl", null, SeneshaSiteKind.CanWorkOriginal, canWork, 1),
                MakeSite(SeneshaFeature.Service, "SeneshaWorkPolicy", "AllowsJob", null, SeneshaSiteKind.JobArgument, isParadicare, 1),
                MakeSite(SeneshaFeature.Service, "Patch_SeneshaWorkSettingsContinuation", "Postfix", null, SeneshaSiteKind.JobOfDriver, isParadicare, 1),
                MakeSite(SeneshaFeature.Service, "Patch_ParadicareNursingPatientEligibility", "Prefix", null, SeneshaSiteKind.JobOfDriver, isParadicare, 1),
                MakeSite(SeneshaFeature.Service, "Patch_ParadicareDraftedRangedRepair", "Prefix", null, SeneshaSiteKind.CanWorkOriginal, canWork, 1)
            };
            MethodInfo native = SeneshaMethod("ParadicareRepairOrderUtility", "IsNativeRepair", typeof(Pawn), typeof(Job));
            MethodInfo replan = SeneshaMethod("ParadicareRepairOrderUtility", "ReplanRestoredJob", typeof(Pawn));
            MethodInfo drafted = SeneshaMethod("ParadicareRepairOrderUtility", "DraftedOption", typeof(Pawn), typeof(Thing));
            MethodInfo provider = AccessTools.DeclaredMethod(typeof(FloatMenuOptionProvider_DraftedRepair), "GetSingleOptionFor", new[] { typeof(Thing), typeof(FloatMenuContext) });
            if (native == null || replan == null || drafted == null || provider == null
                || native.ReturnType != typeof(bool) || replan.ReturnType != typeof(bool) || drafted.ReturnType != typeof(FloatMenuOption))
            {
                BindFailures[SeneshaFeature.Service] = "ParadicareRepairOrderUtility.IsNativeRepair/ReplanRestoredJob/DraftedOption or the drafted repair option provider is missing";
                return false;
            }
            if (!Validate(SeneshaFeature.Service, service))
            {
                return false;
            }
            members["IsNativeRepair"] = native;
            members["ReplanRestoredJob"] = replan;
            members["DraftedRepairProvider"] = provider;
            draftedOption = (Func<Pawn, Thing, FloatMenuOption>)Delegate.CreateDelegate(typeof(Func<Pawn, Thing, FloatMenuOption>), drafted);
            boundFeatures.Add(SeneshaFeature.Service);
            return true;
        }

        private static void BindIdentitySites(bool serviceBound)
        {
            if (serviceBound)
            {
                Validate(SeneshaFeature.TrainingVoice, new List<Site>
                {
                    MakeSite(SeneshaFeature.TrainingVoice, "Patch_ParadicareTrainingVoice", "Prefix", null, SeneshaSiteKind.Identity, isParadicare, 1)
                });
                Validate(SeneshaFeature.Wash, new List<Site>
                {
                    MakeSite(SeneshaFeature.Wash, "ParadicarePrisonerWashEligibility", "Prefix", null, SeneshaSiteKind.JobOfDriver, isParadicare, 1),
                    MakeSite(SeneshaFeature.Wash, "ParadicarePrisonerWashDistance", "Prefix", null, SeneshaSiteKind.JobOfDriver, isParadicare, 1)
                });
            }
            Validate(SeneshaFeature.Equipment, new List<Site>
            {
                MakeSite(SeneshaFeature.Equipment, "ParadicareEquipmentUtility", "MayEquip", null, SeneshaSiteKind.Identity, isParadicare, 1),
                MakeSite(SeneshaFeature.Equipment, "CompParadicareEquipment", "TryIssueBaton", null, SeneshaSiteKind.Identity, isParadicare, 1),
                MakeSite(SeneshaFeature.Equipment, "Patch_SeneshaBatonAfterFactionChange", "Postfix", null, SeneshaSiteKind.Identity, isParadicare, 1)
            });
            Validate(SeneshaFeature.Cleanup, new List<Site>
            {
                MakeSite(SeneshaFeature.Cleanup, "PrisonCleanupUtility", "ShouldAbortCleanup", null, SeneshaSiteKind.Identity, isParadicare, 1)
            });
        }

        private static void BindOptionalPostfixes()
        {
            MethodInfo appearance = SeneshaMethod("ParadicareAppearanceUtility", "IsParadicare", typeof(Pawn));
            if (appearance != null && appearance.ReturnType == typeof(bool))
            {
                members["AppearancePredicate"] = appearance;
                boundFeatures.Add(SeneshaFeature.Appearance);
            }
            else
            {
                BindFailures[SeneshaFeature.Appearance] = "ParadicareAppearanceUtility.IsParadicare(Pawn) is missing";
            }

            MethodInfo installer = SeneshaMethod("PowerEfficiencyUtility", "IsEligibleInstaller", typeof(Pawn));
            if (installer != null && installer.ReturnType == typeof(bool))
            {
                members["IsEligibleInstaller"] = installer;
                boundFeatures.Add(SeneshaFeature.EnergyModule);
            }
            else
            {
                BindFailures[SeneshaFeature.EnergyModule] = "PowerEfficiencyUtility.IsEligibleInstaller(Pawn) is missing";
            }

            MethodInfo desired = SeneshaMethod("ParadicareWardenUtility", "DesiredIdeology", typeof(Pawn));
            if (desired != null && typeof(Ideo).IsAssignableFrom(desired.ReturnType))
            {
                desiredIdeology = (Func<Pawn, Ideo>)Delegate.CreateDelegate(typeof(Func<Pawn, Ideo>), desired);
                boundFeatures.Add(SeneshaFeature.Ideology);
            }
            else
            {
                BindFailures[SeneshaFeature.Ideology] = "ParadicareWardenUtility.DesiredIdeology(Pawn) is missing";
            }
        }

        private static Site MakeSite(SeneshaFeature feature, string type, string method, Type[] parameters, SeneshaSiteKind kind, MethodInfo callee, int expectedCalls)
        {
            Type t = SeneshaType(type);
            MethodBase target = null;
            if (t != null)
            {
                target = parameters == null ? AccessTools.DeclaredMethod(t, method) : AccessTools.DeclaredMethod(t, method, parameters);
            }
            return new Site { Method = target, Kind = kind, Callee = callee, ExpectedCalls = expectedCalls, Feature = feature, Label = type + "." + method };
        }

        private static bool Validate(SeneshaFeature feature, List<Site> group)
        {
            var problems = new List<string>();
            foreach (Site site in group)
            {
                if (site.Method == null)
                {
                    problems.Add(site.Label + " is missing");
                    continue;
                }
                int calls = MechanoidUpgradesCompat.CountCalls(site.Method, site.Callee.DeclaringType, site.Callee.Name);
                if (calls != site.ExpectedCalls)
                {
                    problems.Add(site.Label + " calls " + site.Callee.Name + " " + calls + " times (expected " + site.ExpectedCalls + ")");
                }
                ParameterInfo[] parameters = site.Method.GetParameters();
                if (site.Kind == SeneshaSiteKind.JobArgument && (parameters.Length < 2 || parameters[1].ParameterType != typeof(Job) || !site.Method.IsStatic))
                {
                    problems.Add(site.Label + " has no job as its second argument");
                }
                if (site.Kind == SeneshaSiteKind.JobOfDriver && (parameters.Length < 1 || parameters[0].ParameterType != typeof(JobDriver) || !site.Method.IsStatic))
                {
                    problems.Add(site.Label + " has no job driver as its first argument");
                }
            }
            if (problems.Count > 0)
            {
                BindFailures[feature] = string.Join("; ", problems);
                return false;
            }
            foreach (Site site in group)
            {
                sites[site.Method] = site;
            }
            boundFeatures.Add(feature);
            return true;
        }

        internal static void Reset()
        {
            originalRace = null;
            cloneRace = null;
        }

        internal static void Record(ThingDef original, ThingDef clone)
        {
            if (original == null || clone == null || original.defName != OriginalRaceDefName || !IsFromSenesha(original))
            {
                return;
            }
            originalRace = original;
            cloneRace = clone;
        }

        private static bool IsFromSenesha(ThingDef def)
        {
            return string.Equals(def.modContentPack?.PackageId, PackageId, StringComparison.OrdinalIgnoreCase);
        }

        public static ThingDef OriginalRace => originalRace;

        public static ThingDef CloneRace => cloneRace;

        public static bool IsClone(Pawn pawn)
        {
            return cloneRace != null && pawn != null && pawn.def == cloneRace;
        }

        public static bool IsOriginal(Pawn pawn)
        {
            return pawn != null && pawn.def != null && pawn.def.defName == OriginalRaceDefName;
        }

        public static bool IsOriginalRace(ThingDef def)
        {
            return originalRace != null && def == originalRace;
        }

        public static bool IsServiceIdentity(Pawn pawn)
        {
            return IsOriginal(pawn) || IsClone(pawn);
        }

        public static bool IsServiceIdentityForJob(Pawn pawn, Job job)
        {
            return IsOriginal(pawn) || (IsClone(pawn) && IsServiceJob(job));
        }

        public static bool CanWorkOriginalOnly(Pawn pawn)
        {
            return IsOriginal(pawn) && pawn.Spawned && !pawn.Dead && !pawn.Downed && pawn.Faction == Faction.OfPlayer;
        }

        public static bool IsServiceJob(Job job)
        {
            if (job == null || job.def == null || seneshaAssembly == null)
            {
                return false;
            }
            WorkGiverDef giver = job.workGiverDef;
            if (giver != null && giver.giverClass != null && serviceGiverInterface != null && serviceGiverInterface.IsAssignableFrom(giver.giverClass))
            {
                return true;
            }
            return job.def.driverClass != null && job.def.driverClass.Assembly == seneshaAssembly;
        }

        public static Ideo ConversionIdeo(Pawn reader, Ideo current)
        {
            if (desiredIdeology == null || !IsClone(reader) || !ModsConfig.IdeologyActive)
            {
                return current;
            }
            Job job = reader.CurJob;
            if (job == null || job.def == null || job.def.defName != WardenJobName)
            {
                return current;
            }
            return desiredIdeology(job.targetA.Pawn) ?? current;
        }

        public static FloatMenuOption DraftedRepairOption(Pawn worker, Thing clicked)
        {
            return draftedOption == null ? null : draftedOption(worker, clicked);
        }

        private static Dictionary<string, int> startingSkills;

        private static void BindStartingSkills()
        {
            startingSkills = new Dictionary<string, int>();
            Type utility = SeneshaType("ParadicareWorkUtility");
            string[] names = { "ConstructionSkillLevel", "SocialSkillLevel", "AnimalsSkillLevel", "CraftingSkillLevel", "MeleeSkillLevel" };
            int[] fallbacks = { FallbackConstruction, FallbackSocial, FallbackAnimals, FallbackCrafting, FallbackMelee };
            for (int i = 0; i < names.Length; i++)
            {
                FieldInfo field = utility == null ? null : AccessTools.Field(utility, names[i]);
                object value = field != null && field.IsLiteral && field.FieldType == typeof(int) ? field.GetRawConstantValue() : null;
                startingSkills[names[i]] = value is int level ? level : fallbacks[i];
            }
        }

        public static List<SpecialtySkill> StartingSkills(ThingDef race)
        {
            var result = new List<SpecialtySkill>();
            if (!IsOriginalRace(race))
            {
                return result;
            }
            if (startingSkills == null)
            {
                BindStartingSkills();
            }
            AddSkill(result, SkillDefOf.Construction, startingSkills["ConstructionSkillLevel"], true);
            AddSkill(result, SkillDefOf.Social, startingSkills["SocialSkillLevel"], false);
            AddSkill(result, SkillDefOf.Animals, startingSkills["AnimalsSkillLevel"], false);
            AddSkill(result, SkillDefOf.Crafting, startingSkills["CraftingSkillLevel"], false);
            AddSkill(result, SkillDefOf.Melee, startingSkills["MeleeSkillLevel"], false);
            return result;
        }

        private static void AddSkill(List<SpecialtySkill> list, SkillDef skill, int level, bool primary)
        {
            if (skill != null)
            {
                list.Add(new SpecialtySkill(skill, Math.Max(0, Math.Min(20, level)), primary));
            }
        }

        internal static void ShareBodyGraphics(PawnKindDef original, PawnKindDef clone)
        {
            if (original?.lifeStages == null || clone?.lifeStages == null || !IsFromSenesha(original.race) || original.race.defName != OriginalRaceDefName)
            {
                return;
            }
            for (int i = 0; i < original.lifeStages.Count && i < clone.lifeStages.Count; i++)
            {
                if (original.lifeStages[i]?.bodyGraphicData != null && clone.lifeStages[i] != null)
                {
                    clone.lifeStages[i].bodyGraphicData = original.lifeStages[i].bodyGraphicData;
                }
            }
        }

        internal static int PreferServiceWorkGivers()
        {
            if (!Has(SeneshaFeature.Service))
            {
                return 0;
            }
            int changed = 0;
            foreach (WorkTypeDef workType in DefDatabase<WorkTypeDef>.AllDefsListForReading)
            {
                List<WorkGiverDef> givers = workType.workGiversByPriority;
                if (givers == null || !givers.Any(IsServiceGiver))
                {
                    continue;
                }
                List<WorkGiverDef> ordered = givers.OrderByDescending(g => g.priorityInType).ThenByDescending(g => IsServiceGiver(g) ? 1 : 0).ToList();
                if (!ordered.SequenceEqual(givers))
                {
                    givers.Clear();
                    givers.AddRange(ordered);
                    changed++;
                }
            }
            return changed;
        }

        public static bool IsServiceGiver(WorkGiverDef giver)
        {
            return giver != null && giver.giverClass != null && serviceGiverInterface != null && serviceGiverInterface.IsAssignableFrom(giver.giverClass);
        }

        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            if (!sites.TryGetValue(original, out Site site))
            {
                return instructions;
            }
            MethodInfo replacement;
            switch (site.Kind)
            {
                case SeneshaSiteKind.Identity:
                    replacement = AccessTools.Method(typeof(SeneshaCompat), nameof(IsServiceIdentity));
                    break;
                case SeneshaSiteKind.CanWorkOriginal:
                    replacement = AccessTools.Method(typeof(SeneshaCompat), nameof(CanWorkOriginalOnly));
                    break;
                default:
                    replacement = AccessTools.Method(typeof(SeneshaCompat), nameof(IsServiceIdentityForJob));
                    break;
            }
            FieldInfo driverJob = AccessTools.Field(typeof(JobDriver), nameof(JobDriver.job));
            var list = new List<CodeInstruction>(instructions);
            int replaced = 0;
            for (int i = 0; i < list.Count; i++)
            {
                CodeInstruction call = list[i];
                if ((call.opcode != OpCodes.Call && call.opcode != OpCodes.Callvirt) || !(call.operand is MethodInfo called) || called != site.Callee)
                {
                    continue;
                }
                var emitted = new List<CodeInstruction>();
                if (site.Kind == SeneshaSiteKind.JobArgument)
                {
                    emitted.Add(new CodeInstruction(OpCodes.Ldarg_1));
                }
                else if (site.Kind == SeneshaSiteKind.JobOfDriver)
                {
                    emitted.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    emitted.Add(new CodeInstruction(OpCodes.Ldfld, driverJob));
                }
                emitted.Add(new CodeInstruction(OpCodes.Call, replacement));
                emitted[0].labels.AddRange(call.labels);
                emitted[0].blocks.AddRange(call.blocks);
                list.RemoveAt(i);
                list.InsertRange(i, emitted);
                i += emitted.Count - 1;
                replaced++;
            }
            if (replaced != site.ExpectedCalls)
            {
                Log.Warning("[Mechanoid Sentience] SENESHA " + site.Label + " was adapted at " + replaced + " places (expected " + site.ExpectedCalls + ").");
            }
            return list;
        }
    }
}
