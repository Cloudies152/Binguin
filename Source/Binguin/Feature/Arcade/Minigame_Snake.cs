using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 贪吃蛇。
    /// 方向键 / WASD 控制，撞墙或撞自己结束。分数 = 蛇长 - 3。
    /// </summary>
    public class Minigame_Snake : ArcadeMinigame
    {
        private const int Cols = 24;
        private const int Rows = 16;
        private const float StepSeconds = 0.12f;

        private readonly List<IntVec3> body = new List<IntVec3>();
        private IntVec3 dir;
        private IntVec3 pendingDir;
        private IntVec3 food;
        private float timer;
        private float step;
        private bool started;

        public override string Key
        {
            get { return "snake"; }
        }

        public override string NameKey
        {
            get { return "Binguin_Arcade_Snake_Name"; }
        }

        public override string DescKey
        {
            get { return "Binguin_Arcade_Snake_Desc"; }
        }

        public override void Begin()
        {
            body.Clear();
            body.Add(new IntVec3(Cols / 2, 0, Rows / 2));
            body.Add(new IntVec3(Cols / 2 - 1, 0, Rows / 2));
            body.Add(new IntVec3(Cols / 2 - 2, 0, Rows / 2));
            dir = new IntVec3(1, 0, 0);
            pendingDir = dir;
            timer = 0f;
            step = StepSeconds;
            Score = 0;
            GameOver = false;
            Rewarded = false;
            started = false;
            SpawnFood();
        }

        private void SpawnFood()
        {
            for (int i = 0; i < 500; i++)
            {
                IntVec3 c = new IntVec3(Rand.Range(0, Cols), 0, Rand.Range(0, Rows));
                if (!Occupied(c))
                {
                    food = c;
                    return;
                }
            }
            // 兜底：收集所有空格随机取一个；真的没有空格就结束（别把食物塞到蛇身上）
            List<IntVec3> empty = new List<IntVec3>();
            for (int x = 0; x < Cols; x++)
            {
                for (int z = 0; z < Rows; z++)
                {
                    IntVec3 c = new IntVec3(x, 0, z);
                    if (!Occupied(c))
                    {
                        empty.Add(c);
                    }
                }
            }
            if (empty.Count == 0)
            {
                GameOver = true;
                food = new IntVec3(-1, 0, -1);
                return;
            }
            food = empty[Rand.Range(0, empty.Count)];
        }

        private bool HitsBodyExceptTail(IntVec3 c)
        {
            int limit = body.Count - 1;
            for (int i = 0; i < limit; i++)
            {
                if (body[i].x == c.x && body[i].z == c.z)
                {
                    return true;
                }
            }
            return false;
        }

        private bool Occupied(IntVec3 c)
        {
            for (int i = 0; i < body.Count; i++)
            {
                if (body[i].x == c.x && body[i].z == c.z)
                {
                    return true;
                }
            }
            return false;
        }

        public override void KeyDown(KeyCode key)
        {
            IntVec3 d = IntVec3.Invalid;
            if (key == KeyCode.LeftArrow || key == KeyCode.A)
            {
                d = new IntVec3(-1, 0, 0);
            }
            else if (key == KeyCode.RightArrow || key == KeyCode.D)
            {
                d = new IntVec3(1, 0, 0);
            }
            else if (key == KeyCode.UpArrow || key == KeyCode.W)
            {
                d = new IntVec3(0, 0, 1);
            }
            else if (key == KeyCode.DownArrow || key == KeyCode.S)
            {
                d = new IntVec3(0, 0, -1);
            }
            if (!d.IsValid)
            {
                return;
            }
            // 不能直接反向
            if (body.Count > 1 && d.x == -dir.x && d.z == -dir.z)
            {
                return;
            }
            pendingDir = d;
            started = true;
        }

        public override void Update(float dt, Rect area)
        {
            if (GameOver || !started)
            {
                return;
            }
            timer += dt;
            while (timer >= step && !GameOver)
            {
                timer -= step;
                Tick();
            }
        }

        private void Tick()
        {
            dir = pendingDir;
            IntVec3 head = body[0] + dir;
            if (head.x < 0 || head.x >= Cols || head.z < 0 || head.z >= Rows)
            {
                GameOver = true;
                return;
            }
            // 尾巴这一格本 tick 会移走，不算碰撞（否则追尾会误判）
            if (HitsBodyExceptTail(head))
            {
                GameOver = true;
                return;
            }
            body.Insert(0, head);
            if (head.x == food.x && head.z == food.z)
            {
                Score = body.Count - 3;
                SpawnFood();
                if (step > 0.05f)
                {
                    step -= 0.004f;
                }
            }
            else
            {
                body.RemoveAt(body.Count - 1);
            }
        }

        public override void Draw(Rect area)
        {
            Fill(area, new Color(0.06f, 0.08f, 0.12f));
            float cw = area.width / Cols;
            float ch = area.height / Rows;

            // 网格
            Color grid = new Color(0.12f, 0.16f, 0.22f);
            for (int x = 1; x < Cols; x++)
            {
                Fill(new Rect(area.x + x * cw, area.y, 1f, area.height), grid);
            }
            for (int z = 1; z < Rows; z++)
            {
                Fill(new Rect(area.x, area.y + z * ch, area.width, 1f), grid);
            }

            // 食物
            Fill(new Rect(area.x + food.x * cw + 1f, area.y + (Rows - 1 - food.z) * ch + 1f, cw - 2f, ch - 2f),
                new Color(0.95f, 0.35f, 0.40f));

            // 蛇身（圆一点、逐节变暗）
            for (int i = body.Count - 1; i >= 1; i--)
            {
                float shade = 1f - Mathf.Min(0.5f, i * 0.018f);
                float inset = cw * 0.14f;
                Fill(new Rect(area.x + body[i].x * cw + inset,
                    area.y + (Rows - 1 - body[i].z) * ch + inset,
                    cw - inset * 2f, ch - inset * 2f),
                    new Color(0.20f * shade, 0.72f * shade, 0.86f * shade));
            }

            // 蛇头：更亮、更大，带眼睛和朝向
            IntVec3 head = body[0];
            float hx = area.x + head.x * cw;
            float hy = area.y + (Rows - 1 - head.z) * ch;
            Fill(new Rect(hx + cw * 0.04f, hy + ch * 0.04f, cw * 0.92f, ch * 0.92f),
                new Color(0.62f, 1f, 1f));
            Fill(new Rect(hx + cw * 0.04f, hy + ch * 0.04f, cw * 0.92f, ch * 0.22f),
                new Color(0.86f, 1f, 1f));

            float eye = Mathf.Max(2f, cw * 0.17f);
            float ex = (dir.x != 0) ? (dir.x > 0 ? cw * 0.56f : cw * 0.18f) : cw * 0.30f;
            float ex2 = (dir.x != 0) ? ex : cw * 0.58f;
            float ey = (dir.z != 0) ? (dir.z > 0 ? ch * 0.18f : ch * 0.56f) : ch * 0.26f;
            float ey2 = (dir.z != 0) ? ey : ch * 0.26f;
            Fill(new Rect(hx + ex, hy + ey, eye, eye), new Color(0.05f, 0.08f, 0.12f));
            Fill(new Rect(hx + ex2, hy + ey2, eye, eye), new Color(0.05f, 0.08f, 0.12f));

            if (!started)
            {
                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(area.x, area.y + area.height * 0.45f, area.width, 24f),
                    "  " + "Binguin_Arcade_Snake_Hint".Translate());
            }
        }
    }
}
