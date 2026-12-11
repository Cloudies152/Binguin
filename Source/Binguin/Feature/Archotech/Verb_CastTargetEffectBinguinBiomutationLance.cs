// ============================================================================
// 生物突变枪·改 的 verb
//
// 原版 Verb_CastTargetEffectBiomutationLance 限制：
//   · 只能对人类或动物使用
//   · 目标体型 > 2.5 直接拒绝
//
// 改造版放宽体型上限到 5.0（巨兽也能突变），并保留原有的种族限制提示。
// 这样它和原版在行为上有实质区别，而不只是射程变长。
// ============================================================================

using RimWorld;
using Verse;
using Verse.AI;

namespace Binguin.Feature.Archotech
{
    public class Verb_CastTargetEffectBinguinBiomutationLance : Verse.AI.Verb_CastTargetEffect
    {
        /// <summary>改造版允许的最大体型。</summary>
        public const float MaxBodySize = 5.0f;

        public override bool ValidateTarget(LocalTargetInfo target, bool showMessages = true)
        {
            Pawn pawn = target.Pawn;
            if (pawn != null)
            {
                if (!pawn.RaceProps.Humanlike && !pawn.IsAnimal)
                {
                    if (showMessages)
                    {
                        Messages.Message("MessageBiomutationLanceInvalidTargetRace".Translate(pawn),
                            caster, MessageTypeDefOf.RejectInput, false);
                    }
                    return false;
                }
                if (pawn.BodySize > MaxBodySize)
                {
                    if (showMessages)
                    {
                        Messages.Message("MessageBiomutationLanceTargetTooBig".Translate(pawn),
                            caster, MessageTypeDefOf.RejectInput, false);
                    }
                    return false;
                }
            }
            return base.ValidateTarget(target, showMessages);
        }
    }
}
