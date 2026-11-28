using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 音游选曲窗口：列出所有可用谱面（内置 Boss 三档 + 玩家自定义曲目）。
    /// </summary>
    public class Dialog_BinguinRhythmSongs : Window
    {
        private readonly Building_BinguinArcadeMachine building;
        private Vector2 scroll;

        public Dialog_BinguinRhythmSongs(Building_BinguinArcadeMachine building)
        {
            this.building = building;
            doCloseButton = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = false;
            closeOnClickedOutside = false;
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(640f, 560f); }
        }

        private static Color LevelColor(int level)
        {
            if (level <= 3) return new Color(0.35f, 0.75f, 0.45f);
            if (level <= 6) return new Color(0.35f, 0.65f, 0.85f);
            if (level <= 9) return new Color(0.85f, 0.72f, 0.30f);
            if (level <= 12) return new Color(0.88f, 0.48f, 0.28f);
            return new Color(0.85f, 0.28f, 0.40f);
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 32f), "Binguin_Arcade_SongPicker".Translate());
            Text.Font = GameFont.Small;

            GUI.color = new Color(0.78f, 0.85f, 0.95f);
            Widgets.Label(new Rect(inRect.x, inRect.y + 30f, inRect.width, 20f),
                "Binguin_Arcade_SongPickerHint".Translate());
            GUI.color = Color.white;

            List<RhythmChartDef> charts = BinguinRhythmSongs.AllCharts();
            Rect listOuter = new Rect(inRect.x, inRect.y + 58f, inRect.width, inRect.height - 100f);
            float rowH = 62f;
            Rect view = new Rect(0f, 0f, listOuter.width - 18f, Mathf.Max(listOuter.height, charts.Count * rowH));
            Widgets.BeginScrollView(listOuter, ref scroll, view);
            float y = 0f;
            for (int i = 0; i < charts.Count; i++)
            {
                RhythmChartDef def = charts[i];
                Rect row = new Rect(0f, y, view.width, rowH - 6f);
                Widgets.DrawBoxSolid(row, new Color(0.13f, 0.16f, 0.21f, 0.85f));
                Widgets.Label(new Rect(row.x + 60f, row.y + 6f, row.width - 200f, 22f), def.label);
                // 等级徽章
                Rect lv = new Rect(row.x + 8f, row.y + 8f, 46f, 20f);
                Widgets.DrawBoxSolid(lv, LevelColor(def.level));
                Text.Anchor = TextAnchor.MiddleCenter;
                Text.Font = GameFont.Tiny;
                GUI.color = Color.white;
                Widgets.Label(lv, "Lv." + def.level);
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
                GUI.color = new Color(0.7f, 0.78f, 0.88f);
                Widgets.Label(new Rect(row.x + 60f, row.y + 28f, row.width - 200f, 20f),
                    "Binguin_Arcade_SongInfo".Translate(
                        def.duration.ToString("0.0"), def.Notes.Count.ToString()));
                GUI.color = Color.white;
                if (Widgets.ButtonText(new Rect(row.xMax - 112f, row.y + 12f, 100f, 30f),
                        "Binguin_Arcade_Start".Translate()))
                {
                    ArcadeMinigame game = new Minigame_Rhythm(def.defName);
                    Find.WindowStack.Add(new Window_BinguinArcadeGame(building, game));
                    Close(true);
                    return;
                }
                y += rowH;
            }
            Widgets.EndScrollView();
        }
    }
}
