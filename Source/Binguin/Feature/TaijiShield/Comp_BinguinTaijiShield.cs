// ============================================================================
// 太极盾（2026-12-22 用户需求）
//   「不是穿在身上的盾——是开 3 级太极技能的时候，展开的一面太极图案盾。」
//
//   · 施放 Binguin_Psycast_Taiji 时，在施法者位置生成 Binguin_TaijiShieldField；
//     它跟着施法者走，10 秒 Taiji 状态结束后自动消失（靠 CompBinguinTaijiShieldField 的 tick 校验）。
//   · 盾本身是没有耐久（useHitPoints=false）的视觉 + 拦截罩：
//     CompProjectileInterceptor（半径 5；不设 hitPoints、不设 charge*、不设 disarmedByEmpForTicks →
//     无耐久预算、无充能、不会被 EMP 缴械，存在期间一直有效）。
//     拦截罩敌我过滤由 InterceptFilterPrefix 实现（友军弹直接穿盾）：
//     原版 CheckIntercept 只在 parent.Faction != null 时过滤，而 1.7 的 Thing.SetFaction
//     拒绝给非 Pawn/Building 实体设派系（CanHaveFaction 只放行这两类）——原版
//     MechShield 因此连友军弹一起拦。太极盾不能这样：盾半径 5 覆盖半个战场，
//     误拦队友射击还会被反射打回自己人，所以非敌意弹在 prefix 里就放行。
//   · 所有打进太极状态的伤害仍走 Taiji 的反射（Pawn.PreApplyDamage）。
//     外层拦截罩在弹道到位前就挡下子弹、不会走 PreApplyDamage → 由 TaijiShieldPatches
//     的 postfix 拿 Projectile 伤害信息调同一个 TaijiPreApplyDamage 入口，反射给射手。
// ============================================================================

using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Binguin.Helper;
using Binguin.Feature.Psionics;

namespace Binguin.Feature.TaijiShield
{
    // ==================== 展开的太极盾（视觉实体，跟随施法者） ====================
    // 结构对照原版 Verse.MechShield（反编译确认 1.7），差别只在【要画本体贴图】：
    //   MechShield.DrawAt 整体覆盖且不调 base——它是隐形实体，只画拦截罩泡泡；
    //   太极盾要显示太极图案，所以直接沿用 ThingWithComps.DrawAt——
    //   ★ 1.7 的 ThingWithComps.DrawAt 内部已经依次调用
    //     base.DrawAt（本体贴图）→ Comps_DrawAt → Comps_PostDraw（拦截罩泡泡），
    //   这里再手写一次 Comps_PostDraw 会把泡泡/扇形画两遍（半透明叠加变亮），故不覆盖。
    public class BinguinTaijiShieldVisual : ThingWithComps
    {
        private Thing target;

        public override Vector3 DrawPos
        {
            get { return target == null ? base.DrawPos : target.DrawPos; }
        }

        public void SetTarget(Thing t)
        {
            target = t;
        }

        protected override void Tick()
        {
            base.Tick();
            if (target != null)
            {
                Position = target.Position;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look<Thing>(ref target, "target", false);
        }
    }

    // ==================== 太极盾的定位/生命周期 comp ====================
    public class CompProperties_BinguinTaijiShieldField : CompProperties
    {
        public CompProperties_BinguinTaijiShieldField()
        {
            compClass = typeof(CompBinguinTaijiShieldField);
        }
    }

    public class CompBinguinTaijiShieldField : ThingComp
    {
        public Pawn wearer;
        private int nextProcessTick = -1;

        private static ThingDef cachedFieldDef;
        private static bool fieldDefLookedUp;

        public static ThingDef FieldDef
        {
            get
            {
                if (!fieldDefLookedUp)
                {
                    fieldDefLookedUp = true;
                    cachedFieldDef = DefDatabase<ThingDef>.GetNamedSilentFail("Binguin_TaijiShieldField");
                }
                return cachedFieldDef;
            }
        }

        public static CompBinguinTaijiShieldField FindFieldFor(Pawn wearer)
        {
            if (wearer == null || !wearer.Spawned || wearer.Map == null)
            {
                return null;
            }
            ThingDef def = FieldDef;
            if (def == null)
            {
                return null;
            }
            List<Thing> fields = wearer.Map.listerThings.ThingsOfDef(def);
            for (int i = 0; i < fields.Count; i++)
            {
                CompBinguinTaijiShieldField c = fields[i].TryGetComp<CompBinguinTaijiShieldField>();
                if (c != null && c.wearer == wearer)
                {
                    return c;
                }
            }
            return null;
        }

        public static CompBinguinTaijiShieldField EnsureFieldFor(Pawn wearer)
        {
            try
            {
                if (wearer == null || wearer.Destroyed || !wearer.Spawned || wearer.Map == null)
                {
                    return null;
                }
                CompBinguinTaijiShieldField existing = FindFieldFor(wearer);
                if (existing != null)
                {
                    return existing;
                }
                ThingDef def = FieldDef;
                if (def == null)
                {
                    return null;
                }
                Thing field = ThingMaker.MakeThing(def);

                // ★ 先绑定、再落图：GenSpawn 之后 comp 可能在同一 tick 被扫到，
                //   wearer 还没赋值会被当成「无主盾」立即销毁；中途抛异常也会留下
                //   一个永远不会自毁的孤儿实体。
                //   （实体不设派系：1.7 Thing.SetFaction 只允许 Pawn/Building 类别，
                //   拦截罩的友军放行改由 InterceptFilterPrefix 实现。）
                BinguinTaijiShieldVisual visual = field as BinguinTaijiShieldVisual;
                if (visual != null)
                {
                    visual.SetTarget(wearer);
                }
                CompBinguinTaijiShieldField cc = field.TryGetComp<CompBinguinTaijiShieldField>();
                if (cc != null)
                {
                    cc.wearer = wearer;
                }
                GenSpawn.Spawn(field, wearer.Position, wearer.Map);
                return cc;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极盾展开异常：" + e.Message, severity: 1, isDebug: false);
                return null;
            }
        }

        public static void DeleteFieldFor(Pawn wearer)
        {
            try
            {
                if (wearer == null || wearer.Map == null)
                {
                    return;
                }
                ThingDef def = FieldDef;
                if (def == null)
                {
                    return;
                }
                // 倒序销毁全部匹配项（不只第一个）：理论上同一个人可能因异常/旧档残留
                // 多面盾；ThingsOfDef 返回的是列表器内部列表，Destroy 会当场修改它，
                // 所以必须倒序。
                List<Thing> fields = wearer.Map.listerThings.ThingsOfDef(def);
                for (int i = fields.Count - 1; i >= 0; i--)
                {
                    CompBinguinTaijiShieldField c = fields[i].TryGetComp<CompBinguinTaijiShieldField>();
                    if (c != null && c.wearer == wearer)
                    {
                        Thing f = c.parent;
                        if (f != null && !f.Destroyed)
                        {
                            f.Destroy();
                        }
                    }
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极盾收起异常：" + e.Message, severity: 1, isDebug: false);
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_References.Look<Pawn>(ref wearer, "wearer", false);
        }

        public override void CompTick()
        {
            base.CompTick();
            try
            {
                Thing p = parent;
                if (p == null || p.Destroyed)
                {
                    return;
                }
                if (GenTicks.TicksGame < nextProcessTick)
                {
                    return;
                }
                nextProcessTick = GenTicks.TicksGame + 15;
                // 施法者没了 / 太极状态结束 → 收起盾（HasTaiji 与四条反射补丁共用同一实现）
                if (wearer == null || wearer.Destroyed || !wearer.Spawned
                    || wearer.Map == null || wearer.health == null || !PsionicsPatches.HasTaiji(wearer))
                {
                    if (!p.Destroyed)
                    {
                        p.Destroy();
                    }
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极盾存活校验异常：" + e.Message, severity: 1, isDebug: false);
            }
        }
    }

    // ==================== 外层护盾拦截 → 太极反射 ====================
    // 外层 CompProjectileInterceptor 在弹道到位前就把子弹挡下（不走 Pawn.PreApplyDamage），
    // 所以这里 postfix：确认确实是太极盾的拦截罩挡下后，拿 Projectile 的伤害信息
    // (DamageDef / DamageAmount / ArmorPenetration / Launcher) 调 Pawn.PreApplyDamage 前缀用的
    // 同一个 TaijiPreApplyDamage 入口，把同一份伤害反射给射手（或最近敌人）。
    public static class TaijiShieldPatches
    {
        // ---- 友军放行 ----
        // CheckIntercept 的 prefix：弹的射手对施法者不构成敌意 → 直接判「未拦截」放行
        // （原版只在 parent.Faction != null 时做这个过滤，而太极盾实体拿不到派系，
        //  见文件头说明）。放行后弹照常飞向它自己的目标；真打中人仍走
        // Pawn.PreApplyDamage 的太极反射。对机械盾等其他拦截器一律不干预。
        public static bool InterceptFilterPrefix(CompProjectileInterceptor __instance,
            Projectile projectile, ref bool __result)
        {
            try
            {
                if (__instance == null || __instance.parent == null || projectile == null)
                {
                    return true;
                }
                // ★ 性能：CheckIntercept 对地图上每个拦截罩、每发炮弹飞行期间反复调用
                //   （见 Projectile.TickInterval → ThingsInGroup(ProjectileInterceptor)）。
                //   先做一次类型判断，非太极盾（机械盾/其它 mod 护盾）直接放行，
                //   不再为它们做 TryGetComp 组件扫描。
                if (!(__instance.parent is BinguinTaijiShieldVisual))
                {
                    return true; // 不是太极盾的拦截罩
                }
                CompBinguinTaijiShieldField field = __instance.parent.TryGetComp<CompBinguinTaijiShieldField>();
                if (field == null)
                {
                    return true; // 不是太极盾的拦截罩
                }
                Pawn wearer = field.wearer;
                if (wearer == null || wearer.Dead || wearer.Destroyed || !wearer.Spawned)
                {
                    return true; // 施法者已失效，盾反正马上自毁，不介入
                }
                Thing launcher = projectile.Launcher;
                if (launcher != null && !wearer.HostileTo(launcher))
                {
                    __result = false;
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极盾拦截过滤异常：" + e.Message, severity: 1, isDebug: false);
                return true; // 出错时不拦原版逻辑
            }
        }

        public static void InterceptPostfix(CompProjectileInterceptor __instance, Projectile projectile, bool __result)
        {
            try
            {
                if (!__result || __instance == null || __instance.parent == null || projectile == null)
                {
                    return;
                }
                // DamageDef 为 null 时 new DamageInfo 会直接抛异常（如某些无伤害弹），
                // 伤害 ≤0 也没有反射的意义 —— 挡下即可，不进入反射流程。
                if (projectile.DamageDef == null || projectile.DamageAmount <= 0f)
                {
                    return;
                }
                // ★ 性能：先类型判断再取 comp，其它拦截罩没有命中后立刻返回。
                if (!(__instance.parent is BinguinTaijiShieldVisual))
                {
                    return; // 不是太极盾的拦截罩
                }
                CompBinguinTaijiShieldField field = __instance.parent.TryGetComp<CompBinguinTaijiShieldField>();
                if (field == null)
                {
                    return; // 不是太极盾的拦截罩
                }
                Pawn wearer = field.wearer;
                if (wearer == null || wearer.Dead || wearer.Destroyed || !wearer.Spawned
                    || wearer.health == null || wearer.Map != projectile.Map)
                {
                    return;
                }
                // 方向角取「施法者 → 射手」，让反射那一发有正确的命中方向
                // （-1f 会被 DamageInfo 构造器当哨兵重掷随机角）。
                float angle = -1f;
                if (projectile.Launcher != null)
                {
                    angle = wearer.TrueCenter().AngleToFlat(projectile.Launcher.TrueCenter());
                }
                DamageInfo source = new DamageInfo(projectile.DamageDef, projectile.DamageAmount,
                    projectile.ArmorPenetration, angle, projectile.Launcher, null, null);
                bool absorbed;
                PsionicsPatches.TaijiPreApplyDamage(wearer, ref source, out absorbed);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极盾拦截反伤异常：" + e.Message, severity: 1, isDebug: false);
            }
        }
    }
}
