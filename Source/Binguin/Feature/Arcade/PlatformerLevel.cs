using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>关卡里的巡逻怪：在 minX~maxX 之间来回走</summary>
    public class PlatformerEnemy
    {
        public float X;
        public float Y;
        public int Dir;
        public float MinX;
        public float MaxX;
        public float Speed = 2.2f;
    }

    /// <summary>
    /// 横版闯关关卡：按关卡序号确定性生成（同一关每次一样）。
    /// 坐标单位是"格"，Y 向上。
    /// </summary>
    public class PlatformerLevel
    {
        public const int Height = 14;
        public const int MaxLevel = 10;

        public int Index;
        public int Width;
        public bool[,] Solid;
        public List<IntVec3> Coins = new List<IntVec3>();
        public List<PlatformerEnemy> Enemies = new List<PlatformerEnemy>();
        public float StartX = 3f;
        public float StartY = 3f;
        public float GoalX;

        public PlatformerLevel(int index)
        {
            Index = Mathf.Clamp(index, 1, MaxLevel);
            Width = 220 + (Index - 1) * 22;
            GoalX = Width - 6f;
            Solid = new bool[Width, Height];
            Generate();
        }

        public bool IsSolid(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height)
            {
                return false;
            }
            return Solid[x, y];
        }

        private void SetSolid(int x, int y)
        {
            if (x >= 0 && x < Width && y >= 0 && y < Height)
            {
                Solid[x, y] = true;
            }
        }

        private void Generate()
        {
            // 固定种子：同一关卡每次都一样
            Rand.PushState(9000 + Index * 7919);
            try
            {
                BuildGround();
                BuildPlatforms();
                BuildCoinsAndEnemies();
            }
            finally
            {
                Rand.PopState();
            }
        }

        private void BuildGround()
        {
            // 整条地基
            for (int x = 0; x < Width; x++)
            {
                SetSolid(x, 0);
                SetSolid(x, 1);
            }

            // 坑：从第 25 格开始，数量随关卡增加
            int pits = 3 + (Index + 1) / 2;
            int cursor = 25;
            for (int i = 0; i < pits && cursor < Width - 40; i++)
            {
                int gap = 2 + (i + Index) % 3;               // 2~4 格宽
                bool overPlatform = (i % 3) == 2;             // 每三个坑有一个带跳台
                for (int x = cursor; x < cursor + gap && x < Width; x++)
                {
                    Solid[x, 0] = false;
                    Solid[x, 1] = false;
                }
                if (overPlatform)
                {
                    int py = 4;
                    for (int x = cursor + gap / 2; x < cursor + gap / 2 + 3 && x < Width; x++)
                    {
                        SetSolid(x, py);
                    }
                }
                cursor += gap + 12 + (i * 3) % 9;
            }

            // 起点与终点区补平，避免出生在坑上
            for (int x = 0; x < 10; x++)
            {
                SetSolid(x, 0);
                SetSolid(x, 1);
            }
            for (int x = Width - 12; x < Width; x++)
            {
                SetSolid(x, 0);
                SetSolid(x, 1);
            }
        }

        private void BuildPlatforms()
        {
            int x2 = 14;
            while (x2 < Width - 20)
            {
                int len = 3 + Rand.Range(0, 4);
                int y = 4 + Rand.Range(0, 4);
                for (int i = 0; i < len; i++)
                {
                    SetSolid(x2 + i, y);
                }
                // 有时叠一个小台阶
                if (Rand.Bool && y + 2 < Height - 2)
                {
                    int stepLen = 2 + Rand.Range(0, 2);
                    for (int i = 0; i < stepLen; i++)
                    {
                        SetSolid(x2 + i, y + 2);
                    }
                }
                x2 += len + 6 + Rand.Range(0, 7);
            }
        }

        private void BuildCoinsAndEnemies()
        {
            // 金币：贴着平台/地面摆放
            for (int x = 12; x < Width - 10; x += 2)
            {
                for (int y = 2; y < Height - 1; y++)
                {
                    if (IsSolid(x, y) && !IsSolid(x, y + 1) && !IsSolid(x, y + 2))
                    {
                        if ((x * 7 + y * 13 + Index * 5) % 11 == 0)
                        {
                            Coins.Add(new IntVec3(x, 0, y + 1));
                        }
                    }
                }
            }

            // 巡逻怪：在地面段上
            int count = 2 + Index;
            int placed = 0;
            for (int x = 30; x < Width - 20 && placed < count; x += 9)
            {
                if (!IsSolid(x, 1) || !IsSolid(x, 0))
                {
                    continue;
                }
                // 找这一段地面的左右边界
                int left = x;
                while (left > 2 && IsSolid(left - 1, 1))
                {
                    left--;
                }
                int right = x;
                while (right < Width - 3 && IsSolid(right + 1, 1))
                {
                    right++;
                }
                if (right - left < 4)
                {
                    continue;
                }
                PlatformerEnemy e = new PlatformerEnemy();
                e.Y = 2f;
                e.X = x;
                e.MinX = left + 1.2f;
                e.MaxX = right - 0.8f;
                e.Dir = Rand.Bool ? 1 : -1;
                e.Speed = 1.8f + Index * 0.12f;
                Enemies.Add(e);
                placed++;
            }
        }
    }
}
