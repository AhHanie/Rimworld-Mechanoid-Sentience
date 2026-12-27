using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    public struct CompSignature : IEquatable<CompSignature>
    {
        public readonly Type PropsType;
        public readonly Type CompClass;

        public CompSignature(Type propsType, Type compClass)
        {
            PropsType = propsType;
            CompClass = compClass;
        }

        public static CompSignature Of(CompProperties props)
        {
            return props == null ? default(CompSignature) : new CompSignature(props.GetType(), props.compClass);
        }

        public bool Equals(CompSignature other)
        {
            return PropsType == other.PropsType && CompClass == other.CompClass;
        }

        public override bool Equals(object obj)
        {
            return obj is CompSignature other && Equals(other);
        }

        public override int GetHashCode()
        {
            return ((PropsType?.GetHashCode() ?? 0) * 397) ^ (CompClass?.GetHashCode() ?? 0);
        }

        public override string ToString()
        {
            if (PropsType == null)
            {
                return "<null entry>";
            }
            return PropsType.FullName + " (compClass " + (CompClass?.FullName ?? "null") + ")";
        }
    }

    public static class CompListComparer
    {
        private static readonly CompSignature recharge = new(typeof(CompProperties_SentientRecharge), typeof(CompSentientRecharge));
        private static readonly CompSignature coreClock = new(typeof(CompProperties_SentientApocritonCoreRecharge), typeof(CompSentientApocritonCoreRecharge));
        private static readonly CompSignature passiveClock = new(typeof(CompProperties_SentientApocritonPassiveRecharge), typeof(CompSentientApocritonPassiveRecharge));
        private static readonly (CompSignature Signature, string Label)[] ownedPairs =
        {
            (recharge, "sentient recharge comp"),
            (coreClock, "Apocriton core recharge clock"),
            (passiveClock, "Apocriton passive recharge clock")
        };

        public static IReadOnlyList<string> FindProblems(IList<CompProperties> original, IList<CompProperties> sentient,
            Func<CompSignature, bool> shouldRemove = null, string originalName = "original def", string sentientName = "sentient def")
        {
            var problems = new List<string>();
            var requiredOrder = new List<CompSignature>();
            Dictionary<CompSignature, int> required = CountValidComps(original, originalName, shouldRemove, problems, requiredOrder);
            Dictionary<CompSignature, int> found = CountValidComps(sentient, sentientName, shouldRemove, problems);

            foreach (CompSignature signature in requiredOrder)
            {
                int requiredCount = required[signature];
                int foundCount = found.GetValueOrDefault(signature);
                if (foundCount < requiredCount)
                {
                    problems.Add("missing " + signature + " from " + originalName + ". Requires " + requiredCount + " entries and found " + foundCount + ".");
                }
            }

            int rechargeCount = found.GetValueOrDefault(recharge);
            if (rechargeCount == 0 && !required.ContainsKey(recharge))
            {
                problems.Add("missing sentient recharge comp (" + recharge + ").");
            }
            foreach ((CompSignature signature, string label) in ownedPairs)
            {
                int count = found.GetValueOrDefault(signature);
                if (count > 1)
                {
                    problems.Add("duplicate " + label + ". Expected at most 1 entry and found " + count + ".");
                }
            }
            if (found.ContainsKey(coreClock) && found.ContainsKey(passiveClock))
            {
                problems.Add("Apocriton core and passive recharge clocks would charge the same ability.");
            }
            return problems;
        }

        private static Dictionary<CompSignature, int> CountValidComps(IList<CompProperties> comps, string defName,
            Func<CompSignature, bool> shouldRemove, List<string> problems, List<CompSignature> requiredOrder = null)
        {
            var counts = new Dictionary<CompSignature, int>();
            bool isOriginal = requiredOrder != null;
            var reportedRemovals = new HashSet<CompSignature>();
            for (int i = 0; i < (comps?.Count ?? 0); i++)
            {
                CompSignature signature = CompSignature.Of(comps[i]);
                string problem = InvalidCompProblem(signature);
                if (problem != null)
                {
                    problems.Add(defName + " comp entry " + i + ": " + problem);
                    continue;
                }

                if (typeof(CompProperties_OverseerSubject).IsAssignableFrom(signature.PropsType)
                    || typeof(CompOverseerSubject).IsAssignableFrom(signature.CompClass)
                    || shouldRemove?.Invoke(signature) == true)
                {
                    if (!isOriginal && reportedRemovals.Add(signature))
                    {
                        problems.Add(defName + " comp entry " + i + " still has a forbidden comp: " + signature + ".");
                    }
                    continue;
                }

                if (!counts.TryGetValue(signature, out int count))
                {
                    requiredOrder?.Add(signature);
                }
                counts[signature] = count + 1;
            }
            return counts;
        }

        private static string InvalidCompProblem(CompSignature signature)
        {
            if (signature.PropsType == null)
            {
                return "null comp properties entry.";
            }

            foreach ((CompSignature expected, string label) in ownedPairs)
            {
                if ((signature.PropsType == expected.PropsType || signature.CompClass == expected.CompClass)
                    && !signature.Equals(expected))
                {
                    return "mismatched " + label + " pair. Expected " + expected + " and found " + signature + ".";
                }
            }

            Type compClass = signature.CompClass;
            if (compClass == null)
            {
                return signature + " has a null comp class.";
            }
            if (!typeof(ThingComp).IsAssignableFrom(compClass))
            {
                return signature + " is not a ThingComp class.";
            }
            if (compClass.IsAbstract || compClass.ContainsGenericParameters)
            {
                return signature + " must use a concrete, closed comp class.";
            }
            if (compClass.GetConstructor(Type.EmptyTypes) == null)
            {
                return signature + " has no public parameterless constructor.";
            }
            return null;
        }
    }
}
