using System;
using System.Linq;
using System.Reflection;
using Verse;

namespace Mechanoid_Sentience
{
    internal static class TameableEntitiesCompat
    {
        internal const string PackageId = "pyromann.conditionedentities";
        private const string PropsName = "TameableAnomalies.Components.CompPropertiesConditionableEntity";
        private const string CompName = "TameableAnomalies.Components.CompConditionableEntity";
        private const string UtilityName = "TameableAnomalies.Utilities.ConditioningUtility";

        private static bool bound;
        private static MethodInfo getter;
        private static MethodInfo setter;

        internal static bool IsConditioningComp(CompSignature signature)
        {
            return signature.PropsType?.FullName == PropsName && signature.CompClass?.FullName == CompName;
        }

        internal static int RemoveConditioningCompsFromSentientRaces()
        {
            int removed = 0;
            foreach (ThingDef race in SentientMechRegistry.SentientRaces)
            {
                removed += race.comps?.RemoveAll(c => IsConditioningComp(CompSignature.Of(c))) ?? 0;
            }
            return removed;
        }

        internal static MethodInfo GetConditioningMethod()
        {
            Bind();
            return getter;
        }

        internal static MethodInfo SetConditioningMethod()
        {
            Bind();
            return setter;
        }

        private static void Bind()
        {
            if (bound)
            {
                return;
            }
            bound = true;
            ModContentPack mod = LoadedModManager.RunningModsListForReading.FirstOrDefault(
                m => string.Equals(m.PackageIdPlayerFacing, PackageId, StringComparison.OrdinalIgnoreCase));
            if (mod == null)
            {
                return;
            }

            Type utility = mod.assemblies.loadedAssemblies.Select(a => a.GetType(UtilityName)).FirstOrDefault(t => t != null);
            getter = FindMethod(utility, "GetConditioning", typeof(float), typeof(Pawn));
            setter = FindMethod(utility, "SetConditioning", typeof(void), typeof(Pawn), typeof(float));
            if (getter == null || setter == null)
            {
                string missing = string.Join(", ", new[]
                {
                    getter == null ? "float GetConditioning(Pawn)" : null,
                    setter == null ? "void SetConditioning(Pawn, float)" : null
                }.Where(signature => signature != null));
                Log.Warning("[Mechanoid Sentience] Tameable Entities is active but " + UtilityName
                    + " is missing the expected static signature(s): " + missing + ".");
            }
        }

        private static MethodInfo FindMethod(Type utility, string name, Type returnType, params Type[] parameters)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.DeclaredOnly | BindingFlags.ExactBinding
                | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo method = utility?.GetMethod(name, 0, flags, null, parameters, null);
            return method?.ReturnType == returnType ? method : null;
        }
    }
}
