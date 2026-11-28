using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 横版跳跃闯关（马里奥式）。
    /// 2026-11-28 重做：区块式关卡、踩怪、问号砖、水管、金币、企鹅主角。
    /// 操作：A/D 或 ←/→ 移动，空格/W/↑ 跳（长按跳更高）。
    /// </summary>
    public class Minigame_Platformer : ArcadeMinigame
    {
        private const float Gravity = 48f;
        private const float JumpSpeed = 18.5f;
        private const float MoveSpeed = 8f;
        private const float MaxFall = 34f;
        private const float PlayerW = 0.72f;
        private const float PlayerH = 0.92f;
        private const float CoyoteTime = 0.10f;
        private const float JumpBufferTime = 0.12f;
        private const float InvulnTime = 1.3f;

        private readonly HashSet<KeyCode> held = new HashSet<KeyCode>();
        private PlatformerLevel level;
        private float px, py, vx, vy;
        private bool onGround;
        private float coyote, jumpBuffer;
        private int hearts;
        private int coinsThisLevel;
        private float invuln;
        private int facing = 1;
        private bool finished;
        private bool started;
        private float cameraX;
        private float levelTime;
        private bool jumpHeld;

        public override string Key
        {
            get { return "platformer"; }
        }

        public override bool OwnsGameOverScreen
        {
            get { return true; }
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
            levelTime = 0f;
            jumpHeld = false;
            GameOver = false;
            Rewarded = false;
            held.Clear();
        }

        public override void KeyDown(KeyCode key)
        {
            held.Add(key);
            if (key == KeyCode.Space || key == KeyCode.W || key == KeyCode.UpArrow)
            {
                jumpBuffer = JumpBufferTime;
                jumpHeld = true;
            }
            started = true;
        }

        public override void KeyUp(KeyCode key)
        {
            held.Remove(key);
            if (key == KeyCode.Space || key == KeyCode.W || key == KeyCode.UpArrow)
            {
                jumpHeld = false;
            }
        }

        private bool SolidAt(int x, int y)
        {
            return level.Solid(x, y);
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

        private void PruneHeld()
        {
            if (held.Contains(KeyCode.A) && !Input.GetKey(KeyCode.A)) held.Remove(KeyCode.A);
            if (held.Contains(KeyCode.D) && !Input.GetKey(KeyCode.D)) held.Remove(KeyCode.D);
            if (held.Contains(KeyCode.LeftArrow) && !Input.GetKey(KeyCode.LeftArrow)) held.Remove(KeyCode.LeftArrow);
            if (held.Contains(KeyCode.RightArrow) && !Input.GetKey(KeyCode.RightArrow)) held.Remove(KeyCode.RightArrow);
            if (held.Contains(KeyCode.Space) && !Input.GetKey(KeyCode.Space))
            {
                held.Remove(KeyCode.Space);
                jumpHeld = false;
            }
        }

        public override void Update(float dt, Rect area)
        {
            PruneHeld();
            if (GameOver || level == null || dt <= 0f)
            {
                return;
            }
            if (!started)
            {
                return;
            }
            levelTime += dt;

            // ---- 水平输入 ----
            float dir = 0f;
            if (held.Contains(KeyCode.A) || held.Contains(KeyCode.LeftArrow))
            {
                dir -= 1f;
            }
            if (held.Contains(KeyCode.D) || held.Contains(KeyCode.RightArrow))
            {
                dir += 1f;
            }
            if (dir != 0f)
            {
                facing = dir > 0f ? 1 : -1;
            }
            float accel = onGround ? 60f : 40f;
            vx = Mathf.MoveTowards(vx, dir * MoveSpeed, accel * dt);
            if (dir == 0f && onGround)
            {
                vx = Mathf.MoveTowards(vx, 0f, 50f * dt);
            }

            // ---- 跳跃（土狼时间 + 预输入 + 松手截断）----
            jumpBuffer -= dt;
            coyote -= dt;
            if (jumpBuffer > 0f && coyote > 0f)
            {
                vy = JumpSpeed;
                jumpBuffer = 0f;
                coyote = 0f;
                onGround = false;
            }
            if (vy > 0f && !jumpHeld)
            {
                vy *= Mathf.Pow(0.02f, dt);   // 松手快速减速，实现"短跳"
            }

            vy = Mathf.Max(vy - Gravity * dt, -MaxFall);

            // ---- 位移 ----
            MoveX(vx * dt);
            MoveY(vy * dt);

            bool grounded = OverlapsSolid(px, py - 0.08f) && vy <= 0.01f;
            if (grounded)
            {
                onGround = true;
                coyote = CoyoteTime;
            }
            else
            {
                onGround = false;
            }

            if (py < -3f)
            {
                Hurt(true);
            }

            // ---- 金币 ----
            for (int i = level.Coins.Count - 1; i >= 0; i--)
            {
                IntVec3 c = level.Coins[i];
                if (Mathf.Abs(px - (c.x + 0.5f)) < 0.8f && Mathf.Abs((py + PlayerH / 2f) - (c.z + 0.5f)) < 0.9f)
                {
                    level.Coins.RemoveAt(i);
                    coinsThisLevel++;
                    Score += 100;
                    // 累计金币只在这里加一次（过关结算不要再加，否则双计）
                    GameComponent_BinguinArcadeProgress pg = GameComponent_BinguinArcadeProgress.Instance;
                    if (pg != null)
                    {
                        pg.Coins++;
                        if (pg.Coins >= 100)
                        {
                            if (hearts < 9)
                            {
                                pg.Coins -= 100;
                                hearts++;
                                Messages.Message("Binguin_Arcade_ExtraLife".Translate(),
                                    MessageTypeDefOf.PositiveEvent, false);
                            }
                            else
                            {
                                // 满命时不吞金币，折算成分数
                                Score += 200;
                            }
                        }
                    }
                }
            }

            // ---- 敌人 ----
            for (int i = 0; i < level.Enemies.Count; i++)
            {
                PlatformerEnemy e = level.Enemies[i];
                if (!e.Alive)
                {
                    if (e.Squashed)
                    {
                        e.SquashTimer -= dt;
                    }
                    continue;
                }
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
                // 撞墙 / 悬崖掉头
                if (SolidAt(Mathf.FloorToInt(e.X + e.Dir * 0.5f), Mathf.FloorToInt(e.Y + 0.4f))
                    || !SolidAt(Mathf.FloorToInt(e.X + e.Dir * 0.6f), Mathf.FloorToInt(e.Y - 0.2f)))
                {
                    e.Dir = -e.Dir;
                }

                bool overlapX = Mathf.Abs(px - e.X) < (PlayerW + 0.8f) / 2f;
                bool overlapY = Mathf.Abs((py + PlayerH / 2f) - (e.Y + 0.45f)) < (PlayerH + 0.9f) / 2f;
                if (!overlapX || !overlapY)
                {
                    continue;
                }
                // 从上方踩下去
                if (vy < 0f && py > e.Y + 0.35f)
                {
                    e.Alive = false;
                    e.Squashed = true;
                    e.SquashTimer = 0.4f;
                    vy = 11f;
                    Score += 200;
                }
                else if (invuln <= 0f)
                {
                    Hurt(false);
                    vx = -facing * 7f;
                    vy = 9f;
                }
            }

            if (invuln > 0f)
            {
                invuln -= dt;
            }

            // ---- 终点 ----
            if (!finished && px >= level.GoalX)
            {
                FinishLevel();
                return;
            }

            // ---- 相机 ----
            float viewW = area.width / Mathf.Max(1f, area.height / PlatformerLevel.Height);
            float want = Mathf.Clamp(px - viewW * 0.38f, 0f, Mathf.Max(0f, level.Width - viewW));
            cameraX = Mathf.Lerp(cameraX, want, 1f - Mathf.Exp(-10f * dt));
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
                float step = Mathf.Min(0.1f, remain);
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
                float step = Mathf.Min(0.1f, remain);
                float ny = py + sign * step;
                if (OverlapsSolid(px, ny))
                {
                    if (sign < 0f)
                    {
                        onGround = true;
                        coyote = CoyoteTime;
                    }
                    else
                    {
                        // 顶到方块：问号砖出金币
                        BumpHead();
                    }
                    vy = 0f;
                    return;
                }
                py = ny;
                remain -= step;
            }
        }

        private void BumpHead()
        {
            int tx = Mathf.FloorToInt(px);
            int ty = Mathf.FloorToInt(py + PlayerH + 0.05f);
            for (int x = tx - 1; x <= tx + 1; x++)
            {
                byte t = level.At(x, ty);
                if (t == Pt.Question)
                {
                    level.Tiles[x, ty] = Pt.Used;
                    if (Rand.Bool)
                    {
                        coinsThisLevel++;
                        Score += 100;
                    }
                    else
                    {
                        // 道具：加一条命（最多 9 条）
                        if (hearts < 9)
                        {
                            hearts++;
                        }
                        Score += 200;
                        Messages.Message("Binguin_Arcade_PowerUp".Translate(),
                            MessageTypeDefOf.PositiveEvent, false);
                    }
                    return;
                }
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
            Score += 500 * LevelIndex + coinsThisLevel * 10;
            GameComponent_BinguinArcadeProgress progress = GameComponent_BinguinArcadeProgress.Instance;
            if (progress != null)
            {
                // 金币已在拾取时累加，这里不再重复加
                progress.PlatformerRuns++;
                progress.ReportTime(LevelIndex, levelTime);
                if (LevelIndex >= progress.PlatformerLevel)
                {
                    progress.PlatformerLevel = Mathf.Min(LevelIndex + 1, PlatformerLevel.MaxLevel);
                }
                if (LevelIndex >= progress.PlatformerMaxLevel)
                {
                    progress.PlatformerMaxLevel = LevelIndex;
                }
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
            StartLevel(LevelIndex + 1);
        }

        // ---------------- 绘制 ----------------
        public override void Draw(Rect area)
        {
            float tile = Mathf.Max(1f, area.height / PlatformerLevel.Height);
            float viewW = area.width / tile;
            float skyH = area.height;

            // 天空
            int bands = 6;
            for (int i = 0; i < bands; i++)
            {
                float t = i / (float)bands;
                Color c = Color.Lerp(new Color(0.16f, 0.34f, 0.58f), new Color(0.52f, 0.78f, 0.92f), t);
                Fill(new Rect(area.x, area.y + skyH * t, area.width, skyH / bands + 1f), c);
            }

            // 远山（视差）：用正的取模，避免取模变负导致来回跳
            float span = viewW + 60f;
            float scroll = cameraX * 0.35f;
            for (int i = 0; i < 10; i++)
            {
                float mx = (i * (span / 10f) - scroll) % span;
                if (mx < 0f)
                {
                    mx += span;
                }
                mx -= 10f;
                float mw = 16f + (i % 3) * 7f;
                float mh = 7f + (i % 4) * 2f;
                float px = Mathf.Round(area.x + mx * tile);
                float py = Mathf.Round(area.y + area.height - (mh + 2f) * tile);
                Fill(new Rect(px, py, mw * tile, mh * tile), new Color(0.20f, 0.38f, 0.42f, 0.55f));
            }

            if (level == null)
            {
                return;
            }

            int x0 = Mathf.Max(0, Mathf.FloorToInt(cameraX) - 1);
            int x1 = Mathf.Min(level.Width, Mathf.FloorToInt(cameraX + viewW) + 2);

            // 地形
            for (int x = x0; x < x1; x++)
            {
                for (int y = 0; y < PlatformerLevel.Height; y++)
                {
                    byte t = level.Tiles[x, y];
                    if (t == Pt.Empty)
                    {
                        continue;
                    }
                    float sx = Mathf.Round(area.x + (x - cameraX) * tile);
                    float sy = Mathf.Round(area.y + (PlatformerLevel.Height - 1 - y) * tile);
                    float span2 = Mathf.Ceil(tile) + 1f;
                    Rect r = new Rect(sx, sy, span2, span2);

                    if (t == Pt.Ground)
                    {
                        Fill(r, new Color(0.42f, 0.26f, 0.16f));
                        if (y == 1)
                        {
                            Fill(new Rect(r.x, r.y, r.width, tile * 0.30f), new Color(0.30f, 0.72f, 0.32f));
                            Fill(new Rect(r.x, r.y + tile * 0.30f, r.width, tile * 0.10f),
                                new Color(0.22f, 0.55f, 0.24f));
                        }
                        else
                        {
                            Fill(new Rect(r.x + tile * 0.15f, r.y + tile * 0.2f, tile * 0.18f, tile * 0.18f),
                                new Color(0.34f, 0.20f, 0.12f));
                        }
                    }
                    else if (t == Pt.Hard)
                    {
                        Fill(r, new Color(0.52f, 0.42f, 0.30f));
                        Fill(new Rect(r.x, r.y, r.width, tile * 0.10f), new Color(0.66f, 0.55f, 0.40f));
                    }
                    else if (t == Pt.Brick)
                    {
                        Fill(r, new Color(0.72f, 0.36f, 0.20f));
                        Fill(new Rect(r.x, r.y + tile * 0.46f, r.width, tile * 0.08f), new Color(0.48f, 0.22f, 0.12f));
                        Fill(new Rect(r.x + tile * 0.46f, r.y, tile * 0.08f, tile * 0.46f), new Color(0.48f, 0.22f, 0.12f));
                    }
                    else if (t == Pt.Question)
                    {
                        Fill(r, new Color(0.92f, 0.76f, 0.24f));
                        Fill(new Rect(r.x, r.y, r.width, tile * 0.12f), new Color(1f, 0.90f, 0.45f));
                        Text.Anchor = TextAnchor.MiddleCenter;
                        Text.Font = GameFont.Tiny;
                        GUI.color = new Color(0.35f, 0.24f, 0.05f);
                        Widgets.Label(r, "?");
                        GUI.color = Color.white;
                        Text.Anchor = TextAnchor.UpperLeft;
                    }
                    else if (t == Pt.Used)
                    {
                        Fill(r, new Color(0.48f, 0.42f, 0.32f));
                        Fill(new Rect(r.x, r.y, r.width, tile * 0.10f), new Color(0.60f, 0.54f, 0.42f));
                    }
                    else if (t == Pt.Pipe)
                    {
                        Fill(r, new Color(0.20f, 0.62f, 0.32f));
                        Fill(new Rect(r.x, r.y, tile * 0.16f, r.height), new Color(0.32f, 0.80f, 0.44f));
                        Fill(new Rect(r.x + r.width - tile * 0.16f, r.y, tile * 0.16f, r.height),
                            new Color(0.12f, 0.46f, 0.24f));
                    }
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
                float sx = Mathf.Round(area.x + (c.x + 0.5f - cameraX) * tile);
                float sy = Mathf.Round(area.y + (PlatformerLevel.Height - c.z - 0.5f) * tile);
                float r = tile * 0.42f;
                Fill(new Rect(sx - r / 2f, sy - r / 2f, r, r), new Color(0.98f, 0.84f, 0.30f));
                Fill(new Rect(sx - r * 0.18f, sy - r * 0.30f, r * 0.36f, r * 0.60f),
                    new Color(1f, 0.95f, 0.60f));
            }

            // 敌人（蘑菇）
            for (int i = 0; i < level.Enemies.Count; i++)
            {
                PlatformerEnemy e = level.Enemies[i];
                if (e.X < cameraX - 2 || e.X > cameraX + viewW + 2)
                {
                    continue;
                }
                float sx = Mathf.Round(area.x + (e.X - cameraX) * tile);
                float sy = Mathf.Round(area.y + (PlatformerLevel.Height - e.Y - 0.8f) * tile);
                if (!e.Alive)
                {
                    if (e.Squashed && e.SquashTimer > 0f)
                    {
                        Fill(new Rect(sx - tile * 0.38f, sy + tile * 0.62f, tile * 0.76f, tile * 0.18f),
                            new Color(0.55f, 0.28f, 0.24f));
                    }
                    continue;
                }
                // 身子
                Fill(new Rect(sx - tile * 0.34f, sy + tile * 0.30f, tile * 0.68f, tile * 0.50f),
                    new Color(0.62f, 0.34f, 0.22f));
                // 蘑菇头
                Fill(new Rect(sx - tile * 0.40f, sy, tile * 0.80f, tile * 0.34f),
                    new Color(0.80f, 0.24f, 0.22f));
                Fill(new Rect(sx - tile * 0.16f, sy + tile * 0.06f, tile * 0.10f, tile * 0.10f), Color.white);
                Fill(new Rect(sx + tile * 0.06f, sy + tile * 0.06f, tile * 0.10f, tile * 0.10f), Color.white);
            }

            // 终点旗
            float gx = area.x + (level.GoalX - cameraX) * tile;
            Fill(new Rect(gx, area.y + (PlatformerLevel.Height - 8f) * tile, Mathf.Max(2f, tile * 0.10f), tile * 6f),
                new Color(0.85f, 0.9f, 1f));
            Fill(new Rect(gx, area.y + (PlatformerLevel.Height - 8f) * tile, tile * 1.5f, tile * 1.0f),
                new Color(0.35f, 0.95f, 0.68f));

            // 玩家（小企鹅）
            if (invuln <= 0f || Mathf.Repeat(levelTime * 12f, 1f) > 0.35f)
            {
                float sx = Mathf.Round(area.x + (px - cameraX) * tile);
                float sy = Mathf.Round(area.y + (PlatformerLevel.Height - py - PlayerH) * tile);
                float w = PlayerW * tile, h = PlayerH * tile;
                // 身体
                Fill(new Rect(sx - w / 2f, sy, w, h), new Color(0.14f, 0.20f, 0.30f));
                // 白肚皮
                Fill(new Rect(sx - w * 0.30f, sy + h * 0.28f, w * 0.60f, h * 0.58f),
                    new Color(0.92f, 0.96f, 1f));
                // 眼睛
                float eye = Mathf.Max(1.5f, tile * 0.10f);
                Fill(new Rect(sx - eye * 1.6f + (facing < 0 ? -w * 0.08f : 0f), sy + h * 0.14f, eye, eye), Color.white);
                Fill(new Rect(sx + eye * 0.4f + (facing < 0 ? -w * 0.08f : 0f), sy + h * 0.14f, eye, eye), Color.white);
                // 喙
                Fill(new Rect(sx - w * 0.10f + facing * w * 0.16f, sy + h * 0.30f, w * 0.22f, h * 0.10f),
                    new Color(0.98f, 0.66f, 0.20f));
            }

            // HUD
            Text.Font = GameFont.Small;
            GUI.color = new Color(0.95f, 0.97f, 1f);
            Widgets.Label(new Rect(area.x + 8f, area.y + 6f, area.width - 16f, 20f),
                "Binguin_Arcade_Platformer_Hud".Translate(
                    LevelIndex.ToString(), hearts.ToString(), coinsThisLevel.ToString(), levelTime.ToString("0.0")));
            GUI.color = new Color(0.95f, 0.97f, 1f);
            Widgets.Label(new Rect(area.x + 8f, area.y + 24f, 300f, 20f), "分数 " + Score);
            GUI.color = Color.white;

            if (GameOver)
            {
                Rect over = new Rect(area.x + area.width * 0.18f, area.y + area.height * 0.38f,
                    area.width * 0.64f, 74f);
                Fill(over, new Color(0f, 0f, 0f, 0.78f));
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleCenter;
                string msg = LevelIndex >= PlatformerLevel.MaxLevel && finished
                    ? "Binguin_Arcade_Platformer_Cleared".Translate().ToString()
                    : "Binguin_Arcade_GameOver".Translate(Score.ToString()).ToString();
                Widgets.Label(over, msg);
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
            }
        }
    }
}
