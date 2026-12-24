using HarmonyLib;
using UnityEngine;
using Verse;

namespace Mechanoid_Sentience
{
    public class Mod : Verse.Mod
    {
        public const string HarmonyId = "sk.mechanoidsentience";

        public static ModContentPack ContentPack { get; private set; }

        public Mod(ModContentPack content) : base(content)
        {
            ContentPack = content;
            GetSettings<ModSettings>();

            var harmony = new Harmony(HarmonyId);
            harmony.PatchAllUncategorized(typeof(Mod).Assembly);
            if (ModLister.GetActiveModWithIdentifier(PlayLogEntry_Interaction_SpeakUp.PackageId, ignorePostfix: true) != null)
            {
                try
                {
                    harmony.PatchCategory(typeof(Mod).Assembly, PlayLogEntry_Interaction_SpeakUp.PatchCategory);
                }
                catch (HarmonyException exception)
                {
                    Log.Warning($"[Mechanoid Sentience] Could not apply SpeakUp compatibility to PlayLogEntry_Interaction.ToGameStringFromPOV_Worker. {exception}");
                }
            }
        }

        public override string SettingsCategory()
        {
            return "MechanoidSentience.SettingsTitle".Translate();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            ModSettingsWindow.Draw(inRect);
            base.DoSettingsWindowContents(inRect);
        }
    }
}
