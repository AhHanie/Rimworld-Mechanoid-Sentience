using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Mechanoid_Sentience
{
    public sealed class SubcoreEncounters : MapComponent
    {
        private const int CheckInterval = 250;
        private const int ContactRange = 12;

        private readonly Dictionary<Pawn, HashSet<Pawn>> hits = new Dictionary<Pawn, HashSet<Pawn>>();
        private readonly Dictionary<Faction, List<Pawn>> factionPawns = new Dictionary<Faction, List<Pawn>>();
        private readonly List<(Pawn Mech, Pawn Witness)> attempts = new List<(Pawn, Pawn)>();

        public SubcoreEncounters(Map map) : base(map)
        {
        }

        private static bool Enabled => LegacyGame.CurrentGame?.EncountersEnabled == true;

        public override void FinalizeInit()
        {
            foreach (Pawn defector in map.mapPawns.AllPawnsSpawned.Where(pawn => SubcoreRecords.Get(pawn)?.Defected == true).ToArray())
            {
                ClearCombatWithFactionMates(defector);
            }
        }

        internal void RecordHit(Pawn first, Pawn second)
        {
            if (!Enabled || first.Map != map || second.Map != map)
            {
                return;
            }
            QueueHit(first, second);
            QueueHit(second, first);
        }

        private void QueueHit(Pawn mech, Pawn witness)
        {
            if (!IsCandidateBody(mech) || !IsActive(witness)
                || SubcoreRecords.Get(mech)?.Identity is not { HostileAtCapture: true } identity
                || witness.Faction == null || witness.Faction != identity.Faction)
            {
                return;
            }
            if (!hits.TryGetValue(mech, out var witnesses))
            {
                witnesses = new HashSet<Pawn>();
                hits.Add(mech, witnesses);
            }
            witnesses.Add(witness);
        }

        public override void MapComponentTick()
        {
            if (!Enabled)
            {
                hits.Clear();
                attempts.Clear();
                return;
            }
            int now = Find.TickManager.TicksGame;
            bool checkSight = (now + map.uniqueID) % CheckInterval == 0;
            if (!checkSight && hits.Count == 0 && attempts.Count == 0)
            {
                return;
            }

            foreach (var pair in hits)
            {
                InstalledSubcore core = EligibleCore(pair.Key);
                if (core != null)
                {
                    Pawn witness = null;
                    foreach (Pawn target in pair.Value)
                    {
                        if (ValidWitness(target, core.Identity.Faction) && (witness == null || target.thingIDNumber < witness.thingIDNumber))
                        {
                            witness = target;
                        }
                    }
                    if (witness != null)
                    {
                        TryContact(pair.Key, core, witness, now);
                    }
                }
            }
            hits.Clear();

            if (checkSight)
            {
                IReadOnlyList<Pawn> spawned = map.mapPawns.AllPawnsSpawned;
                foreach (Pawn pawn in spawned)
                {
                    Faction faction = pawn.Faction;
                    if (faction == null || !faction.HostileTo(Faction.OfPlayer) || !IsActive(pawn))
                    {
                        continue;
                    }
                    if (!factionPawns.TryGetValue(faction, out var pawns))
                    {
                        pawns = new List<Pawn>();
                        factionPawns.Add(faction, pawns);
                    }
                    pawns.Add(pawn);
                }
                foreach (Pawn mech in spawned)
                {
                    InstalledSubcore core = EligibleCore(mech);
                    if (core != null && factionPawns.TryGetValue(core.Identity.Faction, out var witnesses))
                    {
                        Pawn witness = SeeWitness(mech, core.Identity.Faction, witnesses);
                        if (witness != null)
                        {
                            TryContact(mech, core, witness, now);
                        }
                    }
                }
                factionPawns.Clear();
            }

            try
            {
                foreach (var attempt in attempts)
                {
                    CompleteAttempt(attempt.Mech, attempt.Witness);
                }
            }
            finally
            {
                attempts.Clear();
            }
        }

        private static bool IsActive(Pawn pawn)
        {
            return pawn is { Spawned: true, Dead: false, Downed: false, IsPrisoner: false, IsSlave: false }
                && pawn.Awake() && pawn.TryGetComp<CompCanBeDormant>()?.Awake != false;
        }

        private static bool IsCandidateBody(Pawn pawn)
        {
            return pawn.Faction == Faction.OfPlayer && pawn.RaceProps.IsMechanoid
                && !SentientMechRegistry.IsSentient(pawn) && IsActive(pawn);
        }

        private InstalledSubcore EligibleCore(Pawn pawn)
        {
            if (pawn.Map != map || !IsCandidateBody(pawn))
            {
                return null;
            }
            InstalledSubcore core = SubcoreRecords.Get(pawn);
            if (core?.Tier != SubcoreTier.High || core.Identity is not { HostileAtCapture: true, Faction: { defeated: false } faction }
                || !faction.HostileTo(Faction.OfPlayer) || !Find.FactionManager.AllFactionsListForReading.Contains(faction)
                || core.Identity.Project(LegacyGame.Decay) == null || !SentientMechConverter.CanDefect(pawn, faction))
            {
                return null;
            }
            return core;
        }

        private bool ValidWitness(Pawn pawn, Faction faction) => pawn.Map == map && pawn.Faction == faction && IsActive(pawn);

        private Pawn SeeWitness(Pawn mech, Faction faction, IEnumerable<Pawn> witnesses)
        {
            foreach (Pawn witness in witnesses)
            {
                if (ValidWitness(witness, faction)
                    && mech.Position.DistanceToSquared(witness.Position) <= ContactRange * ContactRange
                    && GenSight.LineOfSight(mech.Position, witness.Position, map))
                {
                    return witness;
                }
            }
            return null;
        }

        private bool TryContact(Pawn mech, InstalledSubcore core, Pawn witness, int now, bool forceRoll = false)
        {
            bool newContact = core.LastContactTick < 0 || now - core.LastContactTick >= GenDate.TicksPerHour;
            core.LastContactTick = now;
            if (!newContact || now < core.NextAttemptTick)
            {
                return false;
            }

            core.NextAttemptTick = now + GenDate.TicksPerDay;
            double chance = LegacyGame.CurrentGame.DefectionChance / 100d * core.Identity.Remaining(LegacyGame.Decay);
            if (!forceRoll && !Rand.Chance((float)chance))
            {
                return false;
            }
            attempts.Add((mech, witness));
            return true;
        }

        private void CompleteAttempt(Pawn mech, Pawn witness)
        {
            if (!Enabled || EligibleCore(mech) is not InstalledSubcore core || !ValidWitness(witness, core.Identity.Faction))
            {
                return;
            }
            Faction faction = core.Identity.Faction;
            string donor = core.Identity.Donor;
            if (!SentientMechConverter.TryDefect(mech, faction))
            {
                return;
            }

            ClearCombatWithFactionMates(mech);

            try
            {
                Lord lord = witness.GetLord();
                if (lord?.faction == faction && lord.Map == map && lord.CanAddPawn(mech)
                    && lord.CurLordToil is LordToil_AssaultColony or LordToil_AssaultThings or LordToil_ExitMapFighting)
                {
                    lord.AddPawn(mech);
                }
            }
            catch (Exception ex)
            {
                Log.Error("[Mechanoid Sentience] " + mech + " could not join its witness's lord after defection: " + ex);
            }
            if (mech.GetLord() == null)
            {
                try
                {
                    LordMaker.MakeNewLord(faction, new LordJob_ExitMapBest(LocomotionUrgency.Jog, canDefendSelf: true), map, new[] { mech });
                }
                catch (Exception ex)
                {
                    Log.Error("[Mechanoid Sentience] Could not assign an exit lord to " + mech + " after defection: " + ex);
                }
            }
            try
            {
                Find.LetterStack.ReceiveLetter("MS.Legacy.DefectionLetterLabel".Translate(),
                    "MS.Legacy.DefectionLetter".Translate(mech.LabelShort, donor, faction.Name), LetterDefOf.NegativeEvent, mech, faction);
            }
            catch (Exception ex)
            {
                Log.Error("[Mechanoid Sentience] Could not display the defection letter for " + mech + ": " + ex);
            }
        }

        private void ClearCombatWithFactionMates(Pawn defector)
        {
            if (defector.Faction == null)
            {
                return;
            }
            foreach (Pawn ally in map.mapPawns.SpawnedPawnsInFaction(defector.Faction).ToArray())
            {
                if (ally != defector && !ally.HostileTo(defector))
                {
                    StopAttackAgainst(ally, defector);
                    StopAttackAgainst(defector, ally);
                }
            }
        }

        private static void StopAttackAgainst(Pawn pawn, Pawn ally)
        {
            if (pawn.mindState.meleeThreat == ally)
            {
                pawn.mindState.meleeThreat = null;
            }
            if (pawn.mindState.enemyTarget == ally)
            {
                pawn.mindState.enemyTarget = null;
            }

            bool IsObsoleteAttack(Job job) => job != null && !job.playerForced && job.targetA.Thing == ally
                && (job.def == JobDefOf.AttackMelee || job.def == JobDefOf.AttackStatic);

            pawn.jobs?.jobQueue.RemoveAll(pawn, IsObsoleteAttack);
            bool stopJob = IsObsoleteAttack(pawn.CurJob);
            if (pawn.stances?.curStance is Stance_Busy stance && stance.focusTarg.Thing == ally
                && (stopJob || stance.verb?.IsMeleeAttack == true || stance.verb?.EquipmentSource?.def.IsWeapon == true)
                && pawn.CurJob?.playerForced != true)
            {
                stance.verb?.Reset();
                pawn.stances.CancelBusyStanceHard();
            }
            if (stopJob)
            {
                pawn.pather?.StopDead();
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
            }
        }

        internal bool HasPriority(Pawn mech)
        {
            if (!Enabled || EligibleCore(mech) is not InstalledSubcore core)
            {
                return false;
            }
            Faction faction = core.Identity.Faction;
            if (hits.TryGetValue(mech, out var witnesses))
            {
                foreach (Pawn witness in witnesses)
                {
                    if (ValidWitness(witness, faction))
                    {
                        return true;
                    }
                }
            }
            return SeeWitness(mech, faction, map.mapPawns.AllPawnsSpawned) != null;
        }

        internal bool TriggerDebugEncounter(Pawn mech)
        {
            return Enabled && EligibleCore(mech) is InstalledSubcore core
                && SeeWitness(mech, core.Identity.Faction, map.mapPawns.AllPawnsSpawned) is Pawn witness
                && TryContact(mech, core, witness, Find.TickManager.TicksGame, forceRoll: true);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PostApplyDamage))]
    internal static class Pawn_PostApplyDamage_Subcore
    {
        public static void Postfix(Pawn __instance, DamageInfo dinfo, float totalDamageDealt)
        {
            if (totalDamageDealt > 0f && dinfo.Instigator is Pawn instigator && instigator != __instance
                && LegacyGame.CurrentGame?.EncountersEnabled == true)
            {
                __instance.Map?.GetComponent<SubcoreEncounters>()?.RecordHit(__instance, instigator);
            }
        }
    }
}
