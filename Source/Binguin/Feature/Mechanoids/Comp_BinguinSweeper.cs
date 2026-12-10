// ============================================================================
// 冰鹅族机械体：清道夫「划过即清」
//
// 用户需求（2026-12-10）：
//   「滑动扫地机（清道夫）划过有污渍的地方就可以直接清理」
//
// 做法：给清道夫挂一个 comp，每 15 tick 扫一次脚下的格子，
//       把范围内的 Filth 直接销毁。配合原版 Cleaning 工作，
//       它一边走一边就把路过的污渍清掉了。
// ============================================================================

using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Binguin.Feature.Mechanoids
{
    public class CompProperties_BinguinSweeper : CompProperties
    {
        /// <summary>清扫半径（格）。0 表示只清脚下这一格。</summary>
        public int radius = 1;

        /// <summary>扫一次间隔（tick）。</summary>
        public int interval = 15;

        public CompProperties_BinguinSweeper()
        {
            compClass = typeof(CompBinguinSweeper);
        }
    }

    public class CompBinguinSweeper : ThingComp
    {
        public CompProperties_BinguinSweeper Props
        {
            get { return (CompProperties_BinguinSweeper)props; }
        }

        public override void CompTick()
        {
            Pawn pawn = parent as Pawn;
            if (pawn == null || !pawn.Spawned || pawn.Map == null || pawn.Dead || pawn.Downed)
            {
                return;
            }
            if (!parent.IsHashIntervalTick(Props.interval))
            {
                return;
            }

            int r = Props.radius;
            Map map = pawn.Map;
            IntVec3 center = pawn.Position;
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    IntVec3 cell = center + new IntVec3(dx, 0, dz);
                    if (!cell.InBounds(map))
                    {
                        continue;
                    }
                    List<Thing> things = map.thingGrid.ThingsListAt(cell);
                    if (things == null)
                    {
                        continue;
                    }
                    for (int i = things.Count - 1; i >= 0; i--)
                    {
                        Filth filth = things[i] as Filth;
                        if (filth != null && !filth.Destroyed)
                        {
                            filth.Destroy(DestroyMode.Vanish);
                        }
                    }
                }
            }
        }
    }
}
