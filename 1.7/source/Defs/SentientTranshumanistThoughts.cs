using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    internal static class TranshumanistUtility
    {
        internal static bool HasMeme(Pawn pawn)
        {
            return ModsConfig.IdeologyActive && MS_MemeDefOf.Transhumanist != null
                && pawn.Ideo?.HasMeme(MS_MemeDefOf.Transhumanist) == true;
        }
    }

    public class ThoughtWorker_TranshumanistMechanoid : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            return SentientMechRegistry.IsSentient(p) && TranshumanistUtility.HasMeme(p);
        }
    }

    public class ThoughtWorker_AwakenedMechanoidAppreciation : ThoughtWorker
    {
        protected override ThoughtState CurrentSocialStateInternal(Pawn p, Pawn otherPawn)
        {
            return p != otherPawn && SentientMechRegistry.IsSentient(otherPawn)
                && (p.story?.traits?.HasTrait(TraitDefOf.Transhumanist) == true || TranshumanistUtility.HasMeme(p))
                && RelationsUtility.PawnsKnowEachOther(p, otherPawn);
        }
    }
}
