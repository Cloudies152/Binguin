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

        private static ThingDef DamselfishDef
        {
            get
            {
                if (damselfishDef == null)
                {
                    damselfishDef = DefDatabase<ThingDef>.GetNamedSilentFail("Binguin_Mech_Damselfish");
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
            // 性能：Pawn.WorkTypeIsDisabled 调用极频繁，先用最便宜的判断短路
            if (!__instance.RaceProps.IsMechanoid || __instance.def != DamselfishDef)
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
