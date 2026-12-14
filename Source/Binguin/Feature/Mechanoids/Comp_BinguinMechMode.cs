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

using Binguin.Helper;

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
            cmd.defaultLabel = (mode == ModeMining
                ? "Binguin_MechMode_SwitchToPlanting"
                : "Binguin_MechMode_SwitchToMining").Translate();
            cmd.defaultDesc = (mode == ModeMining
                ? "Binguin_MechMode_DescPlanting"
                : "Binguin_MechMode_DescMining").Translate();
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
            // ★ 2026-12-14 安全修复：不再在运行期 new Pawn_EquipmentTracker。
            //   原版只在 PawnComponentsUtility.CreateInitialComponents 里为 RaceProps.ToolUser 的 Pawn
            //   建装备栏；本族机械体继承 LightMechanoid（intelligence=ToolUser），正常一定有。
            //   真缺失说明初始化链不完整，硬造 tracker 会让存档/读档状态与原版预期不一致，
            //   所以这里只记一次警告并跳过武器处理（工作类型切换仍然生效）。
            if (pawn.equipment == null)
            {
                BinguinLogUtility.WarningOnce(
                    "雀鲷缺少装备栏（equipment == null），已跳过模式切换的武器处理。", 731003);
                return;
            }
            if (mode == ModePlanting && Props.rangedWeapon == null)
            {
                BinguinLogUtility.WarningOnce(
                    "雀鲷种植模式缺少 rangedWeapon def，已保留当前装备。", 731004);
                return;
            }

            ThingWithComps current = pawn.equipment.Primary;
            if (mode == ModePlanting)
            {
                if (current != null && current.def == Props.rangedWeapon)
                {
                    return;
                }
                if (current != null)
                {
                    pawn.equipment.DestroyEquipment(current);
                }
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
                if (!silent)
                {
                    Messages.Message("Binguin_MechMode_PlantingMsg".Translate(Props.rangedWeapon.label),
                        pawn, MessageTypeDefOf.NeutralEvent, false);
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
                    Messages.Message("Binguin_MechMode_MiningMsg".Translate(),
                        pawn, MessageTypeDefOf.NeutralEvent, false);
                }
            }
        }
    }
}
