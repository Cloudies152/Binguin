using RimWorld;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 街机游戏窗口：承载一个 ArcadeMinigame，负责输入转发、计时、分数与结算。
    /// forcePause=true，游戏内暂停时也能玩（改用 realtime 计时）。
    /// </summary>
    public class Window_BinguinArcadeGame : Window
    {
        private readonly Building_BinguinArcadeMachine building;
        private readonly ArcadeMinigame game;
        private Rect gameArea;
        private float lastTime;
        private float bestAtOpen;

        public Window_BinguinArcadeGame(Building_BinguinArcadeMachine building, ArcadeMinigame game)
        {
            this.building = building;
            this.game = game;
            doCloseButton = false;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = false;   // 玩小游戏时殖民地继续运行
            closeOnClickedOutside = false;
            bestAtOpen = ArcadeGames.GetBest(game.Key);
            game.Begin();   // 关键：进窗口立刻初始化（否则音游 chart 为 null，显示「谱面或音频缺失」）
            lastTime = Time.realtimeSinceStartup;
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(900f, 640f); }
        }

        private void Restart()
        {
            game.Begin();
            lastTime = 0f;
        }

        private void BackToMenu()
        {
            Close(true);
            if (building != null && !building.Destroyed)
            {
                Find.WindowStack.Add(new Dialog_BinguinArcadeMenu(building));
            }
        }

        private void Settle()
        {
            if (game.Rewarded)
            {
                return;
            }
            game.Rewarded = true;
            if (game.Score <= 0)
            {
                return;   // 0 分不结算，避免开局失败也算成绩
            }
            bool newBest = ArcadeGames.ReportScore(game.Key, game.Score);
            ArcadeGames.AwardPoints(game.Key, game.Score);
            ArcadeGames.TryGiveReward(game.Key, game.Score);
            if (newBest)
            {
                Messages.Message(
                    "Binguin_Arcade_NewBest".Translate(game.Score.ToString()),
                    MessageTypeDefOf.PositiveEvent, false);
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            // ---- 顶部信息 ----
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width - 120f, 32f), game.NameKey.Translate());
            Text.Font = GameFont.Small;

            GUI.color = new Color(0.75f, 0.85f, 1f);
            Widgets.Label(new Rect(inRect.x + inRect.width - 240f, inRect.y + 4f, 240f, 22f),
                "Binguin_Arcade_ScoreLine".Translate(game.Score.ToString(),
                    Mathf.Max(bestAtOpen, game.Score).ToString()));
            GUI.color = Color.white;

            Widgets.Label(new Rect(inRect.x, inRect.y + 30f, inRect.width, 20f),
                game.DescKey.Translate());

            // ---- 游戏区 ----
            gameArea = new Rect(inRect.x, inRect.y + 56f, inRect.width, inRect.height - 128f);

            float now = Time.realtimeSinceStartup;
            float dt = lastTime <= 0f ? 0f : Mathf.Min(0.05f, now - lastTime);
            lastTime = now;

            if (!game.GameOver)
            {
                game.Update(dt, gameArea);
            }
            game.Draw(gameArea);

            // ---- 输入 ----
            Event e = Event.current;
            if (e != null && gameArea.Contains(e.mousePosition))
            {
                Vector2 local = new Vector2(e.mousePosition.x - gameArea.x, e.mousePosition.y - gameArea.y);
                if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag)
                {
                    game.MouseMove(local, gameArea);
                }
                else if (e.type == EventType.MouseDown)
                {
                    game.MouseDown(local, gameArea);
                }
            }
            if (e != null && e.type == EventType.KeyDown)
            {
                game.KeyDown(e.keyCode);
                e.Use();
            }
            else if (e != null && e.type == EventType.KeyUp)
            {
                game.KeyUp(e.keyCode);
            }

            // ---- 结束提示 ----
            if (game.GameOver && !game.OwnsGameOverScreen)
            {
                Settle();
                Rect over = new Rect(gameArea.x + gameArea.width * 0.22f,
                    gameArea.y + gameArea.height * 0.36f,
                    gameArea.width * 0.56f, 74f);
                FillRect(over, new Color(0f, 0f, 0f, 0.72f));
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(over, "Binguin_Arcade_GameOver".Translate(game.Score.ToString()));
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
            }

            // ---- 底部按钮 ----
            float by = inRect.yMax - 46f;
            // 暂停/继续殖民地（窗口会吸收输入，所以给个按钮）
            bool paused = Find.TickManager.Paused;
            if (Widgets.ButtonText(new Rect(inRect.xMax - 320f, by, 150f, 34f),
                    paused ? "Binguin_Arcade_Resume".Translate() : "Binguin_Arcade_Pause".Translate()))
            {
                Find.TickManager.TogglePaused();
            }
            if (Widgets.ButtonText(new Rect(inRect.x, by, 150f, 34f), "Binguin_Arcade_Restart".Translate()))
            {
                Restart();
            }
            if (Widgets.ButtonText(new Rect(inRect.x + 162f, by, 150f, 34f), "Binguin_Arcade_Back".Translate()))
            {
                BackToMenu();
            }
            if (Widgets.ButtonText(new Rect(inRect.xMax - 150f, by, 150f, 34f), "Binguin_Arcade_Close".Translate()))
            {
                Close(true);
            }
        }

        public override void PostClose()
        {
            // 先释放资源（音游的音频对象），再结算分数；
            // 任何一步抛错都不能让 End() 被跳过。
            try
            {
                if (game != null)
                {
                    game.End();
                }
            }
            finally
            {
                // 交给 Settle 统一结算（它自带 Rewarded 去重和 0 分拦截）
                if (game != null)
                {
                    Settle();
                }
            }
        }

        private static void FillRect(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, BaseContent.WhiteTex);
            GUI.color = old;
        }
    }
}
