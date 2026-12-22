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
//   ★ 2026-12-22 追加：控制技能的状态反射（正负一视同仁）：
//     · 眩晕 StunHandler.StunFor：按原版先晕自己，再把同 tick 数眩晕挂回施法者。
//     · CompAbilityEffect_GiveHediff：太极免疫这一次 ApplyInner，并把同一次调用
//       重定向给施法者（不再「双方都中」）。
//       施法者一律取 comp.parent.pawn —— ApplyInner 的第二个参数只是
//       HediffComp_Link.other，在 applyToSelf 类技能里它是被打的目标而非施法者，
//       拿它当反射对象会把太极者自己的自增益甩给无辜目标（本轮修正的真 bug）。
//     眩晕反射用 reflectingTaijiControl、Hediff 用 reflectingTaijiHediff 防互转。
//   ★ 2026-12-22 再追加（后又按用户要求收窄）：只有厚岩顶塌方那种 Kill
//     （dinfo.Value.Category == DamageInfo.SourceCategory.Collapse）才不再直接死亡，
//     而是把同一个 Kill(dinfo, exactCulprit) 原样反射给攻击者/最近敌人；
//     普通 Kill（其他来源/无 dinfo）照常生效，不再做全量反 Kill。
//     反射后自己挂原版灵能过载对应的 PsychicShock（Consciousness 0.1 → Downed，7500 tick）。
//     用 reflectingTaijiKill 标记防两个太极互杀；用 reflectingTaijiDamage 防伤害反射互弹。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

using Binguin.Helper;
using Binguin.Util;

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
                if (caster == null || caster.Map == null || caster.health == null)
                {
                    return;
                }
                // 太极 HediffDef 与反射补丁共用同一份懒加载缓存（见 PsionicsPatches.TaijiDef）
                HediffDef def = PsionicsPatches.TaijiDef;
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
                // 2026-12-22 用户：不是穿在身上的太极盾——开太极技能时展开，太极结束后自动收起
                Binguin.Feature.TaijiShield.CompBinguinTaijiShieldField.EnsureFieldFor(caster);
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
        // ★ 性能：PreApplyDamage 是全游戏每一次 pawn 伤害的热路径，def 只查一次并缓存
        //   （Binguin.Util.DefLookup，retryIfMissing=false = 原来「查不到也不重试」的口径）。
        private static readonly DefLookup<HediffDef> taijiDefLookup =
            new DefLookup<HediffDef>(BinguinPsycastUtility.TaijiHediff, false);

        // 防止两个太极互相无限反射：只包住「我们主动 TakeDamage 反射」的那一下
        private static bool reflectingTaijiDamage;
        // 防止两个太极互相 Kill 反射：只包住「我们主动 Kill 反射」的那一下
        private static bool reflectingTaijiKill;
        // 发起本次 Kill 反射的太极 Pawn：标记期间它自己再被 Kill 也只吸收，不被反射余波顺手杀掉
        private static Pawn killReflectOrigin;

        internal static HediffDef TaijiDef
        {
            get { return taijiDefLookup.Value; }
        }

        // 该 Pawn 当前是否处于太极状态（伤害 / 眩晕 / Hediff / Kill 四条反射、
        // 以及太极盾的生命周期校验共用）
        internal static bool HasTaiji(Pawn pawn)
        {
            HediffDef def = TaijiDef;
            return def != null && pawn != null && pawn.health != null && pawn.health.hediffSet.HasHediff(def);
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
                if (!HasTaiji(__instance))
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

        // ==================== 控制技能负面状态反射（2026-12-22） ====================
        // 眩晕反射：StunFor 执行完后，如果被打的是太极，就把同样 tick 数的眩晕也施加给施法者。
        // 用静态标记防止两个太极互相无限眩晕。
        private static bool reflectingTaijiControl;

        public static void TaijiStunForPostfix(StunHandler __instance, int ticks, Thing instigator,
            bool addBattleLog = true, bool showMote = true, bool disableRotation = false)
        {
            try
            {
                if (__instance == null || ticks <= 0 || instigator == null || reflectingTaijiControl)
                {
                    return;
                }
                Pawn victim = __instance.parent as Pawn;
                Pawn caster = instigator as Pawn;
                if (victim == null || caster == null || caster == victim || caster.Dead || !caster.Spawned)
                {
                    return;
                }
                // 原版自己也按 stances?.stunner 判空（机械体等可能没有），直接解引用会抛异常
                if (caster.stances == null || caster.stances.stunner == null)
                {
                    return;
                }
                if (!HasTaiji(victim))
                {
                    return;
                }
                reflectingTaijiControl = true;
                try
                {
                    caster.stances.stunner.StunFor(ticks, victim, false, false, disableRotation);
                }
                finally
                {
                    reflectingTaijiControl = false;
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极反射眩晕异常：" + DescribeException(e), severity: 1, isDebug: false);
            }
        }

        // ==================== Hediff 免疫 + 反射（2026-12-22） ====================
        // 只处理 CompAbilityEffect_GiveHediff（原版 Stun/Burden/BlindingPulse/VertigoPulse/Focus 等，
        // 含子类 CompAbilityEffect_GiveHediffPsychic）：目标带太极 → 拦下这一次 ApplyInner，
        // 改为对施法者执行同一次 ApplyInner。正负一视同仁；持续时间、精神抵抗、replaceExisting、
        // onlyBrain、HediffComp_Disappears 全部沿用原版逻辑，不用自己照抄字段。
        //
        // ★ 「施法者」只能取 comp.parent.pawn，不能用 ApplyInner 的第二个参数 other。
        //   1.7 原版 CompAbilityEffect_GiveHediff.Apply 有两条调用（反编译确认）：
        //     · applyToTarget                 → ApplyInner(target.Pawn, parent.pawn)
        //     · applyToSelf / onlyApplyToSelf → ApplyInner(parent.pawn, target.Pawn)
        //   也就是第二条里 other 是「被打的人」而不是施法者；other 在 ApplyInner 内部也只用来
        //   填 HediffComp_Link.other。若按 other 反射，太极者自己的自增益会被取消并甩给无辜目标。
        //
        // ★ 为什么用反射：ApplyInner 是 protected，本模组既不是它的派生类、也无法从外部拿到
        //   vanilla 实例的受保护成员（C# protected 访问规则）；调公共的 Apply 又会重复 base.Apply
        //   的音效/播报/好感度，并且会按 applyToTarget/applyToSelf 重新分叉。所以反射调原方法是
        //   唯一「行为完全等同原版、只是换个承受者」的写法。找不到方法时只放行、不拦原版。
        private static bool reflectingTaijiHediff;
        private static MethodInfo applyInnerMethod;
        private static bool applyInnerLookedUp;

        // 查一次缓存一次（同 TaijiDef 的口径）；签名变了就报一次警告并永久放弃该功能
        private static MethodInfo ApplyInnerMethod
        {
            get
            {
                if (!applyInnerLookedUp)
                {
                    applyInnerLookedUp = true;
                    applyInnerMethod = AccessTools.Method(typeof(CompAbilityEffect_GiveHediff), "ApplyInner",
                        new Type[] { typeof(Pawn), typeof(Pawn) });
                    if (applyInnerMethod == null)
                    {
                        BinguinLogUtility.Log("未找到 CompAbilityEffect_GiveHediff.ApplyInner(Pawn, Pawn)，"
                            + "太极 Hediff 反射不可用（原版方法签名已变）", severity: 1, isDebug: false);
                    }
                }
                return applyInnerMethod;
            }
        }

        public static bool TaijiGiveHediffPrefix(CompAbilityEffect_GiveHediff __instance, Pawn target)
        {
            try
            {
                if (__instance == null || __instance.Props == null || __instance.Props.hediffDef == null || target == null)
                {
                    return true;
                }
                // 正在把反射的 Hediff 落回施法者：让它正常生效，防止两个太极互转
                if (reflectingTaijiHediff || !HasTaiji(target))
                {
                    return true;
                }
                Pawn caster = __instance.parent == null ? null : __instance.parent.pawn;
                if (caster == null || caster == target)
                {
                    // 拿不到施法者，或这本来就是「太极者给自己上状态」→ 完全按原版走
                    return true;
                }
                if (caster.health == null || caster.Dead || !caster.Spawned)
                {
                    return true; // 施法者接不住 → 不重定向，也不拦原效果
                }
                MethodInfo applyInner = ApplyInnerMethod;
                if (applyInner == null)
                {
                    return true;
                }
                // 反射已开始：即使这一趟内部出错也不再让原版对太极目标生效（否则会变成「既中招又反射」）
                reflectingTaijiHediff = true;
                try
                {
                    applyInner.Invoke(__instance, new object[] { caster, target });
                }
                catch (Exception e)
                {
                    BinguinLogUtility.Log("太极把 Hediff 反射给施法者失败：" + DescribeException(e),
                        severity: 1, isDebug: false);
                }
                finally
                {
                    reflectingTaijiHediff = false;
                }
                return false; // 太极目标对本次 Hediff 免疫
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极反射 Hediff 异常：" + DescribeException(e), severity: 1, isDebug: false);
                return true; // 前置检查出错时不阻断原效果
            }
        }

        // 反射调用会把原版异常包在 TargetInvocationException.InnerException 里，日志要打真正的原因
        private static string DescribeException(Exception e)
        {
            if (e == null)
            {
                return "null";
            }
            Exception inner = e.InnerException;
            if (inner == null)
            {
                return e.GetType().Name + ": " + e.Message;
            }
            return inner.GetType().Name + ": " + inner.Message;
        }

        // ==================== 厚岩顶塌方 Kill → 原样反射 Kill + 自己晕倒（2026-12-22；之后收窄） ====================
        // Pawn.Kill 的 prefix：只处理厚岩顶塌方那一类 Kill（DamageInfo.SourceCategory.Collapse）。
        // 带太极的 Pawn 被这种 Kill 时，不进入原版死亡流程，而是对攻击者/最近敌人调用
        // 同一份 Kill(dinfo, exactCulprit)（真正 Kill 反射，保留 mod 特定处理）。
        // 然后给自己挂原版 PsychicShock（7500 tick 后自行恢复）。返回 false 阻止原版 Kill。
        // 其他普通 Kill 一律 return true，照常死亡——2026-12-22 用户要求删掉全量反 Kill。
        public static bool TaijiKillPrefix(Pawn __instance, DamageInfo? dinfo, Hediff exactCulprit = null)
        {
            try
            {
                if (__instance == null || __instance.health == null || __instance.Dead)
                {
                    return true;
                }
                if (!HasTaiji(__instance))
                {
                    return true;
                }
                // 只认厚岩顶塌方：原版 RoofCollapserImmediate 的 Kill 带 SourceCategory.Collapse
                if (!dinfo.HasValue || dinfo.Value.Category != DamageInfo.SourceCategory.Collapse)
                {
                    return true;
                }
                // Kill 反射进行中（reflectingTaijiKill）分两种情况：
                //   · 来杀的是「发起这次反射的太极」自己（对方死亡流程里的连带伤害，如爆炸/处决链）
                //     → 仍然吸收 + 心灵冲击。旧实现此时直接放行，等于太极者会被自己反射出去的那一下杀掉。
                //   · 来杀的是别人（多半是对方太极吃到了我们反射过去的 Kill）
                //     → 不再反射，让对方正常死，防无限互杀。
                if (reflectingTaijiKill)
                {
                    if (__instance != killReflectOrigin)
                    {
                        return true;
                    }
                    ApplyTaijiShock(__instance);
                    BinguinLogUtility.Log("太极 Kill 反射途中再次被杀：只吸收不反射（" + __instance.LabelShort + "）");
                    return false;
                }
                DamageInfo src = dinfo.HasValue ? dinfo.Value : default(DamageInfo);
                Thing attacker = ResolveTaijiAttacker(__instance, src);
                if (attacker != null && attacker != __instance && !attacker.Destroyed)
                {
                    bool prev = reflectingTaijiKill;
                    Pawn prevOrigin = killReflectOrigin;
                    reflectingTaijiKill = true;
                    killReflectOrigin = __instance;
                    try
                    {
                        // 真正反射 Kill 调用本身（不是 TakeDamage）：dinfo 可能为 null，
                        // 原样传给 Thing.Kill(DamageInfo?, Hediff)，exactCulprit 也一并传。
                        attacker.Kill(dinfo, exactCulprit);
                    }
                    catch (Exception e)
                    {
                        // 反射目标那边炸了不该让本方的免死/晕倒流程一起中断
                        BinguinLogUtility.Log("太极 Kill 反射给攻击者时异常：" + DescribeException(e),
                            severity: 2, isDebug: false);
                    }
                    finally
                    {
                        reflectingTaijiKill = prev;
                        killReflectOrigin = prevOrigin;
                    }
                }
                ApplyTaijiShock(__instance);
                BinguinLogUtility.Log("太极 Kill 反射：" + __instance.LabelShort + " 触发心灵冲击");
                return false;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极 Kill 反射异常：" + DescribeException(e), severity: 2, isDebug: false);
                return true;
            }
        }

        // 2026-12-22 用户指定：晕倒直接用原版灵能过载（PsychicShock），不再自己写 HediffDef。
        // 原版 PsychicShock 的 Consciousness setMax 0.1 → Downed，7500 tick 后自行消失。
        private static void ApplyTaijiShock(Pawn p)
        {
            Hediff existing = p.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.PsychicShock);
            if (existing != null)
            {
                HediffComp_Disappears d = existing.TryGetComp<HediffComp_Disappears>();
                if (d != null)
                {
                    d.ticksToDisappear = 7500;
                }
                return;
            }
            Hediff shock = HediffMaker.MakeHediff(HediffDefOf.PsychicShock, p, null);
            p.health.AddHediff(shock);
        }
    }
}
