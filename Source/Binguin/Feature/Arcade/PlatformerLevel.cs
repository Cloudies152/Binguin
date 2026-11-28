using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>地表/方块类型</summary>
    public static class Pt
    {
        public const byte Empty = 0;
        public const byte Ground = 1;      // 泥土+草皮
        public const byte Brick = 2;       // 砖块
        public const byte Question = 3;    // 问号砖（顶一下出金币）
        public const byte Used = 4;        // 顶过的问号砖
        public const byte Pipe = 5;        // 水管
        public const byte Hard = 6;        // 石砖
    }

    /// <summary>巡逻怪（蘑菇型）</summary>
    public class PlatformerEnemy
    {
        public float X;
        public float Y;
        public int Dir;
        public float MinX;
        public float MaxX;
        public float Speed = 2.2f;
        public bool Alive = true;
        public bool Squashed;      // 被踩扁的动画状态
        public float SquashTimer;
    }

    /// <summary>
    /// 横版闯关关卡：仿《超级马里奥》的区块式生成。
    /// 由「平地 / 坑 / 台阶 / 水管 / 金币 / 砖块」这些区块拼起来，随关卡变难。
    /// </summary>
    public class PlatformerLevel
    {
        public const int Height = 15;
        public const int MaxLevel = 10;

        public int Index;
        public int Width;
        public byte[,] Tiles;
        public List<IntVec3> Coins = new List<IntVec3>();
        public List<PlatformerEnemy> Enemies = new List<PlatformerEnemy>();
        public float StartX = 2.5f;
        public float StartY = 3f;
        public float GoalX;

        public PlatformerLevel(int index)
        {
            Index = Mathf.Clamp(index, 1, MaxLevel);
            Width = 190 + (Index - 1) * 20;
            GoalX = Width - 8f;
            Tiles = new byte[Width, Height];
            Generate();
        }

        public byte At(int x, int y)
        {
            if (x < 0 || x >= Width)
            {
                return Pt.Empty;
            }
            if (y < 0)
            {
                return Pt.Empty;
            }
            if (y >= Height)
            {
                return Pt.Empty;
            }
            return Tiles[x, y];
        }

        public bool Solid(int x, int y)
        {
            byte t = At(x, y);
            return t != Pt.Empty;
        }

        private void Set(int x, int y, byte v)
        {
            if (x >= 0 && x < Width && y >= 0 && y < Height)
            {
                Tiles[x, y] = v;
            }
        }

        private void Ground(int x, int width)
        {
            for (int i = 0; i < width; i++)
            {
                Set(x + i, 0, Pt.Ground);
                Set(x + i, 1, Pt.Ground);
            }
        }

        private void Generate()
        {
            Rand.PushState(4000 + Index * 7919);
            try
            {
                for (int x = 0; x < Width; x++)
                {
                    for (int y = 0; y < Height; y++)
                    {
                        Tiles[x, y] = Pt.Empty;
                    }
                }
                // 起始安全区
                Ground(0, 14);

                int xPos = 14;
                int chunk = 0;
                while (xPos < Width - 22)
                {
                    int kind = (chunk * 7 + Index * 3) % 6;
                    if (chunk < 2)
                    {
                        kind = 0;   // 开局先给两段平地，别一上来就是墙
                    }
                    if (Index >= 4 && kind == 0)
                    {
                        kind = 3;
                    }
                    switch (kind)
                    {
                        case 0:
                            xPos = ChunkFlat(xPos);
                            break;
                        case 1:
                            xPos = ChunkGap(xPos);
                            break;
                        case 2:
                            xPos = ChunkSteps(xPos);
                            break;
                        case 3:
                            xPos = ChunkPipe(xPos);
                            break;
                        case 4:
                            xPos = ChunkBricks(xPos);
                            break;
                        default:
                            xPos = ChunkCoins(xPos);
                            break;
                    }
                    chunk++;
                    if (Rand.Bool && Index >= 2)
                    {
                        xPos = ChunkGap(xPos);
                    }
                }

                // 终点安全区
                Ground(Mathf.Max(0, Width - 20), 20);
                Set(Mathf.RoundToInt(GoalX), 2, Pt.Empty);
            }
            finally
            {
                Rand.PopState();
            }
        }

        private int ChunkFlat(int x)
        {
            int len = 6 + Rand.Range(0, 6);
            Ground(x, len);
            if (Rand.Bool)
            {
                SpawnEnemy(x + 2, x + len - 2);
            }
            return x + len;
        }

        private int ChunkGap(int x)
        {
            int len = 5 + Rand.Range(0, 5);
            int gap = Mathf.Clamp(2 + Index / 3 + Rand.Range(0, 2), 2, 5);
            // 坑前地面
            Ground(x, 2);
            // 坑（不铺地）
            // 坑上浮砖（有时）
            if (Rand.Bool && gap >= 3)
            {
                int py = 4;
                for (int i = 0; i < gap; i++)
                {
                    Set(x + 2 + i, py, Pt.Brick);
                }
                Coins.Add(new IntVec3(x + 2 + gap / 2, 0, py + 1));
            }
            // 坑后地面
            Ground(x + 2 + gap, len);
            return x + 2 + gap + len;
        }

        private int ChunkSteps(int x)
        {
            int steps = 2 + Rand.Range(0, 2);
            int len = 4;
            Ground(x, len * steps + 2);
            for (int s = 0; s < steps; s++)
            {
                int h = 2 + (s > 0 ? 1 : 0);   // 只递增一次，最高 3 格
                for (int i = 0; i < len; i++)
                {
                    for (int y = 2; y < 2 + h; y++)
                    {
                        Set(x + s * len + i, y, y == 2 + h - 1 ? Pt.Ground : Pt.Hard);
                    }
                }
            }
            Coins.Add(new IntVec3(x + steps * len / 2, 0, 7));
            return x + len * steps + 2;
        }

        private int ChunkPipe(int x)
        {
            int h = 2 + Rand.Range(0, 2);   // 2~3 格，保证能跳上去
            Ground(x, 8);
            for (int i = 0; i < 2; i++)
            {
                for (int y = 2; y < 2 + h; y++)
                {
                    Set(x + 3 + i, y, Pt.Pipe);
                }
            }
            SpawnEnemy(x, x + 2);
            return x + 8;
        }

        private int ChunkBricks(int x)
        {
            int len = 8;
            Ground(x, len);
            // 空中砖块行 + 问号砖
            int y = 4 + Rand.Range(0, 2);
            for (int i = 1; i < len - 1; i++)
            {
                byte t = (i == 2 || i == 4) ? Pt.Question : Pt.Brick;
                Set(x + i, y, t);
            }
            Coins.Add(new IntVec3(x + 3, 0, y + 1));
            if (Rand.Bool)
            {
                SpawnEnemy(x + 1, x + len - 1);
            }
            return x + len;
        }

        private int ChunkCoins(int x)
        {
            int len = 7;
            Ground(x, len);
            for (int i = 1; i < len - 1; i++)
            {
                Coins.Add(new IntVec3(x + i, 0, 3));
            }
            Coins.Add(new IntVec3(x + len / 2, 0, 5));
            return x + len;
        }

        private void SpawnEnemy(int fromX, int toX)
        {
            if (toX - fromX < 2)
            {
                return;
            }
            PlatformerEnemy e = new PlatformerEnemy();
            e.X = Rand.Range((float)fromX, (float)toX);
            e.Y = 2f;
            e.MinX = fromX + 0.2f;
            e.MaxX = toX - 0.2f;
            e.Dir = Rand.Bool ? 1 : -1;
            e.Speed = 1.7f + Index * 0.1f;
            Enemies.Add(e);
        }
    }
}
