using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Mechanoid_Sentience
{
    internal static class CustomPortraitsCompat
    {
        internal const string HarmonyOwner = "rimworld.Nals.CustomPortraits";
        private const string PackageId = "Nals.CustomPortraits";

        internal static bool IsEnabled { get; private set; }

        internal static void Detect()
        {
            if (!ModsConfig.IsActive(PackageId))
            {
                return;
            }

            MethodInfo target = AccessTools.DeclaredMethod(typeof(PortraitsCache), nameof(PortraitsCache.Get));
            var expectedParameters = new[]
            {
                typeof(Pawn),
                typeof(Vector2).MakeByRefType(),
                typeof(Vector3).MakeByRefType(),
                typeof(float).MakeByRefType()
            };
            IsEnabled = target != null && Harmony.GetPatchInfo(target)?.Prefixes.Any(patch =>
            {
                if (patch.owner != HarmonyOwner)
                {
                    return false;
                }

                MethodInfo method = patch.PatchMethod;
                return method.DeclaringType?.FullName == "CustomPortraits.HarmonyPatches"
                    && method.Name == "MyGet"
                    && method.IsStatic
                    && method.ReturnType == typeof(bool)
                    && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(expectedParameters);
            }) == true;

            if (!IsEnabled)
            {
                Log.Warning("[Mechanoid Sentience] [NL] Custom Portraits is active, but its supported PortraitsCache.Get prefix was not found. Using Mechanoid Sentience portrait framing.");
            }
        }
    }

    [StaticConstructorOnStartup]
    internal static class CustomPortraitsStartup
    {
        static CustomPortraitsStartup()
        {
            LongEventHandler.ExecuteWhenFinished(CustomPortraitsCompat.Detect);
        }
    }
}
