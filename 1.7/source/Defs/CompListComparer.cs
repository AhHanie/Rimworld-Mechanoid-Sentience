using System;
using System.Collections.Generic;
using System.Linq;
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

        public bool IsVefAbilities => PropsType != null && CompClass != null
            && PropsType.FullName == CompListComparer.VefPropsTypeName && CompClass.FullName == CompListComparer.VefCompClassName;

        public bool IsHospitalityGuest => PropsType != null && CompClass != null
            && PropsType.FullName == CompListComparer.HospitalityPropsTypeName && CompClass.FullName == CompListComparer.HospitalityCompClassName;

        public bool IsRimpsychePsyche => PropsType != null && CompClass != null
            && PropsType.FullName == CompListComparer.RimpsychePropsTypeName && CompClass.FullName == CompListComparer.RimpsycheCompClassName;

        public bool IsIsekaiHumanlike => IsekaiLevelingCompat.IsHumanlikeComp(this);

        public bool IsSentientRecharge => PropsType == typeof(CompProperties_SentientRecharge) && CompClass == typeof(CompSentientRecharge);

        public bool IsSentientApocritonCoreRecharge => PropsType == typeof(CompProperties_SentientApocritonCoreRecharge) && CompClass == typeof(CompSentientApocritonCoreRecharge);

        public bool IsSentientApocritonPassiveRecharge => PropsType == typeof(CompProperties_SentientApocritonPassiveRecharge) && CompClass == typeof(CompSentientApocritonPassiveRecharge);

        public bool IsExpeditionCancel => PropsType != null && CompClass != null
            && PropsType.FullName == CompListComparer.ExpeditionPropsTypeName && CompClass.FullName == CompListComparer.ExpeditionCompClassName;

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

    [Flags]
    public enum StartupCompMods
    {
        None = 0,
        ShowMeYourHands = 1,
        VanillaCombatOverhaul = 2,
        VanillaMeleeModes = 4
    }

    public static class CompListComparer
    {
        internal const string ShowMeYourHandsPackageId = "Mlie.ShowMeYourHands";
        internal const string VanillaMeleeModesPackageId = "Aliza.VanillaMeleeModes";
        public const string VefPropsTypeName = "VEF.Apparels.CompProperties_ShieldBubble";
        public const string VefCompClassName = "VEF.Abilities.CompAbilities";
        public const string HospitalityPropsTypeName = "Hospitality.CompProperties_Guest";
        public const string HospitalityCompClassName = "Hospitality.CompGuest";
        public const string RimpsychePropsTypeName = RimpsycheCompat.PropsTypeName;
        public const string RimpsycheCompClassName = RimpsycheCompat.CompTypeName;
        public const string ExpeditionPropsTypeName = "KCBExpedition.CompProperties_ExCancel";
        public const string ExpeditionCompClassName = "KCBExpedition.CompExCancel";

        private sealed class StartupCompRule
        {
            public readonly StartupCompMods Mod;
            public readonly string PackageId;
            public readonly string PropsName;
            public readonly string CompName;
            private readonly Intelligence minimumIntelligence;

            public StartupCompRule(StartupCompMods mod, string packageId, Intelligence minimumIntelligence, string propsName, string compName)
            {
                Mod = mod;
                PackageId = packageId;
                this.minimumIntelligence = minimumIntelligence;
                PropsName = propsName;
                CompName = compName;
            }

            public bool Matches(CompSignature signature)
            {
                return signature.CompClass?.FullName == CompName
                    && (Mod == StartupCompMods.ShowMeYourHands
                        ? signature.PropsType == typeof(CompProperties)
                        : signature.PropsType?.FullName == PropsName);
            }

            public bool IsMismatched(CompSignature signature)
            {
                return (signature.CompClass?.FullName == CompName
                    || (Mod != StartupCompMods.ShowMeYourHands && signature.PropsType?.FullName == PropsName))
                    && !Matches(signature);
            }

            public bool AppliesTo(ThingDef def)
            {
                RaceProperties race = def.race;
                return race != null && (minimumIntelligence == Intelligence.Animal ? !def.IsCorpse
                    : minimumIntelligence == Intelligence.Humanlike ? race.Humanlike
                    : race.Humanlike || race.ToolUser);
            }

            public string Description => PackageId + " " + PropsName + " (compClass " + CompName + ")";
        }

        private static readonly StartupCompRule[] startupRules =
        {
            new StartupCompRule(StartupCompMods.ShowMeYourHands, ShowMeYourHandsPackageId, Intelligence.Animal,
                "Verse.CompProperties", "ShowMeYourHands.HandDrawer"),
            new StartupCompRule(StartupCompMods.VanillaCombatOverhaul, VanillaCombatOverhaulCompat.PackageId, Intelligence.ToolUser,
                "VanillaCombatOverhaul.CompProperties_FireMode", "VanillaCombatOverhaul.CompFireMode"),
            new StartupCompRule(StartupCompMods.VanillaCombatOverhaul, VanillaCombatOverhaulCompat.PackageId, Intelligence.ToolUser,
                "VanillaCombatOverhaul.CompProperties_HeightTarget", "VanillaCombatOverhaul.CompHeightTarget"),
            new StartupCompRule(StartupCompMods.VanillaCombatOverhaul, VanillaCombatOverhaulCompat.PackageId, Intelligence.Humanlike,
                "VanillaCombatOverhaul.CompProperties_Suppression", "VanillaCombatOverhaul.CompSuppression"),
            new StartupCompRule(StartupCompMods.VanillaCombatOverhaul, VanillaCombatOverhaulCompat.PackageId, Intelligence.Humanlike,
                "VanillaCombatOverhaul.CompProperties_Loadout", "VanillaCombatOverhaul.CompLoadout"),
            new StartupCompRule(StartupCompMods.VanillaMeleeModes, VanillaMeleeModesPackageId, Intelligence.ToolUser,
                "VMM_VanillaMeleeModes.Comps.VMM_CompProperties_MeleeMode", "VMM_VanillaMeleeModes.Comps.VMM_PawnCompMeleeMode")
        };

        internal static StartupCompMods ActiveStartupMods()
        {
            StartupCompMods mods = StartupCompMods.None;
            if (ModsConfig.IsActive(ShowMeYourHandsPackageId)) mods |= StartupCompMods.ShowMeYourHands;
            if (ModsConfig.IsActive(VanillaCombatOverhaulCompat.PackageId)) mods |= StartupCompMods.VanillaCombatOverhaul;
            if (ModsConfig.IsActive(VanillaMeleeModesPackageId)) mods |= StartupCompMods.VanillaMeleeModes;
            return mods;
        }

        internal static CompSignature[] CaptureStartupCompSignatures(IList<CompProperties> comps)
        {
            return comps == null ? Array.Empty<CompSignature>() : comps.Select(CompSignature.Of)
                .Where(signature => startupRules.Any(rule => rule.Matches(signature))).ToArray();
        }

        internal static string FirstRaceDifference(ThingDef original, ThingDef sentient, StartupCompMods mods, out bool hasVefExtra)
        {
            DmsRaceKind dmsKind = DeadMansSwitchCompat.KindOfSentient(sentient);
            return FirstRaceDifference(original, sentient, SentientMechRegistry.StartupCompSignaturesAtCloning(original, sentient),
                mods, signature => SentientCompRules.IsRemovedFromSentient(dmsKind, signature), out hasVefExtra);
        }

        public static string FirstRaceDifference(ThingDef original, ThingDef sentient, IReadOnlyList<CompSignature> atCloning,
            StartupCompMods mods, Func<CompSignature, bool> isAllowedRemoval, out bool hasVefExtra)
        {
            if (atCloning == null)
            {
                string drift = FirstDifference(original.comps, sentient.comps, isAllowedRemoval, out hasVefExtra);
                return "Missing clone-time record of audited comp signatures." + (drift == null ? "" : " " + drift);
            }
            if (mods == StartupCompMods.None)
            {
                return FirstDifference(original.comps, sentient.comps, isAllowedRemoval, out hasVefExtra);
            }

            var source = (original.comps ?? new List<CompProperties>()).Select(CompSignature.Of).ToList();
            var clone = (sentient.comps ?? new List<CompProperties>()).Select(CompSignature.Of).ToList();
            string WithSequences(string problem) => problem + " Original (" + source.Count + "): " + Format(source)
                + ". Sentient (" + clone.Count + "): " + Format(clone) + ".";

            hasVefExtra = false;
            if (clone.Count(signature => signature.IsSentientRecharge) != 1)
            {
                return WithSequences("Expected exactly one sentient recharge comp.");
            }
            int rechargeIndex = clone.FindIndex(signature => signature.IsSentientRecharge);
            var lateSource = new Dictionary<int, StartupCompRule>();
            var lateClone = new Dictionary<int, StartupCompRule>();
            foreach (StartupCompRule rule in startupRules)
            {
                if ((mods & rule.Mod) == 0)
                {
                    continue;
                }
                if (source.Any(rule.IsMismatched) || clone.Any(rule.IsMismatched))
                {
                    return WithSequences("Mismatched properties or comp class for " + rule.Description + ".");
                }
                int inheritedCount = atCloning.Count(rule.Matches);
                if (inheritedCount > 1)
                {
                    return WithSequences("Duplicate inherited entries for " + rule.Description + " at clone time.");
                }
                int sourceCount = source.Count(rule.Matches);
                int cloneCount = clone.Count(rule.Matches);
                int expectedSourceCount = inheritedCount == 1 || rule.AppliesTo(original) ? 1 : 0;
                int expectedCloneCount = inheritedCount == 1 || rule.AppliesTo(sentient) ? 1 : 0;
                if (sourceCount != expectedSourceCount || cloneCount != expectedCloneCount)
                {
                    return WithSequences("Expected " + expectedSourceCount + " original and " + expectedCloneCount + " sentient entries for "
                        + rule.Description + ", found " + sourceCount + " and " + cloneCount + ".");
                }
                if (inheritedCount != 0 || expectedCloneCount == 0)
                {
                    continue;
                }

                int cloneIndex = clone.FindIndex(rule.Matches);
                if (cloneIndex <= rechargeIndex)
                {
                    return WithSequences("Startup addition " + rule.Description + " must follow the sentient recharge comp.");
                }
                lateClone.Add(cloneIndex, rule);
                if (expectedSourceCount == 1)
                {
                    lateSource.Add(source.FindIndex(rule.Matches), rule);
                }
            }

            StartupCompRule[] sharedSource = lateSource.OrderBy(entry => entry.Key).Select(entry => entry.Value).ToArray();
            StartupCompRule[] sharedClone = lateClone.OrderBy(entry => entry.Key).Select(entry => entry.Value).Where(sharedSource.Contains).ToArray();
            for (int i = 0; i < sharedSource.Length; i++)
            {
                if (sharedSource[i] != sharedClone[i])
                {
                    return WithSequences("Shared startup additions are reordered: expected " + sharedSource[i].Description
                        + " but found " + sharedClone[i].Description + ".");
                }
            }
            string difference = FirstDifference(
                original.comps?.Where((_, index) => !lateSource.ContainsKey(index)).ToList(),
                sentient.comps?.Where((_, index) => !lateClone.ContainsKey(index)).ToList(),
                isAllowedRemoval, out hasVefExtra);
            return difference == null ? null : WithSequences(difference);
        }

        public static string FirstDifference(IList<CompProperties> original, IList<CompProperties> sentient, out bool hasVefExtra)
        {
            return FirstDifference(original, sentient, null, out hasVefExtra);
        }

        public static string FirstDifference(IList<CompProperties> original, IList<CompProperties> sentient, Func<CompSignature, bool> isAllowedRemoval, out bool hasVefExtra)
        {
            List<CompSignature> expected = ExpectedBase(original, isAllowedRemoval);
            List<CompSignature> actual = (sentient ?? new List<CompProperties>()).Select(CompSignature.Of).ToList();
            string difference = Difference(expected, actual, out hasVefExtra);
            if (difference == null)
            {
                return null;
            }
            string label = isAllowedRemoval == null ? "Source without overseer subject, plus the sentient recharge comp" : "Source without overseer subject and allowed removals, plus the sentient recharge comp";
            string note = "";
            if (TryExpeditionNormalization(original, actual, isAllowedRemoval, out List<CompSignature> normalizedExpected, out List<CompSignature> normalizedActual))
            {
                string normalizedDifference = Difference(normalizedExpected, normalizedActual, out bool normalizedVefExtra);
                if (normalizedDifference == null)
                {
                    hasVefExtra = normalizedVefExtra;
                    return null;
                }
                hasVefExtra = false;
                difference = normalizedDifference;
                note = " (after setting aside the Expedition cancel comp that [KCB] Mini Expeditions appends after the recharge comp; the sequences below still include it)";
            }
            return difference + note + " " + label + " (" + expected.Count + "): " + Format(expected)
                + ". Sentient (" + actual.Count + "): " + Format(actual) + ".";
        }

        private static bool TryExpeditionNormalization(IList<CompProperties> original, List<CompSignature> actual, Func<CompSignature, bool> isAllowedRemoval, out List<CompSignature> normalizedExpected, out List<CompSignature> normalizedActual)
        {
            normalizedExpected = null;
            normalizedActual = null;
            List<CompProperties> source = original == null ? new List<CompProperties>() : original.ToList();
            if (source.Count(c => CompSignature.Of(c).IsExpeditionCancel) != 1 || actual.Count(s => s.IsExpeditionCancel) != 1)
            {
                return false;
            }
            int expeditionIndex = actual.FindIndex(s => s.IsExpeditionCancel);
            int rechargeIndex = actual.FindIndex(s => s.IsSentientRecharge);
            if (rechargeIndex < 0 || expeditionIndex < rechargeIndex)
            {
                return false;
            }
            normalizedExpected = ExpectedBase(source.Where(c => !CompSignature.Of(c).IsExpeditionCancel).ToList(), isAllowedRemoval);
            normalizedActual = actual.Where((s, i) => i != expeditionIndex).ToList();
            return true;
        }

        public static List<CompSignature> ExpectedBase(IList<CompProperties> original)
        {
            return ExpectedBase(original, null);
        }

        public static List<CompSignature> ExpectedBase(IList<CompProperties> original, Func<CompSignature, bool> isAllowedRemoval)
        {
            List<CompSignature> expected = (original ?? new List<CompProperties>())
                .Where(c => !(c is CompProperties_OverseerSubject))
                .Select(CompSignature.Of)
                .Where(s => isAllowedRemoval == null || !isAllowedRemoval(s))
                .ToList();
            expected.Add(CompSignature.Of(new CompProperties_SentientRecharge()));
            return expected;
        }

        public static string Format(IList<CompSignature> signatures)
        {
            return signatures.Count == 0 ? "(none)" : string.Join(", ", signatures.Select((s, i) => "[" + i + "] " + s));
        }

        private static string Difference(List<CompSignature> expected, List<CompSignature> actual, out bool hasVefExtra)
        {
            hasVefExtra = false;
            int common = Math.Min(expected.Count, actual.Count);
            for (int i = 0; i < common; i++)
            {
                if (expected[i].Equals(actual[i]))
                {
                    continue;
                }
                int expectedCount = expected.Count(s => s.Equals(expected[i]));
                int actualCount = actual.Count(s => s.Equals(expected[i]));
                if (actualCount > 0 && expectedCount != actualCount)
                {
                    return "Entry " + i + " differs: expected " + expected[i] + " but found " + actual[i] + "; the source has " + expectedCount + " of the expected comp, the sentient def " + actualCount + ".";
                }
                bool actualInExpected = expected.Contains(actual[i]);
                bool expectedInActual = actual.Contains(expected[i]);
                if (actualInExpected && expectedInActual)
                {
                    return "Entry " + i + " is reordered: expected " + expected[i] + " but found " + actual[i] + ".";
                }
                if (!actualInExpected && expectedInActual)
                {
                    return "Entry " + i + " is an unexpected insertion: " + actual[i] + " (expected " + expected[i] + ").";
                }
                if (actualInExpected)
                {
                    return "Entry " + i + " is missing: expected " + expected[i] + " but found " + actual[i] + ".";
                }
                return "Entry " + i + " is changed: expected " + expected[i] + " but found " + actual[i] + ".";
            }
            if (actual.Count < expected.Count)
            {
                return "Entry " + common + " is missing: expected " + expected[common] + ".";
            }
            int vefCount = 0;
            int guestCount = 0;
            int psycheCount = 0;
            int isekaiCount = 0;
            int apocritonCount = 0;
            int passiveCount = 0;
            for (int i = expected.Count; i < actual.Count; i++)
            {
                if (actual[i].IsSentientRecharge)
                {
                    return "Entry " + i + " is a duplicate of the sentient recharge comp " + actual[i] + ".";
                }
                if (actual[i].IsSentientApocritonCoreRecharge)
                {
                    apocritonCount++;
                    if (apocritonCount > 1)
                    {
                        return "Entry " + i + " is a duplicate of the sentient Apocriton core recharge comp " + actual[i] + ".";
                    }
                    if (passiveCount > 0)
                    {
                        return "Entry " + i + " is the sentient Apocriton core recharge comp " + actual[i] + ", which conflicts with the passive recharge comp (the two would charge the same ability).";
                    }
                    continue;
                }
                if (actual[i].IsSentientApocritonPassiveRecharge)
                {
                    passiveCount++;
                    if (passiveCount > 1)
                    {
                        return "Entry " + i + " is a duplicate of the sentient Apocriton passive recharge comp " + actual[i] + ".";
                    }
                    if (apocritonCount > 0)
                    {
                        return "Entry " + i + " is the sentient Apocriton passive recharge comp " + actual[i] + ", which conflicts with the core recharge comp (the two would charge the same ability).";
                    }
                    continue;
                }
                if (actual[i].IsVefAbilities)
                {
                    vefCount++;
                    if (vefCount > 1)
                    {
                        return "Entry " + i + " is a duplicate of the VEF ability comp " + actual[i] + ".";
                    }
                    continue;
                }
                if (actual[i].IsHospitalityGuest)
                {
                    guestCount++;
                    if (guestCount > 1)
                    {
                        return "Entry " + i + " is a duplicate of the Hospitality guest comp " + actual[i] + ".";
                    }
                    continue;
                }
                if (actual[i].IsRimpsychePsyche)
                {
                    psycheCount++;
                    if (psycheCount > 1)
                    {
                        return "Entry " + i + " is a duplicate of the Rimpsyche psyche comp " + actual[i] + ".";
                    }
                    continue;
                }
                if (actual[i].IsIsekaiHumanlike)
                {
                    isekaiCount++;
                    if (isekaiCount > 1)
                    {
                        return "Entry " + i + " is a duplicate of the Isekai Leveling humanlike progression comp " + actual[i] + ".";
                    }
                    continue;
                }
                return "Entry " + i + " is unexpected: " + actual[i] + ".";
            }
            hasVefExtra = vefCount == 1;
            return null;
        }
    }
}
