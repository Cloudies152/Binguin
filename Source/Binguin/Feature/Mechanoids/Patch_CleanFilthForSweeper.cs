// ============================================================================
// 清道夫「滑行清扫」——把原版清洁 Job 换成队列式滑行
//
// 思路（参考原版 WorkGiver_CleanFilth）：
//   · 原版 WorkGiver_CleanFilth 一次就会把附近最多 15 块污渍排队
//   · 抽搐的根源不是寻路，而是 JobDriver_CleanFilth 每到一块就停下来擦
//   · 所以我们只替换「执行层」：后置 JobOnThing，把 Job 换成
//     Binguin_SweepRoute，原样复制它的 targetQueueA
//   · 自定义 JobDriver 逐个航点走过去，靠 CompBinguinSweeper 清脚下
//
// 这样保留原版语义：家区过滤、TicksSinceThickened、预约、优先级、批量队列。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

using Binguin.Helper;

namespace Binguin.Feature.Mechanoids
{
    [StaticConstructorOnStartup]
    public static class Patch_CleanFilthForSweeper
    {
        private static JobDef sweepJobDef;

        static Patch_CleanFilthForSweeper()
        {
            try
            {
                Harmony harmony = new Harmony("binguin.mech.sweepjob");
                MethodInfo target = AccessTools.Method(typeof(WorkGiver_CleanFilth), "JobOnThing");
                if (target == null)
                {
                    BinguinLogUtility.Log("未找到 WorkGiver_CleanFilth.JobOnThing，清道夫滑行清扫不会生效。", severity: 1, isDebug: false);
                    return;
                }
                harmony.Patch(target, null, new HarmonyMethod(
                    typeof(Patch_CleanFilthForSweeper).GetMethod("Postfix",
                        BindingFlags.Static | BindingFlags.NonPublic)));
                BinguinLogUtility.Log("清道夫滑行清扫补丁已挂载。", isDebug: false);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("清道夫滑行清扫补丁挂载失败：" + e, severity: 2, isDebug: false);
            }
        }

        private static JobDef SweepJobDef
        {
            get
            {
                if (sweepJobDef == null)
                {
                    sweepJobDef = DefDatabase<JobDef>.GetNamedSilentFail("Binguin_SweepRoute");
                }
                return sweepJobDef;
            }
        }

        private static void Postfix(Pawn pawn, Thing t, ref Job __result)
        {
            if (__result == null || pawn == null)
            {
                return;
            }
            if (pawn.TryGetComp<CompBinguinSweeper>() == null)
            {
                return;
            }
            JobDef def = SweepJobDef;
            if (def == null)
            {
                return;
            }

            Job job = JobMaker.MakeJob(def);
            List<LocalTargetInfo> queue = __result.GetTargetQueue(TargetIndex.A);
            if (queue != null)
            {
                for (int i = 0; i < queue.Count; i++)
                {
                    job.AddQueuedTarget(TargetIndex.A, queue[i]);
                }
            }
            if (job.targetQueueA == null || job.targetQueueA.Count == 0)
            {
                job.AddQueuedTarget(TargetIndex.A, __result.targetA);
            }
            __result = job;
        }
    }
}
