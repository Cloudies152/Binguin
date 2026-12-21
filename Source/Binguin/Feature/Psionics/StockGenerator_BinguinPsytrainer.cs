// ============================================================================
// 冰鹅派系商人出售「冰鹅灵能学习器」
//
//   非冰鹅只能从冰鹅派系商人处购买学习器 → 由本 StockGenerator 生成
//   Psytrainer_Binguin_Psycast_* （原版自动生成、已被 BinguinPsionicsBootstrap
//   从公开奖励池/帝国商人分类里挪走）。
//   · 只在 faction.def.defName == Binguin（和平派）的商人里出现
//   · 补货时按 chance 决定有没有，随机 1~3 个不同的等级
// ============================================================================

using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.Psionics
{
    public class StockGenerator_BinguinPsytrainer : StockGenerator
    {
        public float chance = 0.7f;
        public string onlyFactionDefName = BinguinFactions.Peaceful;

        public override IEnumerable<Thing> GenerateThings(PlanetTile forTile, Faction faction = null)
        {
            if (!string.IsNullOrEmpty(onlyFactionDefName))
            {
                if (faction == null || faction.def == null || faction.def.defName != onlyFactionDefName)
                {
                    yield break;
                }
            }
            if (!Rand.Chance(chance))
            {
                yield break;
            }
            int want = countRange.RandomInRange;
            if (want < 1)
            {
                want = 1;
            }
            // 随机挑 want 个不同等级
            List<int> levels = new List<int>();
            for (int i = 1; i <= BinguinPsycastUtility.MaxLevel; i++)
            {
                levels.Add(i);
            }
            for (int i = levels.Count - 1; i > 0; i--)
            {
                int j = Rand.RangeInclusive(0, i);
                int t = levels[i];
                levels[i] = levels[j];
                levels[j] = t;
            }
            int spawned = 0;
            for (int i = 0; i < levels.Count && spawned < want; i++)
            {
                ThingDef td = TrainerDef(levels[i]);
                if (td == null)
                {
                    continue;
                }
                Thing thing = null;
                try
                {
                    thing = ThingMaker.MakeThing(td, null);
                }
                catch (Exception e)
                {
                    BinguinLogUtility.Log("生成灵能学习器失败：" + e.Message, severity: 1, isDebug: false);
                }
                if (thing != null)
                {
                    spawned++;
                    yield return thing;
                }
            }
        }

        public override bool HandlesThingDef(ThingDef td)
        {
            if (td == null || td.defName == null)
            {
                return false;
            }
            for (int level = 1; level <= BinguinPsycastUtility.MaxLevel; level++)
            {
                if (td.defName == BinguinPsycastUtility.PsytrainerPrefix + BinguinPsycastUtility.DefNamesByLevel[level])
                {
                    return true;
                }
            }
            return false;
        }

        private static ThingDef TrainerDef(int level)
        {
            string abilityDefName = BinguinPsycastUtility.DefNamesByLevel[level];
            if (abilityDefName == null)
            {
                return null;
            }
            return DefDatabase<ThingDef>.GetNamedSilentFail(
                BinguinPsycastUtility.PsytrainerPrefix + abilityDefName);
        }
    }
}
