using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace Mechanoid_Sentience
{
    [HarmonyPatch]
    public static class Senesha_CallSites
    {
        [HarmonyPrepare]
        public static bool Prepare()
        {
            return SeneshaCompat.SiteMethods.Any();
        }

        [HarmonyTargetMethods]
        public static IEnumerable<MethodBase> TargetMethods()
        {
            return SeneshaCompat.SiteMethods;
        }

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            return SeneshaCompat.Rewrite(instructions, original);
        }
    }
}
