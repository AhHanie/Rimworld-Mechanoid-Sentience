using System;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    public sealed class LegacyGame : GameComponent
    {
        public const int DefaultDefectionChance = 15;
        public const int MinDefectionChance = 0;
        public const int MaxDefectionChance = 100;
        public const int DefaultLifetimeDays = 30;
        public const int MinLifetimeDays = 1;
        public const int MaxLifetimeDays = 120;
        public const int GraceDivisor = 6;
        public const int OpinionDurationDays = 30;

        private double decay;
        private double decayPerTick;

        public LegacyGame(Game game)
        {
            ReadSettings();
        }

        public static LegacyGame CurrentGame => Current.Game?.GetComponent<LegacyGame>();
        public static bool Active => CurrentGame?.Enabled == true;
        public static double Decay => CurrentGame?.decay ?? 0d;

        public bool Enabled { get; private set; }
        public int DefectionChance { get; private set; }
        internal bool EncountersEnabled => Enabled && DefectionChance > 0 && ModSettings.EnableSpontaneousAwakening;

        private void ReadSettings()
        {
            Enabled = ModsConfig.BiotechActive && ModSettings.EnableSubcoreLegacy;
            DefectionChance = Math.Clamp(ModSettings.DefectionChancePercent, MinDefectionChance, MaxDefectionChance);
            decayPerTick = 1d / (Math.Clamp(ModSettings.DonorMemoryLifetimeDays, MinLifetimeDays, MaxLifetimeDays) * GenDate.TicksPerDay);
        }

        public override void LoadedGame() => ReadSettings();

        public override void GameComponentTick()
        {
            if (Enabled)
            {
                decay += decayPerTick;
            }
        }

#if DEBUG
        internal void AdvanceTestDecay(double progress) => decay += progress;
#endif

        public override void ExposeData()
        {
            Scribe_Values.Look(ref decay, "decay");
        }

#if DEBUG
        internal void SetTestRules(bool enabled, int chance = DefaultDefectionChance)
        {
            Enabled = enabled;
            DefectionChance = chance;
        }
#endif
    }
}
