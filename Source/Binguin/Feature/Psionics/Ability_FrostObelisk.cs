// ============================================================================
// 6 级灵能「永冻方尖碑」（2026-12-21 用户要求：建筑类型的技能）
//
//   31 格内的目标位置召唤一座 1×1 的永冻方尖碑建筑：
//     · 持续 6 小时（15000 tick），到期自行融化消失
//     · 每秒（60 tick）对半径 8 格内所有敌对单位释放一次寒霜脉冲：
//         8 点冻伤（DamageDefOf.Frostbite）
//         并挂上「霜寒」hediff 3 秒：Moving 行动能力 ×50%
//     · 方尖碑有 800 耐久，可被敌人摧毁
//     · 方尖碑的阵营 = 施法者阵营（脉冲只打其敌对者）
//   · 数值：50% 精神力、50 心灵熵、瞄准 3 秒、冷却 3 天（XML 里）
//   · 第 6 级原先的「绝对零度」已按用户反馈移除，改为本建筑技能。
// ============================================================================

using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.Psionics
{
    // ==================== 能力效果：召唤方尖碑 ====================
    public class CompProperties_BinguinFrostObeliskAbility : CompProperties_AbilityEffect
    {
        public string buildingDefName = "Binguin_FrostObelisk";

        public CompProperties_BinguinFrostObeliskAbility()
        {
            compClass = typeof(CompAbilityEffect_BinguinFrostObelisk);
        }
    }

    public class CompAbilityEffect_BinguinFrostObelisk : CompAbilityEffect
    {
        public new CompProperties_BinguinFrostObeliskAbility Props
        {
            get { return (CompProperties_BinguinFrostObeliskAbility)props; }
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn caster = parent.pawn;
            if (caster == null || caster.Map == null)
            {
                return false;
            }
            IntVec3 cell = target.Cell;
            if (!target.IsValid || !cell.InBounds(caster.Map))
            {
                return false;
            }
            if (!cell.Standable(caster.Map) || cell.GetEdifice(caster.Map) != null || cell.GetFirstPawn(caster.Map) != null)
            {
                if (throwMessages)
                {
                    Messages.Message("Binguin_FrostObelisk_BadCell".Translate(), caster, MessageTypeDefOf.RejectInput, false);
                }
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
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(Props.buildingDefName);
                if (def == null)
                {
                    BinguinLogUtility.Log("永冻方尖碑：找不到建筑 ThingDef " + Props.buildingDefName, severity: 1, isDebug: false);
                    return;
                }
                Building obelisk = ThingMaker.MakeThing(def, null) as Building;
                if (obelisk == null)
                {
                    BinguinLogUtility.Log("永冻方尖碑：建筑 def 不是 Building", severity: 1, isDebug: false);
                    return;
                }
                GenSpawn.Spawn(obelisk, target.Cell, map, Rot4.North);
                if (caster.Faction != null)
                {
                    obelisk.SetFaction(caster.Faction);
                }
                FleckDef fleck = DefDatabase<FleckDef>.GetNamedSilentFail("Binguin_IceDust");
                if (fleck != null)
                {
                    FleckMaker.Static(target.Cell, map, fleck, 2.5f);
                }
                BinguinLogUtility.Log("永冻方尖碑：在 " + target.Cell + " 召唤成功");
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("永冻方尖碑施放异常：" + e.Message, severity: 2, isDebug: false);
            }
        }
    }

    // ==================== 方尖碑建筑组件：寿命 + 每秒寒霜脉冲 ====================
    public class CompProperties_BinguinFrostObelisk : CompProperties
    {
        public int lifetimeTicks = 15000;      // 6 小时
        public int pulseIntervalTicks = 60;    // 每秒一次
        public float pulseRadius = 8f;
        public float damagePerPulse = 8f;      // 冻伤
        public int chillTicks = 180;           // 霜寒减速 3 秒

        public CompProperties_BinguinFrostObelisk()
        {
            compClass = typeof(CompBinguinFrostObelisk);
        }
    }

    public class CompBinguinFrostObelisk : ThingComp
    {
        private int ageTicks;
        private int ticksSincePulse;

        public CompProperties_BinguinFrostObelisk Props
        {
            get { return (CompProperties_BinguinFrostObelisk)props; }
        }

        public int TicksLeft
        {
            get { return Props.lifetimeTicks - ageTicks; }
        }

        public override void CompTick()
        {
            base.CompTick();
            if (parent == null || !parent.Spawned)
            {
                return;
            }
            ageTicks++;
            ticksSincePulse++;
            if (ageTicks >= Props.lifetimeTicks)
            {
                Melt();
                return;
            }
            if (ticksSincePulse >= Props.pulseIntervalTicks)
            {
                ticksSincePulse = 0;
                Pulse();
            }
        }

        private void Pulse()
        {
            try
            {
                Map map = parent.Map;
                Faction faction = parent.Faction;
                if (map == null || faction == null)
                {
                    return;
                }
                IntVec3 center = parent.Position;
                IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
                HediffDef chillDef = DefDatabase<HediffDef>.GetNamedSilentFail("Binguin_Hediff_FrostChill");
                FleckDef fleck = DefDatabase<FleckDef>.GetNamedSilentFail("Binguin_IceDust");
                for (int i = 0; i < all.Count; i++)
                {
                    Pawn p = all[i];
                    if (p == null || p.Dead || !p.Spawned || p.Faction == null)
                    {
                        continue;
                    }
                    if (!p.HostileTo(faction) || !p.Position.InHorDistOf(center, Props.pulseRadius))
                    {
                        continue;
                    }
                    p.TakeDamage(new DamageInfo(DamageDefOf.Frostbite, Props.damagePerPulse, 0f, -1f, parent, null, null));
                    if (!p.Dead && p.Spawned && chillDef != null)
                    {
                        Hediff_BinguinFrostChill h = p.health.hediffSet.GetFirstHediffOfDef(chillDef) as Hediff_BinguinFrostChill;
                        if (h == null)
                        {
                            h = (Hediff_BinguinFrostChill)HediffMaker.MakeHediff(chillDef, p, null);
                            p.health.AddHediff(h);
                        }
                        h.SetTicksLeft(Props.chillTicks);
                    }
                    if (fleck != null)
                    {
                        FleckMaker.Static(p.Position, map, fleck, 0.8f);
                    }
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("永冻方尖碑脉冲异常：" + e.Message, severity: 1, isDebug: false);
            }
        }

        private void Melt()
        {
            try
            {
                if (parent == null || parent.Destroyed)
                {
                    return;
                }
                FleckDef fleck = DefDatabase<FleckDef>.GetNamedSilentFail("Binguin_IceDust");
                if (fleck != null && parent.Spawned)
                {
                    FleckMaker.Static(parent.Position, parent.Map, fleck, 2f);
                }
                parent.Destroy(DestroyMode.Vanish);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("永冻方尖碑融化异常：" + e.Message, severity: 1, isDebug: false);
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look<int>(ref ageTicks, "binguinObeliskAgeTicks", 0, false);
            Scribe_Values.Look<int>(ref ticksSincePulse, "binguinObeliskTicksSincePulse", 0, false);
        }

        public override string CompInspectStringExtra()
        {
            int left = TicksLeft;
            if (left < 0)
            {
                left = 0;
            }
            return "Binguin_FrostObelisk_Inspect".Translate((left / 2500f).ToString("0.0"));
        }
    }

    // ==================== 霜寒 Hediff：脉冲命中后 3 秒内 Moving ×50% ====================
    public class Hediff_BinguinFrostChill : HediffWithComps
    {
        private int ticksLeft = 180;

        public void SetTicksLeft(int ticks)
        {
            ticksLeft = ticks;
        }

        public override void Tick()
        {
            base.Tick();
            if (ticksLeft > 0)
            {
                ticksLeft--;
            }
            if (ticksLeft <= 0)
            {
                Severity = 0f;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look<int>(ref ticksLeft, "binguinFrostChillTicksLeft", 0, false);
        }
    }
}
