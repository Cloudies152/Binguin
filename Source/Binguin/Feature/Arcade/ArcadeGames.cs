using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 街机小游戏注册表 + 最高分 + 结算奖励。
    /// 最高分只存在内存里（重开游戏会清空），够用且不脏存档。
    /// </summary>
    public static class ArcadeGames
    {
        public const string ThoughtDefName = "Binguin_PlayedArcade";

        private static readonly string[] keys = { "snake", "breakout", "2048", "platformer", "rhythm" };
        private static readonly Dictionary<string, int> best = new Dictionary<string, int>();

        public static IList<string> Keys
        {
            get { return keys; }
        }

        public static ArcadeMinigame Create(string key)
        {
            ArcadeMinigame game;
            switch (key)
            {
                case "snake":
                    game = new Minigame_Snake();
                    break;
                case "breakout":
                    game = new Minigame_Breakout();
                    break;
                case "platformer":
                    game = new Minigame_Platformer();
                    break;
                case "rhythm":
                    game = new Minigame_Rhythm();
                    break;
                default:
                    game = new Minigame_2048();
                    break;
            }
            // 注意：Begin 由 Window_BinguinArcadeGame 构造器统一调用，避免二次初始化
            return game;
        }

        public static string NameOf(string key)
        {
            return (NameKeyOf(key)).Translate();
        }

        public static string DescOf(string key)
        {
            return (DescKeyOf(key)).Translate();
        }

        public static string NameKeyOf(string key)
        {
            switch (key)
            {
                case "snake":
                    return "Binguin_Arcade_Snake_Name";
                case "breakout":
                    return "Binguin_Arcade_Breakout_Name";
                case "platformer":
                    return "Binguin_Arcade_Platformer_Name";
                case "rhythm":
                    return "Binguin_Arcade_Rhythm_Name";
                default:
                    return "Binguin_Arcade_2048_Name";
            }
        }

        public static string DescKeyOf(string key)
        {
            switch (key)
            {
                case "snake":
                    return "Binguin_Arcade_Snake_Desc";
                case "breakout":
                    return "Binguin_Arcade_Breakout_Desc";
                case "platformer":
                    return "Binguin_Arcade_Platformer_Desc";
                case "rhythm":
                    return "Binguin_Arcade_Rhythm_Desc";
                default:
                    return "Binguin_Arcade_2048_Desc";
            }
        }

        public static int GetBest(string key)
        {
            int v;
            if (best.TryGetValue(key, out v))
            {
                return v;
            }
            return 0;
        }

        public static bool ReportScore(string key, int score)
        {
            if (score > GetBest(key))
            {
                best[key] = score;
                return true;
            }
            return false;
        }

        /// <summary>把一局得分折算成街机积分（写进存档）</summary>
        public static int AwardPoints(string key, int score)
        {
            GameComponent_BinguinArcadeProgress progress = GameComponent_BinguinArcadeProgress.Instance;
            if (progress == null || score <= 0)
            {
                return 0;
            }
            int points = key == "rhythm" ? score / 50 : score;
            progress.ArcadePoints += points;
            return points;
        }

        /// <summary>该小游戏的奖励分数线</summary>
        public static int RewardThreshold(string key)
        {
            switch (key)
            {
                case "snake":
                    return 15;
                case "breakout":
                    return 80;
                case "platformer":
                    return 300;
                case "rhythm":
                    return 20000;
                default:
                    return 300;
            }
        }

        /// <summary>结算：给殖民地一位小人一段好心情记忆。返回是否真的给了。</summary>
        public static bool TryGiveReward(string key, int score)
        {
            if (score < RewardThreshold(key))
            {
                return false;
            }
            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamedSilentFail(ThoughtDefName);
            if (def == null)
            {
                Binguin.Helper.BinguinLogUtility.WarningOnce(
                    "找不到 ThoughtDef " + ThoughtDefName + "，街机奖励被跳过。", 9001001);
                return false;
            }
            List<Pawn> candidates = new List<Pawn>();
            List<Map> maps = Find.Maps;
            for (int i = 0; i < maps.Count; i++)
            {
                if (!maps[i].IsPlayerHome)
                {
                    continue;
                }
                List<Pawn> colonists = maps[i].mapPawns.FreeColonistsSpawned;
                for (int j = 0; j < colonists.Count; j++)
                {
                    Pawn p = colonists[j];
                    if (p.needs != null && p.needs.mood != null && !p.Dead && !p.Downed)
                    {
                        candidates.Add(p);
                    }
                }
            }
            if (candidates.Count == 0)
            {
                return false;
            }
            Pawn winner = candidates[Rand.Range(0, candidates.Count)];
            winner.needs.mood.thoughts.memories.TryGainMemory(def, null);
            Binguin.Helper.BinguinLogUtility.Log(
                "街机小游戏 " + key + " 得分 " + score + "，" + winner.LabelShort + " 获得心情加成。",
                isDebug: false);
            return true;
        }
    }
}
