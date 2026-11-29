// ============================================================================
// 冰鹅族【乐队彩蛋】（2026-11-29）
//
// 用户需求：
//   · 殖民地自办演唱会、并且邀请了冰鹅派系时
//   · 有 5% 概率整支乐队（贝斯/吉他/鼓/键盘/主唱）同时出现
//   · 这五个背景平时不会自然生成（spawnCategories = BinguinBand + shuffleable=false）
//
// 实现：开演时（BinguinConcertDirector）调用 TrySpawn，
//       生成 5 个冰鹅小人、强制指定成年背景与技能，作为贵宾加入观众。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

using Binguin.Helper;
using Binguin.Feature.Diplomacy;

namespace Binguin.Feature.Band
{
    public static class BinguinBandCameo
    {
        /// <summary>整支乐队的成年背景（按顺序生成）。</summary>
        private static readonly string[] BandBackstories =
        {
            "Binguin_BS_Adult_50",   // 贝斯手
            "Binguin_BS_Adult_51",   // 吉他手
            "Binguin_BS_Adult_52",   // 鼓手
            "Binguin_BS_Adult_53",   // 键盘手
            "Binguin_BS_Adult_54",   // 主唱
        };

        private const float CameoChance = 0.05f;

        /// <summary>5% 概率让整支乐队到场；没来或已判定过返回空列表。</summary>
        public static List<Pawn> TrySpawn(BinguinConcertBooking booking, Map map, IntVec3 center)
        {
            List<Pawn> result = new List<Pawn>();
            try
            {
                if (booking == null || map == null || booking.bandCameoDone)
                {
                    return result;
                }
                Faction faction = BinguinScrapTrader.PeacefulFaction();
                if (faction == null)
                {
                    return result;
                }
                bool invited = booking.invitedFactionIds != null
                    && booking.invitedFactionIds.Contains(faction.loadID);
                if (!invited)
                {
                    return result;
                }

                // 每场只掷一次，不管来不来
                booking.bandCameoDone = true;
                if (!Rand.Chance(CameoChance))
                {
                    return result;
                }

                PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("Binguin_Scout");
                if (kind == null)
                {
                    kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("Binguin_Militia");
                }
                if (kind == null)
                {
                    return result;
                }

                IntVec3 spot = center.IsValid ? center : map.Center;
                for (int i = 0; i < BandBackstories.Length; i++)
                {
                    Pawn p = PawnGenerator.GeneratePawn(kind, faction);
                    if (p == null)
                    {
                        continue;
                    }
                    ApplyBandBackstory(p, BandBackstories[i]);
                    IntVec3 near = CellFinder.RandomClosewalkCellNear(spot, map, 8);
                    if (!near.IsValid)
                    {
                        near = spot;
                    }
                    GenSpawn.Spawn(p, near, map, WipeMode.Vanish);
                    result.Add(p);
                }
                if (result.Count > 0)
                {
                    Messages.Message("Binguin_BandCameo_Arrived".Translate(),
                        new LookTargets(spot, map), MessageTypeDefOf.PositiveEvent, false);
                    BinguinLogUtility.Log("乐队彩蛋触发：整支乐队到场（" + result.Count + " 人）。",
                        isDebug: false);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("乐队彩蛋生成失败：" + e, severity: 1, isDebug: false);
            }
            return result;
        }

        /// <summary>把背景写进小人，并按 skillGains 补技能。</summary>
        private static void ApplyBandBackstory(Pawn pawn, string defName)
        {
            BackstoryDef def = DefDatabase<BackstoryDef>.GetNamedSilentFail(defName);
            if (def == null || pawn.story == null || pawn.skills == null)
            {
                return;
            }
            pawn.story.Adulthood = def;
            List<SkillGain> gains = def.skillGains;
            if (gains == null)
            {
                return;
            }
            for (int i = 0; i < gains.Count; i++)
            {
                SkillGain gain = gains[i];
                if (gain == null || gain.skill == null)
                {
                    continue;
                }
                SkillRecord record = pawn.skills.GetSkill(gain.skill);
                if (record == null)
                {
                    continue;
                }
                record.levelInt = Mathf.Clamp(record.levelInt + gain.amount, 0, 20);
                record.xpSinceLastLevel = 0f;
            }
        }
    }
}
