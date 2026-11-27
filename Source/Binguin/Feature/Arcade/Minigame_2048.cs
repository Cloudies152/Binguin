using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 2048。
    /// 方向键合并数字，合出 2048 继续玩；无法移动时结束。
    /// </summary>
    public class Minigame_2048 : ArcadeMinigame
    {
        private const int N = 4;

        private readonly int[,] grid = new int[N, N];
        private bool movedThisFrame;

        public override string Key
        {
            get { return "2048"; }
        }

        public override string NameKey
        {
            get { return "Binguin_Arcade_2048_Name"; }
        }

        public override string DescKey
        {
            get { return "Binguin_Arcade_2048_Desc"; }
        }

        public override void Begin()
        {
            for (int x = 0; x < N; x++)
            {
                for (int y = 0; y < N; y++)
                {
                    grid[x, y] = 0;
                }
            }
            Score = 0;
            GameOver = false;
            Rewarded = false;
            Spawn();
            Spawn();
        }

        private void Spawn()
        {
            int empty = 0;
            for (int x = 0; x < N; x++)
            {
                for (int y = 0; y < N; y++)
                {
                    if (grid[x, y] == 0)
                    {
                        empty++;
                    }
                }
            }
            if (empty <= 0)
            {
                return;
            }
            int pick = Rand.Range(0, empty);
            for (int x = 0; x < N; x++)
            {
                for (int y = 0; y < N; y++)
                {
                    if (grid[x, y] != 0)
                    {
                        continue;
                    }
                    if (pick == 0)
                    {
                        grid[x, y] = Rand.Bool ? 2 : 4;
                        return;
                    }
                    pick--;
                }
            }
        }

        public override void KeyDown(KeyCode key)
        {
            if (GameOver)
            {
                return;
            }
            if (key == KeyCode.LeftArrow || key == KeyCode.A)
            {
                movedThisFrame = Slide(true, false);
            }
            else if (key == KeyCode.RightArrow || key == KeyCode.D)
            {
                movedThisFrame = Slide(true, true);
            }
            else if (key == KeyCode.UpArrow || key == KeyCode.W)
            {
                movedThisFrame = Slide(false, false);
            }
            else if (key == KeyCode.DownArrow || key == KeyCode.S)
            {
                movedThisFrame = Slide(false, true);
            }
            else
            {
                return;
            }
            if (movedThisFrame)
            {
                Spawn();
                if (!CanMove())
                {
                    GameOver = true;
                }
            }
        }

        /// <summary>horizontal=true 按行滑动；reverse=true 从右/下往左/上收</summary>
        private bool Slide(bool horizontal, bool reverse)
        {
            bool any = false;
            for (int line = 0; line < N; line++)
            {
                int[] values = new int[N];
                for (int i = 0; i < N; i++)
                {
                    int idx = reverse ? (N - 1 - i) : i;
                    values[i] = horizontal ? grid[idx, line] : grid[line, idx];
                }
                int[] merged = MergeLine(values, ref any);
                for (int i = 0; i < N; i++)
                {
                    int idx = reverse ? (N - 1 - i) : i;
                    if (horizontal)
                    {
                        grid[idx, line] = merged[i];
                    }
                    else
                    {
                        grid[line, idx] = merged[i];
                    }
                }
            }
            return any;
        }

        private int[] MergeLine(int[] input, ref bool any)
        {
            int[] compact = new int[N];
            int n = 0;
            for (int i = 0; i < N; i++)
            {
                if (input[i] != 0)
                {
                    compact[n] = input[i];
                    n++;
                }
            }
            int[] result = new int[N];
            int w = 0;
            for (int i = 0; i < n; i++)
            {
                if (i + 1 < n && compact[i] == compact[i + 1])
                {
                    int v = compact[i] * 2;
                    result[w] = v;
                    Score += v;
                    w++;
                    i++;
                }
                else
                {
                    result[w] = compact[i];
                    w++;
                }
            }
            for (int i = 0; i < N; i++)
            {
                if (input[i] != result[i])
                {
                    any = true;
                }
            }
            return result;
        }

        private bool CanMove()
        {
            for (int x = 0; x < N; x++)
            {
                for (int y = 0; y < N; y++)
                {
                    if (grid[x, y] == 0)
                    {
                        return true;
                    }
                    if (x + 1 < N && grid[x, y] == grid[x + 1, y])
                    {
                        return true;
                    }
                    if (y + 1 < N && grid[x, y] == grid[x, y + 1])
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public override void Update(float dt, Rect area)
        {
        }

        private static Color TileColor(int v)
        {
            switch (v)
            {
                case 2: return new Color(0.28f, 0.34f, 0.44f);
                case 4: return new Color(0.32f, 0.42f, 0.55f);
                case 8: return new Color(0.24f, 0.55f, 0.72f);
                case 16: return new Color(0.20f, 0.68f, 0.76f);
                case 32: return new Color(0.24f, 0.78f, 0.62f);
                case 64: return new Color(0.86f, 0.76f, 0.30f);
                case 128: return new Color(0.90f, 0.62f, 0.26f);
                case 256: return new Color(0.92f, 0.48f, 0.24f);
                case 512: return new Color(0.90f, 0.34f, 0.32f);
                default: return new Color(0.80f, 0.24f, 0.52f);
            }
        }

        public override void Draw(Rect area)
        {
            Fill(area, new Color(0.07f, 0.09f, 0.13f));
            float pad = area.width * 0.012f;
            float cell = (Mathf.Min(area.width, area.height) - pad * (N + 1)) / N;
            float ox = area.x + (area.width - (cell * N + pad * (N + 1))) / 2f + pad;
            float oy = area.y + (area.height - (cell * N + pad * (N + 1))) / 2f + pad;

            for (int x = 0; x < N; x++)
            {
                for (int y = 0; y < N; y++)
                {
                    Rect r = new Rect(ox + x * (cell + pad), oy + (N - 1 - y) * (cell + pad), cell, cell);
                    int v = grid[x, y];
                    Fill(r, v == 0 ? new Color(0.13f, 0.16f, 0.21f) : TileColor(v));
                    if (v != 0)
                    {
                        Text.Font = GameFont.Medium;
                        Text.Anchor = TextAnchor.MiddleCenter;
                        GUI.color = Color.white;
                        Widgets.Label(r, v.ToString());
                        Text.Anchor = TextAnchor.UpperLeft;
                    }
                }
            }
        }
    }
}
