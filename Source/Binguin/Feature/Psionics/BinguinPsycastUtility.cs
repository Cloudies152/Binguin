// ============================================================================
// 冰鹅族灵能（Psionics）—— 2026-12-21 用户需求
//
//   1 级 强制拥抱       Binguin_Psycast_ForceHug
//   2 级 急乱远距折跃   Binguin_Psycast_ChaoticSkip
//   3 级 太极           Binguin_Psycast_Taiji
//   4 级 液氮覆盖       Binguin_Psycast_LiquidNitrogen
//   5 级 陨石雨         Binguin_Psycast_MeteorShower
//   6 级 永冻方尖碑     Binguin_Psycast_FrostObelisk  （建筑类；2026-12-21 替换原绝对零度）
//
// ★ 获得方式（用户定）：
//   · 冰鹅族：灵能等级（灵能链接 Hediff_Psylink 的 level）每次提升时，
//     直接获得对应等级的冰鹅灵能（现在同时还会按原版规则拿一个原版 psycast）。
//   · 非冰鹅：只能从冰鹅派系（Binguin）的商人处购买「学习器」
//     （原版会给每个 IsPsycast 的 AbilityDef 自动生成 Psytrainer_<defName>，
//      我们把它从原版奖励池/帝国商人库存里挪走，只放进冰鹅派系商人的库存）。
//
// ★ 数值都写在 XML（AbilityDef 的 statBases / verbProperties / comps）里，
//   冷却：1 小时 = 2500 tick、1 天 = 60000 tick（本模组注释统一口径）。
// ============================================================================

using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Binguin.Feature.Psionics
{
    public static class BinguinPsycastUtility
    {
        public const string DefPrefix = "Binguin_Psycast_";

        // 1..6 级对应的 defName（下标 0 占位）
        public static readonly string[] DefNamesByLevel = new string[]
        {
            null,
            "Binguin_Psycast_ForceHug",
            "Binguin_Psycast_ChaoticSkip",
            "Binguin_Psycast_Taiji",
            "Binguin_Psycast_LiquidNitrogen",
            "Binguin_Psycast_MeteorShower",
            "Binguin_Psycast_FrostObelisk"
        };

        public const int MaxLevel = 6;

        // 学习器（原版自动生成）defName 前缀
        public const string PsytrainerPrefix = "Psytrainer_";
        public const string TrainerCategoryDefName = "Binguin_PsycastTrainers";

        // Hediff / DamageDef 的 defName 常量
        public const string TaijiHediff = "Binguin_Hediff_Taiji";
        public const string ForceHugHolderHediff = "Binguin_Hediff_ForceHugHolder";
        public const string ForceHugVictimHediff = "Binguin_Hediff_ForceHugVictim";
        public const string NitrogenEnemyHediff = "Binguin_Hediff_LiquidNitrogenFoe";
        public const string NitrogenTerrainDefName = "Binguin_LiquidNitrogenTerrain";

        public static AbilityDef GetDefForLevel(int level)
        {
            if (level < 1 || level > MaxLevel)
            {
                return null;
            }
            return DefDatabase<AbilityDef>.GetNamedSilentFail(DefNamesByLevel[level]);
        }

        public static bool IsBinguinPsycast(AbilityDef def)
        {
            return def != null && !def.defName.NullOrEmpty()
                && def.defName.StartsWith(DefPrefix, System.StringComparison.Ordinal);
        }

        public static bool IsBinguinPsycast(Ability ability)
        {
            return ability != null && IsBinguinPsycast(ability.def);
        }

        /// <summary>这个 pawn 是否已经会某个等级的冰鹅灵能。</summary>
        public static bool KnowsBinguinPsycastOfLevel(Pawn pawn, int level)
        {
            if (pawn == null || pawn.abilities == null)
            {
                return false;
            }
            AbilityDef want = GetDefForLevel(level);
            if (want == null)
            {
                return false;
            }
            List<Ability> list = pawn.abilities.abilities;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].def == want)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>该目标是不是施法者的敌人（用于灵能的「敌人」筛选）。</summary>
        public static bool IsHostileTarget(Pawn caster, Pawn target)
        {
            return caster != null && target != null && target != caster
                && target.Spawned && !target.Dead && target.HostileTo(caster);
        }

        /// <summary>目标是否被灵能完全免疫（心灵敏感度 = 0）。</summary>
        public static bool IsPsychicallyDeaf(Pawn pawn)
        {
            return pawn == null || pawn.GetStatValue(StatDefOf.PsychicSensitivity) <= 0.0001f;
        }

        /// <summary>取某格里的第一个指定死亡状态的敌对 pawn（用于 3x3 折跃）。</summary>
        public static List<Pawn> HostilePawnsInSquare(Map map, IntVec3 center, int radius, Pawn caster)
        {
            List<Pawn> list = new List<Pawn>();
            if (map == null || caster == null)
            {
                return list;
            }
            for (int dx = -radius; dx <= radius; dx++)
            {
                for (int dz = -radius; dz <= radius; dz++)
                {
                    IntVec3 c = new IntVec3(center.x + dx, 0, center.z + dz);
                    if (!c.InBounds(map))
                    {
                        continue;
                    }
                    List<Thing> things = c.GetThingList(map);
                    for (int i = 0; i < things.Count; i++)
                    {
                        Pawn p = things[i] as Pawn;
                        if (p != null && IsHostileTarget(caster, p) && !list.Contains(p))
                        {
                            list.Add(p);
                        }
                    }
                }
            }
            return list;
        }

        /// <summary>取圆内（半径 radius）的敌对 pawn（用于陨石雨之外的圆形效果）。</summary>
        public static List<Pawn> HostilePawnsInRadius(Map map, IntVec3 center, float radius, Pawn caster)
        {
            List<Pawn> list = new List<Pawn>();
            if (map == null || caster == null)
            {
                return list;
            }
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count; i++)
            {
                Pawn p = all[i];
                if (p != null && p.Spawned && !p.Dead && p != caster && p.HostileTo(caster)
                    && p.Position.InHorDistOf(center, radius))
                {
                    list.Add(p);
                }
            }
            return list;
        }

        /// <summary>
        /// 该 Def 是否带「太极技能」统一标记（DefModExtension_BinguinTaijiSkill）。
        /// 2026-12-22：给 AbilityDef 打标后，用这个判断而不是比较 defName 字符串。
        /// </summary>
        public static bool IsTaijiSkill(Def def)
        {
            return def != null && def.HasModExtension<DefModExtension_BinguinTaijiSkill>();
        }

        public static bool IsTaijiSkill(Ability ability)
        {
            return ability != null && IsTaijiSkill(ability.def);
        }
    }
}
