// ============================================================================
// 5 级灵能「陨石雨」
//
//   目标点半径 10 的圆内降下 10 个大小不等（1×1 ~ 4×4）的随机矿物陨石。
//   · 每颗：随机边长 s（1..4）→ s*s 块对应矿物的可挖矿岩（Mineable...）；
//     用原版 MeteoriteIncoming 天降物 + 原版落地爆炸（Bomb，半径 4）
//   · 矿物池：钢铁(常见)/玻璃钢/铀/银/金/翡翠/零部件/寒铁
//   · 数值：40% 精神力、20 心灵熵、瞄准 3 秒、冷却 3 天（180000 tick）
//     ★ 2026-12-21 用户补充：冷却从 24 小时提高到 3 天。
// ============================================================================

using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.Psionics
{
    public class CompProperties_BinguinMeteorShower : CompProperties_AbilityEffect
    {
        public int meteorCount = 10;
        public float radius = 10f;
        public int minSize = 1;
        public int maxSize = 4;
        public int placeAttempts = 80;

        public CompProperties_BinguinMeteorShower()
        {
            compClass = typeof(CompAbilityEffect_BinguinMeteorShower);
        }
    }

    public class CompAbilityEffect_BinguinMeteorShower : CompAbilityEffect
    {
        private static readonly string[] MineralDefNames = new string[]
        {
            "MineableSteel", "MineablePlasteel", "MineableUranium", "MineableSilver",
            "MineableGold", "MineableJade", "MineableComponentsIndustrial", "Binguin_MineableFrostIron"
        };
        private static readonly int[] MineralWeights = new int[] { 30, 15, 15, 10, 8, 5, 7, 10 };

        public new CompProperties_BinguinMeteorShower Props
        {
            get { return (CompProperties_BinguinMeteorShower)props; }
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn caster = parent.pawn;
            if (caster == null || caster.Map == null)
            {
                return false;
            }
            if (!target.IsValid || !target.Cell.InBounds(caster.Map))
            {
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
        {
            return Valid(target, false);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            try
            {
                base.Apply(target, dest);
                Pawn caster = parent.pawn;
                if (caster == null || caster.Map == null)
                {
                    return;
                }
                Map map = caster.Map;
                IntVec3 center = target.Cell;
                List<IntVec3> used = new List<IntVec3>();
                int spawned = 0;
                int failed = 0;
                for (int i = 0; i < Props.meteorCount; i++)
                {
                    IntVec3 cell;
                    if (!TryPickCell(map, center, Props.radius, used, Props.placeAttempts, out cell))
                    {
                        failed++;
                        continue;
                    }
                    used.Add(cell);
                    int size = Rand.RangeInclusive(Props.minSize, Props.maxSize);
                    ThingDef mineral = PickMineral();
                    if (mineral == null)
                    {
                        failed++;
                        continue;
                    }
                    List<Thing> contents = BuildContents(mineral, size);
                    if (contents.Count == 0)
                    {
                        failed++;
                        continue;
                    }
                    try
                    {
                        SkyfallerMaker.SpawnSkyfaller(ThingDefOf.MeteoriteIncoming, contents, cell, map);
                        spawned++;
                    }
                    catch (Exception e)
                    {
                        failed++;
                        BinguinLogUtility.Log("陨石雨生成天降物失败：" + e.Message, severity: 1, isDebug: false);
                    }
                }
                BinguinLogUtility.Log("陨石雨：目标 " + center + "，生成 " + spawned + "/" + Props.meteorCount
                    + " 颗（失败 " + failed + "）");
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("陨石雨施放异常：" + e.Message, severity: 2, isDebug: false);
            }
        }

        private static bool TryPickCell(Map map, IntVec3 center, float radius, List<IntVec3> used,
            int attempts, out IntVec3 cell)
        {
            cell = center;
            float r2 = radius * radius;
            // ★ 采样范围必须跟着 radius 走：原来写死 ±10，改 XML 的 radius 后
            //   radius>10 时外圈永远落不到（<=10 时只是白筛，无行为差异）。
            int ri = (int)radius;
            if (ri < 1)
            {
                ri = 1;
            }
            for (int t = 0; t < attempts; t++)
            {
                int dx = Rand.RangeInclusive(-ri, ri);
                int dz = Rand.RangeInclusive(-ri, ri);
                if (dx * dx + dz * dz > r2)
                {
                    continue;
                }
                IntVec3 c = new IntVec3(center.x + dx, 0, center.z + dz);
                if (!c.InBounds(map) || !c.Standable(map))
                {
                    continue;
                }
                TerrainDef terrain = c.GetTerrain(map);
                if (terrain == null || terrain.affordances == null
                    || !terrain.affordances.Contains(TerrainAffordanceDefOf.Light))
                {
                    continue;
                }
                bool tooClose = false;
                for (int k = 0; k < used.Count; k++)
                {
                    if (used[k].DistanceToSquared(c) < 9) // 尽量别叠在一起
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose)
                {
                    continue;
                }
                cell = c;
                return true;
            }
            return false;
        }

        private static ThingDef PickMineral()
        {
            int total = 0;
            for (int i = 0; i < MineralWeights.Length; i++)
            {
                total += MineralWeights[i];
            }
            int roll = Rand.RangeInclusive(1, total);
            int acc = 0;
            for (int i = 0; i < MineralWeights.Length; i++)
            {
                acc += MineralWeights[i];
                if (roll <= acc)
                {
                    ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(MineralDefNames[i]);
                    if (d != null)
                    {
                        return d;
                    }
                }
            }
            return DefDatabase<ThingDef>.GetNamedSilentFail("MineableSteel");
        }

        private static List<Thing> BuildContents(ThingDef mineral, int size)
        {
            List<Thing> list = new List<Thing>();
            int count = size * size;
            for (int i = 0; i < count; i++)
            {
                Thing t = ThingMaker.MakeThing(mineral, null);
                if (t == null)
                {
                    break;
                }
                Building b = t as Building;
                if (b != null)
                {
                    b.canChangeTerrainOnDestroyed = false;
                }
                list.Add(t);
            }
            return list;
        }
    }
}
