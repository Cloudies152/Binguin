// ============================================================================
// 冰鹅族【人名】（2026-12-04）
//
// 用户需求：
//   · 名 = 冒险家名 + 企鹅种类 + 鱼类 + 藻类
//   · 姓 = 地点/观察站 + 单字寒象姓
//   · 昵称直接复用「名」
//
// 做法：前置 PawnBioAndNameGenerator.GeneratePawnName，冰鹅族小人改用
//       RulePackDef「Binguin_PersonNameMaker」（Defs/Core/Race/RulePackDefs_BinguinNames.xml）。
//       其他种族、数字名、外部指定姓氏时全部放行走原版。
// ============================================================================

using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.Appearance
{
    [StaticConstructorOnStartup]
    public static class Patch_BinguinNameMaker
    {
        private const string PackDefName = "Binguin_PersonNameMaker";

        static Patch_BinguinNameMaker()
        {
            try
            {
                Harmony harmony = new Harmony("binguin.race.names");
                MethodInfo target = AccessTools.Method(typeof(PawnBioAndNameGenerator), "GeneratePawnName");
                if (target == null)
                {
                    BinguinLogUtility.Log("未找到 PawnBioAndNameGenerator.GeneratePawnName，冰鹅族名字规则不会生效。",
                        severity: 1, isDebug: false);
                    return;
                }
                harmony.Patch(target, new HarmonyMethod(
                    typeof(Patch_BinguinNameMaker).GetMethod("Prefix",
                        BindingFlags.Static | BindingFlags.NonPublic)));
                BinguinLogUtility.Log("冰鹅族名字规则补丁已挂载。", isDebug: false);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("冰鹅族名字规则补丁挂载失败：" + e, severity: 2, isDebug: false);
            }
        }

        private static bool Prefix(Pawn pawn, NameStyle style, string forcedLastName, ref Name __result)
        {
            try
            {
                if (pawn == null || pawn.def == null || pawn.def.defName != "Binguin")
                {
                    return true;
                }
                if (style != NameStyle.Full)
                {
                    return true;   // 数字名等走原版
                }
                if (!forcedLastName.NullOrEmpty() || pawn.Name != null)
                {
                    return true;   // 外部已经指定过名字/姓
                }
                RulePackDef pack = DefDatabase<RulePackDef>.GetNamedSilentFail(PackDefName);
                if (pack == null)
                {
                    return true;
                }
                string raw = NameGenerator.GenerateName(pack,
                    delegate (string x) { return !NameTriple.FromString(x).UsedThisGame; },
                    false, "name");
                if (raw.NullOrEmpty())
                {
                    return true;
                }
                __result = NameTriple.FromString(raw);
                return false;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("冰鹅族取名字失败（回退原版）：" + e.Message, severity: 1, isDebug: false);
                return true;
            }
        }
    }
}
