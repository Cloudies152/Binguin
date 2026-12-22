// ============================================================================
// 3 级灵能「太极」
//
//   进入太极状态（持续 10 秒 = 600 tick）：
//     · 免疫受到的伤害（Pawn.PreApplyDamage 前缀 → absorbed=true，跳过原版伤害结算）
//     · 把这次伤害「直接反射」给攻击者：立即用原伤害的 DamageDef、数值、穿甲、
//       角度、武器把同样的伤害打回去（原伤害附带的燃烧/冻伤/流血等也随之生效）
//     · 攻击者可以是任何 Thing（炮塔、建筑等）；无效的攻击者才退回找最近的敌对 Pawn；
//       场上没有敌人 → 不返还
//     · 2026-12-22 用户要求：去掉延时「太极反震」Hediff / 固定伤害类型，改为直接反射
//
//   ★ 避免 A/B 两个太极互弹死循环：反射出去的那一下被另一个太极吸收时只吸收、
//     不再触发反射（静态标记 reflectingTaijiDamage，在 finally 里复位）。
// ============================================================================

using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.Psionics
{
    // ==================== 能力效果：给施法者挂太极 Hediff ====================
    public class CompProperties_BinguinTaiji : CompProperties_AbilityEffect
    {
        public int durationTicks = 600;

        public CompProperties_BinguinTaiji()
        {
            compClass = typeof(CompAbilityEffect_BinguinTaiji);
        }
    }

    public class CompAbilityEffect_BinguinTaiji : CompAbilityEffect
    {
        public new CompProperties_BinguinTaiji Props
        {
            get { return (CompProperties_BinguinTaiji)props; }
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn p = target.Pawn;
            if (p == null || p != parent.pawn)
            {
                if (throwMessages)
                {
                    Messages.Message("Binguin_Taiji_NotSelf".Translate(), parent.pawn, MessageTypeDefOf.RejectInput, false);
                }
                return false;
            }
            return true;
        }

        // 基类 CanApplyOn 会直接解引用 target.Pawn，这里重写为安全版本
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
                HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(BinguinPsycastUtility.TaijiHediff);
                if (def == null)
                {
                    BinguinLogUtility.Log("太极 hediff def 缺失", severity: 1, isDebug: false);
                    return;
                }
                Hediff_BinguinTaiji existing = caster.health.hediffSet.GetFirstHediffOfDef(def) as Hediff_BinguinTaiji;
                if (existing != null)
                {
                    existing.SetTicksLeft(Props.durationTicks);
                }
                else
                {
                    Hediff_BinguinTaiji h = (Hediff_BinguinTaiji)HediffMaker.MakeHediff(def, caster, null);
                    h.SetTicksLeft(Props.durationTicks);
                    caster.health.AddHediff(h);
                }
                FleckDef fleck = DefDatabase<FleckDef>.GetNamedSilentFail("Binguin_IceDust");
                if (fleck != null)
                {
                    FleckMaker.Static(caster.Position, caster.Map, fleck, 1.2f);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极施放异常：" + e.Message, severity: 2, isDebug: false);
            }
        }
    }

    // ==================== 太极状态 Hediff ====================
    public class Hediff_BinguinTaiji : HediffWithComps
    {
        private int ticksLeft = 600;

        public void SetTicksLeft(int ticks)
        {
            ticksLeft = ticks;
        }

        public int TicksLeft
        {
            get { return ticksLeft; }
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
                // Severity 归零 → 原版 ShouldRemove → 下个 tick 清理
                Severity = 0f;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look<int>(ref ticksLeft, "binguinTaijiTicksLeft", 0, false);
        }

        public override string SeverityLabel
        {
            get
            {
                if (ticksLeft <= 0)
                {
                    return null;
                }
                return (ticksLeft / 60f).ToString("0.0") + "s";
            }
        }
    }

    // ==================== 灵能通用 Harmony 补丁方法 ====================
    public static class PsionicsPatches
    {
        // ★ 性能：PreApplyDamage 是全游戏每一次 pawn 伤害的热路径，def 查一次缓存一次
        //   （与 Feature/Appearance 滑冰补丁同一口径：bool 标记，不用 null 当哨兵）。
        private static HediffDef cachedTaijiDef;
        private static bool taijiDefLookedUp;

        // 防止两个太极互相无限反射：只包住「我们主动 TakeDamage 反射」的那一下
        private static bool reflectingTaijiDamage;

        private static HediffDef TaijiDef
        {
            get
            {
                if (!taijiDefLookedUp)
                {
                    taijiDefLookedUp = true;
                    cachedTaijiDef = DefDatabase<HediffDef>.GetNamedSilentFail(BinguinPsycastUtility.TaijiHediff);
                }
                return cachedTaijiDef;
            }
        }

        // ---- 太极：免疫伤害，并把同一次攻击直接反射给攻击者 ----
        public static bool TaijiPreApplyDamage(Pawn __instance, ref DamageInfo dinfo, out bool absorbed)
        {
            absorbed = false;
            try
            {
                if (__instance == null || __instance.health == null || dinfo.Amount <= 0f || dinfo.Def == null)
                {
                    return true;
                }
                HediffDef taijiDef = TaijiDef;
                if (taijiDef == null || !__instance.health.hediffSet.HasHediff(taijiDef))
                {
                    return true;
                }
                // 处于太极状态：完全吸收这次伤害
                absorbed = true;
                // 正在被反射的伤害又打到另一个太极：只吸收，不再反射（防互弹死循环）
                if (reflectingTaijiDamage)
                {
                    return false;
                }
                Thing attacker = ResolveTaijiAttacker(__instance, dinfo);
                if (attacker == null || attacker == __instance || attacker.Destroyed)
                {
                    return false;
                }
                // 直接反射原攻击：同 DamageDef、同数值、同穿甲、同角度、同武器。
                // 不继承原受害者的 HitPart（不同种族身体部件可能对不上）——让原版
                // DamageWorker 按攻击者的身体重新选部位，附带的状态（火/冻伤等）也随之生效。
                DamageInfo reflected = new DamageInfo(dinfo.Def, dinfo.Amount, dinfo.ArmorPenetrationInt,
                    dinfo.Angle, __instance, null, dinfo.Weapon);
                reflectingTaijiDamage = true;
                try
                {
                    attacker.TakeDamage(reflected);
                }
                finally
                {
                    reflectingTaijiDamage = false;
                }
                return false;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极反射补丁异常：" + e.Message, severity: 1, isDebug: false);
                absorbed = false;
                return true;
            }
        }

        // 攻击者：优先直接伤害来源 Thing（Pawn / 炮塔 / 建筑……），
        // 无效（null、已死、已摧毁、不在图上）才退回到最近的敌对 Pawn。
        private static Thing ResolveTaijiAttacker(Pawn victim, DamageInfo dinfo)
        {
            Thing instigator = dinfo.Instigator;
            if (instigator != null && instigator != victim && !instigator.Destroyed
                && (instigator.Spawned || instigator.SpawnedOrAnyParentSpawned))
            {
                Pawn instigatorPawn = instigator as Pawn;
                if (instigatorPawn == null || !instigatorPawn.Dead)
                {
                    return instigator;
                }
            }
            Map map = victim.Map;
            if (map == null)
            {
                return null;
            }
            Pawn best = null;
            float bestDist = float.MaxValue;
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count; i++)
            {
                Pawn p = all[i];
                if (p == null || p == victim || p.Dead || !p.Spawned || !p.HostileTo(victim))
                {
                    continue;
                }
                float dist = p.Position.DistanceToSquared(victim.Position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = p;
                }
            }
            return best;
        }
    }
}
