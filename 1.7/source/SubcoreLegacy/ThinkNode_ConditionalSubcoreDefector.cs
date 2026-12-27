using RimWorld;
using Verse;
using Verse.AI;

namespace Mechanoid_Sentience
{
    public sealed class ThinkNode_ConditionalSubcoreDefector : ThinkNode_Conditional
    {
        protected override bool Satisfied(Pawn pawn) =>
            pawn.Faction != Faction.OfPlayer && SubcoreRecords.Get(pawn)?.Defected == true;
    }
}
