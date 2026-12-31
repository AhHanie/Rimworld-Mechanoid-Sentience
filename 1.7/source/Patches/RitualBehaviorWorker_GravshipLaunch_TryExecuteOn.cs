using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(RitualBehaviorWorker_GravshipLaunch), nameof(RitualBehaviorWorker_GravshipLaunch.TryExecuteOn))]
    public static class RitualBehaviorWorker_GravshipLaunch_TryExecuteOn
    {
        [HarmonyBefore("Fortified")]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo isColonyMech = AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.IsColonyMech));
            MethodInfo filter = AccessTools.Method(typeof(RitualBehaviorWorker_GravshipLaunch_TryExecuteOn), nameof(ShouldBoard));
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(isColonyMech))
                {
                    yield return instruction;
                    continue;
                }

                yield return new CodeInstruction(OpCodes.Dup).MoveLabelsFrom(instruction);
                yield return instruction;
                yield return CodeInstruction.LoadArgument(5);
                yield return new CodeInstruction(OpCodes.Call, filter);
            }
        }

        private static bool ShouldBoard(Pawn pawn, bool shouldBoard, RitualRoleAssignments assignments)
        {
            return shouldBoard && !(SentientMechRegistry.IsSentient(pawn) && assignments.PawnParticipating(pawn));
        }
    }
}
