// ============================================================================
// 无心系心灵枪的 verb
//
// 原版 Verb_CastTargetEffectLances 在 OnGUI / ValidateTarget 里检查
//   pawn.GetStatValue(StatDefOf.PsychicSensitivity) <= 0f
// 心灵敏感度为 0 的单位（机械体、心灵失聪者）会被判定为「无法瞄准」。
//
// 这里继承原版 verb，只去掉「心灵敏感度」这一条限制，
// 其他规则（Boss 免疫、CompTargetEffect.CanApplyOn、射程、视线）全部保留。
// ============================================================================

using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Binguin.Feature.Archotech
{
    public class Verb_CastTargetEffectBinguinLance : Verb_CastTargetEffectLances
    {
        public override void OnGUI(LocalTargetInfo target)
        {
            if (CanHitTarget(target) && verbProps.targetParams.CanTarget(target.ToTargetInfo(caster.Map)))
            {
                Pawn pawn = target.Pawn;
                if (pawn != null)
                {
                    bool blocked = pawn.kindDef.isBoss;
                    if (!blocked && EquipmentSource != null)
                    {
                        foreach (CompTargetEffect comp in EquipmentSource.GetComps<CompTargetEffect>())
                        {
                            if (!comp.CanApplyOn(pawn))
                            {
                                blocked = true;
                                break;
                            }
                        }
                    }
                    if (blocked)
                    {
                        GenUI.DrawMouseAttachment(TexCommand.CannotShoot);
                        if (!string.IsNullOrEmpty(verbProps.invalidTargetPawn))
                        {
                            Widgets.MouseAttachedLabel(verbProps.invalidTargetPawn.CapitalizeFirst(), 0f, -20f);
                        }
                    }
                    // 注意：这里故意不再检查 PsychicSensitivity
                }
                else
                {
                    base.OnGUI(target);
                }
            }
            else
            {
                GenUI.DrawMouseAttachment(TexCommand.CannotShoot);
            }
        }

        public override bool ValidateTarget(LocalTargetInfo target, bool showMessages = true)
        {
            Pawn pawn = target.Pawn;
            if (pawn != null)
            {
                if (pawn.kindDef.isBoss)
                {
                    return false;
                }
                // 注意：这里故意不再检查 PsychicSensitivity
                if (EquipmentSource != null)
                {
                    foreach (CompTargetEffect comp in EquipmentSource.GetComps<CompTargetEffect>())
                    {
                        if (!comp.CanApplyOn(pawn))
                        {
                            return false;
                        }
                    }
                }
            }
            return base.ValidateTarget(target, showMessages);
        }
    }
}
