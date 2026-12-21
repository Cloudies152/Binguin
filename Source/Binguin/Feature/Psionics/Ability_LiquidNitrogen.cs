// ============================================================================
// 4 级灵能「液氮覆盖」
//
//   目标点为中心 11×11 方格 → 地图上出现「液氮覆盖」2 小时（5000 tick）：
//     · 覆盖格的地形替换为 Binguin_LiquidNitrogenTerrain（pathCost=5 → 移速 20%，
//       淡蓝白色贴图，类似积雪）；到期复原原 TerrainDef。
//     · 范围内敌人：Moving 行动能力 ×15%（Hediff Binguin_Hediff_LiquidNitrogenFoe
//       的 capMods.postFactor=0.15），离开范围即移除。
//     · 持续冻伤：0.2 伤害 / tick（12 HP/s）。为性能与避免每 tick 生成伤口事件，
//       2026-12-21 用户改为「每秒结算两次」：每 30 tick 结算一次，每次 6 点
//       （0.2 × 30 = 6）——平均伤害/秒完全一致。
//
//   ★ 性能说明（用户问「每帧 0.2 伤害有没有性能问题」）：
//     每 tick 对每个敌人调用一次 TakeDamage 会产生大量伤口/日志/音效对象。
//     这里只在每 30 tick 扫一次全部已生成 pawn（通常 < 几百个），每次结算 6 点；
//     实际伤害条数降到 2 次/秒，数值不变。区域状态存在 MapComponent（随存档保存）。
//   · 数值：10% 精神力、50 心灵熵、瞄准 2 秒、持续 2 小时、冷却 6 小时（XML）
// ============================================================================

using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.Psionics
{
    // ==================== 能力效果：铺一块液氮区 ====================
    public class CompProperties_BinguinLiquidNitrogen : CompProperties_AbilityEffect
    {
        public int squareRadius = 5;      // 5 → 11×11
        public int durationTicks = 5000;  // 2 小时
        public int damageIntervalTicks = 30;
        public float damagePerTick = 0.2f;

        public CompProperties_BinguinLiquidNitrogen()
        {
            compClass = typeof(CompAbilityEffect_BinguinLiquidNitrogen);
        }
    }

    public class CompAbilityEffect_BinguinLiquidNitrogen : CompAbilityEffect
    {
        public new CompProperties_BinguinLiquidNitrogen Props
        {
            get { return (CompProperties_BinguinLiquidNitrogen)props; }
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
                MapComponent_BinguinLiquidNitrogen comp = caster.Map.GetComponent<MapComponent_BinguinLiquidNitrogen>();
                if (comp == null)
                {
                    BinguinLogUtility.Log("液氮覆盖：地图缺少 MapComponent_BinguinLiquidNitrogen", severity: 1, isDebug: false);
                    return;
                }
                comp.AddZone(target.Cell, Find.TickManager.TicksGame + Props.durationTicks, caster.Faction,
                    Props.squareRadius, Props.damageIntervalTicks, Props.damagePerTick);

                FleckDef fleck = DefDatabase<FleckDef>.GetNamedSilentFail("Binguin_IceDust");
                if (fleck != null)
                {
                    FleckMaker.Static(target.Cell, caster.Map, fleck, 3f);
                }
                BinguinLogUtility.Log("液氮覆盖：目标格 " + target.Cell + " 周围 11x11 覆盖 " + Props.durationTicks + " tick");
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("液氮覆盖施放异常：" + e.Message, severity: 2, isDebug: false);
            }
        }
    }

    // ==================== 存档：地形复原记录 ====================
    public class BinguinNitrogenSavedCell : IExposable
    {
        public IntVec3 cell;
        public TerrainDef terrain;

        public void ExposeData()
        {
            Scribe_Values.Look<IntVec3>(ref cell, "cell", default(IntVec3), false);
            Scribe_Defs.Look<TerrainDef>(ref terrain, "terrain");
        }
    }

    public class BinguinNitrogenZone : IExposable
    {
        public IntVec3 center;
        public int expireTick;
        public Faction ownerFaction;
        public int squareRadius = 5;
        public int damageIntervalTicks = 30;
        public float damagePerTick = 0.2f;
        public List<BinguinNitrogenSavedCell> savedTerrain = new List<BinguinNitrogenSavedCell>();

        public void ExposeData()
        {
            Scribe_Values.Look<IntVec3>(ref center, "center", default(IntVec3), false);
            Scribe_Values.Look<int>(ref expireTick, "expireTick", 0, false);
            Scribe_References.Look<Faction>(ref ownerFaction, "ownerFaction");
            Scribe_Values.Look<int>(ref squareRadius, "squareRadius", 5, false);
            Scribe_Values.Look<int>(ref damageIntervalTicks, "damageIntervalTicks", 30, false);
            Scribe_Values.Look<float>(ref damagePerTick, "damagePerTick", 0.2f, false);
            Scribe_Collections.Look<BinguinNitrogenSavedCell>(ref savedTerrain, "savedTerrain", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && savedTerrain == null)
            {
                savedTerrain = new List<BinguinNitrogenSavedCell>();
            }
        }
    }

    // ==================== 地图组件：区域计时 / 地形切换 / 减速 / 冻伤 ====================
    public class MapComponent_BinguinLiquidNitrogen : MapComponent
    {
        private List<BinguinNitrogenZone> zones = new List<BinguinNitrogenZone>();
        private int tickCounter;
        private static HediffDef cachedFoeHediff;
        private static bool lookedUpFoeHediff;

        public MapComponent_BinguinLiquidNitrogen(Map map)
            : base(map)
        {
        }

        public bool HasActiveZone
        {
            get { return zones != null && zones.Count > 0; }
        }

        public static HediffDef FoeHediff
        {
            get
            {
                if (!lookedUpFoeHediff)
                {
                    lookedUpFoeHediff = true;
                    cachedFoeHediff = DefDatabase<HediffDef>.GetNamedSilentFail(BinguinPsycastUtility.NitrogenEnemyHediff);
                }
                return cachedFoeHediff;
            }
        }

        public void AddZone(IntVec3 center, int expireTick, Faction ownerFaction, int squareRadius,
            int damageIntervalTicks, float damagePerTick)
        {
            if (zones == null)
            {
                zones = new List<BinguinNitrogenZone>();
            }
            BinguinNitrogenZone z = new BinguinNitrogenZone();
            z.center = center;
            z.expireTick = expireTick;
            z.ownerFaction = ownerFaction;
            z.squareRadius = squareRadius;
            z.damageIntervalTicks = damageIntervalTicks;
            z.damagePerTick = damagePerTick;
            ApplyTerrain(z);
            zones.Add(z);
        }

        private TerrainDef NitrogenTerrain()
        {
            return DefDatabase<TerrainDef>.GetNamedSilentFail(BinguinPsycastUtility.NitrogenTerrainDefName);
        }

        private void ApplyTerrain(BinguinNitrogenZone z)
        {
            TerrainDef nit = NitrogenTerrain();
            if (nit == null)
            {
                BinguinLogUtility.WarningOnce("找不到 TerrainDef " + BinguinPsycastUtility.NitrogenTerrainDefName
                    + "，液氮覆盖将只有减速/冻伤、没有地形替换", 9121001);
                return;
            }
            if (z.savedTerrain == null)
            {
                z.savedTerrain = new List<BinguinNitrogenSavedCell>();
            }
            int r = z.squareRadius;
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    IntVec3 c = new IntVec3(z.center.x + dx, 0, z.center.z + dz);
                    if (!c.InBounds(map))
                    {
                        continue;
                    }
                    TerrainDef old = map.terrainGrid.TerrainAt(c);
                    if (old == null || old == nit)
                    {
                        continue;
                    }
                    BinguinNitrogenSavedCell saved = new BinguinNitrogenSavedCell();
                    saved.cell = c;
                    saved.terrain = old;
                    z.savedTerrain.Add(saved);
                    map.terrainGrid.SetTerrain(c, nit);
                }
            }
        }

        private void RestoreTerrain(BinguinNitrogenZone z)
        {
            TerrainDef nit = NitrogenTerrain();
            if (z.savedTerrain == null)
            {
                return;
            }
            for (int i = 0; i < z.savedTerrain.Count; i++)
            {
                BinguinNitrogenSavedCell s = z.savedTerrain[i];
                if (s == null || !s.cell.InBounds(map))
                {
                    continue;
                }
                TerrainDef current = map.terrainGrid.TerrainAt(s.cell);
                if (nit == null || current == nit)
                {
                    // ★ 重叠区域：本格还被其它未到期区域覆盖时不能在这里复原——
                    //   后来创建的区域会跳过“已是液氮”的格子、自己不留记录，
                    //   若这里直接复原，重叠部分会提前变回普通地形，且没有区域接手复原。
                    //   正确做法：保持液氮，把复原记录移交给覆盖它的区域（到期时再复原）。
                    BinguinNitrogenZone other = OtherZoneCovering(z, s.cell);
                    if (other != null && other.savedTerrain != null && s.terrain != null
                        && !ZoneHasSaved(other, s.cell))
                    {
                        other.savedTerrain.Add(s);
                        continue;
                    }
                    if (s.terrain != null)
                    {
                        map.terrainGrid.SetTerrain(s.cell, s.terrain);
                    }
                }
            }
            z.savedTerrain.Clear();
        }

        /// <summary>除 z 外，还有一个未到期区域覆盖 c？</summary>
        private BinguinNitrogenZone OtherZoneCovering(BinguinNitrogenZone z, IntVec3 c)
        {
            for (int i = 0; i < zones.Count; i++)
            {
                BinguinNitrogenZone other = zones[i];
                if (other == z || other == null)
                {
                    continue;
                }
                if (InZone(other, c, map))
                {
                    return other;
                }
            }
            return null;
        }

        private static bool ZoneHasSaved(BinguinNitrogenZone z, IntVec3 c)
        {
            for (int i = 0; i < z.savedTerrain.Count; i++)
            {
                if (z.savedTerrain[i] != null && z.savedTerrain[i].cell == c)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool InZone(BinguinNitrogenZone z, IntVec3 c, Map map)
        {
            if (!c.InBounds(map))
            {
                return false;
            }
            int dx = c.x - z.center.x;
            int dz = c.z - z.center.z;
            return dx >= -z.squareRadius && dx <= z.squareRadius
                && dz >= -z.squareRadius && dz <= z.squareRadius;
        }

        private BinguinNitrogenZone ZoneAt(IntVec3 c)
        {
            for (int i = zones.Count - 1; i >= 0; i--)
            {
                if (InZone(zones[i], c, map))
                {
                    return zones[i];
                }
            }
            return null;
        }

        public override void MapComponentTick()
        {
            if (zones == null || zones.Count == 0)
            {
                return;
            }
            int now = Find.TickManager.TicksGame;
            // 到期区域：还原地形、移除 hediff
            bool removedAny = false;
            for (int i = zones.Count - 1; i >= 0; i--)
            {
                if (now >= zones[i].expireTick)
                {
                    RestoreTerrain(zones[i]);
                    zones.RemoveAt(i);
                    removedAny = true;
                }
            }
            if (removedAny)
            {
                RemoveHediffFromPawnsOutsideZones();
            }
            if (zones.Count == 0)
            {
                return;
            }

            tickCounter++;
            // 每 damageIntervalTicks（默认 30 = 每秒两次）统一处理一次（减速 hediff + 冻伤）
            int interval = zones[0].damageIntervalTicks;
            if (interval < 1)
            {
                interval = 30;
            }
            if (tickCounter % interval != 0)
            {
                return;
            }
            HediffDef foeDef = FoeHediff;
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count; i++)
            {
                Pawn p = all[i];
                if (p == null || p.Dead || !p.Spawned || p.health == null)
                {
                    continue;
                }
                BinguinNitrogenZone z = ZoneAt(p.Position);
                bool isEnemy = z != null && z.ownerFaction != null && p.HostileTo(z.ownerFaction);
                if (foeDef != null)
                {
                    bool has = p.health.hediffSet.HasHediff(foeDef);
                    if (isEnemy && !has)
                    {
                        Hediff h = HediffMaker.MakeHediff(foeDef, p, null);
                        h.Severity = 1f;
                        p.health.AddHediff(h);
                    }
                    else if (!isEnemy && has)
                    {
                        Hediff h = p.health.hediffSet.GetFirstHediffOfDef(foeDef);
                        if (h != null)
                        {
                            p.health.RemoveHediff(h);
                        }
                    }
                }
                if (isEnemy && z != null)
                {
                    // 每 interval 一次：0.2 * 30 = 6 点（每秒两次，均值仍是 0.2/tick）
                    float amount = z.damagePerTick * interval;
                    if (amount > 0f)
                    {
                        DamageInfo dinfo = new DamageInfo(DamageDefOf.Frostbite, amount, 0f, -1f, null, null, null);
                        p.TakeDamage(dinfo);
                    }
                }
            }
        }

        private void RemoveHediffFromPawnsOutsideZones()
        {
            HediffDef foeDef = FoeHediff;
            if (foeDef == null)
            {
                return;
            }
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count; i++)
            {
                Pawn p = all[i];
                if (p == null || p.health == null || p.Dead)
                {
                    continue;
                }
                if (ZoneAt(p.Position) == null && p.health.hediffSet.HasHediff(foeDef))
                {
                    Hediff h = p.health.hediffSet.GetFirstHediffOfDef(foeDef);
                    if (h != null)
                    {
                        p.health.RemoveHediff(h);
                    }
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look<BinguinNitrogenZone>(ref zones, "binguinNitrogenZones", LookMode.Deep);
            Scribe_Values.Look<int>(ref tickCounter, "binguinNitrogenTickCounter", 0, false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && zones == null)
            {
                zones = new List<BinguinNitrogenZone>();
            }
        }
    }
}
