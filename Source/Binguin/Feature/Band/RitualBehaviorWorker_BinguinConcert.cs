// ============================================================================
// 冰鹅族【自办演唱会】· 仪式行为占位 worker（2026-11-29）
//
// ★★ 为什么存在：
//   `RitualBehaviorDef` 不写 `<workerClass>` 时，`Precept_Ritual.behaviorWorker`
//   为 null，而 `Precept_Ritual.ShouldShowGizmo()` 等入口会直接访问它
//   ⇒ NullReferenceException ⇒ `Thing.GetGizmos()` 枚举中断
//   ⇒ **地图上所有物体的按键消失**（见 Concerts_Ritual_Binguin.xml 顶部事故记录）。
//
// ★★ 本类只做一件事：让 Def 能被安全实例化。
//   演唱会的实际开演/收尾逻辑仍然全在自建流程里
//   （`Dialog_BinguinConcertSetup` → `BinguinConcertDirector`），
//   原版仪式阶段推进对我们没有意义，所以全部继承基类行为（no-op）。
// ============================================================================

using RimWorld;
using Verse;

namespace Binguin.Feature.Band
{
    /// <summary>演唱会仪式行为的最小占位 worker（无自有逻辑）。</summary>
    public class RitualBehaviorWorker_BinguinConcert : RitualBehaviorWorker
    {
        // 1.7 的 RitualBehaviorWorker 构造参数是 RitualBehaviorDef（不是 Precept_Ritual）。
        public RitualBehaviorWorker_BinguinConcert(RitualBehaviorDef def) : base(def)
        {
        }
    }
}
