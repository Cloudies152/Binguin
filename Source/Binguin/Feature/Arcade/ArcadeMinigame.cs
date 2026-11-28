using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 街机小游戏基类。
    /// 生命周期：Begin() → 每帧 Update(dt, area) / Draw(area) → GameOver 后停止推进。
    /// 输入由宿主窗口 Window_BinguinArcadeGame 统一转发。
    /// </summary>
    public abstract class ArcadeMinigame
    {
        /// <summary>小游戏 key（用于最高分记录与翻译 key 后缀）</summary>
        public abstract string Key { get; }

        public abstract string NameKey { get; }

        public abstract string DescKey { get; }

        public int Score;

        public bool GameOver;

        /// <summary>通关/结束后是否已经结算奖励</summary>
        public bool Rewarded;

        /// <summary>窗口关闭/切换游戏时清理（停音频、释放资源）</summary>
        public virtual void End()
        {
        }

        /// <summary>重新开局</summary>
        /// <summary>true 表示小游戏自己画结算界面，窗口不再叠一层通用黑框</summary>
        public virtual bool OwnsGameOverScreen
        {
            get { return false; }
        }

        public abstract void Begin();

        /// <summary>每帧推进，dt 为真实时间（秒）</summary>
        public abstract void Update(float dt, Rect area);

        /// <summary>绘制，area 是可用绘制区域</summary>
        public abstract void Draw(Rect area);

        /// <summary>键盘按下</summary>
        public virtual void KeyDown(KeyCode key)
        {
        }

        /// <summary>键盘松开</summary>
        public virtual void KeyUp(KeyCode key)
        {
        }

        /// <summary>鼠标按下，local 为相对 area 左上角的坐标</summary>
        public virtual void MouseDown(Vector2 local, Rect area)
        {
        }

        /// <summary>鼠标移动，local 为相对 area 左上角的坐标</summary>
        public virtual void MouseMove(Vector2 local, Rect area)
        {
        }

        protected static void Fill(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, BaseContent.WhiteTex);
            GUI.color = old;
        }
    }
}
