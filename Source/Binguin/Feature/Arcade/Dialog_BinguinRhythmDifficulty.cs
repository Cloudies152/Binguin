using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 音游选曲（第二级）：选难度（简单 / 普通 / 困难 / 自定义），显示等级与音符数。
    /// </summary>
    public class Dialog_BinguinRhythmDifficulty : Window
    {
        private readonly Building_BinguinArcadeMachine building;
        private readonly RhythmSong song;
        private Vector2 scroll;

        public Dialog_BinguinRhythmDifficulty(Building_BinguinArcadeMachine building, RhythmSong song)
        {
            this.building = building;
            this.song = song;
            doCloseButton = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = false;
            closeOnClickedOutside = false;
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(560f, 460f); }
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
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 32f), song.CleanTitle().ToString());
            Text.Font = GameFont.Small;

            GUI.color = new Color(0.78f, 0.85f, 0.95f);
            Widgets.Label(new Rect(inRect.x, inRect.y + 30f, inRect.width, 20f),
                "Binguin_Arcade_DiffHint".Translate());
            GUI.color = Color.white;

            List<RhythmChartDef> charts = song.Charts;
            Rect outer = new Rect(inRect.x, inRect.y + 60f, inRect.width, inRect.height - 120f);
            float rowH = 62f;
            Rect view = new Rect(0f, 0f, outer.width - 20f, Mathf.Max(outer.height, charts.Count * rowH));
            Widgets.BeginScrollView(outer, ref scroll, view);

            RhythmChartDef picked = null;
            float y = 0f;
            for (int i = 0; i < charts.Count; i++)
            {
                RhythmChartDef def = charts[i];
                Rect row = new Rect(0f, y, view.width, rowH - 6f);
                Widgets.DrawBoxSolid(row, new Color(0.13f, 0.16f, 0.21f, 0.9f));

                // 等级徽章
                Rect lv = new Rect(row.x + 8f, row.y + 12f, 52f, 26f);
                Widgets.DrawBoxSolid(lv, LevelColor(def.level));
                Text.Anchor = TextAnchor.MiddleCenter;
                Text.Font = GameFont.Tiny;
                GUI.color = Color.white;
                Widgets.Label(lv, "Lv." + def.level);
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;

                Widgets.Label(new Rect(row.x + 70f, row.y + 6f, row.width - 210f, 22f),
                    song.DifficultyName(def));
                GUI.color = new Color(0.7f, 0.78f, 0.88f);
                Widgets.Label(new Rect(row.x + 70f, row.y + 28f, row.width - 210f, 20f),
                    "Binguin_Arcade_SongInfo".Translate(
                        def.duration.ToString("0.0"), def.Notes.Count.ToString()));
                GUI.color = Color.white;

                if (Widgets.ButtonText(new Rect(row.xMax - 116f, row.y + 14f, 100f, 30f),
                        "Binguin_Arcade_Start".Translate()))
                {
                    picked = def;
                    break;
                }
                y += rowH;
            }
            Widgets.EndScrollView();

            if (picked != null)
            {
                ArcadeMinigame game = new Minigame_Rhythm(picked.defName);
                Find.WindowStack.Add(new Window_BinguinArcadeGame(building, game));
                Close(true);
                return;
            }

            if (Widgets.ButtonText(new Rect(inRect.x, inRect.yMax - 46f, 130f, 34f),
                    "Binguin_Arcade_BackToSongs".Translate()))
            {
                Find.WindowStack.Add(new Dialog_BinguinRhythmSongs(building));
                Close(true);
            }
        }
    }
}
