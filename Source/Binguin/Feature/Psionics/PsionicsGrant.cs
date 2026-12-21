// ============================================================================
// 冰鹅灵能的获得规则 + 学习器（Psytrainer）整理
//
// ★ 获得规则（用户 2026-12-21 定）：
//   · 冰鹅族：灵能等级提升 → 固定获得对应等级的冰鹅灵能，同时按原版规则
//     再随机获得一个原版 psycast（2026-12-21 用户确认：两个都要）。
//   · 非冰鹅：灵能等级提升按原版随机原版 psycast（池里排除冰鹅灵能）；
//     想学冰鹅灵能，只能去冰鹅派系买学习器。
//
//   原版实现：Hediff_Psylink.TryGiveAbilityOfLevel(abilityLevel, sendLetter)
//   会从「所有 IsPsycast 且 level == abilityLevel 的 AbilityDef」里 RandomElement。
//   这里用 Harmony 前缀整段接管这个方法（只针对 1~6 级，其余仍走原版）。
//
// ★ 学习器：ThingDefGenerator_Neurotrainer.ImpliedThingDefs 会给每个 IsPsycast
//   的 AbilityDef 自动生成 Psytrainer_<defName>（CompUseEffect_GainAbility）。
//   自动生成物默认会被原版奖励池（thingSetMakerTags=RewardStandardLowFreq）
//   和帝国商人（thingCategory=NeurotrainersPsycast）拿到 → 不符合「只能去企鹅
//   派系购买」。所以静态构造里把它们：
//     · thingSetMakerTags 清空
//     · thingCategories 改成独占分类 Binguin_PsycastTrainers
//   再由 Patches/Psionics 把 StockGenerator_BinguinPsytrainer 挂到冰鹅派系的
//   据点/商队商人库存里。
// ============================================================================

using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.Sound;

using Binguin.Helper;

namespace Binguin.Feature.Psionics
{
    /// <summary>Harmony 前缀：通过 Hediff_Psylink.TryGiveAbilityOfLevel 接管升级授予。</summary>
    public static class Patch_BinguinPsylinkGrant
    {
        // ★ 原版签名：TryGiveAbilityOfLevel(int abilityLevel, bool sendLetter = true)。
        //   sendLetter 在原版是可选参数——Harmony 2 要求补丁里对应的参数也必须是可选的，
        //   否则挂载时直接抛异常 → SafePatch 记失败 → 整条授予补丁静默失效。必须保留默认值。
        public static bool Prefix(Hediff_Psylink __instance, int abilityLevel, bool sendLetter = true)
        {
            try
            {
                if (__instance == null || __instance.pawn == null || __instance.pawn.abilities == null)
                {
                    return true;
                }
                Pawn pawn = __instance.pawn;
                // 只接管 1..6 级；超过/低于的照原版
                if (abilityLevel < 1 || abilityLevel > BinguinPsycastUtility.MaxLevel)
                {
                    return true;
                }

                bool binguin = BinguinRaceUtility.IsBinguin(pawn);
                List<AbilityDef> gained = new List<AbilityDef>();

                if (binguin)
                {
                    // 冰鹅族：固定获得对应等级的冰鹅灵能（即使已有同级其他 psycast 也补发）
                    AbilityDef bingDef = BinguinPsycastUtility.GetDefForLevel(abilityLevel);
                    if (bingDef == null)
                    {
                        // 灵能 def 没加载出来（例如没装 Royalty）→ 交回原版
                        return true;
                    }
                    if (!BinguinPsycastUtility.KnowsBinguinPsycastOfLevel(pawn, abilityLevel))
                    {
                        pawn.abilities.GainAbility(bingDef);
                        gained.Add(bingDef);
                    }
                }

                // 原版灵能：冰鹅族与非冰鹅都照原版规则随机学一个（只从非冰鹅的池子里抽）。
                // 2026-12-21 用户确认：升级时「原版灵能 + 固定冰鹅灵能」两个都拿。
                // 判定「该等级是否已有原版灵能」时只数非冰鹅 psycast —— 否则冰鹅刚拿到的
                // 冰鹅灵能会让原版逻辑误以为这个等级已经学过了。
                bool alreadyHasVanillaLevelAbility = false;
                List<Ability> owned = pawn.abilities.abilities;
                for (int i = 0; i < owned.Count; i++)
                {
                    Ability a = owned[i];
                    if (a != null && a.def != null && a.def.IsPsycast && a.def.level == abilityLevel
                        && !BinguinPsycastUtility.IsBinguinPsycast(a.def))
                    {
                        alreadyHasVanillaLevelAbility = true;
                        break;
                    }
                }
                if (!alreadyHasVanillaLevelAbility)
                {
                    List<AbilityDef> pool = new List<AbilityDef>();
                    List<AbilityDef> all = DefDatabase<AbilityDef>.AllDefsListForReading;
                    for (int i = 0; i < all.Count; i++)
                    {
                        AbilityDef d = all[i];
                        if (d == null || !d.IsPsycast || d.level != abilityLevel)
                        {
                            continue;
                        }
                        if (BinguinPsycastUtility.IsBinguinPsycast(d))
                        {
                            continue; // 冰鹅灵能只能靠固定授予 / 学习器；不进随机池
                        }
                        pool.Add(d);
                    }
                    if (pool.Count > 0)
                    {
                        AbilityDef vanilla = pool.RandomElement();
                        pawn.abilities.GainAbility(vanilla);
                        gained.Add(vanilla);
                    }
                }

                // 与原版 TryGiveAbilityOfLevel 一致：即使这次没学到新灵能也要发升级信（信里不带灵能行）
                if (sendLetter && PawnUtility.ShouldSendNotificationAbout(pawn) && !pawn.IsDuplicate)
                {
                    string letterLabel = "LetterLabelPsylinkLevelGained".Translate() + ": " + pawn.LabelShortCap;
                    string letterText = gained.Count > 0
                        ? Hediff_Psylink.MakeLetterTextNewPsylinkLevel(pawn, abilityLevel, gained)
                        : Hediff_Psylink.MakeLetterTextNewPsylinkLevel(pawn, abilityLevel);
                    Find.LetterStack.ReceiveLetter(letterLabel, letterText, LetterDefOf.PositiveEvent, pawn);
                }
                return false; // 整段接管
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("灵能升级授予补丁异常（改走原版）：" + e.Message, severity: 2, isDebug: false);
                return true;
            }
        }
    }

    /// <summary>
    /// 静态构造（全部 Def 加载完、自动生成 ThingDef 之后）：
    /// 把原版给冰鹅灵能自动生成的学习器从公开奖励池/通用灵能训练器分类里挪走，
    /// 放进独占分类 Binguin_PsycastTrainers，只由冰鹅商人库存生成器发放。
    /// </summary>
    [StaticConstructorOnStartup]
    public static class BinguinPsionicsBootstrap
    {
        static BinguinPsionicsBootstrap()
        {
            try
            {
                AdjustGeneratedPsytrainers();
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("灵能学习器整理异常：" + e.Message, severity: 1, isDebug: false);
            }
        }

        private static void AdjustGeneratedPsytrainers()
        {
            ThingCategoryDef ourCategory = DefDatabase<ThingCategoryDef>.GetNamedSilentFail(
                BinguinPsycastUtility.TrainerCategoryDefName);
            if (ourCategory == null)
            {
                BinguinLogUtility.Log("找不到 ThingCategoryDef " + BinguinPsycastUtility.TrainerCategoryDefName
                    + "，学习器仍留在原版分类里", severity: 1, isDebug: false);
            }
            int adjusted = 0;
            for (int level = 1; level <= BinguinPsycastUtility.MaxLevel; level++)
            {
                string abilityDefName = BinguinPsycastUtility.DefNamesByLevel[level];
                ThingDef td = DefDatabase<ThingDef>.GetNamedSilentFail(
                    BinguinPsycastUtility.PsytrainerPrefix + abilityDefName);
                if (td == null)
                {
                    // 没有 Royalty 或生成器没跑（正常情况：没装 Royalty 时不存在）
                    continue;
                }
                // 1) 不在原版随机奖励里出现
                if (td.thingSetMakerTags != null)
                {
                    td.thingSetMakerTags.Clear();
                }
                // 2) 不在帝国商人的 NeurotrainersPsycast 分类里
                if (ourCategory != null)
                {
                    td.thingCategories = new List<ThingCategoryDef>();
                    td.thingCategories.Add(ourCategory);
                }
                adjusted++;
            }
            BinguinLogUtility.Log("灵能学习器整理完成，处理 " + adjusted + " 个 Psytrainer");
        }
    }
}
