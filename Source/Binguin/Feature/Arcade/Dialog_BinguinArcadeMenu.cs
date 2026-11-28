using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 游戏机主菜单：列出可用的小游戏，显示最高分，点击开始。
    /// 2026-11-28：加大窗口 + 滚动，修复第 4 个游戏（音游）被裁掉点不到的问题。
    /// </summary>
    public class Dialog_BinguinArcadeMenu : Window
    {
        private readonly Building_BinguinArcadeMachine building;
        private Vector2 scroll;
        private const float RowH = 84f;

        public Dialog_BinguinArcadeMenu(Building_BinguinArcadeMachine building)
        {
            this.building = building;
            doCloseButton = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = false;          // 开着菜单也让殖民地继续跑
            closeOnClickedOutside = false;
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(560f, 560f); }
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 32f), "Binguin_Arcade_Title".Translate());
            Text.Font = GameFont.Small;

            GameComponent_BinguinArcadeProgress progressTop = GameComponent_BinguinArcadeProgress.Instance;
            int points = progressTop == null ? 0 : progressTop.ArcadePoints;
            GUI.color = new Color(0.95f, 0.86f, 0.45f);
            Widgets.Label(new Rect(inRect.x, inRect.y + 30f, inRect.width, 20f),
                "Binguin_Arcade_Points".Translate(points.ToString()));
            GUI.color = new Color(0.78f, 0.85f, 0.95f);
            Widgets.Label(new Rect(inRect.x, inRect.y + 50f, inRect.width, 20f),
                "Binguin_Arcade_Choose".Translate());
            GUI.color = Color.white;

            IList<string> keys = ArcadeGames.Keys;
            Rect outer = new Rect(inRect.x, inRect.y + 74f, inRect.width, inRect.height - 96f);
            float contentH = keys.Count * RowH;
            Rect view = new Rect(0f, 0f, outer.width - 20f, Mathf.Max(outer.height, contentH));
            Widgets.BeginScrollView(outer, ref scroll, view);

            string startKey = null;
            float y = 0f;
            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                Rect row = new Rect(0f, y, view.width, RowH - 8f);
                Widgets.DrawBoxSolid(row, new Color(0.13f, 0.16f, 0.21f, 0.9f));

                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(row.x + 10f, row.y + 6f, row.width - 150f, 22f),
                    ArcadeGames.NameOf(key));
                GUI.color = new Color(0.72f, 0.78f, 0.86f);
                Widgets.Label(new Rect(row.x + 10f, row.y + 28f, row.width - 150f, 20f),
                    ArcadeGames.DescOf(key));
                GUI.color = new Color(0.68f, 0.88f, 1f);
                string sub;
                if (key == "platformer")
                {
                    GameComponent_BinguinArcadeProgress progress = GameComponent_BinguinArcadeProgress.Instance;
                    int lv = progress == null ? 1 : progress.PlatformerLevel;
                    int mx = progress == null ? 1 : progress.PlatformerMaxLevel;
                    sub = "Binguin_Arcade_Platformer_Progress".Translate(lv.ToString(), mx.ToString());
                }
                else
                {
                    sub = "Binguin_Arcade_Best".Translate(ArcadeGames.GetBest(key).ToString());
                }
                Widgets.Label(new Rect(row.x + 10f, row.y + 50f, row.width - 150f, 20f), sub);
                GUI.color = Color.white;

                if (Widgets.ButtonText(new Rect(row.xMax - 120f, row.y + 20f, 106f, 34f),
                        "Binguin_Arcade_Start".Translate()))
                {
                    startKey = key;
                    break;
                }
                y += RowH;
            }
            Widgets.EndScrollView();

            if (!startKey.NullOrEmpty())
            {
                if (startKey == "rhythm")
                {
                    Find.WindowStack.Add(new Dialog_BinguinRhythmSongs(building));
                }
                else
                {
                    ArcadeMinigame game = ArcadeGames.Create(startKey);
                    Find.WindowStack.Add(new Window_BinguinArcadeGame(building, game));
                }
                Close(true);
                return;
            }
        }
    }
}
