// ============================================================================
// 白昼之夜（铳枪）—— 霰雪无垠终极近战武器 + 「白夜炮击」技能
// （AI 辅助生成，2026-12-22 用户需求）
//
// 用户规格：
//   · 名字：白昼之夜，武器类型：铳枪，近战武器（不是远程武器，不加 verbs）
//   · 归属研究：Binguin_ResearchEndlessSnow（霰雪无垠）
//   · 数值自定；带一个「炮击」技能
//
// 结构：
//   · CompBinguinBlackDayLance : CompEquippable —— 装备时把 AbilityDef 授给小人，
//     卸下时收回。写法同 VoidSword（武器没有 verbs ⇒ 只能是近战武器，
//     炮击用 Ability 系统做额外命令按钮）。
//   · CompAbilityEffect_BinguinBlackDayBombardment : 白夜炮击效果 ——
//     以目标格为中心引爆 1 发主爆弹 + 上下左右 4 发卫星爆弹。
//     伤害用自定义钝击 DamageDef（worker = DamageWorker_BinguinBluntUltra），
//     每次命中按面板伤害 ×2 累积冰爆。
//   · 爆炸不会伤到施法者自己（ignoredThings 里排除 caster）；其余单位无差别。
//   · 数值由 XML 的 CompProperties_BinguinBlackDayBombardment 传入，方便调。
// ============================================================================

using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Binguin.Helper;

namespace Binguin.Feature.IceCombat
{
    // ==================== 武器上的 Comp（授予/收回炮击技能） ====================
    public class CompProperties_BinguinBlackDayLance : CompProperties
    {
        public CompProperties_BinguinBlackDayLance()
        {
            compClass = typeof(CompBinguinBlackDayLance);
        }
    }

    public class CompBinguinBlackDayLance : CompEquippable
    {
        public Pawn Wearer
        {
            get
            {
                if (parent == null)
                {
                    return null;
                }
                Pawn_EquipmentTracker equipment = parent.ParentHolder as Pawn_EquipmentTracker;
                return equipment != null ? equipment.pawn : null;
            }
        }

        public override void Notify_Equipped(Pawn pawn)
        {
            base.Notify_Equipped(pawn);
            SyncAbility(pawn);
        }

        public override void Notify_Unequipped(Pawn pawn)
        {
            base.Notify_Unequipped(pawn);
            AbilityDef def = BinguinBlackDayUtility.BombardmentAbilityDef;
            if (pawn != null && pawn.abilities != null && def != null)
            {
                pawn.abilities.RemoveAbility(def);
            }
        }

        public override IEnumerable<Gizmo> CompGetEquippedGizmosExtra()
        {
            foreach (Gizmo g in base.CompGetEquippedGizmosExtra())
            {
                yield return g;
            }
            // 每次收集装备 gizmo 时校正一次技能是否存在（读档/异常后自动补回）
            SyncAbility(Wearer);
        }

        public void SyncAbility(Pawn pawn)
        {
            if (pawn == null || pawn.abilities == null)
            {
                return;
            }
            AbilityDef def = BinguinBlackDayUtility.BombardmentAbilityDef;
            if (def == null)
            {
                return;
            }
            if (pawn.abilities.GetAbility(def) == null)
            {
                pawn.abilities.GainAbility(def);
            }
        }
    }

    public static class BinguinBlackDayUtility
    {
        private static bool looked;
        private static AbilityDef bombardmentAbility;

        public static AbilityDef BombardmentAbilityDef
        {
            get
            {
                if (!looked)
                {
                    looked = true;
                    bombardmentAbility = DefDatabase<AbilityDef>.GetNamedSilentFail("Binguin_AbilityBlackDayBombardment");
                }
                return bombardmentAbility;
            }
        }
    }

    // ==================== 技能「白夜炮击」 ====================
    public class CompProperties_BinguinBlackDayBombardment : CompProperties_AbilityEffect
    {
        public string damageDefName = "Binguin_BlackDayBluntDamage";
        public string explosionSoundName = "Explosion_Rocket";
        public int centerDamage = 32;
        public float centerRadius = 3.2f;
        public float centerArmorPenetration = 0.65f;
        public int satelliteDamage = 20;
        public float satelliteRadius = 2.3f;
        public float satelliteArmorPenetration = 0.45f;
        public float satelliteOffset = 2.4f;

        public CompProperties_BinguinBlackDayBombardment()
        {
            compClass = typeof(CompAbilityEffect_BinguinBlackDayBombardment);
        }
    }

    public class CompAbilityEffect_BinguinBlackDayBombardment : CompAbilityEffect
    {
        private CompProperties_BinguinBlackDayBombardment Cfg
        {
            get
            {
                CompProperties_BinguinBlackDayBombardment p = Props as CompProperties_BinguinBlackDayBombardment;
                if (p == null)
                {
                    p = new CompProperties_BinguinBlackDayBombardment();
                }
                return p;
            }
        }

        // 基类 Valid/CanApplyOn 对特定 target 类型会做硬转换；与 VoidStrike 同样返回 true。
        public override bool Valid(LocalTargetInfo target, bool throwMessages)
        {
            return true;
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
        {
            return true;
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            try
            {
                Pawn caster = parent.pawn;
                if (caster == null || caster.Map == null || !target.IsValid)
                {
                    return;
                }
                // 只有还装备着白昼之夜才能放（防止技能残留/其他途径误触发）
                if (caster.equipment == null || caster.equipment.Primary == null
                    || caster.equipment.Primary.TryGetComp<CompBinguinBlackDayLance>() == null)
                {
                    return;
                }
                Map map = caster.Map;
                IntVec3 center = target.Cell;
                if (!center.InBounds(map))
                {
                    return;
                }
                CompProperties_BinguinBlackDayBombardment cfg = Cfg;
                DamageDef damageDef = DefDatabase<DamageDef>.GetNamedSilentFail(cfg.damageDefName);
                if (damageDef == null)
                {
                    damageDef = DamageDefOf.Blunt;
                }
                SoundDef sound = string.IsNullOrEmpty(cfg.explosionSoundName)
                    ? null : DefDatabase<SoundDef>.GetNamedSilentFail(cfg.explosionSoundName);
                ThingWithComps primary = caster.equipment.Primary;
                ThingDef weaponDef = primary.def;

                // 近战伤害倍率 × 武器品质倍率
                float mult = caster.GetStatValue(StatDefOf.MeleeDamageFactor);
                mult *= primary.GetStatValue(StatDefOf.MeleeWeapon_DamageMultiplier);
                int centerDamage = Mathf.Max(1, Mathf.RoundToInt(cfg.centerDamage * mult));
                int satelliteDamage = Mathf.Max(1, Mathf.RoundToInt(cfg.satelliteDamage * mult));

                List<Thing> ignored = new List<Thing>();
                ignored.Add(caster);

                // 中心主爆弹
                GenExplosion.DoExplosion(
                    center: center,
                    map: map,
                    radius: Mathf.Max(0.5f, cfg.centerRadius),
                    damType: damageDef,
                    instigator: caster,
                    damAmount: centerDamage,
                    armorPenetration: cfg.centerArmorPenetration,
                    explosionSound: sound,
                    weapon: weaponDef,
                    applyDamageToExplosionCellsNeighbors: true,
                    ignoredThings: ignored,
                    damageFalloff: false,
                    doVisualEffects: true,
                    doSoundEffects: true);

                // 上下左右 4 发卫星爆弹
                int off = Mathf.Max(1, Mathf.RoundToInt(cfg.satelliteOffset));
                int[] dxs = new int[] { off, -off, 0, 0 };
                int[] dzs = new int[] { 0, 0, off, -off };
                for (int i = 0; i < 4; i++)
                {
                    IntVec3 cell = new IntVec3(center.x + dxs[i], 0, center.z + dzs[i]);
                    if (!cell.InBounds(map))
                    {
                        continue;
                    }
                    GenExplosion.DoExplosion(
                        center: cell,
                        map: map,
                        radius: Mathf.Max(0.5f, cfg.satelliteRadius),
                        damType: damageDef,
                        instigator: caster,
                        damAmount: satelliteDamage,
                        armorPenetration: cfg.satelliteArmorPenetration,
                        explosionSound: sound,
                        weapon: weaponDef,
                        applyDamageToExplosionCellsNeighbors: true,
                        ignoredThings: ignored,
                        damageFalloff: false,
                        doVisualEffects: true,
                        doSoundEffects: true);
                }

                BinguinLogUtility.Log("白夜炮击：中心 " + centerDamage + " / 卫星 " + satelliteDamage
                    + "（倍率 " + mult.ToString("0.00") + "），落点 " + center);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("白夜炮击异常：" + e.Message, severity: 2, isDebug: false);
            }
        }
    }
}
