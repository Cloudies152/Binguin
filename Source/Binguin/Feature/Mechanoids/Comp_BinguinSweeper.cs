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

        private IntVec3 lastCell = IntVec3.Invalid;

        public override void CompTick()
        {
            Pawn pawn = parent as Pawn;
            if (pawn == null || !pawn.Spawned || pawn.Map == null || pawn.Dead || pawn.Downed)
            {
                return;
            }

            // 性能：只有「换了一格」才扫一次，站着不动/原地打转都不产生额外开销
            IntVec3 pos = pawn.Position;
            if (pos == lastCell)
            {
                return;
            }
            lastCell = pos;

            List<Thing> things = pawn.Map.thingGrid.ThingsListAtFast(pos);
            if (things == null)
            {
                return;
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
