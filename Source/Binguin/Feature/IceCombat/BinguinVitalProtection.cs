// ============================================================================
// 冰鹅族：致命部位高伤害保护（2026-12-24 用户需求）
//
// 规格：命中致命部位、伤害足以致死时，不直接死亡；改为把该部位压到 1 HP
// 并让小人倒地。已经倒地的小人不会触发（可以正常补刀）。
//
// 实现点：
//   · Harmony prefix 挂 DamageWorker_AddInjury.FinalizeAndAddInjury(
//       Pawn, Hediff_Injury, DamageInfo, DamageResult)
//     —— 这是所有普通伤害（子弹/近战/爆炸等 AddInjury 家族）在把 injury
//        塞进 HediffSet 之前的最后一步；在此修改 injury.Severity 最安全。
//   · 只在目标为冰鹅族、未倒地、外部暴力伤害、且命中「致命部位」+
//     且该伤害本来就会致死（WouldDieAfterAddingHediff=true）时触发。
//   · 把 injury.Severity 压低到 partHealth - 1；如果仍会死，再按原版
//     的安全余量继续压低，保证不会因这次 injury 死亡（尽量锁在部位 1 HP）。
//   · 临时设置 health.forceDowned，让随后的 CheckForStateChange 跳过
//     「倒地即死」的随机判定并直接 MakeDowned；如果该伤害本身没有让
//     小人进入 Downed（少见，例如非脑部要害），postfix 用原版
//     HealthUtility.DamageUntilDowned 补一次倒地。
//   · 致命部位 = 身体核心部位，或自己/子孙 BodyPartDef 带 vital 标签
//     （脑、心、肝、肺等；Destruction 会导致死亡）。
// ============================================================================

using System;
using HarmonyLib;
using RimWorld;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.IceCombat
{
    public static class BinguinVitalProtection
    {
        // 记录这次 FinalizeAndAddInjury 是否由我们改写了伤害（prefix → postfix 配对）
        [ThreadStatic]
        private static bool protectedThisInjury;

        public static bool FinalizeAndAddInjuryPrefix(Pawn pawn, Hediff_Injury injury, DamageInfo dinfo)
        {
            protectedThisInjury = false;
            try
            {
                if (pawn == null || injury == null || injury.Part == null)
                {
                    return true;
                }
                if (pawn.Dead || pawn.Downed || pawn.health == null || pawn.health.hediffSet == null)
                {
                    return true;
                }
                if (dinfo.Def == null || !dinfo.Def.ExternalViolenceFor(pawn) || dinfo.IgnoreInstantKillProtection)
                {
                    return true;
                }
                if (!BinguinRaceUtility.IsBinguin(pawn))
                {
                    return true;
                }
                BodyPartRecord part = injury.Part;
                if (!IsFatalPart(part))
                {
                    return true;
                }

                float partHealth = pawn.health.hediffSet.GetPartHealth(part);
                if (partHealth <= 1f)
                {
                    return true; // 已经没有可锁的 1 HP 了
                }

                // 只保护「本来会致死」的致命部位命中：不会致死的高伤害
                // （例如打掉一个肾脏，另一个还能工作）不触发，避免误保护。
                if (!pawn.health.WouldDieAfterAddingHediff(injury))
                {
                    return true;
                }

                float originalSeverity = injury.Severity;
                float clampedSeverity = partHealth - 1f;
                if (clampedSeverity < 0.1f)
                {
                    clampedSeverity = 0.1f;
                }
                injury.Severity = clampedSeverity;

                // 若压到 1 HP 后依然会死（例如同时超过总伤害阈值），按原版
                // 致死保护的思路继续下调，直到不会再因这条 injury 死亡。
                if (pawn.health.WouldDieAfterAddingHediff(injury))
                {
                    float step = 1f;
                    for (int i = 0; i < 7; i++)
                    {
                        if (!pawn.health.WouldDieAfterAddingHediff(injury))
                        {
                            break;
                        }
                        float next = injury.Severity - step;
                        if (next < 0.1f)
                        {
                            next = 0.1f;
                        }
                        injury.Severity = next;
                        step *= 2f;
                    }
                }
                if (pawn.health.WouldDieAfterAddingHediff(injury))
                {
                    // 实在无法保住（极端已有伤害）就还原，按原版流程走
                    injury.Severity = originalSeverity;
                    return true;
                }

                // 让 CheckForStateChange 跳过「倒地即死」随机判定，直接 Downed。
                pawn.health.forceDowned = true;
                protectedThisInjury = true;
                BinguinLogUtility.Log("致命部位保护触发：" + pawn.LabelShort + " 被 " + dinfo.Def.defName
                    + " 命中 " + part.Label + "，伤害 " + originalSeverity.ToString("0.##")
                    + " → " + injury.Severity.ToString("0.##") + "（锁在 " + part.Label + " 1 HP / 倒地）");
            }
            catch (Exception e)
            {
                protectedThisInjury = false;
                BinguinLogUtility.Log("致命部位保护异常：" + e.Message, severity: 1, isDebug: false);
            }
            return true; // 继续执行原方法（用改过的 injury 正常入体）
        }

        public static void FinalizeAndAddInjuryPostfix(Pawn pawn, Hediff_Injury injury, DamageInfo dinfo)
        {
            if (!protectedThisInjury)
            {
                return;
            }
            protectedThisInjury = false;
            try
            {
                if (pawn == null || pawn.health == null || pawn.Dead)
                {
                    return;
                }
                // 大多数致命伤（脑/心等降到 1 HP）会因疼痛休克/失去意识而
                // 自然进入 Downed；若没有，就用原版辅助补到倒地。
                if (!pawn.Downed)
                {
                    HealthUtility.DamageUntilDowned(pawn, false, DamageDefOf.Blunt);
                }
                // DamageUntilDowned 正常会自己复位；这里兜底避免 forceDowned 残留。
                pawn.health.forceDowned = false;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("致命部位保护倒地收尾异常：" + e.Message, severity: 1, isDebug: false);
            }
        }

        /// <summary>这个部位是否属于致命部位：核心部位，或自己/子孙带 vital 标签。</summary>
        private static bool IsFatalPart(BodyPartRecord part)
        {
            if (part == null || part.def == null)
            {
                return false;
            }
            if (part.parent == null)
            {
                return true; // core part（躯干）
            }
            if (HasVitalTag(part.def))
            {
                return true;
            }
            if (part.parts != null)
            {
                for (int i = 0; i < part.parts.Count; i++)
                {
                    if (IsFatalPart(part.parts[i]))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool HasVitalTag(BodyPartDef def)
        {
            if (def == null || def.tags == null)
            {
                return false;
            }
            for (int i = 0; i < def.tags.Count; i++)
            {
                if (def.tags[i] != null && def.tags[i].vital)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
