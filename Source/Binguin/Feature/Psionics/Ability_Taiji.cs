// ============================================================================
// 3 级灵能「太极」
//
//   进入太极状态（持续 10 秒 = 600 tick）：
//     · 免疫受到的伤害（Pawn.PreApplyDamage 前缀 → absorbed=true，跳过原版伤害结算）
//     · 把将要受到的伤害等量「返还」给攻击者（以 hediff 形式挂在攻击者身上，
//       每 tick 结算 1 点，直到还完）
//     · 没有指向的攻击者（Instigator 不是 pawn）时，找施法者最近的敌人；
//       场上没有敌人 → 不返还
//
//   ★ 避免 A/B 两个太极互弹死循环：太极返还的伤害类型是 Binguin_TaijiReturnDamage，
//     该伤害仍然被太极吸收，但不再触发返还。
//   ★ 返还伤害用独立 Hediff Binguin_Hediff_TaijiBacklash（Severity = 待结算伤害）。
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

    // ==================== 返还伤害 Hediff：挂在攻击者身上 ====================
    public class Hediff_BinguinTaijiBacklash : HediffWithComps
    {
        // 每 tick 最多返还 1 点，直到还完（Severity 就是剩余待结算伤害）
        public const float DamagePerTick = 1f;

        public override void Tick()
        {
            base.Tick();
            float remaining = Severity;
            if (remaining <= 0f || pawn == null || pawn.Dead)
            {
                return;
            }
            float dose = remaining < DamagePerTick ? remaining : DamagePerTick;
            Severity = remaining - dose;
            DamageDef dmgDef = DefDatabase<DamageDef>.GetNamedSilentFail(BinguinPsycastUtility.TaijiReturnDamage);
            if (dmgDef == null)
            {
                Severity = 0f;
                return;
            }
            try
            {
                pawn.TakeDamage(new DamageInfo(dmgDef, dose, 0f, -1f, null, null, null));
            }
            catch (Exception e)
            {
                Severity = 0f;
                BinguinLogUtility.Log("太极返还伤害异常：" + e.Message, severity: 1, isDebug: false);
            }
        }

        public override string SeverityLabel
        {
            get { return Severity.ToString("0"); }
        }
    }

    // ==================== 灵能通用 Harmony 补丁方法 ====================
    public static class PsionicsPatches
    {
        // ★ 性能：PreApplyDamage 是全游戏每一次 pawn 伤害的热路径，def 查一次缓存一次
        //   （与 Feature/Appearance 滑冰补丁同一口径：bool 标记，不用 null 当哨兵）。
        private static HediffDef cachedTaijiDef;
        private static bool taijiDefLookedUp;
        private static DamageDef cachedTaijiReturnDamage;
        private static bool taijiReturnLookedUp;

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

        private static DamageDef TaijiReturnDamageDef
        {
            get
            {
                if (!taijiReturnLookedUp)
                {
                    taijiReturnLookedUp = true;
                    cachedTaijiReturnDamage = DefDatabase<DamageDef>.GetNamedSilentFail(BinguinPsycastUtility.TaijiReturnDamage);
                }
                return cachedTaijiReturnDamage;
            }
        }

        // ---- 太极：免疫伤害并把伤害返还 ----
        public static bool TaijiPreApplyDamage(Pawn __instance, ref DamageInfo dinfo, out bool absorbed)
        {
            absorbed = false;
            try
            {
                if (__instance == null || __instance.health == null || dinfo.Amount <= 0f)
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
                DamageDef def = dinfo.Def;
                if (def != null && def == TaijiReturnDamageDef)
                {
                    // 返还伤害本身不再被返还，防止两个太极之间无限弹
                    return false;
                }
                float amount = dinfo.Amount;
                Pawn attacker = ResolveTaijiAttacker(__instance, dinfo);
                if (attacker != null)
                {
                    AddTaijiBacklash(attacker, amount);
                }
                return false;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极免疫补丁异常：" + e.Message, severity: 1, isDebug: false);
                absorbed = false;
                return true;
            }
        }

        private static Pawn ResolveTaijiAttacker(Pawn victim, DamageInfo dinfo)
        {
            Pawn instigator = dinfo.Instigator as Pawn;
            if (instigator != null && instigator != victim && instigator.Spawned && !instigator.Dead)
            {
                return instigator;
            }
            // 没有指向的攻击者 → 最近的敌人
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

        private static void AddTaijiBacklash(Pawn attacker, float amount)
        {
            if (attacker == null || attacker.health == null || amount <= 0f)
            {
                return;
            }
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(BinguinPsycastUtility.TaijiBacklashHediff);
            if (def == null)
            {
                return;
            }
            Hediff existing = attacker.health.hediffSet.GetFirstHediffOfDef(def);
            if (existing == null)
            {
                existing = HediffMaker.MakeHediff(def, attacker, null);
                existing.Severity = amount;
                attacker.health.AddHediff(existing);
            }
            else
            {
                existing.Severity = existing.Severity + amount;
            }
        }
    }
}
