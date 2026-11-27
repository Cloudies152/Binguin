using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 横版跳跃闯关（马里奥式）。
    /// 8 关，关卡确定性生成；进度（当前关 / 最高关 / 金币）写进 GameComponent，随存档保留。
    /// 操作：A/D 或 ←/→ 移动，空格/W/↑ 跳。
    /// </summary>
    public class Minigame_Platformer : ArcadeMinigame
    {
        private const float Gravity = 46f;
        private const float JumpSpeed = 15.2f;
        private const float MoveSpeed = 7.4f;
        private const float MaxFall = 34f;
        private const float PlayerW = 0.72f;
        private const float PlayerH = 0.94f;
        private const float CoyoteTime = 0.10f;
        private const float JumpBuffer = 0.12f;
        private const float InvulnTime = 1.3f;

        private readonly HashSet<KeyCode> held = new HashSet<KeyCode>();
        private PlatformerLevel level;
        private float px;
        private float py;
        private float vx;
        private float vy;
        private bool onGround;
        private float coyote;
        private float jumpBuffer;
        private int hearts;
        private int coinsThisLevel;
        private float invuln;
        private int facing = 1;
        private bool finished;
        private bool started;
        private float cameraX;
        private float runTimer;
        private float levelTime;

        public override string Key
        {
            get { return "platformer"; }
        }

        public override string NameKey
        {
            get { return "Binguin_Arcade_Platformer_Name"; }
        }

        public override string DescKey
        {
            get { return "Binguin_Arcade_Platformer_Desc"; }
        }

        public int LevelIndex
        {
            get { return level == null ? 1 : level.Index; }
        }

        public override void Begin()
        {
            held.Clear();
            Score = 0;
            GameComponent_BinguinArcadeProgress progress = GameComponent_BinguinArcadeProgress.Instance;
            int index = progress == null ? 1 : Mathf.Clamp(progress.PlatformerLevel, 1, PlatformerLevel.MaxLevel);
            StartLevel(index);
        }

        private void StartLevel(int index)
        {
            level = new PlatformerLevel(index);
            px = level.StartX;
            py = level.StartY;
            vx = 0f;
            vy = 0f;
            onGround = false;
            coyote = 0f;
            jumpBuffer = 0f;
            hearts = 3;
            coinsThisLevel = 0;
            invuln = 0f;
            finished = false;
            started = false;
            cameraX = 0f;
            runTimer = 0f;
            levelTime = 0f;
            GameOver = false;
            Rewarded = false;
            held.Clear();
        }

        public override void KeyDown(KeyCode key)
        {
            held.Add(key);
            if (key == KeyCode.Space || key == KeyCode.W || key == KeyCode.UpArrow)
            {
                jumpBuffer = JumpBuffer;
            }
            started = true;
        }

        public override void KeyUp(KeyCode key)
        {
            held.Remove(key);
        }

        private bool Held(KeyCode a, KeyCode b, KeyCode c)
        {
            return held.Contains(a) || held.Contains(b) || held.Contains(c);
        }

        private bool SolidAt(int x, int y)
        {
            return level.IsSolid(x, y);
        }

        private bool OverlapsSolid(float x, float y)
        {
            int x0 = Mathf.FloorToInt(x - PlayerW / 2f);
            int x1 = Mathf.FloorToInt(x + PlayerW / 2f - 0.001f);
            int y0 = Mathf.FloorToInt(y);
            int y1 = Mathf.FloorToInt(y + PlayerH - 0.001f);
            for (int tx = x0; tx <= x1; tx++)
            {
                for (int ty = y0; ty <= y1; ty++)
                {
                    if (SolidAt(tx, ty))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public override void Update(float dt, Rect area)
        {
            if (GameOver || level == null)
            {
                return;
            }
            if (dt <= 0f)
            {
                return;
            }
            runTimer += dt;
            if (!finished)
            {
                levelTime += dt;
            }

            if (!started)
            {
                return;
            }

            // ---- 水平输入 ----
            float target = 0f;
            if (held.Contains(KeyCode.A) || held.Contains(KeyCode.LeftArrow))
            {
                target -= 1f;
            }
            if (held.Contains(KeyCode.D) || held.Contains(KeyCode.RightArrow))
            {
                target += 1f;
            }
            if (target != 0f)
            {
                facing = target > 0f ? 1 : -1;
            }
            float accel = onGround ? 55f : 38f;
            vx = Mathf.MoveTowards(vx, target * MoveSpeed, accel * dt);
            if (target == 0f && onGround)
            {
                vx = Mathf.MoveTowards(vx, 0f, 42f * dt);
            }

            // ---- 跳跃 ----
            jumpBuffer -= dt;
            coyote -= dt;
            if (jumpBuffer > 0f && coyote > 0f)
            {
                vy = JumpSpeed;
                jumpBuffer = 0f;
                coyote = 0f;
                onGround = false;
            }
            // 松开跳跃键提前截断上升，手感更像马里奥
            if (vy > 0f && !held.Contains(KeyCode.Space) && !held.Contains(KeyCode.W) && !held.Contains(KeyCode.UpArrow))
            {
                vy -= Gravity * 1.2f * dt;
            }

            // ---- 重力 ----
            vy = Mathf.Max(vy - Gravity * dt, -MaxFall);

            // ---- 位移与碰撞 ----
            MoveX(vx * dt);
            MoveY(vy * dt);

            // ---- 地形状态 ----
            bool grounded = OverlapsSolid(px, py - 0.07f) && vy <= 0.01f;
            if (grounded)
            {
                onGround = true;
                coyote = CoyoteTime;
            }
            else
            {
                onGround = false;
            }

            // ---- 掉坑 ----
            if (py < -2f)
            {
                Hurt(true);
            }

            // ---- 金币 ----
            for (int i = level.Coins.Count - 1; i >= 0; i--)
            {
                IntVec3 c = level.Coins[i];
                if (Mathf.Abs(px - (c.x + 0.5f)) < 0.75f && Mathf.Abs((py + PlayerH / 2f) - (c.z + 0.5f)) < 0.85f)
                {
                    level.Coins.RemoveAt(i);
                    coinsThisLevel++;
                    Score += 10;
                }
            }

            // ---- 敌人 ----
            for (int i = 0; i < level.Enemies.Count; i++)
            {
                PlatformerEnemy e = level.Enemies[i];
                e.X += e.Dir * e.Speed * dt;
                if (e.X < e.MinX)
                {
                    e.X = e.MinX;
                    e.Dir = 1;
                }
                else if (e.X > e.MaxX)
                {
                    e.X = e.MaxX;
                    e.Dir = -1;
                }
                if (invuln <= 0f
                    && Mathf.Abs(px - e.X) < (PlayerW + 0.8f) / 2f
                    && Mathf.Abs((py + PlayerH / 2f) - (e.Y + 0.4f)) < (PlayerH + 0.8f) / 2f)
                {
                    Hurt(false);
                    vx = -facing * 7f;
                    vy = 9f;
                }
            }

            // ---- 受伤无敌计时 ----
            if (invuln > 0f)
            {
                invuln -= dt;
            }

            // ---- 终点 ----
            if (!finished && px >= level.GoalX)
            {
                FinishLevel();
            }

            // ---- 相机 ----
            float viewW = area.width / Mathf.Max(1f, area.height / PlatformerLevel.Height);
            float wantX = Mathf.Clamp(px - viewW * 0.38f, 0f, Mathf.Max(0f, level.Width - viewW));
            cameraX = Mathf.Lerp(cameraX, wantX, 1f - Mathf.Exp(-8f * dt));
        }

        private void MoveX(float dx)
        {
            if (dx == 0f)
            {
                return;
            }
            float sign = Mathf.Sign(dx);
            float remain = Mathf.Abs(dx);
            while (remain > 0f)
            {
                float step = Mathf.Min(0.12f, remain);
                float nx = px + sign * step;
                if (OverlapsSolid(nx, py))
                {
                    vx = 0f;
                    return;
                }
                px = nx;
                remain -= step;
            }
        }

        private void MoveY(float dy)
        {
            if (dy == 0f)
            {
                return;
            }
            float sign = Mathf.Sign(dy);
            float remain = Mathf.Abs(dy);
            while (remain > 0f)
            {
                float step = Mathf.Min(0.10f, remain);
                float ny = py + sign * step;
                if (OverlapsSolid(px, ny))
                {
                    if (sign < 0f)
                    {
                        onGround = true;
                        coyote = CoyoteTime;
                    }
                    vy = 0f;
                    return;
                }
                py = ny;
                remain -= step;
            }
        }

        private void Hurt(bool fell)
        {
            hearts--;
            invuln = InvulnTime;
            if (hearts <= 0)
            {
                GameOver = true;
                return;
            }
            // 回到本关起点（掉坑时）或原地（被怪撞时）
            if (fell)
            {
                px = level.StartX;
                py = level.StartY;
                vx = 0f;
                vy = 0f;
            }
        }

        private void FinishLevel()
        {
            finished = true;
            Score += 100 * LevelIndex + coinsThisLevel * 5;
            GameComponent_BinguinArcadeProgress progress = GameComponent_BinguinArcadeProgress.Instance;
            if (progress != null)
            {
                progress.Coins += coinsThisLevel;
                if (LevelIndex >= progress.PlatformerLevel)
                {
                    progress.PlatformerLevel = Mathf.Min(LevelIndex + 1, PlatformerLevel.MaxLevel);
                }
                if (LevelIndex >= progress.PlatformerMaxLevel)
                {
                    progress.PlatformerMaxLevel = LevelIndex;
                }
                progress.PlatformerRuns++;
                progress.ReportTime(LevelIndex, levelTime);
                float best = progress.GetBestTime(LevelIndex);
                Messages.Message("Binguin_Arcade_Platformer_TimeMsg".Translate(
                    LevelIndex.ToString(), levelTime.ToString("0.0"), best.ToString("0.0")),
                    MessageTypeDefOf.NeutralEvent, false);
            }
            if (LevelIndex >= PlatformerLevel.MaxLevel)
            {
                GameOver = true;
                return;
            }
            // 自动进入下一关（分数跨关累计，不清零）
            StartLevel(LevelIndex + 1);
        }

        public override void Draw(Rect area)
        {
            // 背景
            int bands = 4;
            for (int i = 0; i < bands; i++)
            {
                float t = i / (float)bands;
                Color c = Color.Lerp(new Color(0.05f, 0.09f, 0.18f), new Color(0.10f, 0.26f, 0.36f), t);
                Fill(new Rect(area.x, area.y + area.height * t, area.width, area.height / bands + 1f), c);
            }

            if (level == null)
            {
                return;
            }

            float tile = Mathf.Max(1f, area.height / PlatformerLevel.Height);
            float viewW = area.width / tile;

            // 地面/平台
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cameraX) - 1);
            int x1 = Mathf.Min(level.Width, Mathf.FloorToInt(cameraX + viewW) + 2);
            for (int x = x0; x < x1; x++)
            {
                for (int y = 0; y < PlatformerLevel.Height; y++)
                {
                    if (!level.Solid[x, y])
                    {
                        continue;
                    }
                    float sx = area.x + (x - cameraX) * tile;
                    float sy = area.y + (PlatformerLevel.Height - 1 - y) * tile;
                    Fill(new Rect(sx, sy, tile + 0.5f, tile + 0.5f), new Color(0.16f, 0.30f, 0.44f));
                    Fill(new Rect(sx, sy, tile + 0.5f, tile * 0.22f), new Color(0.36f, 0.68f, 0.86f));
                }
            }

            // 金币
            for (int i = 0; i < level.Coins.Count; i++)
            {
                IntVec3 c = level.Coins[i];
                if (c.x < cameraX - 2 || c.x > cameraX + viewW + 2)
                {
                    continue;
                }
                float sx = area.x + (c.x + 0.5f - cameraX) * tile;
                float sy = area.y + (PlatformerLevel.Height - 1 - c.z - 0.5f) * tile;
                float r = tile * 0.32f;
                Fill(new Rect(sx - r / 2f, sy - r / 2f, r, r), new Color(0.98f, 0.84f, 0.30f));
            }

            // 敌人
            for (int i = 0; i < level.Enemies.Count; i++)
            {
                PlatformerEnemy e = level.Enemies[i];
                if (e.X < cameraX - 2 || e.X > cameraX + viewW + 2)
                {
                    continue;
                }
                float sx = area.x + (e.X - cameraX) * tile;
                float sy = area.y + (PlatformerLevel.Height - 1 - e.Y - 0.8f) * tile;
                Fill(new Rect(sx - tile * 0.36f, sy, tile * 0.72f, tile * 0.8f), new Color(0.78f, 0.30f, 0.55f));
                Fill(new Rect(sx - tile * 0.22f, sy + tile * 0.22f, tile * 0.12f, tile * 0.14f), Color.white);
                Fill(new Rect(sx + tile * 0.10f, sy + tile * 0.22f, tile * 0.12f, tile * 0.14f), Color.white);
            }

            // 终点旗
            float gx = area.x + (level.GoalX - cameraX) * tile;
            Fill(new Rect(gx, area.y + (PlatformerLevel.Height - 6) * tile, Mathf.Max(2f, tile * 0.12f), tile * 5f),
                new Color(0.85f, 0.9f, 1f));
            Fill(new Rect(gx, area.y + (PlatformerLevel.Height - 6) * tile, tile * 1.4f, tile * 1.1f),
                new Color(0.35f, 0.95f, 0.68f));

            // 玩家
            if (invuln <= 0f || Mathf.Repeat(runTimer * 12f, 1f) > 0.35f)
            {
                float sx = area.x + (px - cameraX) * tile;
                float sy = area.y + (PlatformerLevel.Height - 1 - py - PlayerH) * tile;
                Fill(new Rect(sx - PlayerW * tile / 2f, sy, PlayerW * tile, PlayerH * tile),
                    new Color(0.35f, 0.85f, 0.98f));
                float eye = Mathf.Max(2f, tile * 0.11f);
                Fill(new Rect(sx - eye * 2f + (facing > 0 ? 0f : 0f), sy + tile * 0.18f, eye, eye), Color.white);
                Fill(new Rect(sx + eye * 0.4f, sy + tile * 0.18f, eye, eye), Color.white);
            }

            // HUD
            Text.Font = GameFont.Small;
            GUI.color = new Color(0.9f, 0.95f, 1f);
            Widgets.Label(new Rect(area.x + 8f, area.y + 6f,
                300f, 20f), "Binguin_Arcade_Platformer_Hud".Translate(LevelIndex.ToString(), hearts.ToString(), coinsThisLevel.ToString(), levelTime.ToString("0.0")));
            GUI.color = Color.white;

            if (GameOver)
            {
                string msg = LevelIndex >= PlatformerLevel.MaxLevel && finished
                    ? "Binguin_Arcade_Platformer_Cleared".Translate()
                    : "Binguin_Arcade_GameOver".Translate(Score.ToString());
                Rect over = new Rect(area.x + area.width * 0.2f, area.y + area.height * 0.4f,
                    area.width * 0.6f, 60f);
                Fill(over, new Color(0f, 0f, 0f, 0.75f));
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(over, msg);
                Text.Anchor = TextAnchor.UpperLeft;
            }
        }
    }
}
