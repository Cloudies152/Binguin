// ============================================================================
// 冰鹅族支线任务【迷途的企鹅】—— 竹松明、日记本、60页结局
// 2026-12-25 用户需求；AI 辅助生成。
//
// 流程：
//   · 玩家与和平派冰鹅的关系为中立/友善时，自动发出一次正式任务；
//   · 接受后，女性冰鹅「竹松明」来到殖民地，固定社交 0、艺术 12+，
//     固定特性：易碎的共鸣、神经质、善良（易碎的共鸣见下面的心情补丁）；
//   · 日记接取后的第 1~5 次 23:00 固定写五篇；之后在 23:00 写殖民地事件
//     （死亡/他人结婚/自己结婚/飞船启动/各种族第一印象/日常），每类只写一次；
//   · 满 60 页后，玩家在日记本里选择“留下”或“离开”；次日 6:00 收到回信；
//       留下 → 神经质换成工作勤奋（原版 Industriousness 2 级），社交 +10；
//       离开 → 她离开地图，并标记下一次黑衣人事件由她穿着极佳威灵装甲、
//              手持冰鹅族突击步枪回到殖民地。
//
// ★ 日记文字是直接写的中文原文（用户定稿口吻），没有走 Keyed 翻译。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

using Binguin.Helper;
using Binguin.Core;

namespace Binguin.Feature.LostPenguin
{
    public class GameComponent_BinguinLostPenguin : GameComponent
    {
        public const string QuestTag = "BinguinLostPenguin";
        public const int GoalPages = 60;

        public Pawn zhu;
        private bool accepted;
        private bool ended;
        private bool endingAvailable;
        private bool offerOpen;
        private bool pendingBlackReplacement;
        private bool replyDone;
        private int endingChoice;          // 0=未选，1=留下，2=离开
        private int endingChoiceDay = -1;
        private int dailyWrites;
        private int lastWriteDay = -2;
        private int nextOfferDay;
        private int nextRoutineDay;

        private List<string> pageTexts = new List<string>();
        private List<string> seenTypes = new List<string>();
        private List<string> pendingTexts = new List<string>();
        private List<int> knownColonistIds = new List<int>();

        private static readonly string[] RoutineBodies = new string[]
        {
            "早上在门口捡到一颗白石子。对着光看，里面有一道细细的灰色纹路。我把它放进装石头的铁盒里，和那颗像月牙的放在一起。",
            "雪落在袖口上，化成很小的一点水。我画了一片雪花，还没画完，它就消失了。",
            "厨房的汤有点咸。有人说“今天盐放多了”，还是喝完了。我偷偷多添了半碗。",
            "医务室的创可贴是企鹅图案的。剩下最后一片。我没舍得用，夹进日记本里。",
            "两个孩子在院子里追跑，鞋底踩得雪咯吱响。我站在门口，一直看到他们被大人叫回去。",
            "田垄边冒出一棵很小的绿芽。我怕雪把它压住，蹲在那里看了好久。",
            "今天吃到了烤土豆。皮上有一块焦黑，我把它剥下来，先放在手心里吹凉。",
            "晾衣绳上少了一只袜子。风很大，它不知道会被吹到哪里去。我也抬头找了很久。",
            "有人坐在窗边，什么也没做。我本来想走开，最后还是在他旁边的凳子上坐下了。",
            "栏里的羊驼把鼻子凑到我的袖口。它闻了闻，又慢吞吞地退回去。我手心有点痒。",
            "下雨了。屋檐的水珠一颗一颗掉在石板上。我数到五十，有一颗正好落在我的鞋尖。",
            "木工房的声音一直没停。刨花落在地上，卷成小圈。我捡了一个，形状像没说完的话。",
            "晚上有人弹琴。弹到一半停住了，过了一会儿，又从同一个地方重新开始。",
            "研究台边的灯亮到很晚。纸上画着我认不得的图。我给他们添了一壶热水，没有人发现，我也没有说。",
            "今天画画的时候，手一抖，把红色的颜料弄到了纸上。那片红后来变成了一朵花。我看了它很久。",
            "夜里抬头，看见了一颗很亮的星。云过来以后，它就不见了。我想，它明天还会在那里吧。",
            "火堆噼啪响。有人讲了一个笑话，我没听懂，只看见对面的孩子笑得差点从凳子上滑下来。",
            "棉衣的帽子太大了，一低头就盖住眼睛。有人说这样像一颗裹起来的糖。我没反驳。",
            "商队带来了很多亮晶晶的小东西。我在一个装羽毛的盒子前站了很久，最后买了一颗蓝色的扣子。",
            "今天有人过生日。蛋糕上的奶油抹得不太平。我分到的那一块，上面正好有一颗草莓。",
            "有人吵架了。声音很大，我把耳朵捂住，还是能听见。后来我躲在屋檐下，不知道能做什么。",
            "傍晚的时候，他们中的一个人去道歉了。另一个先别过脸，过了一会儿又递过去一碗饭。",
            "有人被抬进了医务室。血蹭在门框上。我在外面站了很久，手心全是汗。",
            "守夜的人打了个哈欠。我给他倒了一杯热水。他说谢谢，我摇了一下头，又觉得应该点头。",
            "墓地旁边开了一朵很小的花。我蹲下来看了一会儿。风有点凉，我把围巾拉高了一点。",
            "草丛里有亮亮的小虫。我伸出手，它就飞走了。我沿着草走了几步，又看见了一只。",
            "屋顶漏了雨。一个人爬上去补，我在下面递东西。他每拿一样，我就在心里数一下。",
            "果园里很甜。我摘了一个掉在地上的果子，擦干净，放进了口袋里。",
            "有人把野花插进空药瓶里。瓶子放在窗台上，花瓣被风吹得一抖一抖的。",
            "早上起了大雾。我走到院子中央，回头的时候已经看不清房门了。原来迷路不一定要去很远的地方。",
            "有人出门了。门口的人一遍一遍说“路上小心”。走出好远，我还能听见。",
            "出门的人回来时带着土。袋子里放着几颗不认识的石头。我分到一颗，像一颗小小的星星。",
            "今天又听见有人过生日。蜡烛点起来的时候，大家都静了一下，然后是笑声。",
            "半夜打雷。我把被子拉到鼻子上，数着雷声之间的间隔。数着数着，天就亮了。",
            "屋檐下挂了一串风铃。它响的时候，我想起家那边的冰，也想起今天中午那碗汤的热气。",
            "昨晚梦见自己站在一块很大的雪地上。远处有人喊我的名字。我跑过去，却一直跑不到。醒来枕头有点湿。",
            "画了一整天的光。把画挂起来以后，才发现窗户正对着那幅画。",
            "白色的颜料只剩一点了。我拿水把它调稀，画完了一整片雪。",
            "旧信在抽屉最里面。纸已经发黄了。读完以后，我按原来的折痕折好，放回同一个角落。",
            "一只冰鹅低头梳理胸前的羽毛。掉下来的绒毛落在雪里，我捡起来，编进了绳子里。",
            "今天想起故乡的冰面。想起脚踩上去的声响。这里的雪不一样，踩下去软软的，有脚印。",
            "有个孩子长高了一点。去年他够不到门把手，现在已经可以了。我比了一下，刚好到我的肩膀。",
            "夜里很冷，汤冒着白气。我捧着碗，手指被烫得有点红。",
            "有人把旧布裁成小旗，挂在门口。风一吹，它们就一起朝一个方向飘。",
            "椅子的一条腿有点晃。有人垫了一小块木片。再坐上去的时候，不晃了。",
            "地里的草长得比苗还快。我蹲下去拔了几根。指甲缝里全是黑土，洗了很久才洗掉。",
            "有人砌墙，砖块对齐了又歪，歪了又重来。我在旁边帮他数，数到第二十块的时候，他终于没有再挪。",
            "桌子上放着一只用木头刻的小鸟。翅膀不太对称。我拿起来摸了摸，又轻轻放了回去。",
            "商队要走了。有人换到一只哨子。他吹了一下，声音很尖，惊起了树上的两只鸟。",
            "读了一首短诗。我把它抄在纸边。抄到一半，忽然想到一句自己的，赶紧写在下面。",
            "给朋友画像。他说“一点也不像”。我说“对不起”。他把画折好，放进了胸前的口袋。",
            "雪停以后，窗台上有一道很亮的光。我把手放在那里，过了一会儿，手背变暖了。",
            "今天我笑了很多次。笑到一半，又突然想哭。我把两种感觉都写下来，写在同一行。",
            "炉火快灭了。有人拿钳子拨了拨，火星跳出来，落在炉边的石板上，亮了一下就暗了。",
            "洗画笔的水变成了灰绿色。我换了一碗清水，把笔尖一根一根理开。",
            "屋檐下挂着的冰开始滴水。一滴，两滴。春天也许还远，但我开始等了。",
            "已经很晚了。隔壁还有人翻身的声音。我睁着眼，把今天听见的声音在脑子里过了一遍。",
            "心里有个很吵的地方。像有人在反复拉一段弹错的弦。我试着不去听它，可它还在那里。",
            "重新拿起笔的时候，先在纸上画了一个小小的圆。那是今天捡到的石子。旁边，我留了很大一块空白。"
        };

        public static GameComponent_BinguinLostPenguin Instance
        {
            get
            {
                if (Verse.Current.Game == null) return null;
                return Verse.Current.Game.GetComponent<GameComponent_BinguinLostPenguin>();
            }
        }

        public IList<string> PageTexts { get { return pageTexts; } }
        public bool DiaryVisible { get { return accepted && (BinguinMod.Settings == null || BinguinMod.Settings.showDiaryBook); } }
        public int PageCount { get { return pageTexts.Count; } }
        public bool EndingAvailable { get { return endingAvailable; } }
        public bool EndingChosen { get { return endingChoice != 0; } }
        public bool Ended { get { return ended; } }
        public bool ReplyDone { get { return replyDone; } }
        public Pawn Zhu { get { return zhu; } }

        public GameComponent_BinguinLostPenguin(Game game) : base()
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref zhu, "binguinLostPenguinZhu");
            Scribe_Values.Look(ref accepted, "binguinLostPenguinAccepted", false);
            Scribe_Values.Look(ref ended, "binguinLostPenguinEnded", false);
            Scribe_Values.Look(ref endingAvailable, "binguinLostPenguinEndingAvailable", false);
            Scribe_Values.Look(ref offerOpen, "binguinLostPenguinOfferOpen", false);
            Scribe_Values.Look(ref pendingBlackReplacement, "binguinLostPenguinPendingBlack", false);
            Scribe_Values.Look(ref replyDone, "binguinLostPenguinReplyDone", false);
            Scribe_Values.Look(ref endingChoice, "binguinLostPenguinChoice", 0);
            Scribe_Values.Look(ref endingChoiceDay, "binguinLostPenguinChoiceDay", -1);
            Scribe_Values.Look(ref dailyWrites, "binguinLostPenguinDailyWrites", 0);
            Scribe_Values.Look(ref lastWriteDay, "binguinLostPenguinLastWriteDay", -2);
            Scribe_Values.Look(ref nextOfferDay, "binguinLostPenguinNextOfferDay", 0);
            Scribe_Values.Look(ref nextRoutineDay, "binguinLostPenguinNextRoutineDay", 0);
            Scribe_Collections.Look(ref pageTexts, "binguinLostPenguinPages", LookMode.Value);
            Scribe_Collections.Look(ref seenTypes, "binguinLostPenguinSeen", LookMode.Value);
            Scribe_Collections.Look(ref pendingTexts, "binguinLostPenguinPending", LookMode.Value);
            Scribe_Collections.Look(ref knownColonistIds, "binguinLostPenguinKnownColonists", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (pageTexts == null) pageTexts = new List<string>();
                if (seenTypes == null) seenTypes = new List<string>();
                if (pendingTexts == null) pendingTexts = new List<string>();
                if (knownColonistIds == null) knownColonistIds = new List<int>();
            }
        }

        public bool IsAccepted { get { return accepted; } }

        public void DebugForceOffer()
        {
            nextOfferDay = 0;
            offerOpen = false;
        }

        public void DebugWriteOnePage()
        {
            if (!accepted || ended || pageTexts.Count >= GoalPages) return;
            if (dailyWrites < 5)
            {
                int n = dailyWrites + 1;
                dailyWrites = n;
                RecordPage("intro_" + n, IntroBody(n));
            }
            else
            {
                QueueRoutine();
                FlushPending();
            }
        }

        public void DebugForceReplyNow()
        {
            if (endingChoice == 0) return;
            endingChoiceDay = CurrentDay() - 1;
        }

        public void DebugFillDiary()
        {
            while (pageTexts.Count < GoalPages)
            {
                int before = pageTexts.Count;
                DebugWriteOnePage();
                if (pageTexts.Count == before) break;
            }
        }

        // ----------------------------- 右上角日记本图标 -----------------------------

        public override void GameComponentOnGUI()
        {
            if (!accepted || Verse.Current.Game == null) return;
            if (BinguinMod.Settings == null || !BinguinMod.Settings.showDiaryBook) return;
            if (Find.WindowStack != null && Find.WindowStack.IsOpen(typeof(Dialog_BinguinDiary))) return;
            Texture2D tex = Dialog_BinguinDiary.CoverTex;
            if (tex == null) return;

            float w = 64f;
            float h = w * 367f / 256f;
            float x = UI.screenWidth - w - 12f;
            float y = 78f;
            try
            {
                if (Find.LetterStack != null) y = Mathf.Max(y, Find.LetterStack.LastTopY + 6f);
            }
            catch (Exception)
            {
            }
            if (y > UI.screenHeight - h - 20f) y = 78f;
            Rect r = new Rect(x, y, w, h);
            if (Event.current.type == EventType.Repaint)
            {
                Widgets.DrawTextureFitted(r, tex, 1f);
            }
            if (Widgets.ButtonInvisible(r))
            {
                Find.WindowStack.Add(new Dialog_BinguinDiary());
            }
            TooltipHandler.TipRegion(r, "竹松明的日记\n已写 " + pageTexts.Count + " / " + GoalPages + " 页\n点击打开");
        }

        // ----------------------------- 主循环 -----------------------------

        public override void GameComponentTick()
        {
            if (Verse.Current.Game == null || Find.TickManager == null) return;
            if (Find.TickManager.TicksGame % 250 != 0) return;

            if (!accepted)
            {
                TickQuestOffer();
                return;
            }
            if (ended) return;
            if (zhu == null || zhu.Dead || zhu.Destroyed)
            {
                if (!endingAvailable) EndQuest(QuestEndOutcome.Fail);
                return;
            }

            Map map = Find.AnyPlayerHomeMap;
            if (map == null) return;
            int day;
            int hour;
            try
            {
                day = (int)(Find.TickManager.TicksAbs / GenDate.TicksPerDay);
                hour = GenLocalDate.HourInteger(map);
            }
            catch (Exception)
            {
                return;
            }

            // 飞船进入倒计时后，游戏马上会结束，等不到下一个 23 点；这一件即时落笔。
            if (ShipCountdown.CountingDown && !HasSeen("ship_launch"))
            {
                AddPending("ship_launch", BuildShipLaunchBody());
            }

            if (endingChoice != 0 && !replyDone)
            {
                if (day > endingChoiceDay && hour >= 6)
                {
                    ApplyEndingReply();
                }
                return;
            }

            if (hour == 23 && day != lastWriteDay)
            {
                lastWriteDay = day;
                OnDailyWrite(day);
            }
        }

        private void TickQuestOffer()
        {
            if (ended) return;
            if (offerOpen)
            {
                Quest q = FindOurQuest();
                if (q == null)
                {
                    offerOpen = false;
                    nextOfferDay = CurrentDay() + 10;
                    return;
                }
                if (q.State == QuestState.Ongoing)
                {
                    offerOpen = false;
                    AcceptQuest(q);
                    return;
                }
                if (q.State != QuestState.NotYetAccepted)
                {
                    offerOpen = false;
                    nextOfferDay = CurrentDay() + 10;
                }
                return;
            }

            if (Find.AnyPlayerHomeMap == null) return;
            int day = CurrentDay();
            if (day < nextOfferDay) return;

            Faction faction = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail("Binguin"));
            if (faction == null || faction.defeated) return;
            FactionRelationKind relation = faction.PlayerRelationKind;
            if (relation != FactionRelationKind.Neutral && relation != FactionRelationKind.Ally) return;

            OfferQuest();
        }

        private static int CurrentDay()
        {
            return (int)(Find.TickManager.TicksAbs / GenDate.TicksPerDay);
        }

        private static Quest FindOurQuest()
        {
            List<Quest> list = Find.QuestManager.QuestsListForReading;
            for (int i = 0; i < list.Count; i++)
            {
                Quest q = list[i];
                if (q == null || q.tags == null) continue;
                if (!q.tags.Contains(QuestTag)) continue;
                if (q.State == QuestState.NotYetAccepted || q.State == QuestState.Ongoing) return q;
            }
            return null;
        }

        private void OfferQuest()
        {
            try
            {
                Quest q = new Quest();
                q.root = DefDatabase<QuestScriptDef>.GetNamedSilentFail("Binguin_LostPenguinQuest");
                q.name = "迷途的企鹅";
                q.description = "一位迷途的冰鹅画家想在殖民地停留。她会带着一本日记，慢慢写下这里的人和事。当日记写满六十页时，请你听她说出最后的选择。\n\n（可在 Mod 选项里关闭或重新打开右上角的日记本悬浮窗。）";
                q.points = 0f;
                q.hidden = false;
                if (q.tags == null) q.tags = new List<string>();
                q.tags.Add(QuestTag);
                q.appearanceTick = Find.TickManager.TicksGame;
                q.acceptanceExpireTick = Find.TickManager.TicksGame + 15 * GenDate.TicksPerDay;
                q.SetNotYetAccepted();
                Find.QuestManager.Add(q);
                q.PostAdded();
                QuestUtility.SendLetterQuestAvailable(q, null);
                offerOpen = true;
                BinguinLogUtility.Log("已发出支线任务【迷途的企鹅】。", isDebug: false);
            }
            catch (Exception e)
            {
                nextOfferDay = CurrentDay() + 3;
                BinguinLogUtility.Log("发出【迷途的企鹅】任务失败：" + e, severity: 2, isDebug: false);
            }
        }

        private void AcceptQuest(Quest q)
        {
            try
            {
                Map map = Find.AnyPlayerHomeMap;
                if (map == null)
                {
                    EndingFailSafe(q, "没有玩家主地图");
                    return;
                }
                accepted = true;
                dailyWrites = 0;
                lastWriteDay = -2;
                nextRoutineDay = 0;
                pageTexts.Clear();
                seenTypes.Clear();
                pendingTexts.Clear();
                EndingReset();

                zhu = GenerateZhu(map);
                if (zhu == null)
                {
                    EndingFailSafe(q, "生成竹松明失败");
                    return;
                }
                IntVec3 cell;
                if (!TryFindEntryCell(map, out cell))
                {
                    EndingFailSafe(q, "找不到入口格");
                    zhu = null;
                    return;
                }
                GenSpawn.Spawn(zhu, cell, map);

                // 接受那一刻的殖民地名单，之后少了谁就知道是死亡。
                knownColonistIds.Clear();
                List<Pawn> alive = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive;
                for (int i = 0; i < alive.Count; i++)
                {
                    Pawn p = alive[i];
                    if (p != null && p.IsColonist && p != zhu && !p.Dead)
                    {
                        knownColonistIds.Add(p.thingIDNumber);
                    }
                }

                Find.LetterStack.ReceiveLetter("迷途的企鹅", "竹松明加入了殖民地。\n\n右上角会出现她的日记本；从今晚起，她会在日记里写下自己的所见所想。", LetterDefOf.PositiveEvent);
                BinguinLogUtility.Log("已接受【迷途的企鹅】，竹松明加入殖民地。", isDebug: false);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("接受【迷途的企鹅】时出错：" + e, severity: 2, isDebug: false);
            }
        }

        private static void EndingFailSafe(Quest q, string reason)
        {
            BinguinLogUtility.Log("【迷途的企鹅】接受失败：" + reason, severity: 1, isDebug: false);
            try
            {
                if (q != null && q.State == QuestState.Ongoing) q.End(QuestEndOutcome.Fail, true, true);
            }
            catch (Exception)
            {
            }
        }

        private static Pawn GenerateZhu(Map map)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("Binguin_Colonist");
            if (kind == null)
            {
                BinguinLogUtility.Log("找不到 PawnKindDef Binguin_Colonist，无法生成竹松明。", severity: 1, isDebug: false);
                return null;
            }
            PawnGenerationRequest req = new PawnGenerationRequest(kind, Faction.OfPlayer);
            req.FixedGender = Gender.Female;
            req.ForceGenerateNewPawn = true;
            req.CanGeneratePawnRelations = false;
            Pawn pawn = PawnGenerator.GeneratePawn(req);
            if (pawn == null) return null;

            pawn.Name = new NameSingle("竹松明");

            // 固定特性：先清掉随机特性，再加三条指定的。
            if (pawn.story != null && pawn.story.traits != null)
            {
                List<Trait> old = new List<Trait>(pawn.story.traits.allTraits);
                for (int i = 0; i < old.Count; i++)
                {
                    pawn.story.traits.RemoveTrait(old[i], true);
                }
                TraitDef fragile = DefDatabase<TraitDef>.GetNamedSilentFail("Binguin_FragileResonance");
                TraitDef neurotic = DefDatabase<TraitDef>.GetNamedSilentFail("Neurotic");
                if (fragile != null) pawn.story.traits.GainTrait(new Trait(fragile, 1));
                if (neurotic != null) pawn.story.traits.GainTrait(new Trait(neurotic, 1));
                if (TraitDefOf.Kind != null) pawn.story.traits.GainTrait(new Trait(TraitDefOf.Kind, 0));
            }

            // 固定社交 0、艺术 12+。
            if (pawn.skills != null)
            {
                SkillRecord social = pawn.skills.GetSkill(SkillDefOf.Social);
                if (social != null) social.Level = 0;
                SkillRecord art = pawn.skills.GetSkill(SkillDefOf.Artistic);
                if (art != null && art.Level < 12) art.Level = 12;
            }
            return pawn;
        }

        private static bool TryFindEntryCell(Map map, out IntVec3 cell)
        {
            return CellFinder.TryFindRandomEdgeCellWith(
                delegate (IntVec3 c) { return map.reachability.CanReachColony(c) && !c.Fogged(map); },
                map, CellFinder.EdgeRoadChance_Neutral, out cell);
        }

        // ----------------------------- 日记 -----------------------------

        private void OnDailyWrite(int day)
        {
            if (pageTexts.Count >= GoalPages) return;

            if (dailyWrites < 5)
            {
                int n = dailyWrites + 1;
                dailyWrites = n;
                RecordPage("intro_" + n, IntroBody(n));
                if (dailyWrites == 5)
                {
                    nextRoutineDay = day + 1;
                }
                return;
            }

            ObserveColony();
            if (day >= nextRoutineDay)
            {
                QueueRoutine();
                nextRoutineDay = day + Rand.RangeInclusive(1, 3);
            }
            FlushPending();
        }

        private static string IntroBody(int n)
        {
            switch (n)
            {
                case 1:
                    return "今天，我在殖民地外面捡到一颗灰色的石子。它有一道白色的纹，像还没画完的路。\n\n回去的时候，我走得很慢，一直把它攥在手心里。";
                case 2:
                    return "厨房的灯亮得很早。有人把勺子碰在锅沿上，叮的一声，又赶紧停住。\n\n我坐在桌边，把面包撕成很小的块。";
                case 3:
                    return "我数过，今天有人对我说了三次“谢谢”。\n\n第一次我忘了回答，第二次声音太小，第三次我终于点了点头。回到房间，我把它们记在这里。";
                case 4:
                    return "晚上大家围在火边，谁也没有让我说很多话。\n\n火光一跳一跳的，我把手伸过去，指尖终于暖了。";
                default:
                    return "我决定把这本日记写下去。每天一页，或者有想写的事情再写。\n\n要是能一直写下去就好了。";
            }
        }

        private bool HasSeen(string type)
        {
            return seenTypes.Contains(type);
        }

        private void AddPending(string type, string body)
        {
            if (string.IsNullOrEmpty(type) || string.IsNullOrEmpty(body)) return;
            if (HasSeen(type)) return;
            seenTypes.Add(type);
            pendingTexts.Add(body);
        }

        private void QueueRoutine()
        {
            for (int i = 0; i < RoutineBodies.Length; i++)
            {
                string type = "routine_" + i;
                if (!HasSeen(type))
                {
                    AddPending(type, RoutineBodies[i]);
                    return;
                }
            }
        }

        private static string EndingPageBody()
        {
            return "这一页写完，就是第六十页了。\n\n我大概已经不再迷茫了。剩下的日子，我想好好做自己——画想画的画，捡想捡的石子，和重要的人一起，把每一天过完。";
        }

        private void RecordPage(string type, string body)
        {
            if (pageTexts.Count >= GoalPages) return;
            // 第 60 页固定是她的收束语，不被当天的日常/事件文字顶掉。
            if (pageTexts.Count == GoalPages - 1) body = EndingPageBody();
            if (string.IsNullOrEmpty(body)) return;
            if (!HasSeen(type)) seenTypes.Add(type);
            pageTexts.Add(body);

            LetterDef def = DefDatabase<LetterDef>.GetNamedSilentFail("Binguin_DiaryLetter");
            if (def == null) def = LetterDefOf.NeutralEvent;
            string title = "竹松明的日记 · 第 " + pageTexts.Count + " 页";
            Find.LetterStack.ReceiveLetter(title, body, def);

            if (pageTexts.Count >= GoalPages && !endingAvailable)
            {
                endingAvailable = true;
                Find.LetterStack.ReceiveLetter("日记写满了六十页",
                    "竹松明已经写满了六十页日记。她说自己不再迷茫，想听听你的决定。\n\n请点开右上角的日记本，在最后一页选择：让她留下，还是让她离开。",
                    def);
            }
        }

        private void FlushPending()
        {
            if (pendingTexts.Count == 0) return;
            int i = 0;
            while (i < pendingTexts.Count && pageTexts.Count < GoalPages)
            {
                RecordPage("pending_page_" + i, pendingTexts[i]);
                i++;
            }
            pendingTexts.Clear();
        }

        // ----------------------------- 观察殖民地（全部只在 23 点调用） -----------------------------

        private void ObserveColony()
        {
            List<Pawn> alive = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive;
            List<int> nowIds = new List<int>();
            HashSet<string> seenRacesThisPass = new HashSet<string>();

            for (int i = 0; i < alive.Count; i++)
            {
                Pawn p = alive[i];
                if (p == null || p.Dead) continue;
                if (p.IsColonist)
                {
                    nowIds.Add(p.thingIDNumber);
                    ObserveMarriage(p);
                }

                // 各个种族的想法：每种人族只写一次（含敌人/访客，只要是此时在地图上的活人）。
                if (p.Map != null && p.RaceProps != null && p.RaceProps.Humanlike && p.def != null)
                {
                    string raceType = "race_" + p.def.defName;
                    if (!HasSeen(raceType) && !seenRacesThisPass.Contains(raceType))
                    {
                        seenRacesThisPass.Add(raceType);
                        AddPending(raceType, BuildRaceBody(p));
                    }
                }
            }

            // 死亡：只记第一次有人离开，而且必须是原本就在名册里的人。
            bool missing = false;
            for (int i = 0; i < knownColonistIds.Count; i++)
            {
                int id = knownColonistIds[i];
                if (!nowIds.Contains(id))
                {
                    missing = true;
                    break;
                }
            }
            if (missing && !HasSeen("death"))
            {
                AddPending("death", "今天，名册上少了一个熟悉的名字。\n\n食堂里那个总坐着的位子空了。我没有问太多，只是在路过时放慢了一会儿脚步。原来告别常常来不及准备。");
            }

            // 新来的殖民者：记一次。
            for (int i = 0; i < nowIds.Count; i++)
            {
                int id = nowIds[i];
                if (!knownColonistIds.Contains(id))
                {
                    if (!HasSeen("new_colonist"))
                    {
                        Pawn np = FindPawnById(alive, id);
                        string who = np != null ? np.LabelShort : "一位新朋友";
                        AddPending("new_colonist", "殖民地里又来了一位新成员：" + who + "。\n\n大家都在忙着认识彼此。我也把画架挪了个位置，好让新来的人能看见窗外的光。");
                    }
                    knownColonistIds.Add(id);
                }
            }
            // 记下死亡后更新名册，避免同一批失踪反复检查。
            if (missing)
            {
                knownColonistIds.Clear();
                knownColonistIds.AddRange(nowIds);
            }
        }

        private void ObserveMarriage(Pawn p)
        {
            if (p == null || p.relations == null) return;
            Pawn spouse = p.relations.GetFirstDirectRelationPawn(PawnRelationDefOf.Spouse);
            if (spouse == null) return;
            if (p == zhu)
            {
                if (!HasSeen("marriage_self"))
                {
                    AddPending("marriage_self", "今天，我有了自己的家。\n\n" + spouse.LabelShort + " 牵着我的手时，我的心跳得很快，却没有缩回壳里。原来有人愿意站在身边，真的会让人勇敢一点。");
                }
            }
            else if (!HasSeen("marriage_other"))
            {
                AddPending("marriage_other", "今天有人结婚了：" + p.LabelShort + " 和 " + spouse.LabelShort + "。\n\n大家笑着鼓掌，我把他们画了下来。原来幸福被很多人看着的时候，会变得更亮一些。");
            }
        }

        private static Pawn FindPawnById(List<Pawn> list, int id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].thingIDNumber == id) return list[i];
            }
            return null;
        }

        private static string BuildShipLaunchBody()
        {
            return "飞船开始启动了。\n\n所有人都仰着头，看着那团越来越亮的光。我也站在人群里，忽然想起自己第一次来到这里的雪夜。那时我迷着路，如今却清楚地知道自己站在哪里。原来这就是找到方向的感觉。";
        }

        private static string BuildRaceBody(Pawn p)
        {
            string key = p.def.defName;
            string label = p.def.label;
            if (string.IsNullOrEmpty(label)) label = key;

            if (key == "Binguin")
            {
                return "我们冰鹅族大概都有一点相似：羽毛很白，心思却很多。看着同族们忙来忙去，我常常觉得像在照镜子。\n\n原来不用变得和别人不一样，也可以被接纳。";
            }
            if (key == "Human")
            {
                return "人类是很有趣的种族。他们明明那么脆弱，却总想着照顾别人。\n\n我画过他们的手，粗糙，温热，拿得起工具，也握得住眼泪。";
            }
            if (key.IndexOf("Nivarian", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "今天留意到了" + label + "。他们身上有一种很安静的气质，像雪后的远山。\n\n我偷偷观察了很久，最后只敢画下一小片衣角。" ;
            }
            if (key.IndexOf("Miho", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "今天的日记想留给" + label + "。他们像从传说里走出来的生灵，连影子都带着一点不真实的光。\n\n可当他们坐下来吃饭、说话，又让人觉得亲切。神秘和温柔，原来可以住在一起。" ;
            }
            if (key.IndexOf("Raven", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "我见到了" + label + "。他们像夜色里收拢的翅膀，安静，却让人忍不住多看一眼。\n\n我有点怕自己画不好，可越是这样，越想试着画。" ;
            }
            if (key.IndexOf("Kiiro", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "今天遇见了" + label + "。他们说笑的时候，像把一小束阳光带进了屋子里。\n\n我想，若每种族都有自己的颜色，那他们的一定是明亮的黄色。" ;
            }
            if (key.IndexOf("vivi", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("Hornet", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "今天看见了" + label + "。他们身上有风的影子，动作轻得像怕惊动什么。\n\n我在画本边缘留了一块空白，想下次再好好画他们。" ;
            }
            return "今天，我在殖民地里看见了" + label + "。\n\n他们的模样和我想象的不太一样。世界真大，每一种生灵都有自己的故事。我想把这些故事都看一遍。";
        }

        // ----------------------------- 结局 -----------------------------

        public void ChooseEnding(bool stay)
        {
            if (!endingAvailable || ended || endingChoice != 0) return;
            endingChoice = stay ? 1 : 2;
            endingChoiceDay = CurrentDay();
            Messages.Message("你合上了日记。明早，竹松明会给你答复。", MessageTypeDefOf.NeutralEvent, false);
        }

        private void ApplyEndingReply()
        {
            replyDone = true;
            ended = true;
            LetterDef def = DefDatabase<LetterDef>.GetNamedSilentFail("Binguin_DiaryLetter");
            if (def == null) def = LetterDefOf.NeutralEvent;
            try
            {
                if (endingChoice == 1)
                {
                    if (zhu != null && zhu.story != null && zhu.story.traits != null)
                    {
                        Trait neuro = null;
                        List<Trait> ts = zhu.story.traits.allTraits;
                        for (int i = 0; i < ts.Count; i++)
                        {
                            if (ts[i].def != null && ts[i].def.defName == "Neurotic") { neuro = ts[i]; break; }
                        }
                        if (neuro != null) zhu.story.traits.RemoveTrait(neuro, true);
                        if (TraitDefOf.Industriousness != null && !zhu.story.traits.HasTrait(TraitDefOf.Industriousness))
                        {
                            zhu.story.traits.GainTrait(new Trait(TraitDefOf.Industriousness, 2));
                        }
                    }
                    if (zhu != null && zhu.skills != null)
                    {
                        SkillRecord social = zhu.skills.GetSkill(SkillDefOf.Social);
                        if (social != null) social.Level = Mathf.Min(20, social.Level + 10);
                    }
                    Find.LetterStack.ReceiveLetter("竹松明的回信",
                        "早上好。\n\n谢谢你愿意让我留下来。我把自己那点神经质似的担忧收好了，从今天起，想做些实实在在的事。\n\n我会好好画，也会好好学。往后的日子，请多指教。",
                        def);
                }
                else
                {
                    Find.LetterStack.ReceiveLetter("竹松明的回信",
                        "早上好。\n\n谢谢你把这六十页读完。我想出去走一走，看看更远的地方。\n\n如果有一天风雪又把我送回这里，希望我们都还记得这本日记。",
                        def);
                    pendingBlackReplacement = true;
                    LeaveColony();
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("【迷途的企鹅】次日回信处理异常：" + e, severity: 2, isDebug: false);
            }
            // 第一次完成去留选择后自动收起右上角悬浮窗；写入 Mod 设置，下次启动也不会再显示。可在 Mod 选项重新打开。
            if (BinguinMod.Settings != null && BinguinMod.Settings.showDiaryBook)
            {
                BinguinMod.Settings.showDiaryBook = false;
                BinguinMod.Settings.Write();
            }
            EndQuest(QuestEndOutcome.Success);
        }

        private void LeaveColony()
        {
            if (zhu == null || zhu.Dead || zhu.Destroyed) return;
            try
            {
                if (zhu.Spawned)
                {
                    zhu.DeSpawn(DestroyMode.Vanish);
                }
                Find.WorldPawns.PassToWorld(zhu, PawnDiscardDecideMode.KeepForever);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("竹松明离开地图失败：" + e, severity: 2, isDebug: false);
            }
        }

        private void EndQuest(QuestEndOutcome outcome)
        {
            try
            {
                List<Quest> list = Find.QuestManager.QuestsListForReading;
                for (int i = 0; i < list.Count; i++)
                {
                    Quest q = list[i];
                    if (q != null && q.tags != null && q.tags.Contains(QuestTag) && q.State == QuestState.Ongoing)
                    {
                        q.End(outcome, true, true);
                        break;
                    }
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("【迷途的企鹅】结束任务异常：" + e, severity: 1, isDebug: false);
            }
        }

        private void EndingReset()
        {
            endingAvailable = false;
            endingChoice = 0;
            endingChoiceDay = -1;
            replyDone = false;
            pendingBlackReplacement = false;
        }

        // ----------------------------- 黑衣人替换 -----------------------------

        /// <summary>下一次黑衣人事件真正要执行时，由 IncidentWorker_WandererJoin 的前缀调用。</summary>
        public bool TrySpawnAsStrangerInBlack(Map map)
        {
            if (!pendingBlackReplacement || zhu == null || zhu.Dead || zhu.Destroyed) return false;
            IntVec3 cell;
            if (!TryFindEntryCell(map, out cell)) return false;
            try
            {
                if (zhu.Spawned) zhu.DeSpawn(DestroyMode.Vanish);
                GenSpawn.Spawn(zhu, cell, map);
                zhu.SetFaction(Faction.OfPlayer);

                // 极佳威灵装甲（金属材质选塑钢）
                ThingDef armorDef = DefDatabase<ThingDef>.GetNamedSilentFail("Binguin_WillingArmor");
                if (armorDef != null && zhu.apparel != null)
                {
                    // 让她这次回来只以要求的装备示人：先清掉原来的衣物，再穿极佳威灵装甲。
                    zhu.apparel.DestroyAll(DestroyMode.Vanish);
                    Apparel armor = ThingMaker.MakeThing(armorDef, ThingDefOf.Plasteel) as Apparel;
                    if (armor != null)
                    {
                        CompQuality qc = armor.TryGetComp<CompQuality>();
                        if (qc != null) qc.SetQuality(QualityCategory.Excellent, null);
                        zhu.apparel.Wear(armor, false, true);
                    }
                }

                // 冰鹅族突击步枪
                ThingDef rifleDef = DefDatabase<ThingDef>.GetNamedSilentFail("Binguin_AssaultRifle");
                if (rifleDef != null && zhu.equipment != null)
                {
                    zhu.equipment.DestroyAllEquipment(DestroyMode.Vanish);
                    ThingWithComps rifle = ThingMaker.MakeThing(rifleDef) as ThingWithComps;
                    if (rifle != null) zhu.equipment.AddEquipment(rifle);
                }

                pendingBlackReplacement = false;
                Find.LetterStack.ReceiveLetter("黑衣人",
                    "殖民地陷入危急时，一个穿着极佳威灵装甲、手持冰鹅族突击步枪的身影来到了门口。\n\n是竹松明。她风尘仆仆，却站得笔直。",
                    LetterDefOf.PositiveEvent, new LookTargets(zhu));
                return true;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("黑衣人替换生成竹松明失败：" + e, severity: 2, isDebug: false);
                return false;
            }
        }
    }

    // ========================================================================
    // 调试命令（开发验收用；玩家正常流程不需要）
    // ========================================================================
    public static class DebugActions_BinguinLostPenguin
    {
        [DebugAction("冰鹅族", "LostPenguin: offer quest now")]
        public static void OfferNow()
        {
            GameComponent_BinguinLostPenguin c = GameComponent_BinguinLostPenguin.Instance;
            if (c != null) c.DebugForceOffer();
        }

        [DebugAction("冰鹅族", "LostPenguin: accept quest now")]
        public static void AcceptNow()
        {
            GameComponent_BinguinLostPenguin c = GameComponent_BinguinLostPenguin.Instance;
            if (c == null || c.IsAccepted) return;
            Quest q = FindOurQuestForDebug();
            Map map = Find.AnyPlayerHomeMap;
            if (q != null && q.State == QuestState.NotYetAccepted && map != null && map.mapPawns.FreeColonists.Count > 0)
            {
                q.Accept(map.mapPawns.FreeColonists[0]);
            }
        }

        [DebugAction("冰鹅族", "LostPenguin: write one diary page")]
        public static void WriteOnePage()
        {
            GameComponent_BinguinLostPenguin c = GameComponent_BinguinLostPenguin.Instance;
            if (c != null) c.DebugWriteOnePage();
        }

        [DebugAction("冰鹅族", "LostPenguin: force next-morning reply")]
        public static void ForceReplyNow()
        {
            GameComponent_BinguinLostPenguin c = GameComponent_BinguinLostPenguin.Instance;
            if (c != null) c.DebugForceReplyNow();
        }

        [DebugAction("冰鹅族", "LostPenguin: fill diary to 60 pages")]
        public static void FillDiary()
        {
            GameComponent_BinguinLostPenguin c = GameComponent_BinguinLostPenguin.Instance;
            if (c != null) c.DebugFillDiary();
        }

        private static Quest FindOurQuestForDebug()
        {
            List<Quest> list = Find.QuestManager.QuestsListForReading;
            for (int i = 0; i < list.Count; i++)
            {
                Quest q = list[i];
                if (q == null || q.tags == null) continue;
                if (q.tags.Contains(GameComponent_BinguinLostPenguin.QuestTag)
                    && (q.State == QuestState.NotYetAccepted || q.State == QuestState.Ongoing)) return q;
            }
            return null;
        }
    }

    /// <summary>“易碎的共鸣”：竹松明的所有正/负面心情效果 ×1.25。</summary>
    public static class BinguinFragileResonance
    {
        public const float MoodMultiplier = 1.25f;

        public static void ThoughtMoodOffsetPostfix(Thought __instance, ref float __result)
        {
            if (__result == 0f || __instance == null || __instance.pawn == null) return;
            if (__instance.pawn.story == null || __instance.pawn.story.traits == null) return;
            TraitDef fragile = DefDatabase<TraitDef>.GetNamedSilentFail("Binguin_FragileResonance");
            if (fragile == null || !__instance.pawn.story.traits.HasTrait(fragile)) return;
            __result *= MoodMultiplier;
        }
    }

    /// <summary>把下一次真正的 StrangerInBlackJoin 事件换成竹松明归来。</summary>
    public static class BinguinLostPenguinPatch
    {
        public static bool WandererJoinTryExecutePrefix(IncidentWorker_WandererJoin __instance, IncidentParms parms, ref bool __result)
        {
            if (__instance == null || __instance.def == null || __instance.def.defName != "StrangerInBlackJoin") return true;
            GameComponent_BinguinLostPenguin comp = GameComponent_BinguinLostPenguin.Instance;
            if (comp == null) return true;
            Map map = parms.target as Map;
            if (map == null) return true;
            if (!comp.TrySpawnAsStrangerInBlack(map)) return true;
            __result = true;
            return false;
        }
    }
}
