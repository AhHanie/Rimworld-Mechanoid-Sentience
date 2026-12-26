using System.Reflection;
using HarmonyLib;
using Verse;

namespace Mechanoid_Sentience
{
    internal static class VanillaCombatOverhaulCompat
    {
        internal const string PackageId = "cruesoe.vanillacombatoverhaul";
        private const string LoadoutUtilityTypeName = "VanillaCombatOverhaul.LoadoutUtility";

        private static bool bound;
        private static MethodInfo swapMethod;

        internal static MethodInfo SwapMethod
        {
            get
            {
                if (!bound && ModsConfig.IsActive(PackageId))
                {
                    bound = true;
                    swapMethod = AccessTools.TypeByName(LoadoutUtilityTypeName)?.GetMethod("Swap", 0,
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly | BindingFlags.ExactBinding,
                        null, CallingConventions.Any, new[] { typeof(Pawn), typeof(ThingWithComps) }, null);
                    if (swapMethod == null || swapMethod.ReturnType != typeof(bool))
                    {
                        swapMethod = null;
                        Log.Warning("[Mechanoid Sentience] " + PackageId + " is active but the supported static bool "
                            + LoadoutUtilityTypeName + ".Swap(Pawn, ThingWithComps) was not found. Update Vanilla Combat Overhaul "
                            + "or report the installed version so the sentient weapon swap guard can be updated.");
                    }
                }
                return swapMethod;
            }
        }
    }
}
