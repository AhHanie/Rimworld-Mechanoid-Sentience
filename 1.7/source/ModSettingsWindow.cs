using UnityEngine;
using Verse;

namespace Mechanoid_Sentience
{
    public static class ModSettingsWindow
    {
        public static void Draw(Rect parent)
        {
            var listing = new Listing_Standard();
            listing.Begin(parent);
            listing.CheckboxLabeled(
                "MechanoidSentience.EnableSpontaneousAwakening".Translate(),
                ref ModSettings.EnableSpontaneousAwakening,
                "MS.Legacy.SpontaneousTooltip".Translate());
            listing.CheckboxLabeled(
                "MechanoidSentience.AllowSentientMechsInClusters".Translate(),
                ref ModSettings.AllowSentientMechsInClusters,
                "MechanoidSentience.AllowSentientMechsInClustersTooltip".Translate());
            string portraitTooltip = CustomPortraitsCompat.IsEnabled
                ? "MechanoidSentience.UseCloseUpPortraitsCustomPortraitsTooltip"
                : "MechanoidSentience.UseCloseUpPortraitsTooltip";
            listing.CheckboxLabeled(
                "MechanoidSentience.UseCloseUpPortraits".Translate(),
                ref ModSettings.UseCloseUpPortraits,
                portraitTooltip.Translate());
            DrawLegacyRow(listing);
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && ModSettings.EnableSubcoreLegacy;
            try
            {
                ModSettings.DefectionChancePercent = DrawSlider(listing, "MS.Legacy.DefectionSetting", "MS.Legacy.DefectionTooltip",
                    ModSettings.DefectionChancePercent, LegacyGame.MinDefectionChance, LegacyGame.MaxDefectionChance);
                ModSettings.DonorMemoryLifetimeDays = DrawSlider(listing, "MS.Legacy.LifetimeSetting", "MS.Legacy.LifetimeTooltip",
                    ModSettings.DonorMemoryLifetimeDays, LegacyGame.MinLifetimeDays, LegacyGame.MaxLifetimeDays);
            }
            finally
            {
                GUI.enabled = wasEnabled;
            }
            listing.CheckboxLabeled(
                "MechanoidSentience.EnableDebugLogging".Translate(),
                ref ModSettings.EnableDebugLogging,
                "MechanoidSentience.EnableDebugLoggingTooltip".Translate());
            listing.End();
        }

        private static void DrawLegacyRow(Listing_Standard listing)
        {
            const float iconSize = 22f;
            const float controlSize = 24f;
            const float gap = 6f;
            string label = "MS.Legacy.Setting".Translate();
            float labelWidth = Mathf.Min(Text.CalcSize(label).x + 1f, listing.ColumnWidth - iconSize - controlSize - gap * 2f);
            Rect row = listing.GetRect(Mathf.Max(controlSize, Text.CalcHeight(label, labelWidth)));
            var labelRect = new Rect(row.x, row.y, labelWidth, row.height);
            var infoRect = new Rect(labelRect.xMax + gap, row.y, iconSize, iconSize);
            Widgets.Label(labelRect, label);
            TooltipHandler.TipRegion(labelRect, "MS.Legacy.SettingTooltip".Translate());
            if (Widgets.ButtonImage(infoRect, TexButton.Info, tooltip: "MS.Legacy.HelpTitle".Translate())
                && !Find.WindowStack.IsOpen<Dialog_SubcoreLegacyInfo>())
            {
                Find.WindowStack.Add(new Dialog_SubcoreLegacyInfo());
            }
            Widgets.Checkbox(row.xMax - controlSize, row.y, ref ModSettings.EnableSubcoreLegacy, controlSize);
            TooltipHandler.TipRegion(new Rect(row.xMax - controlSize, row.y, controlSize, controlSize), "MS.Legacy.SettingTooltip".Translate());
            listing.Gap();
        }

        private static int DrawSlider(Listing_Standard listing, string labelKey, string tooltipKey, int value, int min, int max)
        {
            string label = labelKey.Translate(value);
            Rect labelRect = listing.GetRect(Text.CalcHeight(label, listing.ColumnWidth));
            Widgets.Label(labelRect, label);
            Rect sliderRect = listing.GetRect(20f);
            int selection = Mathf.RoundToInt(Widgets.HorizontalSlider(sliderRect, value, min, max, roundTo: 1f));
            TooltipHandler.TipRegion(new Rect(labelRect.x, labelRect.y, labelRect.width, sliderRect.yMax - labelRect.y), tooltipKey.Translate());
            return selection;
        }
    }
}
