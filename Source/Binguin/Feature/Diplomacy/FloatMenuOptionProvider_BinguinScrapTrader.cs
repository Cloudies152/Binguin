// ============================================================================
// 冰鹅族【垃圾回收商船】——通讯台右键入口（2026-11-29）
//
// 1.6+ 的 FloatMenuOptionProvider 会在选中殖民者右键点击任意 Thing 时回调，
// 这里只接管「通讯台」这一种建筑，给出一条「召唤垃圾回收商船」选项。
// ============================================================================

using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Binguin.Feature.Diplomacy
{
    public class FloatMenuOptionProvider_BinguinScrapTrader : FloatMenuOptionProvider
    {
        // 只允许未征召的殖民者操作通讯台
        protected override bool Drafted
        {
            get { return false; }
        }

        protected override bool Undrafted
        {
            get { return true; }
        }

        protected override bool Multiselect
        {
            get { return false; }
        }

        public override bool TargetThingValid(Thing thing, FloatMenuContext context)
        {
            Building_CommsConsole console = thing as Building_CommsConsole;
            return console != null && console.Spawned;
        }

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Thing clickedThing, FloatMenuContext context)
        {
            Building_CommsConsole console = clickedThing as Building_CommsConsole;
            if (console == null)
            {
                yield break;
            }

            string reason;
            if (!BinguinScrapTrader.CanCall(console.Map, out reason))
            {
                yield return new FloatMenuOption(
                    "Binguin_ScrapTrader_Call".Translate().ToString() + "（" + reason + "）", null);
                yield break;
            }

            yield return new FloatMenuOption(
                "Binguin_ScrapTrader_Call".Translate().ToString(), delegate
                {
                    BinguinScrapTrader.TryCall(console.Map);
                });
        }
    }
}
