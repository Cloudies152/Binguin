// ============================================================================
// 6 级灵能「绝对零度」（用户让提建议的第 6 级，先按这个方案实现）
//
//   以施法者为中心，把当前地图上所有敌人瞬间冻结：
//     · 立即受到 35 点冻伤（DamageDefOf.Frostbite）
//     · 眩晕 8 秒（480 tick）
//     · 每名敌人位置播放冰尘特效 + 原版灵能脉冲音效
//   数值：60% 精神力、50 心灵熵、瞄准 2 秒、冷却 3 天（180000 tick）
//   （这是第 6 级的「大招」定位：全图控场，接陨石雨/液氮/折跃都很好用；
//     不喜欢的话这个 defName / 数值 / 效果都可以单独换。）
// ============================================================================

using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.Sound;

using Binguin.Helper;

namespace Binguin.Feature.Psionics
{
    public class CompProperties_BinguinAbsoluteZero : CompProperties_AbilityEffect
    {
        public int stunTicks = 480;   // 8 秒
        public float damage = 35f;    // 冻伤

        public CompProperties_BinguinAbsoluteZero()
        {
            compClass = typeof(CompAbilityEffect_BinguinAbsoluteZero);
        }
    }

    public class CompAbilityEffect_BinguinAbsoluteZero : CompAbilityEffect
    {
        public new CompProperties_BinguinAbsoluteZero Props
        {
            get { return (CompProperties_BinguinAbsoluteZero)props; }
        }

        // 自身为中心的即时技能：无目标（targetRequired=False）也能施放
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            return true;
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
        {
            return true;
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
                IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
                // 先收集再处理（TakeDamage 可能改变列表/造成连锁）
                List<Pawn> foes = new List<Pawn>();
                for (int i = 0; i < all.Count; i++)
                {
                    Pawn p = all[i];
                    if (p != null && p != caster && p.Spawned && !p.Dead && p.HostileTo(caster))
                    {
                        foes.Add(p);
                    }
                }
                FleckDef iceDust = DefDatabase<FleckDef>.GetNamedSilentFail("Binguin_IceDust");
                for (int i = 0; i < foes.Count; i++)
                {
                    Pawn p = foes[i];
                    if (p == null || p.Dead || !p.Spawned)
                    {
                        continue;
                    }
                    try
                    {
                        if (iceDust != null)
                        {
                            FleckMaker.Static(p.Position, map, iceDust, 1.5f);
                        }
                        FleckMaker.Static(p.Position, map, FleckDefOf.PsycastSkipFlashEntry);
                        SoundDefOf.PsycastPsychicPulse.PlayOneShot(new TargetInfo(p.Position, map));
                        p.TakeDamage(new DamageInfo(DamageDefOf.Frostbite, Props.damage, 0f, -1f, caster, null, null));
                        if (!p.Dead && p.Spawned)
                        {
                            p.stances.stunner.StunFor(Props.stunTicks, caster, false, false);
                        }
                    }
                    catch (Exception e)
                    {
                        BinguinLogUtility.Log("绝对零度处理单个目标异常：" + e.Message, severity: 1, isDebug: false);
                    }
                }
                BinguinLogUtility.Log("绝对零度：冻结 " + foes.Count + " 个敌人（" + Props.stunTicks + " tick）");
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("绝对零度施放异常：" + e.Message, severity: 2, isDebug: false);
            }
        }
    }
}
