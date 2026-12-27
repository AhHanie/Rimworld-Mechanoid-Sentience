#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    internal static class ExpeditionAutoTest
    {
        internal const string PropsTypeName = "KCBExpedition.CompProperties_ExCancel";
        private const string CompTypeName = "KCBExpedition.CompExCancel";

        private static void Check(bool condition, string what)
        {
            MechSentienceAutoTest.Check(condition, "Expedition: " + what);
        }

        public static void RunPure()
        {
            Type propsType = AccessTools.TypeByName(PropsTypeName);
            if (propsType == null)
            {
                return;
            }

            var expedition = (CompProperties)Activator.CreateInstance(propsType);
            CompSignature signature = CompSignature.Of(expedition);
            Check(signature.CompClass.FullName == CompTypeName, "the installed cancel properties use the expected comp class");

            ThingDef original = ThingDef.Named("Mech_Lancer");
            ThingDef sentient = SentientMechRegistry.SentientOf(original);
            Check(original.comps.Any(c => CompSignature.Of(c).Equals(signature))
                && sentient?.comps.Any(c => CompSignature.Of(c).Equals(signature)) == true,
                "the installed mod attaches its cancel comp to both Lancer races");
            if (sentient == null)
            {
                return;
            }

            bool Removal(CompSignature comp) => SentientCompRules.IsRemovedFromSentient(DmsRaceKind.None, comp);
            var clone = new List<CompProperties>(sentient.comps);
            clone.RemoveAll(c => CompSignature.Of(c).Equals(signature));
            Check(CompListComparer.FindProblems(original.comps, clone, Removal).Any(p => p.Contains(PropsTypeName)),
                "a missing cancel comp on the clone is reported");
            clone.Insert(0, expedition);
            Check(CompListComparer.FindProblems(original.comps, clone, Removal).Count == 0,
                "the cancel comp can appear ahead of the inherited comps");
        }
    }
}
#endif
