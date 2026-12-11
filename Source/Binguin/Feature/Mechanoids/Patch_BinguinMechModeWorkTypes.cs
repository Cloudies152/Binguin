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
