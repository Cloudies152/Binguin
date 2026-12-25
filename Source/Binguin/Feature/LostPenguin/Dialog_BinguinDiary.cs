// ============================================================================
// 竹松明的日记本窗口 —— 打开图片作为跨页背景，文字覆盖在左右纸页上。
// 底图是用户给的内部书页；封面（透明底）是右上角常驻图标和日记信件图标。
// AI 辅助生成（2026-12-25）。
// ============================================================================

using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Binguin.Feature.LostPenguin
{
    public class Dialog_BinguinDiary : Window
    {
        private int spread = -1;

        public Dialog_BinguinDiary()
        {
            doCloseX = true;
            doCloseButton = false;
            absorbInputAroundWindow = true;
            closeOnAccept = false;
            closeOnCancel = false;
            forcePause = true;
            resizeable = false;
            draggable = true;
            doWindowBackground = true;
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(880f, 800f); }
        }

        private static Texture2D pagesTex;
        private static Texture2D coverTex;

        public static Texture2D PagesTex
        {
            get
            {
                if (pagesTex == null) pagesTex = ContentFinder<Texture2D>.Get("UI/Diary/BinguinDiaryPages", true);
                return pagesTex;
            }
        }

        public static Texture2D CoverTex
        {
            get
            {
                if (coverTex == null) coverTex = ContentFinder<Texture2D>.Get("UI/Diary/BinguinDiaryCover", true);
                return coverTex;
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            GameComponent_BinguinLostPenguin comp = GameComponent_BinguinLostPenguin.Instance;
            if (comp == null)
            {
                Widgets.Label(inRect, "找不到日记。");
                return;
            }

            int pageCount = comp.PageCount;
            int maxSpread = pageCount <= 0 ? 0 : (pageCount - 1) / 2;
            if (spread < 0 || spread > maxSpread) spread = maxSpread;

            float bookW = inRect.width;
            float bookH = bookW * 0.75f;
            Rect bookRect = new Rect(inRect.x, inRect.y, bookW, bookH);

            if (PagesTex != null)
            {
                Widgets.DrawTextureFitted(bookRect, PagesTex, 1f);
            }
            else
            {
                Widgets.DrawBoxSolid(bookRect, new Color(0.92f, 0.95f, 0.9f, 1f));
            }

            int leftIndex = spread * 2;
            int rightIndex = leftIndex + 1;

            // 纸页上的文字区（对应底图的左右页）。字体选小号让每页能放下几段字。
            // 左页上方有花朵/标签，文字从更靠下的位置开始，避免第一行压在花上。
            Rect leftRect = new Rect(bookRect.x + bookRect.width * 0.092f,
                bookRect.y + bookRect.height * 0.205f,
                bookRect.width * 0.365f, bookRect.height * 0.665f);
            Rect rightRect = new Rect(bookRect.x + bookRect.width * 0.545f,
                bookRect.y + bookRect.height * 0.145f,
                bookRect.width * 0.365f, bookRect.height * 0.725f);

            DrawPage(leftRect, comp, leftIndex, pageCount);
            DrawPage(rightRect, comp, rightIndex, pageCount);

            // —— 底部翻页栏 ——
            float footerY = bookRect.yMax + 6f;
            if (pageCount > 0)
            {
                if (spread > 0)
                {
                    if (Widgets.ButtonText(new Rect(inRect.x, footerY, 120f, 34f), "上一页"))
                    {
                        spread--;
                    }
                }
                if (spread < maxSpread)
                {
                    if (Widgets.ButtonText(new Rect(inRect.x + 128f, footerY, 120f, 34f), "下一页"))
                    {
                        spread++;
                    }
                }
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(inRect.x + 260f, footerY, inRect.width - 260f, 34f),
                    "第 " + (spread * 2 + 1) + " - " + Mathf.Min(pageCount, spread * 2 + 2) + " 页 / 共 " + pageCount + " 页");
                Text.Anchor = TextAnchor.UpperLeft;
            }
            else
            {
                Widgets.Label(new Rect(inRect.x, footerY, inRect.width, 34f), "日记还没有写下第一页。");
            }

            // —— 60 页后的选项：可以选择留下或离开 ——
            float choiceY = footerY + 48f;
            if (comp.EndingAvailable && !comp.EndingChosen)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(inRect.x, choiceY, inRect.width, 24f), "最后一页已经写满。你愿意让竹松明留下吗？");
                Text.Anchor = TextAnchor.UpperLeft;

                float half = inRect.width * 0.5f;
                if (Widgets.ButtonText(new Rect(inRect.x + 60f, choiceY + 30f, half - 120f, 40f), "让她留下"))
                {
                    comp.ChooseEnding(true);
                    Close();
                }
                if (Widgets.ButtonText(new Rect(inRect.x + half + 60f, choiceY + 30f, half - 120f, 40f), "让她离开"))
                {
                    comp.ChooseEnding(false);
                    Close();
                }
            }
            else if (comp.EndingChosen && !comp.ReplyDone)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(inRect.x, choiceY, inRect.width, 24f), "你已经在最后一页写下了决定。明天早上，会收到竹松明的回信。");
                Text.Anchor = TextAnchor.UpperLeft;
            }
            else if (comp.ReplyDone)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(inRect.x, choiceY, inRect.width, 24f), "这本日记已经写满了。");
                Text.Anchor = TextAnchor.UpperLeft;
            }
        }

        private void DrawPage(Rect rect, GameComponent_BinguinLostPenguin comp, int index, int pageCount)
        {
            if (index < 0 || index >= pageCount || index >= comp.PageTexts.Count)
            {
                return;
            }
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = true;
            GUI.color = new Color(0.16f, 0.20f, 0.17f, 1f);
            Widgets.Label(rect, comp.PageTexts[index].Trim());
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = true;

            // 页码写在纸页下方（不覆盖正文）
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.25f, 0.32f, 0.27f, 0.8f);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(new Rect(rect.x, rect.yMax - 4f, rect.width, 22f), "— 第 " + (index + 1) + " 页 —");
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
        }
    }
}
