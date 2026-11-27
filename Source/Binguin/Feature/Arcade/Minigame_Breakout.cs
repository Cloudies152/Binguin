using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 打砖块。
    /// 鼠标左右移动（或 A/D）控制挡板，球撞掉砖块得分；漏球扣命，3 命耗尽结束。
    /// 坐标全部用 0~1 归一化，随窗口尺寸自适应。
    /// </summary>
    public class Minigame_Breakout : ArcadeMinigame
    {
        private const int BrickRows = 4;
        private const int BrickCols = 10;
        private const float BrickTop = 0.07f;
        private const float BrickHeight = 0.055f;
        private const float BrickStep = 0.070f;
        private const float PaddleY = 0.90f;
        private const float PaddleHalf = 0.11f;
        private const float BallR = 0.014f;

        private readonly bool[,] bricks = new bool[BrickCols, BrickRows];
        private float paddleX;
        private float ballX;
        private float ballY;
        private float vx;
        private float vy;
        private int lives;
        private int bricksLeft;
        private float respawnTimer;
        private float keyMove;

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
            lives = 3;
            Score = 0;
            GameOver = false;
            Rewarded = false;
            keyMove = 0f;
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
            if (key == KeyCode.A || key == KeyCode.LeftArrow)
            {
                keyMove = -1f;
            }
            else if (key == KeyCode.D || key == KeyCode.RightArrow)
            {
                keyMove = 1f;
            }
        }

        public override void MouseMove(Vector2 local, Rect area)
        {
            if (area.width <= 0f)
            {
                return;
            }
            paddleX = Mathf.Clamp01(local.x / area.width);
        }

        public override void Update(float dt, Rect area)
        {
            if (GameOver)
            {
                return;
            }
            // 键盘按住（KeyDown 只给一次方向，这里按帧衰减）
            if (keyMove != 0f)
            {
                paddleX = Mathf.Clamp01(paddleX + keyMove * dt * 1.4f);
                keyMove *= 0.75f;
                if (Mathf.Abs(keyMove) < 0.02f)
                {
                    keyMove = 0f;
                }
            }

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
                vx = Mathf.Clamp(vx, -0.85f, 0.85f);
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
                Mathf.Max(6f, area.height * 0.018f));
            Fill(paddle, new Color(0.75f, 0.95f, 1f));

            // 球
            float rad = Mathf.Max(5f, BallR * area.width);
            Fill(new Rect(area.x + ballX * area.width - rad / 2f, area.y + ballY * area.height - rad / 2f, rad, rad),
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
