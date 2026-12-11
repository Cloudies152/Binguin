// ============================================================================
// 冰鹅族机械体：雀鲷「采矿 / 种植」双模式
//
// 用户需求（2026-12-10）：
//   「种植采矿复合机（雀鲷），中型机械体，可以切换采矿和种植模式，
//     采矿为近战（动力爪），种植为远程（链式霰弹枪）」
//
// 做法：
//   · 采矿模式（0）：卸掉远程武器，用本体的动力爪（race.tools）近战
//   · 种植模式（1）：装上一把链式霰弹枪
//   · Gizmo 一键切换；状态随存档保存
// ============================================================================

using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using UnityEngine;

namespace Binguin.Feature.Mechanoids
{
    public class CompProperties_BinguinMechMode : CompProperties
    {
        /// <summary>种植模式使用的远程武器。</summary>
        public ThingDef rangedWeapon;

        public CompProperties_BinguinMechMode()
        {
            compClass = typeof(CompBinguinMechMode);
        }
    }

    public class CompBinguinMechMode : ThingComp
    {
        /// <summary>0 = 采矿（近战），1 = 种植（远程）。</summary>
        public int mode = 0;

        private const int ModeMining = 0;
        private const int ModePlanting = 1;

        public CompProperties_BinguinMechMode Props
        {
            get { return (CompProperties_BinguinMechMode)props; }
        }

        private Pawn Pawn
        {
            get { return parent as Pawn; }
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            ApplyMode(silent: true);
            if (Pawn != null)
            {
                Pawn.Notify_DisabledWorkTypesChanged();
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look<int>(ref mode, "binguinMechMode", ModeMining);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (Pawn == null || Pawn.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            Command_Toggle cmd = new Command_Toggle();
            cmd.defaultLabel = mode == ModeMining ? "切换到种植模式" : "切换到采矿模式";
            cmd.defaultDesc = mode == ModeMining
                ? "卸下近战爪，挂载链式霰弹枪，用于种植与远程作战。"
                : "卸下远程武器，切回动力爪，用于采矿与近战。";
            cmd.groupKey = 731001;
            cmd.icon = TexCommand.Attack;   // L3：用原版常量，避免贴图路径不存在
            cmd.isActive = delegate { return mode == ModePlanting; };
            cmd.toggleAction = delegate { ToggleMode(); };
            yield return cmd;
        }

        private void ToggleMode()
        {
            mode = mode == ModeMining ? ModePlanting : ModeMining;
            ApplyMode(silent: false);
            if (Pawn != null)
            {
                // 让工作类型缓存刷新，WorkGiver 立刻按新模式筛选
                Pawn.Notify_DisabledWorkTypesChanged();
                // L4：当前 job 可能是旧模式下的活，直接中断让它重新选
                if (Pawn.CurJob != null && Pawn.jobs != null)
                {
                    Pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                }
            }
        }

        private void ApplyMode(bool silent)
        {
            Pawn pawn = Pawn;
            if (pawn == null)
            {
                return;
            }
            // FIX: 机械体默认可能没有 equipment 追踪器（pawn.equipment == null）。
            // 原写法直接 return，会让「切换武器」静默失效——种植模式拿不到霰弹枪、采矿模式也卸不掉。
            // 按需创建一个追踪器，使 AddEquipment/DestroyEquipment 正常工作；已存在时不重复创建。
            if (pawn.equipment == null)
            {
                pawn.equipment = new Pawn_EquipmentTracker(pawn);
            }

            ThingWithComps current = pawn.equipment.Primary;
            if (mode == ModePlanting)
            {
                if (Props.rangedWeapon != null && current != null && current.def == Props.rangedWeapon)
                {
                    return;
                }
                if (current != null)
                {
                    pawn.equipment.DestroyEquipment(current);
                }
                if (Props.rangedWeapon != null)
                {
                    ThingWithComps gun = ThingMaker.MakeThing(Props.rangedWeapon, null) as ThingWithComps;
                    if (gun != null)
                    {
                        // L1：模式切换不保留品质，固定为「一般」
                        CompQuality quality = gun.TryGetComp<CompQuality>();
                        if (quality != null)
                        {
                            quality.SetQuality(QualityCategory.Normal, null);
                        }
                        pawn.equipment.AddEquipment(gun);
                    }
                }
                if (!silent)
                {
                    string msg = Props.rangedWeapon != null
                        ? "雀鲷切换到种植模式：" + Props.rangedWeapon.label + "已挂载。"
                        : "雀鲷切换到种植模式。";
                    Messages.Message(msg, pawn, MessageTypeDefOf.NeutralEvent, false);
                }
            }
            else
            {
                if (current != null)
                {
                    pawn.equipment.DestroyEquipment(current);
                }
                if (!silent)
                {
                    Messages.Message("雀鲷切换到采矿模式：动力爪已展开。", pawn, MessageTypeDefOf.NeutralEvent, false);
                }
            }
        }
    }
}
