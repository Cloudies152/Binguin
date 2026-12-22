// ============================================================================
// 太极盾（2026-12-22 用户需求）
//   「不是穿在身上的盾——是开 3 级太极技能的时候，展开的一面太极图案盾。」
//
//   · 施放 Binguin_Psycast_Taiji 时，在施法者位置生成 Binguin_TaijiShieldField；
//     它跟着施法者走，10 秒 Taiji 状态结束后自动消失（靠 CompBinguinTaijiShieldField 的 tick 校验）。
//   · 盾本身是没有耐久（useHitPoints=false）的视觉 + 拦截罩：
//     CompProjectileInterceptor（半径 5；不设 hitPoints、不设 charge*、不设 disarmedByEmpForTicks →
//     无耐久预算、无充能、不会被 EMP 缴械，存在期间一直有效）。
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

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            Comps_PostDraw(); // CompProjectileInterceptor 的拦截罩气泡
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

        private static bool HasTaiji(Pawn p)
        {
            HediffDef def = PsionicsPatches.TaijiDef;
            return def != null && p != null && p.health != null && p.health.hediffSet.HasHediff(def);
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
                GenSpawn.Spawn(field, wearer.Position, wearer.Map);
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
                List<Thing> fields = wearer.Map.listerThings.ThingsOfDef(def);
                for (int i = 0; i < fields.Count; i++)
                {
                    CompBinguinTaijiShieldField c = fields[i].TryGetComp<CompBinguinTaijiShieldField>();
                    if (c != null && c.wearer == wearer)
                    {
                        Thing f = c.parent;
                        if (f != null && !f.Destroyed)
                        {
                            f.Destroy();
                        }
                        return;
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
                // 施法者没了 / 太极状态结束 → 收起盾
                if (wearer == null || wearer.Destroyed || !wearer.Spawned
                    || wearer.Map == null || wearer.health == null || !HasTaiji(wearer))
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
        public static void InterceptPostfix(CompProjectileInterceptor __instance, Projectile projectile, bool __result)
        {
            try
            {
                if (!__result || __instance == null || __instance.parent == null || projectile == null)
                {
                    return;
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
                DamageInfo source = new DamageInfo(projectile.DamageDef, projectile.DamageAmount,
                    projectile.ArmorPenetration, -1f, projectile.Launcher, null, null);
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
