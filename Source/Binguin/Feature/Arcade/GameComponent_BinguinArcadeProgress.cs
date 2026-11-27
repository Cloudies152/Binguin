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

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look<int>(ref PlatformerLevel, "platformerLevel", 1, false);
            Scribe_Values.Look<int>(ref PlatformerMaxLevel, "platformerMaxLevel", 1, false);
            Scribe_Values.Look<int>(ref Coins, "arcadeCoins", 0, false);
            Scribe_Values.Look<int>(ref PlatformerRuns, "platformerRuns", 0, false);
        }
    }
}
