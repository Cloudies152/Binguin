using System.Collections.Generic;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 街机进度存档：跟着殖民地存档走，重开游戏不丢。
    /// 目前记录：横版闯关的当前关卡 / 最高通关关卡 / 累计金币 / 游玩次数。
    /// </summary>
    public class GameComponent_BinguinArcadeProgress : GameComponent
    {
        public int PlatformerLevel = 1;
        public int PlatformerMaxLevel = 1;
        public int Coins;
        public int PlatformerRuns;
        public int ArcadePoints;
        public List<float> PlatformerBestTimes = new List<float>();

        public GameComponent_BinguinArcadeProgress(Game game)
            : base()
        {
        }

        public static GameComponent_BinguinArcadeProgress Instance
        {
            get
            {
                if (Current.Game == null)
                {
                    return null;
                }
                return Current.Game.GetComponent<GameComponent_BinguinArcadeProgress>();
            }
        }

        public float GetBestTime(int level)
        {
            if (PlatformerBestTimes == null || level < 1 || level > PlatformerBestTimes.Count)
            {
                return 0f;
            }
            return PlatformerBestTimes[level - 1];
        }

        public void ReportTime(int level, float seconds)
        {
            if (PlatformerBestTimes == null)
            {
                PlatformerBestTimes = new List<float>();
            }
            while (PlatformerBestTimes.Count < level)
            {
                PlatformerBestTimes.Add(0f);
            }
            float prev = PlatformerBestTimes[level - 1];
            if (prev <= 0f || seconds < prev)
            {
                PlatformerBestTimes[level - 1] = seconds;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look<int>(ref PlatformerLevel, "platformerLevel", 1, false);
            Scribe_Values.Look<int>(ref PlatformerMaxLevel, "platformerMaxLevel", 1, false);
            Scribe_Values.Look<int>(ref Coins, "arcadeCoins", 0, false);
            Scribe_Values.Look<int>(ref PlatformerRuns, "platformerRuns", 0, false);
            Scribe_Values.Look<int>(ref ArcadePoints, "arcadePoints", 0, false);
            Scribe_Collections.Look<float>(ref PlatformerBestTimes, "platformerBestTimes", LookMode.Value);
        }
    }
}
