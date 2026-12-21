// ============================================================================
// 2 级灵能「急乱远距折跃」
//
//   目标点周围 3×3 方格内的所有敌人：被乱序折跃出地图（播放原版 Skip 特效）。
//   · 折跃：DeSpawn + WorldPawns.PassToWorld（离开地图、不作为尸体，以后可能在
//     世界事件里再出现）
//   · 参照原版 Skip：不检查心灵敏感度（心灵失聪也照常折跃）
//   · 折跃失败（skipResistant / 抛异常 → 仍在地图上）时「移出」：
//     DeSegun + Destroy
//   · 数值：9% 精神力、15 心灵熵、0.2 秒瞄准、5 秒冷却（XML 里）
// ============================================================================

using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.Sound;

using Binguin.Helper;

namespace Binguin.Feature.Psionics
{
    public class CompProperties_BinguinChaoticSkip : CompProperties_AbilityEffect
    {
        public int squareRadius = 1; // 1 → 3x3（目标格 ±1）
        public int effecterTicks = 60;

        public CompProperties_BinguinChaoticSkip()
        {
            compClass = typeof(CompAbilityEffect_BinguinChaoticSkip);
        }
    }

    public class CompAbilityEffect_BinguinChaoticSkip : CompAbilityEffect
    {
        public new CompProperties_BinguinChaoticSkip Props
        {
            get { return (CompProperties_BinguinChaoticSkip)props; }
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn caster = parent.pawn;
            if (caster == null || caster.Map == null)
            {
                return false;
            }
            if (!target.IsValid || !target.Cell.InBounds(caster.Map))
            {
                if (throwMessages)
                {
                    Messages.Message("Binguin_ChaoticSkip_OutOfBounds".Translate(), caster, MessageTypeDefOf.RejectInput, false);
                }
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        // 基类 CanApplyOn 直接读 target.Pawn.health → 对选格技能会空引用，必须重写
        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
        {
            return Valid(target, false);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            try
            {
                base.Apply(target, dest);
                Pawn caster = parent.pawn;
                if (caster == null || caster.Map == null)
                {
                    return;
                }
                Map map = caster.Map;
                IntVec3 center = target.Cell;
                List<Pawn> targets = BinguinPsycastUtility.HostilePawnsInSquare(map, center, Props.squareRadius, caster);
                int skipped = 0;
                for (int i = 0; i < targets.Count; i++)
                {
                    if (SkipOut(targets[i], caster, map, Props.effecterTicks))
                    {
                        skipped++;
                    }
                }
                BinguinLogUtility.Log("急乱远距折跃：目标格 " + center + "，3x3 内折跃出地图 " + skipped + " 个敌人");
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("急乱远距折跃异常：" + e.Message, severity: 2, isDebug: false);
            }
        }

        /// <summary>把一个敌人折跃出地图（播放原版 Skip 特效）；失败则直接移出。</summary>
        private static bool SkipOut(Pawn p, Pawn caster, Map map, int effecterTicks)
        {
            if (p == null || !p.Spawned || p.Dead)
            {
                return false;
            }
            IntVec3 pos = p.Position;
            PlaySkipFx(pos, map, effecterTicks);

            // 按 2026-12-21 用户要求：和原版 Skip 一样不检查心灵敏感度（心灵失聪也能折跃）
            // kindDef 可能为空（部分 mod pawn），判空避免 NRE 打断整批折跃
            bool canSkip = p.kindDef == null || !p.kindDef.skipResistant;
            if (canSkip)
            {
                try
                {
                    p.DeSpawn(DestroyMode.Vanish);
                    Find.WorldPawns.PassToWorld(p, PawnDiscardDecideMode.Discard);
                    if (!p.Spawned)
                    {
                        return true;
                    }
                }
                catch (Exception e)
                {
                    BinguinLogUtility.Log("折跃出地图失败（改为移出）：" + e.Message, severity: 1, isDebug: false);
                }
            }
            // 折跃失败 → 移出
            try
            {
                if (p.Spawned)
                {
                    p.DeSpawn(DestroyMode.Vanish);
                }
                p.Destroy(DestroyMode.Vanish);
                return true;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("急乱远距折跃移出失败：" + e.Message, severity: 1, isDebug: false);
                return false;
            }
        }

        private static void PlaySkipFx(IntVec3 pos, Map map, int effecterTicks)
        {
            try
            {
                FleckMaker.Static(pos, map, FleckDefOf.PsycastSkipFlashEntry);
                FleckMaker.Static(pos, map, FleckDefOf.PsycastSkipInnerExit);
                FleckMaker.Static(pos, map, FleckDefOf.PsycastSkipOuterRingExit);
                Effecter entry = EffecterDefOf.Skip_Entry.Spawn(pos, map);
                entry.Trigger(new TargetInfo(pos, map), new TargetInfo(pos, map), -1);
                Effecter exit = EffecterDefOf.Skip_Exit.Spawn(pos, map);
                exit.Trigger(new TargetInfo(pos, map), new TargetInfo(pos, map), -1);
                SoundDefOf.Psycast_Skip_Entry.PlayOneShot(new TargetInfo(pos, map));
                SoundDefOf.Psycast_Skip_Exit.PlayOneShot(new TargetInfo(pos, map));
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("折跃特效播放异常：" + e.Message, severity: 1, isDebug: false);
            }
        }
    }
}
