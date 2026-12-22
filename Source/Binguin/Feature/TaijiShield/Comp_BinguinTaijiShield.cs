// ============================================================================
// 太极盾（2026-12-22 用户需求）
//
//   · 跟寒门盾差不多：Belt 层、双层护盾（外层 Binguin_TaijiShieldField
//     拦截罩 + 内层原版 CompShield 个人盾）
//   · 无限耐久：盾体 MaxHitPoints / 内层 EnergyShieldEnergyMax /
//     外层拦截罩 hitPoints 都设成 1,000,000（等效无限，正常游戏打不空）
//   · 穿戴时给穿戴者续上「太极」Hediff（每 30 tick 刷到 600）→
//     所有打到穿戴者的攻击走太极的伤害/眩晕/Hediff 反射；
//     外层拦截罩挡下的弹道由下面的 Harmony postfix 手动触发同一套太极反射。
//   · 脱下后太极 Hediff 不再续命，会在 600 tick 内自然消失。
// ============================================================================

using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Binguin.Helper;
using Binguin.Feature.Psionics;

namespace Binguin.Feature.TaijiShield
{
    // ==================== 太极盾外层护盾场 ====================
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
        private static ThingDef cachedShieldDef;
        private static bool shieldDefLookedUp;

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

        public static ThingDef ShieldDef
        {
            get
            {
                if (!shieldDefLookedUp)
                {
                    shieldDefLookedUp = true;
                    cachedShieldDef = DefDatabase<ThingDef>.GetNamedSilentFail("Binguin_TaijiShield");
                }
                return cachedShieldDef;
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
                GenSpawn.Spawn(field, wearer.Position, wearer.Map);
                MechShield ms = field as MechShield;
                if (ms != null)
                {
                    ms.SetTarget(wearer);
                }
                CompBinguinTaijiShieldField cc = field.TryGetComp<CompBinguinTaijiShieldField>();
                if (cc != null)
                {
                    cc.wearer = wearer;
                }
                BinguinLogUtility.Log("太极盾场已生成，跟随 " + wearer.LabelShort);
                return cc;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极盾场生成异常：" + e.Message, severity: 1, isDebug: false);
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
                BinguinLogUtility.Log("太极盾场销毁异常：" + e.Message, severity: 1, isDebug: false);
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
                if (wearer == null || wearer.Destroyed || !wearer.Spawned
                    || wearer.Map == null || wearer.apparel == null)
                {
                    if (!p.Destroyed)
                    {
                        p.Destroy();
                    }
                    return;
                }
                ThingDef shieldDef = ShieldDef;
                bool stillWearing = false;
                List<Apparel> worn = wearer.apparel.WornApparel;
                for (int i = 0; i < worn.Count; i++)
                {
                    if (worn[i] != null && worn[i].def == shieldDef)
                    {
                        stillWearing = true;
                        break;
                    }
                }
                if (!stillWearing)
                {
                    if (!p.Destroyed)
                    {
                        p.Destroy();
                    }
                    return;
                }
                if (!(p is MechShield) && p.Spawned && p.Map == wearer.Map && p.Position != wearer.Position)
                {
                    IntVec3 dest = wearer.Position;
                    p.DeSpawn();
                    GenSpawn.Spawn(p, dest, wearer.Map);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极盾场跟随异常：" + e.Message, severity: 1, isDebug: false);
            }
        }
    }

    // ==================== 太极盾 Apparel 承载 comp ====================
    public class CompProperties_BinguinTaijiShieldBearer : CompProperties
    {
        public CompProperties_BinguinTaijiShieldBearer()
        {
            compClass = typeof(CompBinguinTaijiShieldBearer);
        }
    }

    public class CompBinguinTaijiShieldBearer : ThingComp
    {
        private int nextRefreshTick = -1;

        private Pawn Wearer
        {
            get
            {
                Apparel a = parent as Apparel;
                return a == null ? null : a.Wearer;
            }
        }

        public override void Notify_Equipped(Pawn pawn)
        {
            base.Notify_Equipped(pawn);
            CompBinguinTaijiShieldField.EnsureFieldFor(pawn);
            RefreshTaiji(pawn);
        }

        public override void Notify_Unequipped(Pawn pawn)
        {
            base.Notify_Unequipped(pawn);
            CompBinguinTaijiShieldField.DeleteFieldFor(pawn);
        }

        public override void Notify_WearerDied()
        {
            base.Notify_WearerDied();
            Pawn wearer = Wearer;
            if (wearer == null && parent != null && parent.ParentHolder is Pawn_ApparelTracker)
            {
                Pawn_ApparelTracker tr = (Pawn_ApparelTracker)parent.ParentHolder;
                if (tr != null)
                {
                    wearer = tr.pawn;
                }
            }
            CompBinguinTaijiShieldField.DeleteFieldFor(wearer);
        }

        public override void CompTick()
        {
            base.CompTick();
            try
            {
                if (GenTicks.TicksGame < nextRefreshTick)
                {
                    return;
                }
                nextRefreshTick = GenTicks.TicksGame + 30;
                Pawn w = Wearer;
                if (w == null || w.Dead || w.Destroyed || !w.Spawned || w.health == null)
                {
                    return;
                }
                // 残血/丢失后重建外层盾场
                CompBinguinTaijiShieldField.EnsureFieldFor(w);
                // 续上太极（每 30 tick 刷一次；Hediff 原本 600 tick）
                RefreshTaiji(w);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("太极盾刷新异常：" + e.Message, severity: 1, isDebug: false);
            }
        }

        private static void RefreshTaiji(Pawn w)
        {
            if (w == null || w.health == null)
            {
                return;
            }
            HediffDef def = PsionicsPatches.TaijiDef;
            if (def == null)
            {
                return;
            }
            Hediff_BinguinTaiji h = w.health.hediffSet.GetFirstHediffOfDef(def) as Hediff_BinguinTaiji;
            if (h == null)
            {
                if (w.health.hediffSet.HasHediff(def))
                {
                    return; // 已有同名 Hediff 但不是我们类：不重复添加
                }
                h = (Hediff_BinguinTaiji)HediffMaker.MakeHediff(def, w, null);
                h.SetTicksLeft(600);
                w.health.AddHediff(h);
            }
            else
            {
                h.SetTicksLeft(600);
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
                    return; // 不是太极盾的拦截罩（例如寒门盾的）→ 不处理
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
