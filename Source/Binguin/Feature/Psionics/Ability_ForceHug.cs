// ============================================================================
// 1 级灵能「强制拥抱」
//
//   把 5 格内的一个敌人强行抱在怀里（最多 15 秒）：
//     · 施法者获得 Hediff_BinguinForceHugHolder（带「放下」按钮 + 每 tick 拉住目标）
//     · 目标获得 Hediff_BinguinForceHugVictim，被眩晕、锁在施法者脚下
//     · 放下（手动点「放下」/ 到时间 / 施法者死亡、倒地 / 目标死亡）→
//       目标眩晕 5 秒（300 tick）
//   · 数值：10% 精神力、15 心灵熵、瞄准 1 秒、冷却 1 小时、拥抱 15 秒（XML 可调）
//   · 目标要求：5 格内的敌对 pawn；已有拥抱 / 灵能失聪（敏感度 0）不生效。
// ============================================================================

using System;
using System.Collections.Generic;
using UnityEngine;
using RimWorld;
using Verse;

using Binguin.Helper;
using Binguin.Util;

namespace Binguin.Feature.Psionics
{
    // ==================== 能力效果 ====================
    public class CompProperties_BinguinForceHug : CompProperties_AbilityEffect
    {
        public int holdTicks = 900;        // 15 秒
        public int releaseStunTicks = 300; // 5 秒

        public CompProperties_BinguinForceHug()
        {
            compClass = typeof(CompAbilityEffect_BinguinForceHug);
        }
    }

    public class CompAbilityEffect_BinguinForceHug : CompAbilityEffect
    {
        public new CompProperties_BinguinForceHug Props
        {
            get { return (CompProperties_BinguinForceHug)props; }
        }

        // ★ 性能：Valid 在瞄准期间每帧被调用（Verb_CastAbility.OnGUI → ValidateTarget），
        //   def 名是常量 → 懒加载缓存（缺失时保留原来的重试语义）。
        private static readonly DefLookup<HediffDef> holderDefLookup =
            new DefLookup<HediffDef>(BinguinPsycastUtility.ForceHugHolderHediff, true);
        private static readonly DefLookup<HediffDef> victimDefLookup =
            new DefLookup<HediffDef>(BinguinPsycastUtility.ForceHugVictimHediff, true);

        private static HediffDef HolderDef
        {
            get { return holderDefLookup.Value; }
        }

        private static HediffDef VictimDef
        {
            get { return victimDefLookup.Value; }
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn caster = parent.pawn;
            Pawn victim = target.Pawn;
            if (caster == null || victim == null || victim == caster)
            {
                return false;
            }
            if (!BinguinPsycastUtility.IsHostileTarget(caster, victim))
            {
                if (throwMessages)
                {
                    Messages.Message("Binguin_ForceHug_NotEnemy".Translate(), caster, MessageTypeDefOf.RejectInput, false);
                }
                return false;
            }
            if (BinguinPsycastUtility.IsPsychicallyDeaf(victim))
            {
                if (throwMessages)
                {
                    MoteMaker.ThrowText(victim.DrawPos, victim.Map, "TextMote_Immune".Translate());
                }
                return false;
            }
            HediffDef holderDef = HolderDef;
            HediffDef victimDef = VictimDef;
            if ((holderDef != null && caster.health.hediffSet.HasHediff(holderDef))
                || (victimDef != null && victim.health.hediffSet.HasHediff(victimDef)))
            {
                return false;
            }
            return base.Valid(target, throwMessages);
        }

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
                Pawn victim = target.Pawn;
                if (caster == null || victim == null || caster.Map == null || !victim.Spawned)
                {
                    return;
                }
                HediffDef holderDef = HolderDef;
                HediffDef victimDef = VictimDef;
                if (holderDef == null || victimDef == null)
                {
                    BinguinLogUtility.Log("强制拥抱 hediff def 缺失", severity: 1, isDebug: false);
                    return;
                }
                if (caster.health.hediffSet.HasHediff(holderDef) || victim.health.hediffSet.HasHediff(victimDef))
                {
                    return;
                }

                Hediff_BinguinForceHugHolder holder = (Hediff_BinguinForceHugHolder)HediffMaker.MakeHediff(holderDef, caster, null);
                holder.Begin(caster, victim, Props.holdTicks, Props.releaseStunTicks);
                caster.health.AddHediff(holder);

                Hediff_BinguinForceHugVictim victimHediff = (Hediff_BinguinForceHugVictim)HediffMaker.MakeHediff(victimDef, victim, null);
                victimHediff.holder = caster;
                victim.health.AddHediff(victimHediff);

                // 立即拉到施法者脚下并眩晕
                victim.stances.stunner.StunFor(Props.holdTicks, caster, false, false);
                if (victim.Position != caster.Position)
                {
                    victim.Position = caster.Position;
                    victim.Notify_Teleported();
                }
                MoteMaker.ThrowText(caster.DrawPos, caster.Map, "Binguin_ForceHug_Mote".Translate(), 3f);
                BinguinLogUtility.Log("强制拥抱：抱住了 " + victim.LabelShort);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("强制拥抱施放异常：" + e.Message, severity: 2, isDebug: false);
            }
        }
    }

    // ==================== 施法者身上的「拥抱中」状态 ====================
    public class Hediff_BinguinForceHugHolder : HediffWithComps
    {
        private Pawn victim;
        private int ticksLeft;
        private int releaseStunTicks = 300;
        private bool ended;

        public Pawn Victim
        {
            get { return victim; }
        }

        public void Begin(Pawn holder, Pawn target, int holdTicks, int stunTicks)
        {
            victim = target;
            ticksLeft = holdTicks;
            releaseStunTicks = stunTicks;
            ended = false;
            Severity = 1f;
        }

        public override void Tick()
        {
            base.Tick();
            if (ended)
            {
                return;
            }
            Pawn holder = pawn;
            if (holder == null || holder.Dead || holder.Map == null || holder.Downed)
            {
                Drop();
                return;
            }
            if (victim == null || victim.Dead || !victim.Spawned || victim.Map != holder.Map)
            {
                Drop();
                return;
            }
            ticksLeft--;
            // 每 tick 刷新眩晕（stunTicksLeft = max(旧, 60)）→ 一直被动
            victim.stances.stunner.StunFor(60, holder, false, false);
            if (victim.Position != holder.Position)
            {
                victim.Position = holder.Position;
                victim.Notify_Teleported();
            }
            if (ticksLeft <= 0)
            {
                Drop();
            }
        }

        /// <summary>放下对方：移除双方 hediff，并让目标眩晕 5 秒。</summary>
        public void Drop()
        {
            if (ended)
            {
                return;
            }
            ended = true;
            Pawn holder = pawn;
            Pawn v = victim;
            victim = null;
            if (v != null && v.health != null)
            {
                HediffDef vDef = DefDatabase<HediffDef>.GetNamedSilentFail(BinguinPsycastUtility.ForceHugVictimHediff);
                if (vDef != null)
                {
                    Hediff vh = v.health.hediffSet.GetFirstHediffOfDef(vDef);
                    if (vh != null)
                    {
                        v.health.RemoveHediff(vh);
                    }
                }
                if (!v.Dead && v.Spawned && releaseStunTicks > 0)
                {
                    v.stances.stunner.StunFor(releaseStunTicks, holder, false, false);
                }
            }
            Severity = 0f;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            IEnumerable<Gizmo> baseGizmos = base.GetGizmos();
            if (baseGizmos != null)
            {
                foreach (Gizmo g in baseGizmos)
                {
                    yield return g;
                }
            }
            if (pawn != null && pawn.Faction != null && pawn.Faction.IsPlayer && victim != null)
            {
                Command_Action drop = new Command_Action();
                drop.defaultLabel = "Binguin_ForceHug_Drop".Translate();
                drop.defaultDesc = "Binguin_ForceHug_DropDesc".Translate();
                drop.icon = ContentFinder<Texture2D>.Get("UI/Abilities/Binguin_ForceHug", false);
                if (drop.icon == null)
                {
                    drop.icon = BaseContent.BadTex;
                }
                drop.action = delegate
                {
                    Drop();
                };
                yield return drop;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look<Pawn>(ref victim, "binguinHugVictim");
            Scribe_Values.Look<int>(ref ticksLeft, "binguinHugTicksLeft", 0, false);
            Scribe_Values.Look<int>(ref releaseStunTicks, "binguinHugStunTicks", 300, false);
            Scribe_Values.Look<bool>(ref ended, "binguinHugEnded", false, false);
        }

        public override string SeverityLabel
        {
            get
            {
                if (ticksLeft <= 0)
                {
                    return null;
                }
                return (ticksLeft / 60f).ToString("0.0") + "s";
            }
        }
    }

    // ==================== 目标身上的「被抱住」状态 ====================
    public class Hediff_BinguinForceHugVictim : HediffWithComps
    {
        public Pawn holder;

        public override void Tick()
        {
            base.Tick();
            // 施法者不在了（死亡/离图/被移除）→ 自己解除，并给 5 秒眩晕
            if (holder == null || holder.Dead || !holder.Spawned || holder.Map != pawn.Map)
            {
                if (pawn != null && !pawn.Dead && pawn.Spawned)
                {
                    pawn.stances.stunner.StunFor(300, holder, false, false);
                }
                Severity = 0f;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look<Pawn>(ref holder, "binguinHugHolder");
        }
    }
}
