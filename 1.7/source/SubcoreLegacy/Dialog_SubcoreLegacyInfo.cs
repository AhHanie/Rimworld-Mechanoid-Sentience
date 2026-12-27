using UnityEngine;
using Verse;

namespace Mechanoid_Sentience
{
    internal sealed class Dialog_SubcoreLegacyInfo : Window
    {
        private static readonly string[] sections = { "Awakening", "Retrofit", "Ripscan", "Decay", "Defection", "Work", "Profiles" };
        private Vector2 scrollPosition;

        public Dialog_SubcoreLegacyInfo()
        {
            layer = WindowLayer.Dialog;
            doCloseButton = true;
            doCloseX = true;
            closeOnAccept = false;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override Vector2 InitialSize => new Vector2(Mathf.Min(760f, UI.screenWidth - 20f), Mathf.Min(680f, UI.screenHeight - 20f));

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            string title = "MS.Legacy.HelpTitle".Translate();
            float titleWidth = inRect.width - 30f;
            float titleHeight = Text.CalcHeight(title, titleWidth);
            Widgets.Label(new Rect(0f, 0f, titleWidth, titleHeight), title);
            Text.Font = GameFont.Small;

            Rect viewport = new Rect(0f, titleHeight + 12f, inRect.width, inRect.height - titleHeight - CloseButSize.y - 24f);
            float width = viewport.width - 20f;
            var headings = new string[sections.Length];
            var bodies = new string[sections.Length];
            float contentHeight = 0f;
            for (int i = 0; i < sections.Length; i++)
            {
                headings[i] = ("MS.Legacy.Help." + sections[i] + ".Heading").Translate();
                string key = "MS.Legacy.Help." + sections[i] + ".Body";
                bodies[i] = sections[i] == "Ripscan" ? key.Translate(LegacyGame.OpinionDurationDays) : key.Translate();
                contentHeight += Text.CalcHeight(headings[i], width) + 4f + Text.CalcHeight(bodies[i], width) + 14f;
            }

            Widgets.BeginScrollView(viewport, ref scrollPosition, new Rect(0f, 0f, width, contentHeight));
            float y = 0f;
            for (int i = 0; i < sections.Length; i++)
            {
                y = DrawWrapped(headings[i], y, width) + 4f;
                y = DrawWrapped(bodies[i], y, width) + 14f;
            }
            Widgets.EndScrollView();
        }

        private static float DrawWrapped(string value, float y, float width)
        {
            float height = Text.CalcHeight(value, width);
            Widgets.Label(new Rect(0f, y, width, height), value);
            return y + height;
        }
    }
}
