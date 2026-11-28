using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 2048（带滑动动画）。
    /// 方向键合并数字，合出 2048 继续玩；无法移动时结束。
    /// 2026-11-28：加入 0.12 秒的滑动动画，合并的方块会稍微放大一下。
    /// </summary>
    public class Minigame_2048 : ArcadeMinigame
    {
        private const int N = 4;
        private const float AnimTime = 0.12f;

        private class TileMove
        {
            public float fx;
            public float fy;
            public float tx;
            public float ty;
            public int value;
            public bool merged;
        }

        private readonly int[,] grid = new int[N, N];
        private readonly List<TileMove> anim = new List<TileMove>();
        private readonly List<TileMove> pops = new List<TileMove>();
        private float animT = 1f;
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
            anim.Clear();
            pops.Clear();
            animT = 1f;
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
            if (animT < 1f)
            {
                return;   // 动画没播完不接受输入，避免状态错乱
            }
            anim.Clear();
            pops.Clear();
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
                // 向上 = 往屏幕上方（y 索引变大）合并
                movedThisFrame = Slide(false, true);
            }
            else if (key == KeyCode.DownArrow || key == KeyCode.S)
            {
                movedThisFrame = Slide(false, false);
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
                animT = anim.Count > 0 ? 0f : 1f;
            }
        }

        /// <summary>horizontal=true 按行滑动；reverse=true 从右/下往左/上收</summary>
        private bool Slide(bool horizontal, bool reverse)
        {
            bool any = false;
            for (int line = 0; line < N; line++)
            {
                // 取出这一行的值（按滑动方向排列）
                int[] values = new int[N];
                for (int i = 0; i < N; i++)
                {
                    int idx = reverse ? (N - 1 - i) : i;
                    values[i] = horizontal ? grid[idx, line] : grid[line, idx];
                }

                // 压缩
                List<int> compact = new List<int>();
                List<int> srcPos = new List<int>();
                for (int i = 0; i < N; i++)
                {
                    if (values[i] != 0)
                    {
                        compact.Add(values[i]);
                        srcPos.Add(reverse ? (N - 1 - i) : i);
                    }
                }

                // 合并
                List<int> outVals = new List<int>();
                List<int> outA = new List<int>();
                List<int> outB = new List<int>();
                for (int i = 0; i < compact.Count; i++)
                {
                    if (i + 1 < compact.Count && compact[i] == compact[i + 1])
                    {
                        int v = compact[i] * 2;
                        outVals.Add(v);
                        outA.Add(srcPos[i]);
                        outB.Add(srcPos[i + 1]);
                        Score += v;
                        any = true;
                        i++;
                    }
                    else
                    {
                        outVals.Add(compact[i]);
                        outA.Add(srcPos[i]);
                        outB.Add(srcPos[i]);
                    }
                }

                // 写回 + 记录动画
                for (int i = 0; i < N; i++)
                {
                    int idx = reverse ? (N - 1 - i) : i;
                    int val = i < outVals.Count ? outVals[i] : 0;
                    int old = horizontal ? grid[idx, line] : grid[line, idx];
                    if (horizontal)
                    {
                        grid[idx, line] = val;
                    }
                    else
                    {
                        grid[line, idx] = val;
                    }

                    if (val != 0)
                    {
                        TileMove m = new TileMove();
                        m.value = val;
                        if (horizontal)
                        {
                            m.fx = reverse ? (N - 1 - outA[i]) : outA[i];
                            m.fy = line;
                            m.tx = idx;
                            m.ty = line;
                        }
                        else
                        {
                            m.fx = line;
                            m.fy = reverse ? (N - 1 - outA[i]) : outA[i];
                            m.tx = line;
                            m.ty = idx;
                        }
                        bool merged = outA[i] != outB[i];
                        m.merged = merged;
                        if (m.fx != m.tx || m.fy != m.ty || merged)
                        {
                            anim.Add(m);
                        }
                        if (merged)
                        {
                            pops.Add(m);
                        }
                    }

                    if (old != val)
                    {
                        any = true;
                    }
                }
            }
            return any;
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
            if (animT < 1f)
            {
                animT += dt / AnimTime;
                if (animT > 1f)
                {
                    animT = 1f;
                }
            }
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

        private void DrawTile(Rect r, int v, float scale)
        {
            float w = r.width * scale;
            float h = r.height * scale;
            Rect rr = new Rect(r.x + (r.width - w) / 2f, r.y + (r.height - h) / 2f, w, h);
            Fill(rr, TileColor(v));
            if (v != 0)
            {
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.white;
                Widgets.Label(rr, v.ToString());
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;   // 不还原会污染窗口底部按钮字号
            }
        }

        public override void Draw(Rect area)
        {
            Fill(area, new Color(0.07f, 0.09f, 0.13f));
            float pad = area.width * 0.012f;
            float cell = (Mathf.Min(area.width, area.height) - pad * (N + 1)) / N;
            float ox = area.x + (area.width - (cell * N + pad * (N + 1))) / 2f + pad;
            float oy = area.y + (area.height - (cell * N + pad * (N + 1))) / 2f + pad;

            // 底板
            for (int x = 0; x < N; x++)
            {
                for (int y = 0; y < N; y++)
                {
                    Fill(new Rect(ox + x * (cell + pad), oy + (N - 1 - y) * (cell + pad), cell, cell),
                        new Color(0.13f, 0.16f, 0.21f));
                }
            }

            if (animT < 1f && anim.Count > 0)
            {
                // 动画帧：从起点插值到终点
                float t = Mathf.Clamp01(animT);
                t = 1f - (1f - t) * (1f - t);  // ease out
                for (int i = 0; i < anim.Count; i++)
                {
                    TileMove m = anim[i];
                    float gx = Mathf.Lerp(m.fx, m.tx, t);
                    float gy = Mathf.Lerp(m.fy, m.ty, t);
                    float scale = 1f;
                    if (m.merged && t > 0.75f)
                    {
                        scale = 1f + 0.12f * Mathf.Sin((t - 0.75f) / 0.25f * Mathf.PI);
                    }
                    Rect r = new Rect(ox + gx * (cell + pad), oy + (N - 1 - gy) * (cell + pad), cell, cell);
                    DrawTile(r, m.value, scale);
                }
                return;
            }

            // 静态帧
            for (int x = 0; x < N; x++)
            {
                for (int y = 0; y < N; y++)
                {
                    int v = grid[x, y];
                    if (v == 0)
                    {
                        continue;
                    }
                    Rect r = new Rect(ox + x * (cell + pad), oy + (N - 1 - y) * (cell + pad), cell, cell);
                    DrawTile(r, v, 1f);
                }
            }
        }
    }
}
