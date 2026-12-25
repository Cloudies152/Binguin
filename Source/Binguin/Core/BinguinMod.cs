// ============================================================================
// Mod 入口类 + Mod 选项（设置）界面
//   · ★★★ 2026-10-09【改用原版身形 / 脸版】：
//     "女性身形 4 / 5 切换"这一整套已经**去掉** —— 因为本版的身体贴图
//     直接指向原版（Naked_Female / Naked_Thin），不存在自绘的两套身形。
//     对应的 `Source/BinguinBodySwitch.cs` 已删除，所以这里不能再引用
//     `BinguinBodySwitch.RefreshAll()`（否则编译不过）。
// ============================================================================

using System;
using UnityEngine;
using Verse;
using RimWorld;

using Binguin.Helper;
using Binguin.Feature.Band;
using Binguin.Feature.Arcade;

namespace Binguin.Core
{
    public class BinguinSettings : ModSettings
    {
        /// <summary>
        /// ★★ 尚方宝剑【远程斩击】测试开关（2026-10-06 用户需求）。
        ///
        /// 用户原文：「注意，远程斩击是测试玩法，要在 mod 选项打开，常态只能用于近战」。
        ///   · false（默认）⇒ 尚方宝剑是**纯近战**武器（面板 30 钝击 / 冷却 0.7s）
        ///   · true          ⇒ 额外获得技能「天顶鱼斩」：14 条鱼轮流远程斩击
        ///
        /// ★ 为什么做成选项而不是直接给：远程斩击每秒 14 次、带范围伤害 + 冰爆，
        ///   属于测试性质的超规格玩法，会让普通存档失衡。
        /// ★ 开关是**即时生效**的：`CompBinguinVoidSword.CompGetEquippedGizmosExtra`
        ///   每帧都重新判断，所以场上已装备的剑也会立刻加上/去掉技能按钮。
        /// </summary>
        public bool enableVoidStrike = false;

        /// <summary>
        /// ★★ 2026-10-22 新增：主线程预绘制兼容补丁（左爻 2026-10-22 加的
        /// `Patch_BinguinMainThreadPreDraw`）的开关。
        ///
        /// 背景：1.7 的绘制先在主线程 `EnsureInitialized`，再在工作线程并行
        /// `ParallelPreDraw`；作者日志里出现过这条并行链上的并发集合异常。
        /// 那个补丁把冰鹅族实体的预绘制挪到主线程来回避 —— 但它自己标注
        /// **根因未确认、未实测**，而它 hook 的是全局 `Thing.DynamicDrawPhase`，
        /// 一旦和第三方绘制补丁（ChezhouLib / HAR 的线程局部上下文）发生
        /// 锁顺序冲突，表现就是**画面卡死**。
        /// ⇒ 默认 **关闭**（出问题可以先怀疑这里）；需要时在 Mod 选项里打开。
        /// </summary>
        public bool enableMainThreadPreDraw = false;

        /// <summary>右上角竹松明的日记本悬浮窗。第一次完成『留下/离开』后自动关闭并写盘，可在 Mod 选项重新打开。</summary>
        public bool showDiaryBook = true;

        /// <summary>音游 4 个键位（可在 Mod 选项里循环切换）</summary>
        public KeyCode rhythmKey0 = KeyCode.D;
        public KeyCode rhythmKey1 = KeyCode.F;
        public KeyCode rhythmKey2 = KeyCode.J;
        public KeyCode rhythmKey3 = KeyCode.K;

        /// <summary>音游判定偏移（秒），正值让判定整体延后</summary>
        public float rhythmOffset = 0f;

        /// <summary>音游下落速度倍率</summary>
        public float rhythmSpeed = 1f;

        /// <summary>音游难度：0=简单 1=普通 2=困难</summary>
        public int rhythmDifficulty = 1;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look<bool>(ref enableVoidStrike, "enableVoidStrike", false, false);
            Scribe_Values.Look<bool>(ref enableMainThreadPreDraw, "enableMainThreadPreDraw", false, false);
            Scribe_Values.Look<bool>(ref showDiaryBook, "showDiaryBook", true, false);
            Scribe_Values.Look<KeyCode>(ref rhythmKey0, "rhythmKey0", KeyCode.D, false);
            Scribe_Values.Look<KeyCode>(ref rhythmKey1, "rhythmKey1", KeyCode.F, false);
            Scribe_Values.Look<KeyCode>(ref rhythmKey2, "rhythmKey2", KeyCode.J, false);
            Scribe_Values.Look<KeyCode>(ref rhythmKey3, "rhythmKey3", KeyCode.K, false);
            Scribe_Values.Look<float>(ref rhythmOffset, "rhythmOffset", 0f, false);
            Scribe_Values.Look<float>(ref rhythmSpeed, "rhythmSpeed", 1f, false);
            Scribe_Values.Look<int>(ref rhythmDifficulty, "rhythmDifficulty", 1, false);
        }
    }

    public class BinguinMod : Mod
    {
        private Vector2 settingsScroll;
        public static BinguinSettings Settings;

        public BinguinMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<BinguinSettings>();
            BinguinLogUtility.Log("原版身形版：DLL 已加载：" + GetType().Assembly.FullName);
        }

        public override string SettingsCategory()
        {
            return "Binguin_Interface_001".Translate().ToString();
        }

        private static readonly KeyCode[] KeyCandidates =
        {
            KeyCode.D, KeyCode.F, KeyCode.J, KeyCode.K,
            KeyCode.A, KeyCode.S, KeyCode.G, KeyCode.H,
            KeyCode.L, KeyCode.Semicolon, KeyCode.Comma, KeyCode.Period,
            KeyCode.LeftArrow, KeyCode.DownArrow, KeyCode.UpArrow, KeyCode.RightArrow,
            KeyCode.Keypad1, KeyCode.Keypad2, KeyCode.Keypad3, KeyCode.Keypad4
        };

        private static KeyCode CycleKey(Listing_Standard ls, string label, KeyCode current)
        {
            if (!ls.ButtonText(label + "：" + current.ToString()))
            {
                return current;
            }
            int idx = 0;
            for (int i = 0; i < KeyCandidates.Length; i++)
            {
                if (KeyCandidates[i] == current)
                {
                    idx = i;
                    break;
                }
            }
            return KeyCandidates[(idx + 1) % KeyCandidates.Length];
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            // ★ 2026-11-29：条目越来越多，低分辨率下末尾按钮会超出窗口 → 加滚动容器
            Rect viewRect = new Rect(0f, 0f, inRect.width - 20f, 1500f);
            Widgets.BeginScrollView(inRect, ref settingsScroll, viewRect);
            Listing_Standard ls = new Listing_Standard();
            ls.Begin(viewRect);
            ls.Label("Binguin_Interface_002".Translate().ToString());
            ls.Gap(2f);
            ls.Label("Binguin_Interface_003".Translate().ToString());
            ls.Label("Binguin_Interface_004".Translate().ToString());

            ls.GapLine();
            ls.Gap(6f);
            ls.Label("Binguin_Interface_005".Translate().ToString());
            ls.Gap(4f);
            // ★ 用户需求：远程斩击属于测试玩法，默认关闭，常态只能近战
            bool beforeVoid = Settings.enableVoidStrike;
            ls.CheckboxLabeled("Binguin_Interface_006".Translate().ToString(),
                ref Settings.enableVoidStrike,
                "Binguin_Interface_007".Translate().ToString()
                + "Binguin_Interface_008".Translate().ToString()
                + "Binguin_Interface_009".Translate().ToString()
                + "Binguin_Interface_010".Translate().ToString());
            if (beforeVoid != Settings.enableVoidStrike)
            {
                // 即时生效：不需要重开存档。场上已装备的剑会在下一帧刷新技能按钮。
                BinguinLogUtility.Log("尚方宝剑远程斩击 = " + (Settings.enableVoidStrike ? "开" : "关"));
            }
            ls.GapLine();
            ls.Gap(6f);
            ls.Label("Binguin_Interface_045".Translate().ToString());
            ls.Gap(4f);
            bool beforePreDraw = Settings.enableMainThreadPreDraw;
            ls.CheckboxLabeled("Binguin_Interface_046".Translate().ToString(),
                ref Settings.enableMainThreadPreDraw,
                "Binguin_Interface_047".Translate().ToString());
            if (beforePreDraw != Settings.enableMainThreadPreDraw)
            {
                BinguinLogUtility.Log("主线程预绘制兼容补丁 = "
                    + (Settings.enableMainThreadPreDraw ? "开" : "关"));
            }
            ls.GapLine();
            ls.Gap(6f);
            ls.CheckboxLabeled("显示竹松明的日记本悬浮窗（右上角）", ref Settings.showDiaryBook,
                "关闭后右上角不再显示日记本。第一次完成竹松明的去留选择后会自动关闭；想再看可以在 Mod 选项重新打开。");
            ls.GapLine();
            ls.Gap(6f);
            ls.Label("Binguin_Interface_011".Translate().ToString());
            ls.Gap(4f);
            ls.Label("Binguin_Interface_012".Translate().ToString());
            ls.Label("Binguin_Interface_013".Translate().ToString());
            ls.Gap(4f);

            if (ls.ButtonText("Binguin_Interface_014".Translate().ToString()))
            {
                BinguinUserSongs.OpenFolder();
            }
            if (ls.ButtonText("Binguin_Interface_015".Translate().ToString()))
            {
                BinguinUserSongs.Rescan();
            }

            ls.Gap(4f);
            ls.Label("Binguin_Interface_016".Translate().ToString() + BinguinUserSongs.LoadedNames.Count + "Binguin_Interface_017".Translate().ToString());
            ls.Label("Binguin_Interface_018".Translate().ToString() + BinguinUserSongs.LastResult);
            ls.Label("Binguin_Interface_019".Translate().ToString() + (BinguinUserSongs.FolderPath.NullOrEmpty()
                ? "Binguin_Interface_020".Translate().ToString() : BinguinUserSongs.FolderPath));

            ls.GapLine();
            ls.Gap(6f);
            ls.Label("Binguin_Arcade_Keybinds".Translate().ToString());
            Settings.rhythmKey0 = CycleKey(ls, "Binguin_Arcade_Key0".Translate().ToString(), Settings.rhythmKey0);
            Settings.rhythmKey1 = CycleKey(ls, "Binguin_Arcade_Key1".Translate().ToString(), Settings.rhythmKey1);
            Settings.rhythmKey2 = CycleKey(ls, "Binguin_Arcade_Key2".Translate().ToString(), Settings.rhythmKey2);
            Settings.rhythmKey3 = CycleKey(ls, "Binguin_Arcade_Key3".Translate().ToString(), Settings.rhythmKey3);

            Rect offRect = ls.GetRect(26f);
            Settings.rhythmOffset = Widgets.HorizontalSlider(offRect, Settings.rhythmOffset, -0.2f, 0.2f, false,
                "Binguin_Arcade_Offset".Translate((Settings.rhythmOffset * 1000f).ToString("0")));
            Rect spdRect = ls.GetRect(26f);
            Settings.rhythmSpeed = Widgets.HorizontalSlider(spdRect, Settings.rhythmSpeed, 0.6f, 2.4f, false,
                "Binguin_Arcade_Speed".Translate(Settings.rhythmSpeed.ToString("0.0")));

            ls.GapLine();
            ls.Gap(6f);
            ls.Label("Binguin_Arcade_SongFolder".Translate().ToString());
            if (ls.ButtonText("Binguin_Arcade_OpenSongFolder".Translate().ToString()))
            {
                BinguinRhythmSongs.OpenFolder();
            }
            if (ls.ButtonText("Binguin_Arcade_RescanSongs".Translate().ToString()))
            {
                BinguinRhythmSongs.Rescan();
            }
            ls.Label("Binguin_Arcade_SongStatus".Translate().ToString() + BinguinRhythmSongs.LastResult);
            ls.Label("Binguin_Arcade_SongFolderPath".Translate().ToString() + BinguinRhythmSongs.FolderPath);

            ls.End();
            Widgets.EndScrollView();
        }
    }
}
