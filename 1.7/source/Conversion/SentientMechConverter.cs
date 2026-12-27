using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Mechanoid_Sentience
{
    public static class SentientMechConverter
    {
        private static readonly FieldInfo CompsField = AccessTools.Field(typeof(ThingWithComps), "comps");
        private static readonly FieldInfo CompsByTypeField = AccessTools.Field(typeof(ThingWithComps), "compsByType");
        private static readonly FieldInfo OverseerSubjectField = AccessTools.Field(typeof(Pawn), "overseerSubject");

        public static bool ForceFailureForTesting;

        public static Action<Pawn> AfterSwapForTesting;

        public static bool ForceFailureAfterProgressionForTesting;

        public static Action<Pawn> AfterProgressionForTesting;

        public static AcceptanceReport CanConvert(Pawn pawn)
        {
            return CanConvert(pawn, Faction.OfPlayer, out _, out _);
        }

        internal static bool CanDefect(Pawn pawn, Faction destination) =>
            CanConvert(pawn, destination, out _, out _).Accepted;

        private static AcceptanceReport CanConvert(Pawn pawn, Faction destination, out ThingDef sentientRace, out PawnKindDef sentientKind)
        {
            sentientRace = null;
            sentientKind = null;
            if (pawn == null || pawn.Destroyed || pawn.Dead)
            {
                return "MechanoidSentience.Reject.NoPawn".Translate();
            }
            if (!ModsConfig.BiotechActive)
            {
                return "MechanoidSentience.Reject.MissingDlc".Translate();
            }
            if (SentientMechRegistry.IsSentient(pawn))
            {
                return "MechanoidSentience.Reject.AlreadySentient".Translate(pawn.LabelShort);
            }
            if (!pawn.RaceProps.IsMechanoid)
            {
                return "MechanoidSentience.Reject.NotMechanoid".Translate(pawn.LabelShort);
            }
            if (DeadMansSwitchCompat.IsPlatformDrone(pawn))
            {
                return "MechanoidSentience.Reject.PlatformDrone".Translate(pawn.LabelShort);
            }
            if (!pawn.Spawned || pawn.Map == null)
            {
                return "MechanoidSentience.Reject.NotSpawned".Translate(pawn.LabelShort);
            }
            if (pawn.IsGestating())
            {
                return "MechanoidSentience.Reject.Gestating".Translate(pawn.LabelShort);
            }
            if (pawn.IsDeactivated())
            {
                return "MechanoidSentience.Reject.Deactivated".Translate(pawn.LabelShort);
            }
            if (!SentientMechRegistry.TryGetSentient(pawn.def, pawn.kindDef, out sentientRace, out sentientKind))
            {
                return "MechanoidSentience.Reject.Unsupported".Translate(pawn.def.LabelCap);
            }
            if (pawn.health?.hediffSet?.GetBrain() == null)
            {
                return "MechanoidSentience.Reject.NoBrain".Translate(pawn.LabelShort);
            }
            if (DeadMansSwitchCompat.IsLeaving(pawn))
            {
                return "MechanoidSentience.Reject.DmsLeaving".Translate(pawn.LabelShort);
            }
            if (LegacyGame.Active && SubcoreRecords.InstalledTier(pawn) != SubcoreTier.High)
            {
                return "MS.Legacy.RequiresHigh".Translate();
            }
            if (ModsConfig.IdeologyActive && destination == Faction.OfPlayer && destination?.ideos?.PrimaryIdeo == null)
            {
                return "MechanoidSentience.Reject.NoIdeo".Translate();
            }
            return true;
        }

        public static bool TryConvert(Pawn pawn)
        {
            return TryConvert(pawn, showMessages: true);
        }

        public static bool TryConvert(Pawn pawn, bool showMessages) =>
            TryConvert(pawn, ConversionCause.CatalystOrManual, Faction.OfPlayer, showMessages);

        internal static bool TryAwakenFromIncident(Pawn pawn) =>
            TryConvert(pawn, ConversionCause.Incident, Faction.OfPlayer, showMessages: false);

        internal static bool TryDefect(Pawn pawn, Faction destination) =>
            TryConvert(pawn, ConversionCause.Defection, destination, showMessages: false);

        private static bool TryConvert(Pawn pawn, ConversionCause cause, Faction destination, bool showMessages)
        {
            AcceptanceReport report = CanConvert(pawn, destination, out ThingDef sentientRace, out PawnKindDef sentientKind);
            if (!report.Accepted)
            {
                if (showMessages)
                {
                    Messages.Message(report.Reason, MessageTypeDefOf.RejectInput, historical: false);
                }
                return false;
            }

            InstalledSubcore core = SubcoreRecords.Get(pawn);
            ResolvedDonor donor = LegacyGame.Active ? core?.Identity?.Project(LegacyGame.Decay) : null;
            if (cause == ConversionCause.Defection && (donor == null || core.Identity.Faction != destination))
            {
                return false;
            }
            SubcoreTier tier = SubcoreRecords.InstalledTier(pawn);
            var state = new ConversionState(pawn);
            try
            {
                Convert(pawn, sentientRace, sentientKind, state, destination, donor);
            }
            catch (Exception ex)
            {
                bool completed = state.Stage == ConversionStage.Respawned;
                Log.Error("[Mechanoid Sentience] " + (completed ? "A late step after converting " : "Converting ") + pawn.ToStringSafe() + (completed ? " failed; the conversion itself is complete and the pawn is kept: " : " failed, restoring it: ") + ex);
                Rollback(pawn, state);
                if (!completed)
                {
                    if (showMessages)
                    {
                        Messages.Message("MechanoidSentience.ConversionFailed".Translate(pawn.LabelShort), pawn, MessageTypeDefOf.NegativeEvent, historical: false);
                    }
                    return false;
                }
            }
            SubcoreRecords.Set(pawn, new InstalledSubcore
            {
                Tier = tier,
                Origin = state.IdentityOrigin,
                Defected = cause == ConversionCause.Defection
            });
            RunAfterCommit(pawn, () => donor?.ApplyOpinions(pawn));
            RunAfterCommit(pawn, () => SentientMechWeaponRules.Disarm(pawn, allowDrop: true));
            RunAfterCommit(pawn, () => SentientMetalhorror.RemoveMetalhorrorImplants(pawn));
            RunAfterCommit(pawn, () => HackingExpansionCompat.RemoveDisabledHediff(pawn));
            RunAfterCommit(pawn, () => pawn.GetLord()?.Notify_PawnLost(pawn, PawnLostCondition.ForcedToJoinOtherLord));
            if (!DeadMansSwitchCompat.CanWearApparel(pawn))
            {
                RunAfterCommit(pawn, () => pawn.apparel?.DropAll(pawn.Position, forbid: false));
            }
            RunAfterCommit(pawn, () => RefreshGraphics(pawn, state));
            if (showMessages)
            {
                RunAfterCommit(pawn, () => Messages.Message("MechanoidSentience.ConversionSucceeded".Translate(pawn.LabelShort,
                    pawn.kindDef.LabelCap), pawn, MessageTypeDefOf.PositiveEvent, historical: false));
            }
            return true;
        }

        private static void Convert(Pawn pawn, ThingDef sentientRace, PawnKindDef sentientKind, ConversionState state,
            Faction destination, ResolvedDonor donor)
        {
            Map map = pawn.Map;
            DmsRaceKind dmsKind = DeadMansSwitchCompat.KindOfOriginal(pawn.def);

            pawn.TryGetComp<CompCanBeDormant>()?.WakeUp();
            if (pawn.Drafted)
            {
                pawn.drafter.Drafted = false;
            }
            DisconnectFromOverseer(pawn);
            pawn.jobs?.StopAll();

            RemoveOverseerComp(pawn, map);

            state.Stage = ConversionStage.Despawned;
            pawn.DeSpawn();

            IsekaiLevelingCompat.Progression progression = SwapToSentientDefs(pawn, sentientRace, sentientKind, dmsKind);

            AfterSwapForTesting?.Invoke(pawn);
            if (ForceFailureForTesting)
            {
                ForceFailureForTesting = false;
                throw new InvalidOperationException("Forced failure after despawn and comp reconciliation (SentientMechConverter.ForceFailureForTesting).");
            }

            state.IdentityOrigin = BuildSentientIdentity(pawn, donor);
            if (pawn.Faction != destination)
            {
                pawn.SetFaction(destination);
            }

            IsekaiLevelingCompat.ApplyProgression(pawn, progression);
            AfterProgressionForTesting?.Invoke(pawn);
            if (ForceFailureAfterProgressionForTesting)
            {
                ForceFailureAfterProgressionForTesting = false;
                throw new InvalidOperationException("Forced failure after carrying over Isekai Leveling progression (SentientMechConverter.ForceFailureAfterProgressionForTesting).");
            }

            InitializeForFaction(pawn);
            GenSpawn.Spawn(pawn, state.Cell, map, state.Rotation, WipeMode.Vanish, respawningAfterLoad: false);
            if (!pawn.Spawned || pawn.Map != map || pawn.Faction != destination)
            {
                throw new InvalidOperationException("Converted mech did not respawn with its intended faction.");
            }
            state.Stage = ConversionStage.Respawned;
        }

        private static void RunAfterCommit(Pawn pawn, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Error("[Mechanoid Sentience] A step after awakening " + pawn + " failed: " + ex);
            }
        }

        private static void RefreshGraphics(Pawn pawn, ConversionState state)
        {
            pawn.Drawer.renderer.SetAllGraphicsDirty();
            PortraitsCache.SetDirty(pawn);
            GlobalTextureAtlasManager.TryMarkPawnFrameSetDirty(pawn);
            Find.ColonistBar.MarkColonistsDirty();
            if (state.WasSelected)
            {
                Find.Selector.Select(pawn, playSound: false, forceDesignatorDeselect: false);
            }
        }

        internal static void PrepareUnspawned(Pawn pawn, ThingDef sentientRace, PawnKindDef sentientKind)
        {
            DmsRaceKind dmsKind = DeadMansSwitchCompat.KindOfOriginal(pawn.def);
            RemoveOverseerComp(pawn, null);
            IsekaiLevelingCompat.Progression progression = SwapToSentientDefs(pawn, sentientRace, sentientKind, dmsKind);
            SentientIdentityOrigin origin = BuildSentientIdentity(pawn, null);
            InitializeForFaction(pawn);
            SubcoreRecords.Set(pawn, new InstalledSubcore
            {
                Tier = LegacyGame.Active ? SubcoreTier.High : SubcoreTier.Unknown,
                Origin = origin
            });
            IsekaiLevelingCompat.ApplyProgression(pawn, progression);
            if (!SentientMechWeaponRules.Disarm(pawn, allowDrop: false))
            {
                throw new InvalidOperationException(pawn.ToStringSafe() + " could not be taken off its equipment.");
            }
            pawn.Drawer.renderer.SetAllGraphicsDirty();
            PortraitsCache.SetDirty(pawn);
            GlobalTextureAtlasManager.TryMarkPawnFrameSetDirty(pawn);
        }

        private static IsekaiLevelingCompat.Progression SwapToSentientDefs(Pawn pawn, ThingDef sentientRace, PawnKindDef sentientKind, DmsRaceKind dmsKind)
        {
            RemoveDeadMansSwitchComps(pawn, dmsKind);
            RemoveOverseerBoundComps(pawn);
            RemoveHackTargetComps(pawn);
            IsekaiLevelingCompat.Progression progression = RemoveMobRankComps(pawn);
            RemoveConditioningComps(pawn);
            pawn.def = sentientRace;
            pawn.kindDef = sentientKind;
            ReconcileComps(pawn, sentientRace);
            return progression;
        }

        private static void RemoveConditioningComps(Pawn pawn)
        {
            static bool IsConditioningComp(ThingComp comp) => TameableEntitiesCompat.IsConditioningComp(CompSignature.Of(comp?.props));

            var live = CompsField.GetValue(pawn) as List<ThingComp>;
            if (live?.Exists(IsConditioningComp) == true)
            {
                SetComps(pawn, live.FindAll(comp => !IsConditioningComp(comp)));
            }
        }

        private static SentientIdentityOrigin BuildSentientIdentity(Pawn pawn, ResolvedDonor donor)
        {
            pawn.verbTracker = new VerbTracker(pawn);
            pawn.meleeVerbs = new Pawn_MeleeVerbs(pawn);
            pawn.skills = new Pawn_SkillTracker(pawn);
            pawn.story = new Pawn_StoryTracker(pawn);
            pawn.workSettings = new Pawn_WorkSettings(pawn);
            PawnComponentsUtility.CreateInitialComponents(pawn);
            return SentientMechGenerator.Generate(pawn, LegacyGame.Active, donor);
        }

        private static void InitializeForFaction(Pawn pawn)
        {
            if (ModsConfig.IdeologyActive)
            {
                pawn.ideo.SetIdeo(pawn.Faction?.ideos?.PrimaryIdeo);
            }
            pawn.needs.AddOrRemoveNeedsAsAppropriate();
            if (pawn.Faction == Faction.OfPlayer)
            {
                VerifyNeeds(pawn);
            }

            pawn.Notify_DisabledWorkTypesChanged();
            if (pawn.Faction == Faction.OfPlayer)
            {
                pawn.workSettings.EnableAndInitialize();
                ClearSleepSchedule(pawn);
                if (pawn.playerSettings != null)
                {
                    pawn.playerSettings.hostilityResponse = HostilityResponseMode.Attack;
                }
            }
            pawn.health.capacities.Notify_CapacityLevelsDirty();
            pawn.health.hediffSet.DirtyCache();
        }

        private static void DisconnectFromOverseer(Pawn pawn)
        {
            Pawn overseer = pawn.GetOverseer();
            if (overseer == null)
            {
                return;
            }
            overseer.mechanitor?.UnassignPawnFromAnyControlGroup(pawn);
            if (overseer.relations.TryRemoveDirectRelation(PawnRelationDefOf.Overseer, pawn))
            {
                pawn.OverseerSubject?.Notify_DisconnectedFromOverseer();
            }
            overseer.mechanitor?.Notify_BandwidthChanged();
        }

        private static void RemoveOverseerComp(Pawn pawn, Map map)
        {
            if (CompsField.GetValue(pawn) is List<ThingComp> comps)
            {
                CompOverseerSubject overseerComp = comps.OfType<CompOverseerSubject>().FirstOrDefault();
                if (overseerComp != null)
                {
                    if (map != null)
                    {
                        overseerComp.PostDeSpawn(map);
                    }
                    SetComps(pawn, comps.Where(c => c != overseerComp).ToList());
                }
            }
            OverseerSubjectField.SetValue(pawn, null);
        }

        private static void RemoveDeadMansSwitchComps(Pawn pawn, DmsRaceKind kind)
        {
            if (kind != DmsRaceKind.Automatroid && kind != DmsRaceKind.HumanlikeAutomatroid)
            {
                return;
            }
            if (!(CompsField.GetValue(pawn) is List<ThingComp> live))
            {
                return;
            }
            List<ThingComp> kept = DeadMansSwitchCompat.WithoutOwnershipComps(live, kind, out List<ThingComp> removed);
            if (removed.Count == 0)
            {
                return;
            }
            SetComps(pawn, kept);
            DeadMansSwitchCompat.ClearCachedDeadManSwitch(pawn);
            Logger.Message("Removed " + removed.Count + " Dead Man's Switch comp(s) from " + pawn.ToStringSafe() + ": " + removed.Select(c => c.GetType().FullName).ToCommaList());
        }

        private static void RemoveOverseerBoundComps(Pawn pawn)
        {
            if (!(CompsField.GetValue(pawn) is List<ThingComp> live))
            {
                return;
            }
            List<ThingComp> kept = WorkModesCompat.WithoutOverseerBoundComps(live, out List<ThingComp> removed);
            if (removed.Count == 0)
            {
                return;
            }
            SetComps(pawn, kept);
            WorkModesCompat.NotifyCompsRemoved();
            Logger.Message("Removed " + removed.Count + " overseer bound comp(s) from " + pawn.ToStringSafe() + ": " + removed.Select(c => c.GetType().FullName).ToCommaList());
        }

        private static void RemoveHackTargetComps(Pawn pawn)
        {
            if (!(CompsField.GetValue(pawn) is List<ThingComp> live))
            {
                return;
            }
            List<ThingComp> kept = HackingExpansionCompat.WithoutTargetComps(live, out List<ThingComp> removed);
            if (removed.Count == 0)
            {
                return;
            }
            SetComps(pawn, kept);
            Logger.Message("Removed " + removed.Count + " Hacking Expansion hack target comp(s) from " + pawn.ToStringSafe() + ": " + removed.Select(c => c.GetType().FullName).ToCommaList());
        }

        private static IsekaiLevelingCompat.Progression RemoveMobRankComps(Pawn pawn)
        {
            if (!IsekaiLevelingCompat.IsAvailable || !(CompsField.GetValue(pawn) is List<ThingComp> live))
            {
                return null;
            }
            List<ThingComp> kept = IsekaiLevelingCompat.WithoutMobRankComps(live, out List<ThingComp> removed);
            if (removed.Count == 0)
            {
                return null;
            }
            IsekaiLevelingCompat.Progression progression = IsekaiLevelingCompat.CaptureProgression(removed);
            SetComps(pawn, kept);
            Logger.Message("Removed " + removed.Count + " Isekai Leveling creature rank comp(s) from " + pawn.ToStringSafe() + (progression != null ? ", carrying over " + progression : ", with no earned progression to carry over") + ".");
            return progression;
        }

        private static void ReconcileComps(Pawn pawn, ThingDef sentientRace)
        {
            var live = CompsField.GetValue(pawn) as List<ThingComp>;
            List<ThingComp> reconciled;
            List<ThingComp> created;
            try
            {
                reconciled = CompReconciler.Reconcile(live, sentientRace.comps, props => CreateComp(pawn, props), out created);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Could not bring the comps of " + pawn.ToStringSafe() + " in line with " + sentientRace.defName + ": " + ex.Message, ex);
            }
            SetComps(pawn, reconciled);
            if (created.Count > 0)
            {
                Logger.Message("Added " + created.Count + " comp(s) to " + pawn.ToStringSafe() + ": " + created.Select(c => c.GetType().FullName).ToCommaList());
            }
        }

        private static ThingComp CreateComp(Pawn pawn, CompProperties props)
        {
            var comp = (ThingComp)Activator.CreateInstance(props.compClass);
            comp.parent = pawn;
            comp.Initialize(props);
            comp.PostPostMake();
            return comp;
        }

        internal static void SetComps(Pawn pawn, List<ThingComp> comps)
        {
            if (comps == null || comps.Count == 0)
            {
                CompsField.SetValue(pawn, null);
                CompsByTypeField.SetValue(pawn, null);
            }
            else
            {
                CompsField.SetValue(pawn, comps);
                CompsByTypeField.SetValue(pawn, comps.GroupBy(c => c.GetType()).ToDictionary(g => g.Key, g => g.ToArray()));
            }
            pawn.compStyleable = pawn.GetComp<CompStyleable>();
            pawn.compForbiddable = pawn.GetComp<CompForbiddable>();
            pawn.compQuality = pawn.GetComp<CompQuality>();
            RimpsycheCompat.ClearCache(pawn);
        }

        private static void ClearSleepSchedule(Pawn pawn)
        {
            if (pawn.timetable == null)
            {
                return;
            }
            for (int hour = 0; hour < 24; hour++)
            {
                if (pawn.timetable.GetAssignment(hour) == TimeAssignmentDefOf.Sleep)
                {
                    pawn.timetable.SetAssignment(hour, TimeAssignmentDefOf.Anything);
                }
            }
        }

        private static void VerifyNeeds(Pawn pawn)
        {
            Pawn_NeedsTracker needs = pawn.needs;
            if (!SentientMechNeeds.HasExactlyAllowedNeeds(needs))
            {
                Log.Error("[Mechanoid Sentience] " + pawn.ToStringSafe() + " should have exactly mood, recreation, beauty and mech energy but has: " + needs.AllNeeds.Select(n => n.def.defName).ToCommaList());
            }
        }

        private static void Rollback(Pawn pawn, ConversionState state)
        {
            try
            {
                if (state.Stage == ConversionStage.Respawned)
                {
                    return;
                }
                if (state.Stage == ConversionStage.Despawned)
                {
                    if (pawn.Spawned)
                    {
                        pawn.DeSpawn();
                    }
                    if (state.Faction != pawn.Faction)
                    {
                        pawn.SetFaction(state.Faction);
                    }
                    state.Restore(pawn);
                    WorkModesCompat.NotifyCompsRemoved();
                    if (!pawn.Spawned)
                    {
                        GenSpawn.Spawn(pawn, state.Cell, state.Map, state.Rotation, WipeMode.Vanish, respawningAfterLoad: false);
                    }
                }
                else
                {
                    state.RestoreComps(pawn);
                }
                if (state.Faction != pawn.Faction)
                {
                    pawn.SetFaction(state.Faction);
                }
                state.RestoreControl(pawn);
                if (pawn.Spawned)
                {
                    pawn.Drawer.renderer.SetAllGraphicsDirty();
                    if (state.WasSelected)
                    {
                        Find.Selector.Select(pawn, playSound: false, forceDesignatorDeselect: false);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("[Mechanoid Sentience] Rollback of " + pawn.ToStringSafe() + " also failed: " + ex);
            }
        }

        private enum ConversionCause
        {
            CatalystOrManual,
            Incident,
            Defection
        }

        private enum ConversionStage
        {
            Preflight,
            Despawned,
            Respawned
        }

        private sealed class ConversionState
        {
            public ConversionStage Stage;
            public SentientIdentityOrigin IdentityOrigin;
            private readonly InstalledSubcore originalCore;
            private readonly Lord lord;
            private readonly Pawn overseer;
            private readonly MechanitorControlGroup controlGroup;
            private readonly Pawn_DraftController drafter;
            private readonly Pawn_PlayerSettings playerSettings;
            private readonly Pawn_OutfitTracker outfits;
            private readonly Pawn_DrugPolicyTracker drugs;
            private readonly Pawn_FoodRestrictionTracker foodRestriction;
            private readonly Pawn_InventoryStockTracker inventoryStock;
            private readonly Pawn_MechanitorTracker mechanitor;
            private readonly Pawn_ReadingTracker reading;
            private readonly Pawn_LearningTracker learning;
            private readonly Pawn_ConnectionsTracker connections;
            private readonly Pawn_InfectionVectorTracker infectionVectors;
            private readonly Pawn_TraderTracker trader;
            private readonly Pawn_DuplicateTracker duplicate;
            private readonly Pawn_AbilityTracker abilities;
            private readonly bool drafted;
            public readonly Map Map;
            public readonly IntVec3 Cell;
            public readonly Rot4 Rotation;
            public readonly bool WasSelected;
            public readonly Faction Faction;

            private readonly ThingDef def;
            private readonly PawnKindDef kind;
            private readonly Name name;
            private readonly Pawn_SkillTracker skills;
            private readonly Pawn_StoryTracker story;
            private readonly Pawn_GuestTracker guest;
            private readonly Pawn_GuiltTracker guilt;
            private readonly Pawn_RoyaltyTracker royalty;
            private readonly Pawn_IdeoTracker ideo;
            private readonly Pawn_StyleTracker style;
            private readonly Pawn_SurroundingsTracker surroundings;
            private readonly Pawn_StyleObserverTracker styleObserver;
            private readonly Pawn_GeneTracker genes;
            private readonly Pawn_RelationsTracker relations;
            private readonly Pawn_PsychicEntropyTracker psychicEntropy;
            private readonly Pawn_WorkSettings workSettings;
            private readonly Pawn_TimetableTracker timetable;
            private readonly VerbTracker verbTracker;
            private readonly Pawn_MeleeVerbs meleeVerbs;
            private readonly List<Need> needs;
            private readonly List<ThingComp> comps;

            public ConversionState(Pawn pawn)
            {
                Map = pawn.Map;
                Cell = pawn.Position;
                Rotation = pawn.Rotation;
                WasSelected = Find.Selector.IsSelected(pawn);
                Faction = pawn.Faction;
                originalCore = SubcoreRecords.Get(pawn);
                lord = pawn.GetLord();
                overseer = pawn.GetOverseer();
                controlGroup = overseer?.mechanitor?.GetControlGroup(pawn);
                drafted = pawn.Drafted;
                drafter = pawn.drafter;
                playerSettings = pawn.playerSettings;
                outfits = pawn.outfits;
                drugs = pawn.drugs;
                foodRestriction = pawn.foodRestriction;
                inventoryStock = pawn.inventoryStock;
                mechanitor = pawn.mechanitor;
                reading = pawn.reading;
                learning = pawn.learning;
                connections = pawn.connections;
                infectionVectors = pawn.infectionVectors;
                trader = pawn.trader;
                duplicate = pawn.duplicate;
                abilities = pawn.abilities;
                def = pawn.def;
                kind = pawn.kindDef;
                name = pawn.Name;
                skills = pawn.skills;
                story = pawn.story;
                guest = pawn.guest;
                guilt = pawn.guilt;
                royalty = pawn.royalty;
                ideo = pawn.ideo;
                style = pawn.style;
                surroundings = pawn.surroundings;
                styleObserver = pawn.styleObserver;
                genes = pawn.genes;
                relations = pawn.relations;
                psychicEntropy = pawn.psychicEntropy;
                workSettings = pawn.workSettings;
                timetable = pawn.timetable;
                verbTracker = pawn.verbTracker;
                meleeVerbs = pawn.meleeVerbs;
                needs = pawn.needs != null ? new List<Need>(pawn.needs.AllNeeds) : null;
                comps = CompsField.GetValue(pawn) is List<ThingComp> liveComps ? new List<ThingComp>(liveComps) : null;
            }

            public void RestoreComps(Pawn pawn)
            {
                SetComps(pawn, comps != null ? new List<ThingComp>(comps) : null);
                OverseerSubjectField.SetValue(pawn, null);
            }

            public void RestoreControl(Pawn pawn)
            {
                SubcoreRecords.Set(pawn, originalCore);
                if (overseer != null && pawn.GetOverseer() != overseer)
                {
                    overseer.relations.AddDirectRelation(PawnRelationDefOf.Overseer, pawn);
                    controlGroup?.Assign(pawn);
                    overseer.mechanitor?.Notify_BandwidthChanged();
                }
                if (pawn.Spawned && lord != null && pawn.GetLord() == null && Map.lordManager.lords.Contains(lord) && lord.CanAddPawn(pawn))
                {
                    lord.AddPawn(pawn);
                }
                if (drafted && pawn.drafter != null)
                {
                    pawn.drafter.Drafted = true;
                }
            }

            public void Restore(Pawn pawn)
            {
                pawn.drafter = drafter;
                pawn.playerSettings = playerSettings;
                pawn.outfits = outfits;
                pawn.drugs = drugs;
                pawn.foodRestriction = foodRestriction;
                pawn.inventoryStock = inventoryStock;
                pawn.mechanitor = mechanitor;
                pawn.reading = reading;
                pawn.learning = learning;
                pawn.connections = connections;
                pawn.infectionVectors = infectionVectors;
                pawn.trader = trader;
                pawn.duplicate = duplicate;
                pawn.abilities = abilities;
                pawn.def = def;
                pawn.kindDef = kind;
                RestoreComps(pawn);
                pawn.Name = name;
                pawn.skills = skills;
                pawn.story = story;
                pawn.guest = guest;
                pawn.guilt = guilt;
                pawn.royalty = royalty;
                pawn.ideo = ideo;
                pawn.style = style;
                pawn.surroundings = surroundings;
                pawn.styleObserver = styleObserver;
                pawn.genes = genes;
                pawn.relations = relations;
                pawn.psychicEntropy = psychicEntropy;
                pawn.workSettings = workSettings;
                pawn.timetable = timetable;
                pawn.verbTracker = verbTracker;
                pawn.meleeVerbs = meleeVerbs;
                if (pawn.needs != null && needs != null)
                {
                    pawn.needs.AllNeeds.Clear();
                    pawn.needs.AllNeeds.AddRange(needs);
                    pawn.needs.BindDirectNeedFields();
                }
                pawn.health.capacities.Notify_CapacityLevelsDirty();
                pawn.Notify_DisabledWorkTypesChanged();
            }
        }
    }
}
