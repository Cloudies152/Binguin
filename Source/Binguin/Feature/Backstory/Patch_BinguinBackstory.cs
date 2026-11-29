// ============================================================================
// 冰鹅族【专属背景】筛选（2026-11-29）
//
// 原版 BackstoryDef 没有「限定种族」字段：不处理的话冰鹅族小人会和人类
// 共用同一套童年/成年背景。这里给 PawnBioAndNameGenerator 的分类过滤器
// 打补丁，让冰鹅族只从 BinguinChildhood / BinguinAdulthood 两个分类取值。
//
// 背景定义见 Defs/Core/Race/BackstoryDefs_Binguin.xml（童年 30 + 成年 30）。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.Backstory
{
    [StaticConstructorOnStartup]
    public static class Patch_BinguinBackstory
    {
        static Patch_BinguinBackstory()
        {
            try
            {
                Harmony harmony = new Harmony("binguin.race.backstory");
                MethodInfo target = AccessTools.Method(typeof(PawnBioAndNameGenerator),
                    "GetBackstoryCategoryFiltersFor");
                if (target != null)
                {
                    harmony.Patch(target, null, new HarmonyMethod(
                        typeof(Patch_BinguinBackstory).GetMethod("Postfix",
                            BindingFlags.Static | BindingFlags.NonPublic)));
                    BinguinLogUtility.Log("冰鹅族专属背景筛选补丁已挂载。", isDebug: false);
                }
                else
                {
                    BinguinLogUtility.Log("未找到 GetBackstoryCategoryFiltersFor，专属背景不会生效。",
                        severity: 1, isDebug: false);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("专属背景补丁挂载失败：" + e, severity: 2, isDebug: false);
            }
        }

        private static void Postfix(Pawn pawn, FactionDef faction,
            ref List<BackstoryCategoryFilter> __result)
        {
            try
            {
                if (pawn == null || pawn.def == null || pawn.def.defName != "Binguin")
                {
                    return;
                }
                // 新生儿仍走原版分类
                if (pawn.DevelopmentalStage == DevelopmentalStage.Newborn)
                {
                    return;
                }
                List<BackstoryCategoryFilter> list = new List<BackstoryCategoryFilter>();
                BackstoryCategoryFilter child = new BackstoryCategoryFilter();
                child.categoriesChildhood = new List<string> { "BinguinChildhood" };
                list.Add(child);
                BackstoryCategoryFilter adult = new BackstoryCategoryFilter();
                adult.categoriesAdulthood = new List<string> { "BinguinAdulthood" };
                list.Add(adult);
                __result = list;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("专属背景筛选失败（回退原版）：" + e.Message,
                    severity: 1, isDebug: false);
            }
        }
    }
}
