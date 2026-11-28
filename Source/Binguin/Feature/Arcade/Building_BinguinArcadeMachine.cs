using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 冰鹅游戏机。
    /// 通电后提供「玩游戏机」按钮，打开小游戏选择窗口。
    /// </summary>
    public class Building_BinguinArcadeMachine : Building
    {
        public bool HasPower
        {
            get
            {
                CompPowerTrader power = GetComp<CompPowerTrader>();
                return power == null || power.PowerOn;
            }
        }

        private static Texture2D menuIcon;

        private static Texture2D MenuIcon
        {
            get
            {
                if (menuIcon == null)
                {
                    menuIcon = ContentFinder<Texture2D>.Get(
                        "Things/Building/Joy/Binguin/ArcadeMachine_MenuIcon", false);
                }
                return menuIcon;
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
            {
                yield return g;
            }

            Command_Action play = new Command_Action();
            play.defaultLabel = "Binguin_Arcade_Play".Translate();
            play.defaultDesc = "Binguin_Arcade_PlayDesc".Translate();
            play.icon = MenuIcon;
            play.action = delegate
            {
                Find.WindowStack.Add(new Dialog_BinguinArcadeMenu(this));
            };
            if (!HasPower)
            {
                play.Disable("Binguin_Arcade_NoPower".Translate());
            }
            yield return play;
        }
    }
}
