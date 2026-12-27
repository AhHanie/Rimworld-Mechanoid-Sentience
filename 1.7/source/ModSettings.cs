using System;
using Verse;

namespace Mechanoid_Sentience
{
    public class ModSettings : Verse.ModSettings
    {
        public static bool EnableSpontaneousAwakening = true;
        public static bool AllowSentientMechsInClusters;
        public static bool UseCloseUpPortraits = false;
        public static bool EnableDebugLogging = false;
        public static bool EnableSubcoreLegacy;
        public static int DefectionChancePercent = LegacyGame.DefaultDefectionChance;
        public static int DonorMemoryLifetimeDays = LegacyGame.DefaultLifetimeDays;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref EnableSpontaneousAwakening, "enableSpontaneousAwakening", true);
            Scribe_Values.Look(ref AllowSentientMechsInClusters, "allowSentientMechsInClusters", false);
            Scribe_Values.Look(ref UseCloseUpPortraits, "useCloseUpPortraits", false);
            Scribe_Values.Look(ref EnableDebugLogging, "enableDebugLogging", false);
            Scribe_Values.Look(ref EnableSubcoreLegacy, "enableSubcoreLegacy", false);
            Scribe_Values.Look(ref DefectionChancePercent, "defectionChancePercent", LegacyGame.DefaultDefectionChance);
            Scribe_Values.Look(ref DonorMemoryLifetimeDays, "donorMemoryLifetimeDays", LegacyGame.DefaultLifetimeDays);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                DefectionChancePercent = Math.Clamp(DefectionChancePercent, LegacyGame.MinDefectionChance, LegacyGame.MaxDefectionChance);
                DonorMemoryLifetimeDays = Math.Clamp(DonorMemoryLifetimeDays, LegacyGame.MinLifetimeDays, LegacyGame.MaxLifetimeDays);
            }
        }
    }
}
