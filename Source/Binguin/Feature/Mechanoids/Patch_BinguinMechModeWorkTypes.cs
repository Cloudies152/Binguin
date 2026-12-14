// ============================================================================
// 雀鲷「采矿 / 种植」双模式：按模式禁用工作类型
//
// 用户需求（2026-12-10）：
//   「直接写工作类型吧」——采矿模式只干采矿，种植模式只干种植。
//
// 做法：后置 Pawn.WorkTypeIsDisabled：
//   · 采矿模式（mode 0）：禁用 Growing / PlantCutting
//   · 种植模式（mode 1）：禁用 Mining
// 切换模式时 CompBinguinMechMode 会调用 Notify_DisabledWorkTypesChanged。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.Mechanoids
{
    [StaticConstructorOnStartup]
    public static class Patch_BinguinMechModeWorkTypes
    {
        static Patch_BinguinMechModeWorkTypes()
        {
            try
            {
                Harmony harmony = new Harmony("binguin.mech.modeworktypes");
                MethodInfo target = AccessTools.Method(typeof(Pawn), "WorkTypeIsDisabled", new Type[] { typeof(WorkTypeDef) });
                if (target == null)
                {
                    BinguinLogUtility.Log("未找到 Pawn.WorkTypeIsDisabled，雀鲷模式分工不会生效。", severity: 1, isDebug: false);
                    return;
                }
                harmony.Patch(target, null, new HarmonyMethod(
                    typeof(Patch_BinguinMechModeWorkTypes).GetMethod("Postfix",
                        BindingFlags.Static | BindingFlags.NonPublic)));
                BinguinLogUtility.Log("雀鲷模式工作类型补丁已挂载。", isDebug: false);

                // ★ 2026-12-14：原版 WorkTypeIsDisabled 查的是 GetDisabledWorkTypes() 的缓存列表，
                //   工作面板（Pawn_WorkSettings）也直接读这个列表。只改 WorkTypeIsDisabled 的返回值
                //   会让"工作标签页/分配"不跟随模式变化，所以这里把模式禁止的类型同步进非永久列表。
                MethodInfo disabledTarget = AccessTools.Method(typeof(Pawn), "GetDisabledWorkTypes", new Type[] { typeof(bool) });
                if (disabledTarget == null)
                {
                    BinguinLogUtility.Log("未找到 Pawn.GetDisabledWorkTypes，雀鲷工作面板不会随模式刷新。", severity: 1, isDebug: false);
                }
                else
                {
                    harmony.Patch(disabledTarget, null, new HarmonyMethod(
                        typeof(Patch_BinguinMechModeWorkTypes).GetMethod("PostfixDisabledWorkTypes",
                            BindingFlags.Static | BindingFlags.NonPublic)));
                    BinguinLogUtility.Log("雀鲷工作类型缓存补丁已挂载。", isDebug: false);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("雀鲷模式工作类型补丁挂载失败：" + e, severity: 2, isDebug: false);
            }
        }

        private static ThingDef damselfishDef;
        // FIX: 用「已解析」标志缓存查询结果。否则当 def 不存在（如未启用 Biotech）时，
        // damselfishDef 恒为 null，每次调用都会重新查 DefDatabase，而这个后置每个 pawn 都会触发。
        private static bool damselfishDefResolved;

        private static ThingDef DamselfishDef
        {
            get
            {
                if (!damselfishDefResolved)
                {
                    damselfishDef = DefDatabase<ThingDef>.GetNamedSilentFail("Binguin_Mech_Damselfish");
                    damselfishDefResolved = true;
                }
                return damselfishDef;
            }
        }

        private static WorkTypeDef growingDef;
        private static WorkTypeDef plantCuttingDef;
        private static WorkTypeDef miningDef;
        private static bool workTypeDefsResolved;

        private static void EnsureWorkTypeDefs()
        {
            if (workTypeDefsResolved)
            {
                return;
            }
            workTypeDefsResolved = true;
            growingDef = DefDatabase<WorkTypeDef>.GetNamedSilentFail("Growing");
            plantCuttingDef = DefDatabase<WorkTypeDef>.GetNamedSilentFail("PlantCutting");
            miningDef = DefDatabase<WorkTypeDef>.GetNamedSilentFail("Mining");
        }

        /// <summary>
        /// ★ 2026-12-14：把模式禁止的工作类型补进 GetDisabledWorkTypes(permanentOnly:false) 的列表。
        /// 机械体默认禁用了除 mechEnabledWorkTypes 之外的所有类型，这里只做"追加"，不删除；
        /// permanentOnly=true（特质/基因的永久禁用）不碰。
        /// 切换模式时 CompBinguinMechMode 调 Notify_DisabledWorkTypesChanged() 会清缓存，列表随之重建。
        /// </summary>
        private static void PostfixDisabledWorkTypes(Pawn __instance, bool permanentOnly, ref List<WorkTypeDef> __result)
        {
            try
            {
                if (permanentOnly || __result == null || __instance == null || __instance.def != DamselfishDef)
                {
                    return;
                }
                CompBinguinMechMode comp = __instance.TryGetComp<CompBinguinMechMode>();
                if (comp == null)
                {
                    return;
                }
                EnsureWorkTypeDefs();
                if (comp.mode == 0)
                {
                    if (growingDef != null && !__result.Contains(growingDef))
                    {
                        __result.Add(growingDef);
                    }
                    if (plantCuttingDef != null && !__result.Contains(plantCuttingDef))
                    {
                        __result.Add(plantCuttingDef);
                    }
                }
                else if (miningDef != null && !__result.Contains(miningDef))
                {
                    __result.Add(miningDef);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("雀鲷工作类型缓存补丁异常：" + e.Message, severity: 1, isDebug: false);
            }
        }

        private static void Postfix(Pawn __instance, WorkTypeDef w, ref bool __result)
        {
            if (__result || __instance == null || w == null)
            {
                return;
            }
            // FIX: 性能——WorkTypeIsDisabled 调用极频繁，def 引用比较是最便宜的短路。
            // def == DamselfishDef 已隐含「是机械体」，无需再访问 RaceProps.IsMechanoid，
            // 省掉对每个 pawn 的 RaceProps 属性访问；def 缺失时 DamselfishDef 为 null，比较恒不等而安全返回。
            if (__instance.def != DamselfishDef)
            {
                return;
            }
            CompBinguinMechMode comp = __instance.TryGetComp<CompBinguinMechMode>();
            if (comp == null)
            {
                return;
            }
            if (comp.mode == 0)
            {
                if (w.defName == "Growing" || w.defName == "PlantCutting")
                {
                    __result = true;
                }
            }
            else if (w.defName == "Mining")
            {
                __result = true;
            }
        }
    }
}
