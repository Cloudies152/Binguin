using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 游戏机主菜单：列出可用的小游戏，显示最高分，点击开始。
    /// </summary>
    public class Dialog_BinguinArcadeMenu : Window
    {
        private readonly Building_BinguinArcadeMachine building;

        public Dialog_BinguinArcadeMenu(Building_BinguinArcadeMachine building)
        {
            this.building = building;
            doCloseButton = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
            closeOnClickedOutside = false;
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(520f, 420f); }
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 32f), "Binguin_Arcade_Title".Translate());
            Text.Font = GameFont.Small;

            GUI.color = new Color(0.78f, 0.85f, 0.95f);
            Widgets.Label(new Rect(inRect.x, inRect.y + 30f, inRect.width, 20f),
                "Binguin_Arcade_Choose".Translate());
            GUI.color = Color.white;

            GameComponent_BinguinArcadeProgress progressTop = GameComponent_BinguinArcadeProgress.Instance;
            int points = progressTop == null ? 0 : progressTop.ArcadePoints;
            GUI.color = new Color(0.95f, 0.86f, 0.45f);
            Widgets.Label(new Rect(inRect.x, inRect.y + 48f, inRect.width, 20f),
                "Binguin_Arcade_Points".Translate(points.ToString()));
            GUI.color = Color.white;

            IList<string> keys = ArcadeGames.Keys;
            float y = inRect.y + 74f;
            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                Rect row = new Rect(inRect.x, y, inRect.width, 82f);
                Widgets.DrawBoxSolid(row, new Color(0.13f, 0.16f, 0.21f, 0.85f));

                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(row.x + 10f, row.y + 8f, row.width - 150f, 22f),
                    ArcadeGames.NameOf(key));
                GUI.color = new Color(0.72f, 0.78f, 0.86f);
                Widgets.Label(new Rect(row.x + 10f, row.y + 32f, row.width - 150f, 20f),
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
                Widgets.Label(new Rect(row.x + 10f, row.y + 54f, row.width - 150f, 20f), sub);
                GUI.color = Color.white;

                if (key == "rhythm")
                {
                    Binguin.Core.BinguinSettings st = Binguin.Core.BinguinMod.Settings;
                    int diff = st == null ? 1 : st.rhythmDifficulty;
                    string diffKey = diff <= 0 ? "Binguin_Arcade_Diff_Easy"
                        : diff >= 2 ? "Binguin_Arcade_Diff_Hard" : "Binguin_Arcade_Diff_Normal";
                    if (Widgets.ButtonText(new Rect(row.xMax - 246f, row.y + 24f, 118f, 34f),
                            "Binguin_Arcade_Difficulty".Translate(diffKey.Translate().ToString())))
                    {
                        if (st != null)
                        {
                            st.rhythmDifficulty = (st.rhythmDifficulty + 1) % 3;
                        }
                    }
                }
                if (Widgets.ButtonText(new Rect(row.xMax - 120f, row.y + 24f, 106f, 34f),
                        "Binguin_Arcade_Start".Translate()))
                {
                    ArcadeMinigame game = ArcadeGames.Create(key);
                    Find.WindowStack.Add(new Window_BinguinArcadeGame(building, game));
                    Close(true);
                    return;
                }
                y += 90f;
            }
        }
    }
}
