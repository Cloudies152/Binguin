using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 打砖块。
    /// 鼠标左右移动（或按住 A/D）控制挡板；挡板平滑跟随，不会一顿一顿。
    /// 漏球扣命，3 命耗尽结束。坐标全部 0~1 归一化，随窗口自适应。
    /// </summary>
    public class Minigame_Breakout : ArcadeMinigame
    {
        private const int BrickRows = 4;
        private const int BrickCols = 10;
        private const float BrickTop = 0.07f;
        private const float BrickHeight = 0.055f;
        private const float BrickStep = 0.070f;
        private const float PaddleY = 0.90f;
        private const float PaddleHalf = 0.12f;
        private const float BallR = 0.014f;
        private const float KeySpeed = 1.6f;      // 键盘移动速度（每秒屏宽比例）
        private const float Follow = 20f;         // 挡板跟随鼠标的平滑度

        private readonly bool[,] bricks = new bool[BrickCols, BrickRows];
        private readonly HashSet<KeyCode> held = new HashSet<KeyCode>();
        private float paddleX = 0.5f;
        private float targetX = 0.5f;
        private float ballX;
        private float ballY;
        private float vx;
        private float vy;
        private int lives;
        private int bricksLeft;
        private float respawnTimer;

        public override string Key
        {
            get { return "breakout"; }
        }

        public override string NameKey
        {
            get { return "Binguin_Arcade_Breakout_Name"; }
        }

        public override string DescKey
        {
            get { return "Binguin_Arcade_Breakout_Desc"; }
        }

        public override void Begin()
        {
            for (int c = 0; c < BrickCols; c++)
            {
                for (int r = 0; r < BrickRows; r++)
                {
                    bricks[c, r] = true;
                }
            }
            bricksLeft = BrickCols * BrickRows;
            paddleX = 0.5f;
            targetX = 0.5f;
            held.Clear();
            lives = 3;
            Score = 0;
            GameOver = false;
            Rewarded = false;
            ResetBall();
        }

        private void ResetBall()
        {
            ballX = 0.5f;
            ballY = 0.62f;
            vx = Rand.Range(0.28f, 0.42f) * (Rand.Bool ? 1f : -1f);
            vy = -0.55f;
            respawnTimer = 0f;
        }

        public override void KeyDown(KeyCode key)
        {
            held.Add(key);
        }

        public override void KeyUp(KeyCode key)
        {
            held.Remove(key);
        }

        public override void MouseMove(Vector2 local, Rect area)
        {
            if (area.width <= 0f)
            {
                return;
            }
            targetX = Mathf.Clamp01(local.x / area.width);
        }

        private void PruneHeld()
        {
            if (held.Contains(KeyCode.A) && !Input.GetKey(KeyCode.A)) held.Remove(KeyCode.A);
            if (held.Contains(KeyCode.D) && !Input.GetKey(KeyCode.D)) held.Remove(KeyCode.D);
            if (held.Contains(KeyCode.LeftArrow) && !Input.GetKey(KeyCode.LeftArrow)) held.Remove(KeyCode.LeftArrow);
            if (held.Contains(KeyCode.RightArrow) && !Input.GetKey(KeyCode.RightArrow)) held.Remove(KeyCode.RightArrow);
        }

        public override void Update(float dt, Rect area)
        {
            PruneHeld();
            if (GameOver)
            {
                return;
            }

            // 键盘：按住持续移动目标位置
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
                targetX = Mathf.Clamp01(targetX + dir * dt * KeySpeed);
            }
            // 平滑跟随（指数插值，帧率无关）
            paddleX = Mathf.Lerp(paddleX, targetX, 1f - Mathf.Exp(-Follow * dt));

            if (respawnTimer > 0f)
            {
                respawnTimer -= dt;
                if (respawnTimer <= 0f)
                {
                    ResetBall();
                }
                return;
            }

            ballX += vx * dt;
            ballY += vy * dt;

            // 左右墙
            if (ballX < BallR)
            {
                ballX = BallR;
                vx = Mathf.Abs(vx);
            }
            else if (ballX > 1f - BallR)
            {
                ballX = 1f - BallR;
                vx = -Mathf.Abs(vx);
            }
            // 顶
            if (ballY < BallR)
            {
                ballY = BallR;
                vy = Mathf.Abs(vy);
            }

            // 挡板
            if (vy > 0f && ballY >= PaddleY - BallR && ballY <= PaddleY + BallR * 2f
                && Mathf.Abs(ballX - paddleX) <= PaddleHalf + BallR)
            {
                ballY = PaddleY - BallR;
                vy = -Mathf.Abs(vy) * 1.01f;
                vx += (ballX - paddleX) * 1.6f;
                // 限速：总速度不超过 0.8 屏/秒，否则低帧率下位移会超过判定带宽而穿模
                float speed = Mathf.Sqrt(vx * vx + vy * vy);
                if (speed > 0.80f)
                {
                    float k = 0.80f / speed;
                    vx *= k;
                    vy *= k;
                }
            }

            // 砖块
            int gc = Mathf.FloorToInt(ballX * BrickCols);
            for (int r = 0; r < BrickRows; r++)
            {
                float top = BrickTop + r * BrickStep;
                if (ballY < top || ballY > top + BrickHeight)
                {
                    continue;
                }
                if (gc < 0 || gc >= BrickCols || !bricks[gc, r])
                {
                    continue;
                }
                bricks[gc, r] = false;
                bricksLeft--;
                Score += 10;
                vy = -vy;
                if (bricksLeft <= 0)
                {
                    Score += 50;
                    GameOver = true;
                }
                break;
            }

            // 漏球
            if (ballY > 1f + BallR)
            {
                lives--;
                if (lives <= 0)
                {
                    GameOver = true;
                }
                else
                {
                    respawnTimer = 0.7f;
                }
            }
        }

        public override void Draw(Rect area)
        {
            Fill(area, new Color(0.06f, 0.08f, 0.12f));

            // 砖块
            for (int c = 0; c < BrickCols; c++)
            {
                for (int r = 0; r < BrickRows; r++)
                {
                    if (!bricks[c, r])
                    {
                        continue;
                    }
                    float pad = area.width * 0.002f;
                    Rect rr = new Rect(
                        area.x + c * area.width / BrickCols + pad,
                        area.y + (BrickTop + r * BrickStep) * area.height,
                        area.width / BrickCols - pad * 2f,
                        BrickHeight * area.height - pad);
                    Color col = Color.Lerp(new Color(0.42f, 0.86f, 1f), new Color(0.62f, 0.40f, 0.95f),
                        r / (float)BrickRows);
                    Fill(rr, col);
                }
            }

            // 挡板
            Rect paddle = new Rect(
                area.x + (paddleX - PaddleHalf) * area.width,
                area.y + PaddleY * area.height,
                PaddleHalf * 2f * area.width,
                Mathf.Max(8f, area.height * 0.020f));
            Fill(paddle, new Color(0.75f, 0.95f, 1f));
            Fill(new Rect(paddle.x, paddle.y, paddle.width, paddle.height * 0.35f),
                new Color(0.95f, 1f, 1f));

            // 球
            float rad = Mathf.Max(6f, BallR * area.width);
            Fill(new Rect(area.x + ballX * area.width - rad / 2f,
                area.y + ballY * area.height - rad / 2f, rad, rad),
                new Color(1f, 0.98f, 0.85f));

            // 命数
            Text.Font = GameFont.Small;
            GUI.color = new Color(0.85f, 0.9f, 1f);
            Widgets.Label(new Rect(area.x + 6f, area.y + area.height - 24f, 200f, 20f),
                "Binguin_Arcade_Lives".Translate(lives.ToString()));
            GUI.color = Color.white;
        }
    }
}
