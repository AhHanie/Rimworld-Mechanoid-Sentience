using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    public sealed class SubcoreIdentity : IExposable
    {
        private const int OpinionLimit = 12;
        private const int OpinionCap = 35;

        private int version = 1;
        private double capturedAt;
        private int seed;
        public string Donor;
        public Faction Faction;
        public bool HostileAtCapture;
        private BackstoryDef childhood;
        private BackstoryDef adulthood;
        private List<InheritedSkill> skills = new List<InheritedSkill>();
        private List<InheritedTrait> traits = new List<InheritedTrait>();
        private List<InheritedOpinion> opinions = new List<InheritedOpinion>();

        public static SubcoreIdentity Capture(Pawn pawn)
        {
            var identity = new SubcoreIdentity
            {
                capturedAt = LegacyGame.Decay,
                seed = Gen.HashCombineInt(pawn.thingIDNumber, Find.TickManager.TicksGame),
                Donor = pawn.LabelShort,
                Faction = pawn.Faction,
                HostileAtCapture = pawn.Faction?.HostileTo(RimWorld.Faction.OfPlayer) == true,
                childhood = ValidStory(pawn.story?.Childhood, BackstorySlot.Childhood),
                adulthood = ValidStory(pawn.story?.Adulthood, BackstorySlot.Adulthood)
            };
            if (pawn.skills != null)
            {
                identity.skills.AddRange(pawn.skills.skills.Where(skill => skill.def != null)
                    .Select(skill => new InheritedSkill
                    {
                        Def = skill.def,
                        Level = Math.Clamp(skill.levelInt, 0, 20),
                        Passion = (Passion)Math.Clamp((int)skill.passion, 0, (int)Passion.Major)
                    }));
            }
            if (pawn.story?.traits != null)
            {
                identity.traits.AddRange(pawn.story.traits.allTraits
                    .Where(trait => trait.sourceGene == null && !trait.Suppressed
                        && SentientMechGenerator.IsDonorTraitAllowed(trait.def, trait.Degree))
                    .Select(trait => new InheritedTrait { Def = trait.def, Degree = trait.Degree }));
            }
            if (pawn.relations != null)
            {
                IEnumerable<Pawn> targets = pawn.relations.RelatedPawns;
                var memories = pawn.needs?.mood?.thoughts.memories.Memories;
                if (memories != null)
                {
                    targets = targets.Concat(memories.Select(memory => memory.otherPawn));
                }
                identity.opinions.AddRange(targets.Where(target => target != pawn && target?.RaceProps.Humanlike == true)
                    .Distinct()
                    .Select(target => new InheritedOpinion { Target = target, Offset = pawn.relations.OpinionOf(target) })
                    .Where(opinion => opinion.Offset != 0)
                    .OrderByDescending(opinion => Math.Abs(opinion.Offset))
                    .ThenBy(opinion => opinion.Target.thingIDNumber)
                    .Take(OpinionLimit));
                foreach (InheritedOpinion opinion in identity.opinions)
                {
                    opinion.Offset = Math.Clamp(opinion.Offset, -OpinionCap, OpinionCap);
                }
            }
            return identity;
        }

        internal static SubcoreIdentity CreateTestIdentity(Faction faction)
        {
            var identity = new SubcoreIdentity
            {
                capturedAt = LegacyGame.Decay,
                Donor = faction?.Name ?? "test donor",
                Faction = faction,
                HostileAtCapture = faction?.HostileTo(RimWorld.Faction.OfPlayer) == true
            };
            identity.skills.Add(new InheritedSkill { Def = SkillDefOf.Shooting, Level = 17, Passion = Passion.Major });
            return identity;
        }

        public double Remaining(double counter)
        {
            const double grace = 1d / LegacyGame.GraceDivisor;
            double progress = counter - capturedAt;
            return progress >= 1d - 1e-9 ? 0d : Math.Clamp((1d - progress) / (1d - grace), 0d, 1d);
        }

        public ResolvedDonor Project(double counter)
        {
            double fraction = Remaining(counter);
            if (fraction <= 0d)
            {
                return null;
            }
            var donor = new ResolvedDonor
            {
                Childhood = Keeps(fraction, 1) ? childhood : null,
                Adulthood = Keeps(fraction, 2) ? adulthood : null
            };
            foreach (InheritedSkill skill in skills)
            {
                donor.Skills.Add(new InheritedSkill
                {
                    Def = skill.Def,
                    Level = ScaleTowardZero(skill.Level, fraction),
                    Passion = fraction >= 2d / 3d ? skill.Passion
                        : fraction >= 1d / 3d && skill.Passion != Passion.None ? Passion.Minor : Passion.None
                });
            }
            foreach (InheritedTrait trait in traits)
            {
                int key = Gen.HashCombineInt(GenText.StableStringHash(trait.Def.defName), trait.Degree);
                if (Keeps(fraction, key))
                {
                    donor.Traits.Add(trait);
                }
            }
            foreach (InheritedOpinion opinion in opinions)
            {
                int offset = ScaleTowardZero(opinion.Offset, fraction);
                if (offset != 0 && opinion.Target != null && !opinion.Target.Destroyed)
                {
                    donor.Opinions.Add(new InheritedOpinion { Target = opinion.Target, Offset = offset });
                }
            }
            return donor.HasMemory ? donor : null;
        }

        private static int ScaleTowardZero(int value, double fraction) =>
            Math.Sign(value) * (int)Math.Floor(Math.Abs(value) * fraction + 1e-9);

        private bool Keeps(double fraction, int key)
        {
            uint hash = unchecked((uint)Gen.HashCombineInt(seed, key));
            hash ^= hash >> 16;
            hash = unchecked(hash * 0x7feb352d);
            hash ^= hash >> 15;
            hash = unchecked(hash * 0x846ca68b);
            hash ^= hash >> 16;
            return fraction > (hash + 0.5d) / 4294967296d;
        }

        private static BackstoryDef ValidStory(BackstoryDef story, BackstorySlot slot) => story?.slot == slot ? story : null;

        public void ExposeData()
        {
            Scribe_Values.Look(ref version, "version", 1);
            Scribe_Values.Look(ref capturedAt, "capturedAt");
            Scribe_Values.Look(ref seed, "seed");
            Scribe_Values.Look(ref Donor, "donor");
            Scribe_References.Look(ref Faction, "faction");
            Scribe_Values.Look(ref HostileAtCapture, "hostile");
            Scribe_Defs.Look(ref childhood, "childhood");
            Scribe_Defs.Look(ref adulthood, "adulthood");
            Scribe_Collections.Look(ref skills, "skills", LookMode.Deep);
            Scribe_Collections.Look(ref traits, "traits", LookMode.Deep);
            Scribe_Collections.Look(ref opinions, "opinions", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                childhood = ValidStory(childhood, BackstorySlot.Childhood);
                adulthood = ValidStory(adulthood, BackstorySlot.Adulthood);
                skills ??= new List<InheritedSkill>();
                traits ??= new List<InheritedTrait>();
                opinions ??= new List<InheritedOpinion>();
                skills.RemoveAll(skill => skill?.Def == null);
                traits.RemoveAll(trait => trait == null || !SentientMechGenerator.IsDonorTraitAllowed(trait.Def, trait.Degree));
                opinions.RemoveAll(opinion => opinion?.Target?.RaceProps.Humanlike != true);
            }
        }
    }

    public sealed class ResolvedDonor
    {
        public BackstoryDef Childhood;
        public BackstoryDef Adulthood;
        public readonly List<InheritedSkill> Skills = new List<InheritedSkill>();
        public readonly List<InheritedTrait> Traits = new List<InheritedTrait>();
        public readonly List<InheritedOpinion> Opinions = new List<InheritedOpinion>();

        public bool HasMemory => Childhood != null || Adulthood != null || Traits.Count > 0 || Opinions.Count > 0
            || Skills.Exists(skill => skill.Level > 0 || skill.Passion != Passion.None);

        public void ApplyOpinions(Pawn pawn)
        {
            var handler = pawn.needs?.mood?.thoughts.memories;
            if (handler == null || Opinions.Count == 0)
            {
                return;
            }
            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamed("MS_SubcoreLegacyOpinion");
            foreach (InheritedOpinion opinion in Opinions)
            {
                if (opinion.Target != pawn)
                {
                    var memory = (Thought_MemorySocial)ThoughtMaker.MakeThought(def);
                    memory.opinionOffset = opinion.Offset;
                    handler.TryGainMemory(memory, opinion.Target);
                }
            }
        }
    }

    public sealed class InheritedSkill : IExposable
    {
        public SkillDef Def;
        public int Level;
        public Passion Passion;

        public void ExposeData()
        {
            Scribe_Defs.Look(ref Def, "def");
            Scribe_Values.Look(ref Level, "level");
            Scribe_Values.Look(ref Passion, "passion");
        }
    }

    public sealed class InheritedTrait : IExposable
    {
        public TraitDef Def;
        public int Degree;

        public void ExposeData()
        {
            Scribe_Defs.Look(ref Def, "def");
            Scribe_Values.Look(ref Degree, "degree");
        }
    }

    public sealed class InheritedOpinion : IExposable
    {
        public Pawn Target;
        public int Offset;

        public void ExposeData()
        {
            Scribe_References.Look(ref Target, "target");
            Scribe_Values.Look(ref Offset, "offset");
        }
    }
}
