// ============================================================================
// 清道夫滑行清扫的 JobDriver
//
// 继承原版队列结构：
//   ClearDespawnedNullOrForbiddenQueuedTargets → SucceedOnNoTargetInQueue
//   → ExtractNextTargetFromQueue → 自定义「走路」toil → Jump 回开头
//
// 与 JobDriver_CleanFilth 的唯一区别：没有擦地 toil。
// 走到目标格就算完成一个航点，脚下的污渍由 CompBinguinSweeper 处理。
// 到达判定用坐标（IntVec3），因为污渍随时可能被自己/火/别人清掉。
// ============================================================================

using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Binguin.Feature.Mechanoids
{
    public class JobDriver_BinguinSweepRoute : JobDriver
    {
        private const TargetIndex FilthInd = TargetIndex.A;
        private const int MaxWaypoints = 40;

        private IntVec3 dest = IntVec3.Invalid;
        private int waypoints;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            // FIX: 队列可能为 null（没有任何排队目标时），先判空再预约，避免 foreach null 抛 NRE。
            // 预约口径与原版 JobDriver_CleanFilth 一致：整条 targetQueueA 一次性 ReserveAsManyAsPossible，
            // 后续 ExtractNextTargetFromQueue 只是把目标从队列搬到 targetA，预约始终挂在队列上，无需 Extend。
            List<LocalTargetInfo> queue = job.GetTargetQueue(TargetIndex.A);
            if (queue != null)
            {
                pawn.ReserveAsManyAsPossible(queue, job);
            }
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            Toil init = Toils_JobTransforms.ClearDespawnedNullOrForbiddenQueuedTargets(FilthInd);
            yield return init;
            yield return Toils_JobTransforms.SucceedOnNoTargetInQueue(FilthInd);
            yield return Toils_JobTransforms.ExtractNextTargetFromQueue(FilthInd);

            Toil walk = new Toil();
            walk.defaultCompleteMode = ToilCompleteMode.Never;

            walk.initAction = delegate
            {
                waypoints++;
                LocalTargetInfo targ = job.GetTarget(FilthInd);
                dest = targ.HasThing ? targ.Thing.Position : targ.Cell;
                if (!dest.IsValid || pawn.pather == null)
                {
                    ReadyForNextToil();
                    return;
                }
                // 1.7 的 StartPath 返回 void；是否走不动由 tickAction 的 MovingNow 判断
                pawn.pather.StartPath(dest, PathEndMode.OnCell);
            };

            walk.tickAction = delegate
            {
                // 硬性退出先于移动判断
                if (pawn.Downed || pawn.Dead || pawn.Drafted)
                {
                    ReadyForNextToil();
                    return;
                }
                // 到达：用坐标判，污渍是否还在都无所谓
                if (dest.IsValid && pawn.Position == dest)
                {
                    ReadyForNextToil();
                    return;
                }
                // 没到却停住了 = 被堵/寻路失败，结束本航点，别每 tick 重试
                if (pawn.pather == null || !pawn.pather.MovingNow)
                {
                    ReadyForNextToil();
                }
            };

            yield return walk;

            // 还有航点额度就跳回队首继续下一块，否则走到头自然结束 Job
            yield return Toils_Jump.JumpIf(init, delegate
            {
                return waypoints <= MaxWaypoints;
            });
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look<IntVec3>(ref dest, "binguinSweepDest", IntVec3.Invalid);
            Scribe_Values.Look<int>(ref waypoints, "binguinSweepWaypoints", 0);
        }
    }
}
