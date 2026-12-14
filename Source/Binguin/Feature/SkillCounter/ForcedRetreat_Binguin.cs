using System;
using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Binguin.Helper;

namespace Binguin.Feature.SkillCounter
{
    public enum RetreatMode
    {
        WalkToEdge = 0,     // 正常走到边缘
        ExitJob = 1,        // 直接走离场 Job
        FarthestPoint = 2   // 无边缘 → 走到离地图中心最远处
    }

    /// <summary>
    /// 强制撤退：三层结构。① 人形有派系 → 组撤离领主（可砸墙）；
    /// ② 动物 / 实体 / 散兵 → 个体离场 Job；③ 走不到 → 移出地图。
    /// 2026-12-07 修复：S1/S2/M1/M2/M4（+M5/L2/L4）。
    /// 2026-12-07 第二版审查修复：S-1（lordManager 判活）/ M-1（精神状态走个体）/ M-2（suppressMaps 序列化）。
    /// </summary>
    public static class ForcedRetreat_Binguin
    {
        private const int ReissueInterval = 15;      // 复查间隔
        private const int MinIssueCooldown = 6;      // 重发最小间隔
        private const int MovingWindow = 120;        // 移动中不打扰
        private const int MaxWalkTicks = 2500;       // 走路超时 1 小时
        private const int MaxExitTicks = 5000;       // 离场超时 2 小时
        private const int MaxLordTicks = 5000;       // 领主超时 2 小时
        private const int MaxDownedTicks = 5000;
        // M-5：条目绝对寿命上限（默认 3 倍离场超时 = 6 游戏小时）
        private const int MaxEntryTicks = MaxExitTicks * 3;     // 倒地跟踪上限
        private const int EdgeRadius = 2;            // 到达判定
        private const int StealsToExit = 6;          // 被抢→转离场
        private const int StealsToRemove = 24;       // 被抢→移出
        private const int StuckTicks = 120;          // 卡住判定
        private const int DefaultSuppress = 1500;    // 默认压制 30 秒
        private const int SuppressScan = 60;         // 压制期间每秒扫一次
        private const int MaxRemovedIds = 5000;
        private const int IssueFailsToRelease = 3;   // L2：连续下发失败达到此数 → 放手

        // M4：条目随存档序列化
        private sealed class Entry : IExposable
        {
            public Pawn pawn;
            public Map map;
            public IntVec3 target;
            public RetreatMode mode;
            public int startTick;
            public int lastIssueTick;
            public int modeStartTick;
            public int steals;
            public IntVec3 lastPos;
            public int lastMoveTick;
            public bool done;
            public bool waitUntilEdge;   // 异象实体：必须到边缘才移除
            public int issueFails;       // L2：连续下发失败计数
            public int downedSinceTick = -1;   // ★ 2026-12-14：本次倒地开始的 tick（-1 = 未倒地）

            public void ExposeData()
            {
                Scribe_References.Look<Pawn>(ref pawn, "pawn");
                Scribe_References.Look<Map>(ref map, "map");
                Scribe_Values.Look<IntVec3>(ref target, "target");
                int m = (int)mode;
                Scribe_Values.Look<int>(ref m, "mode", 0);
                mode = (RetreatMode)m;
                Scribe_Values.Look<int>(ref startTick, "startTick");
                Scribe_Values.Look<int>(ref lastIssueTick, "lastIssueTick", -999);
                Scribe_Values.Look<int>(ref modeStartTick, "modeStartTick");
                Scribe_Values.Look<int>(ref steals, "steals");
                Scribe_Values.Look<IntVec3>(ref lastPos, "lastPos");
                Scribe_Values.Look<int>(ref lastMoveTick, "lastMoveTick");
                Scribe_Values.Look<bool>(ref done, "done");
                Scribe_Values.Look<bool>(ref waitUntilEdge, "waitUntilEdge");
                Scribe_Values.Look<int>(ref issueFails, "issueFails");
                Scribe_Values.Look<int>(ref downedSinceTick, "downedSinceTick", -1);
            }
        }

        // M4：撤离组随存档序列化
        private sealed class LordGroup : IExposable
        {
            public Lord lord;
            public List<Pawn> pawns = new List<Pawn>();
            public int startTick;

            public void ExposeData()
            {
                Scribe_References.Look<Lord>(ref lord, "lord");
                Scribe_Collections.Look<Pawn>(ref pawns, "pawns", LookMode.Reference);
                Scribe_Values.Look<int>(ref startTick, "startTick");
            }
        }

        private static readonly List<Entry> active = new List<Entry>();
        private static readonly List<LordGroup> lordGroups = new List<LordGroup>();
        // ★ 2026-12-14（L-6）：这两个集合改为随存档保存/恢复，所以不能是 readonly
        //   （Scribe_Collections.Look 在 LoadingVars 时会替换整个 HashSet 实例）。
        private static HashSet<int> removedIds = new HashSet<int>();
        private static HashSet<int> stuckIds = new HashSet<int>();
        private static readonly List<Map> suppressMaps = new List<Map>();
        // M-2：读档暂存——LoadingVars 时 Look 创建的引用列表（元素在 PostLoadInit 前才解析），
        // ResumeAfterLoad 过滤回填 suppressMaps 后置 null；本身不序列化
        private static List<Map> loadedSuppressMaps;
        private static readonly Dictionary<int, IntVec3> farthestCache = new Dictionary<int, IntVec3>();

        private static int suppressUntil = -1;
        private static int nextScan;
        private static Faction refugeeFaction;
        private static JobDef exitJobDef;

        /// <summary>压制窗口结束 tick（存档用）。</summary>
        public static int SuppressUntilTick
        {
            get { return suppressUntil; }
            set { suppressUntil = value; }
        }

        public static int ActiveCount
        {
            get { return active.Count; }
        }

        // ---------------- 对外入口 ----------------

        public static int RetreatAll(Map map, int suppressTicks = DefaultSuppress)
        {
            if (map == null)
            {
                return 0;
            }

            int now = Find.TickManager.TicksGame;

            if (suppressTicks > 0)
            {
                stuckIds.Clear();
                if (!suppressMaps.Contains(map))
                {
                    suppressMaps.Add(map);
                }
                suppressUntil = Math.Max(suppressUntil, now + suppressTicks);
                nextScan = now + SuppressScan;
            }

            return Sweep(map, now);
        }

        public static int RetreatAllMaps(int suppressTicks = DefaultSuppress)
        {
            int total = 0;
            List<Map> maps = Find.Maps;
            for (int i = 0; i < maps.Count; i++)
            {
                total += RetreatAll(maps[i], suppressTicks);
            }
            return total;
        }

        /// <summary>读档后：清理跨局残留（S1），恢复压制地图（M-2），校验恢复的撤退条目（M4），窗口未过就重新扫一遍。</summary>
        public static void ResumeAfterLoad()
        {
            // S1：缓存 / 派系是每局独立的，无条件清，避免撞号或挂到旧局派系。
            // ★ 2026-12-14：removedIds / stuckIds 现在由 ExposeRetreatData 随存档恢复，
            //   这里不能再清（清了就等于没存）。旧档没有这两个节点时 Look 会给空集合。
            farthestCache.Clear();
            refugeeFaction = null;

            // M-2：suppressMaps 随存档恢复（ExposeRetreatData 暂存到 loadedSuppressMaps，
            // Map 引用此时已解析），只保留 Find.Maps 中仍存在的地图；
            // 过滤放在早退之前，窗口已过也不长期持有失效地图引用（兼做 L4 剔除）
            suppressMaps.Clear();
            if (loadedSuppressMaps != null)
            {
                for (int i = 0; i < loadedSuppressMaps.Count; i++)
                {
                    Map m = loadedSuppressMaps[i];
                    if (m != null && Find.Maps.Contains(m) && !suppressMaps.Contains(m))
                    {
                        suppressMaps.Add(m);
                    }
                }
            }
            loadedSuppressMaps = null;

            // M4：校验读档恢复的条目，失效的丢弃（pawn 引用此时已解析）
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Entry e = active[i];
                if (e == null || e.pawn == null || e.pawn.Destroyed || e.pawn.Dead
                    || e.map == null || (e.pawn.Spawned && e.pawn.Map != e.map))
                {
                    active.RemoveAt(i);
                }
            }

            // M4：校验撤离组；lord 失效但成员还在的，置空 lord 交给 TickLords 转个体
            for (int i = lordGroups.Count - 1; i >= 0; i--)
            {
                LordGroup g = lordGroups[i];
                if (g == null)
                {
                    lordGroups.RemoveAt(i);
                    continue;
                }

                // S-1：Lord.Map 会解引用 lordManager（原版 Cleanup 会把它置 null），不能用来判活；
                // 先短路 lordManager 判空。是否仍在 lordManager.lords 由 TickLords 在运行时校验
                if (g.lord != null && g.lord.lordManager == null)
                {
                    g.lord = null;
                }

                for (int j = g.pawns.Count - 1; j >= 0; j--)
                {
                    Pawn p = g.pawns[j];
                    if (p == null || p.Destroyed || p.Dead)
                    {
                        g.pawns.RemoveAt(j);
                    }
                }

                if (g.pawns.Count == 0)
                {
                    lordGroups.RemoveAt(i);
                }
            }

            if (Find.TickManager == null || suppressUntil <= Find.TickManager.TicksGame)
            {
                return;
            }

            nextScan = Find.TickManager.TicksGame;
            // M-2：只恢复存档里记录的压制地图（上面已过滤），不再扩大到 Find.Maps 全部地图

            Log("读档后恢复压制窗口。");
        }

        public static void Tick()
        {
            int now = Find.TickManager.TicksGame;

            if (suppressMaps.Count > 0 && now <= suppressUntil && now >= nextScan)
            {
                nextScan = now + SuppressScan;
                for (int i = suppressMaps.Count - 1; i >= 0; i--)
                {
                    // L4：剔除已销毁的地图，避免长期持有旧引用
                    if (!Find.Maps.Contains(suppressMaps[i]))
                    {
                        suppressMaps.RemoveAt(i);
                        continue;
                    }
                    Sweep(suppressMaps[i], now);
                }
            }

            TickLords(now);

            for (int i = active.Count - 1; i >= 0; i--)
            {
                Entry e = active[i];
                if (e.done || e.pawn == null || e.pawn.Dead || !e.pawn.Spawned || e.pawn.Map != e.map)
                {
                    active.RemoveAt(i);
                    continue;
                }

                if (TickEntry(e, now))
                {
                    active.RemoveAt(i);
                }
            }
        }

        public static void Clear()
        {
            active.Clear();
            lordGroups.Clear();
            stuckIds.Clear();
            removedIds.Clear();
            farthestCache.Clear();
            suppressMaps.Clear();
            loadedSuppressMaps = null;   // M-2：读档暂存列表一并清
            suppressUntil = -1;
            nextScan = 0;
            refugeeFaction = null;   // S1：派系缓存每局独立，必须一并清
        }

        /// <summary>M4：撤退条目 / 撤离组随存档序列化（由 GameComponent.ExposeData 调用）。</summary>
        public static void ExposeRetreatData()
        {
            List<Entry> entries = active;
            Scribe_Collections.Look<Entry>(ref entries, "binguinRetreatActive", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                active.Clear();
                if (entries != null)
                {
                    active.AddRange(entries);
                }
            }

            List<LordGroup> groups = lordGroups;
            Scribe_Collections.Look<LordGroup>(ref groups, "binguinRetreatLords", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                lordGroups.Clear();
                if (groups != null)
                {
                    lordGroups.AddRange(groups);
                }
            }

            // M-2：被压制地图列表随存档序列化（Map 是 ILoadReferenceable，用 Reference 模式）。
            // 引用模式的元素在 LoadingVars 阶段还是 null（ResolvingCrossRefs 才回填到 Look 创建的列表），
            // 不能像 Deep 列表那样立即拷贝元素，先暂存列表实例，ResumeAfterLoad（PostLoadInit）再过滤回填
            List<Map> maps = suppressMaps;
            Scribe_Collections.Look<Map>(ref maps, "binguinSuppressMaps", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                loadedSuppressMaps = maps;
            }

            // ★ 2026-12-14（L-6）：回归者/卡住保护集合随存档保存与恢复。
            //   旧存档没有这两个节点 ⇒ Look 会把字段置 null ⇒ 兜底成空集合。
            Scribe_Collections.Look<int>(ref removedIds, "binguinRetreatRemovedIds", LookMode.Value);
            if (removedIds == null)
            {
                removedIds = new HashSet<int>();
            }
            Scribe_Collections.Look<int>(ref stuckIds, "binguinRetreatStuckIds", LookMode.Value);
            if (stuckIds == null)
            {
                stuckIds = new HashSet<int>();
            }
        }

        // ---------------- 领主路径 ----------------

        private static void TickLords(int now)
        {
            for (int i = lordGroups.Count - 1; i >= 0; i--)
            {
                LordGroup g = lordGroups[i];

                // M1：及时清掉死亡 / 离场成员
                for (int j = g.pawns.Count - 1; j >= 0; j--)
                {
                    Pawn p = g.pawns[j];
                    if (p == null || p.Dead || p.Destroyed || !p.Spawned)
                    {
                        g.pawns.RemoveAt(j);
                    }
                }

                if (g.pawns.Count == 0)
                {
                    lordGroups.RemoveAt(i);
                    continue;
                }

                // M1：lord 失效（被原版销毁 / 不在管理器）→ 立刻把剩余 pawn 转个体
                // S-1：Lord.Map 解引用可能已被 Cleanup 置 null 的 lordManager，先短路 lordManager 判空
                bool lordValid = g.lord != null && g.lord.lordManager != null
                    && g.lord.lordManager.lords.Contains(g.lord);
                if (!lordValid)
                {
                    ConvertToSolo(g, now, "撤离领主失效");
                    lordGroups.RemoveAt(i);
                    continue;
                }

                if (now - g.startTick > MaxLordTicks)
                {
                    // 领主送不走：剩下的转个体（startTick 不再被重建刷新，超时仍有效）
                    ConvertToSolo(g, now, "撤离队伍超时");
                    lordGroups.RemoveAt(i);
                }
            }
        }

        /// <summary>M1/M5/M7：把组内剩余 pawn 转个体路径；跳过倒地 / 非敌对 / 不可处理的。</summary>
        private static void ConvertToSolo(LordGroup g, int now, string reason)
        {
            int n = 0;
            for (int j = 0; j < g.pawns.Count; j++)
            {
                Pawn p = g.pawns[j];
                if (p != null && p.Spawned && !p.Dead && !p.Downed && IsTarget(p) && CanHandle(p))
                {
                    if (StartEntry(p, now))
                    {
                        n++;
                    }
                }
            }
            Log(reason + "，剩余 " + n + " 个单位转个体处理。");
        }

        /// <summary>同派系合并成一支撤离领主；canDig 让原版逻辑挖墙开路（砸门由个体路径 Job 负责）。</summary>
        private static int StartLords(Map map, List<Pawn> pawns, int now)
        {
            Dictionary<Faction, List<Pawn>> groups = new Dictionary<Faction, List<Pawn>>();
            for (int i = 0; i < pawns.Count; i++)
            {
                Faction f = pawns[i].Faction;
                if (f == null)
                {
                    continue;
                }

                List<Pawn> list;
                if (!groups.TryGetValue(f, out list))
                {
                    list = new List<Pawn>();
                    groups[f] = list;
                }
                list.Add(pawns[i]);
            }

            int count = 0;
            foreach (KeyValuePair<Faction, List<Pawn>> kv in groups)
            {
                // M1：同派系已有有效撤离组 → 只增量加入新成员，不重建 lord（保留 startTick，超时仍有效）
                LordGroup existing = FindOurGroup(map, kv.Key);
                if (existing != null)
                {
                    for (int i = 0; i < kv.Value.Count; i++)
                    {
                        Pawn p = kv.Value[i];
                        if (existing.pawns.Contains(p))
                        {
                            continue;   // 避免重复 AddPawn
                        }
                        Detach(p);
                        existing.lord.AddPawn(p);
                        existing.pawns.Add(p);
                        count++;
                    }
                    continue;
                }

                for (int i = 0; i < kv.Value.Count; i++)
                {
                    Detach(kv.Value[i]);
                }

                Lord lord;
                try
                {
                    lord = LordMaker.MakeNewLord(kv.Key,
                        new LordJob_ExitMapBest(LocomotionUrgency.Sprint, true), map, kv.Value);
                }
                catch (Exception ex)
                {
                    Warn("建立撤离领主失败：" + ex.Message, 962240);
                    lord = null;
                }

                if (lord == null)
                {
                    // M-3：建 lord 失败 → 降级到个体路径，避免 pawn 被 Detach 后无人接管
                    for (int i = 0; i < kv.Value.Count; i++)
                    {
                        Pawn p = kv.Value[i];
                        if (p != null && p.Spawned && !p.Dead && !p.Downed && IsTarget(p) && CanHandle(p))
                        {
                            if (StartEntry(p, now))
                            {
                                count++;
                            }
                        }
                    }
                    continue;
                }

                LordGroup g = new LordGroup();
                g.lord = lord;
                g.pawns.AddRange(kv.Value);
                g.startTick = now;
                lordGroups.Add(g);
                count += kv.Value.Count;
            }

            return count;
        }

        /// <summary>M1：找本模块在该地图、该派系下仍有效的撤离组。</summary>
        private static LordGroup FindOurGroup(Map map, Faction f)
        {
            for (int i = 0; i < lordGroups.Count; i++)
            {
                LordGroup g = lordGroups[i];
                // S-1：不调用 Lord.Map（它解引用可能已置 null 的 lordManager）；
                // 先短路 lordManager 判空，再用 lordManager.map 比对地图、lords 校验注册
                if (g.lord != null && g.lord.lordManager != null
                    && g.lord.faction == f
                    && g.lord.lordManager.map == map
                    && g.lord.lordManager.lords.Contains(g.lord))
                {
                    return g;
                }
            }
            return null;
        }

        /// <summary>M1：pawn 是否已在本模块创建的撤离 lord 里。</summary>
        private static bool InOurLord(Pawn p)
        {
            Lord lord = p.GetLord();
            if (lord == null)
            {
                return false;
            }
            for (int i = 0; i < lordGroups.Count; i++)
            {
                if (lordGroups[i].lord == lord)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>M1：pawn 是否已在个体跟踪里。</summary>
        private static bool IsTracked(Pawn p)
        {
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i].pawn == p)
                {
                    return true;
                }
            }
            return false;
        }

        // ---------------- 个体路径 ----------------

        /// <returns>true 表示该条目结束（已移出 / 已放手）。</returns>
        private static bool TickEntry(Entry e, int now)
        {
            Pawn p = e.pawn;

            // M5：到边缘判定放在倒地判定之前，倒在出口旁的也能移出
            if (p.Position.InHorDistOf(e.target, EdgeRadius))
            {
                Remove(e);
                return true;
            }

            // M-5：绝对寿命上限。无移动能力 / waitUntilEdge 绕圈这两类条目
            // 原本没有任何出口，会永久被跟踪、每 15 tick 重发 Job。
            // 到期后：异象实体放手（保留“必须到边缘”的设计），其余按设计移出。
            if (now - e.startTick > MaxEntryTicks)
            {
                if (e.waitUntilEdge)
                {
                    Release(p);
                    return true;
                }
                Remove(e);
                return true;
            }

            if (p.Downed)
            {
                // M5：倒地超时明确移出，不再只是放手
                // ★ 2026-12-14（L-2）：从「本次开始倒地」计时，而不是条目创建时间 e.startTick
                if (e.downedSinceTick < 0)
                {
                    e.downedSinceTick = now;
                }
                if (now - e.downedSinceTick > MaxDownedTicks)
                {
                    Remove(e);
                    return true;
                }
                return false;
            }
            e.downedSinceTick = -1;

            if (!p.health.capacities.CapableOf(PawnCapacityDefOf.Moving))
            {
                return false;
            }

            // 卡住判定
            if (p.Position != e.lastPos)
            {
                e.lastPos = p.Position;
                e.lastMoveTick = now;
            }
            else if (p.pather != null && p.pather.Moving)
            {
                e.lastMoveTick = now;
            }
            else if (now - e.lastMoveTick > StuckTicks)
            {
                JobDef curDef = e.mode == RetreatMode.ExitJob ? ExitJobDef : JobDefOf.Goto;
                if (!IsRunning(e, curDef, true))
                {
                    // 被抢：继续追，累计后升级 / 移出
                    e.steals++;
                    e.lastMoveTick = now;
                    if (e.mode != RetreatMode.ExitJob)
                    {
                        ToExitJob(e, now, "卡住且被抢");
                    }
                    else if (!e.waitUntilEdge && e.steals >= StealsToRemove)
                    {
                        Remove(e);
                        return true;
                    }
                    return false;
                }

                if (IsHumanlike(p))
                {
                    // 人形：保持撤退状态，继续砸门开路
                    e.lastMoveTick = now;
                    Issue(e, now, e.mode == RetreatMode.ExitJob ? ExitJobDef : JobDefOf.Goto);
                    return false;
                }

                // 其他生物：放手
                stuckIds.Add(p.thingIDNumber);
                Release(p);
                return true;
            }

            return Advance(e, now);
        }

        /// <returns>true 表示条目结束。</returns>
        private static bool Advance(Entry e, int now)
        {
            bool exitMode = e.mode == RetreatMode.ExitJob;
            JobDef def = exitMode ? ExitJobDef : JobDefOf.Goto;

            if (!exitMode && now - e.startTick > MaxWalkTicks)
            {
                ToExitJob(e, now, "走路超时");
                return false;
            }

            if (exitMode && !e.waitUntilEdge && now - e.modeStartTick > MaxExitTicks)
            {
                Remove(e);
                return true;
            }

            if (def == null)
            {
                // L2：def 缺失属配置错误，警告一次并放弃条目，不移出地图
                Warn("撤退 JobDef 缺失（ExitMapBest/ExitMap），放弃该条目。", 962220);
                e.done = true;
                return true;
            }

            if (IsRunning(e, def, !exitMode))
            {
                if (now - e.lastMoveTick < MovingWindow || now - e.lastIssueTick < ReissueInterval)
                {
                    return false;
                }
            }
            else
            {
                if (now - e.lastIssueTick < MinIssueCooldown)
                {
                    return false;
                }

                e.steals++;
                if (!exitMode && e.steals >= StealsToExit)
                {
                    ToExitJob(e, now, "Job 反复被抢");
                    return false;
                }
                if (exitMode && !e.waitUntilEdge && e.steals >= StealsToRemove)
                {
                    Remove(e);
                    return true;
                }
            }

            Issue(e, now, def);
            return false;
        }

        private static void ToExitJob(Entry e, int now, string reason)
        {
            e.mode = RetreatMode.ExitJob;
            e.modeStartTick = now;
            e.steals = 0;
            e.lastIssueTick = -999;
            Log(e.pawn.LabelShort + " 改走离场 Job（" + reason + "）。");
        }

        // ---------------- 扫描 ----------------

        private static int Sweep(Map map, int now)
        {
            List<Pawn> lordable = new List<Pawn>();
            int solo = 0;
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;

            for (int i = 0; i < all.Count; i++)
            {
                Pawn p = all[i];
                // M5：倒地的不收集（恢复后再入正常流程）
                if (p == null || p.Dead || !p.Spawned || p.Destroyed || p.Downed)
                {
                    continue;
                }

                if (stuckIds.Contains(p.thingIDNumber))
                {
                    continue;
                }

                // 被移出过又刷回来：只处理敌对的（M2）
                if (removedIds.Contains(p.thingIDNumber))
                {
                    if (!IsTarget(p))
                    {
                        // M2：非敌对回归者（商队 / 任务 / 访客），移除记录并放行
                        removedIds.Remove(p.thingIDNumber);
                        continue;
                    }
                    if (CanHandle(p) && Neutralize(p))
                    {
                        if (StartEntry(p, now))
                        {
                            solo++;
                        }
                    }
                    continue;
                }

                if (!IsTarget(p) || !CanHandle(p))
                {
                    continue;
                }

                // M-1：精神状态（狂暴 / 猎杀人类等）的人形不走 lord 路径——lord duty 压不住精神状态，
                // 改走个体路径（Issue 里有 RecoverFromState）；StartEntry 的 IsTracked 防重复
                if (p.Faction != null && !IsEntity(p) && IsHumanlike(p) && !p.InMentalState)
                {
                    // M1：已在己方撤离 lord / 已个体跟踪的跳过，避免每 60 tick 重建
                    if (!InOurLord(p) && !IsTracked(p))
                    {
                        lordable.Add(p);
                    }
                }
                else if (StartEntry(p, now))
                {
                    solo++;
                }
            }

            int started = StartLords(map, lordable, now) + solo;
            if (started > 0)
            {
                Log("对 " + started + " 个单位下撤退令。");
            }
            return started;
        }

        private static bool StartEntry(Pawn p, int now)
        {
            if (IsTracked(p))
            {
                return false;
            }

            Entry e = new Entry();
            e.pawn = p;
            e.map = p.Map;
            e.startTick = now;
            e.lastIssueTick = -999;
            e.modeStartTick = now;
            e.lastPos = p.PositionHeld;
            e.lastMoveTick = now;

            bool entity = IsEntity(p);
            bool madAnimal = p.RaceProps != null && p.RaceProps.Animal && p.InAggroMentalState;

            IntVec3 exit = FindExit(p);
            if (!exit.IsValid)
            {
                e.mode = RetreatMode.FarthestPoint;
                e.target = FarthestCell(p.Map);
                if (!e.target.IsValid)
                {
                    return false;
                }
                Log(p.LabelShort + " 无可用边缘，改走「离地图中心最远处」。");
            }
            else if (entity || madAnimal)
            {
                e.mode = RetreatMode.ExitJob;
                e.target = exit;
                e.waitUntilEdge = entity;
            }
            else
            {
                e.mode = RetreatMode.WalkToEdge;
                e.target = exit;
            }

            active.Add(e);
            Issue(e, now, e.mode == RetreatMode.ExitJob ? ExitJobDef : JobDefOf.Goto);
            return true;
        }

        // ---------------- 筛选 ----------------

        private static bool IsTarget(Pawn p)
        {
            Faction player = Faction.OfPlayerSilentFail;
            if (player == null)
            {
                return false;
            }

            if (p.HostileTo(player) || p.InAggroMentalState)
            {
                return true;
            }

            MentalStateDef msd = p.MentalStateDef;
            return msd != null
                && (msd == MentalStateDefOf.Manhunter || msd == MentalStateDefOf.ManhunterPermanent);
        }

        private static bool CanHandle(Pawn p)
        {
            if (p.IsQuestLodger() || p.IsColonist || p.IsPrisonerOfColony || p.IsSlaveOfColony)
            {
                return false;
            }

            return p.Faction == null || p.Faction.def == null || !p.Faction.def.isPlayer;
        }

        private static bool IsHumanlike(Pawn p)
        {
            return p.RaceProps != null && p.RaceProps.Humanlike;
        }

        private static bool IsEntity(Pawn p)
        {
            try
            {
                return p.IsEntity;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ---------------- 位置 ----------------

        private static IntVec3 FindExit(Pawn pawn)
        {
            IntVec3 spot;
            try
            {
                if (RCellFinder.TryFindBestExitSpot(pawn, out spot))
                {
                    return spot;
                }
            }
            catch (Exception)
            {
            }

            // 兜底：从外圈往里扫最近的可行走格
            Map map = pawn.Map;
            for (int ring = 0; ring < 60; ring++)
            {
                for (int x = ring; x < map.Size.x - ring; x++)
                {
                    IntVec3 a = new IntVec3(x, 0, ring);
                    IntVec3 b = new IntVec3(x, 0, map.Size.z - 1 - ring);
                    if (a.Walkable(map) && a.Standable(map)) return a;
                    if (b.Walkable(map) && b.Standable(map)) return b;
                }
                for (int z = ring; z < map.Size.z - ring; z++)
                {
                    IntVec3 a = new IntVec3(ring, 0, z);
                    IntVec3 b = new IntVec3(map.Size.x - 1 - ring, 0, z);
                    if (a.Walkable(map) && a.Standable(map)) return a;
                    if (b.Walkable(map) && b.Standable(map)) return b;
                }
            }

            return IntVec3.Invalid;
        }

        private static IntVec3 FarthestCell(Map map)
        {
            IntVec3 cached;
            if (farthestCache.TryGetValue(map.uniqueID, out cached))
            {
                return cached;
            }

            IntVec3 center = map.Center;
            IntVec3 best = IntVec3.Invalid;
            int bestDist = -1;

            for (int x = 0; x < map.Size.x; x++)
            {
                for (int z = 0; z < map.Size.z; z++)
                {
                    IntVec3 c = new IntVec3(x, 0, z);
                    if (!c.Walkable(map) || !c.Standable(map))
                    {
                        continue;
                    }

                    int d = (c - center).LengthHorizontalSquared;
                    if (d > bestDist)
                    {
                        bestDist = d;
                        best = c;
                    }
                }
            }

            farthestCache[map.uniqueID] = best;
            return best;
        }

        // ---------------- Job ----------------

        private static JobDef ExitJobDef
        {
            get
            {
                if (exitJobDef == null)
                {
                    exitJobDef = DefDatabase<JobDef>.GetNamedSilentFail("ExitMapBest")
                        ?? DefDatabase<JobDef>.GetNamedSilentFail("ExitMap");
                }
                return exitJobDef;
            }
        }

        private static bool IsRunning(Entry e, JobDef def, bool matchTarget)
        {
            if (e.pawn.jobs == null || e.pawn.CurJob == null || def == null)
            {
                return false;
            }

            if (e.pawn.CurJobDef != def)
            {
                return false;
            }

            return !matchTarget || e.pawn.CurJob.targetA.Cell == e.target;
        }

        private static void Issue(Entry e, int now, JobDef def)
        {
            if (def == null)
            {
                // L2：def 缺失警告一次并放弃条目，让原版 AI 接管，不移出地图
                Warn("撤退 JobDef 缺失（ExitMapBest/ExitMap），放弃该条目。", 962220);
                e.done = true;
                return;
            }

            Pawn p = e.pawn;
            try
            {
                if (p.InMentalState && p.MentalState != null)
                {
                    p.MentalState.RecoverFromState();
                    if (p.InMentalState)
                    {
                        p.mindState.mentalStateHandler.Reset();
                    }
                }

                Detach(p);
                p.jobs.StopAll(false, true);

                Job job = new Job(def, e.target);
                job.locomotionUrgency = LocomotionUrgency.Sprint;
                job.expiryInterval = 600;
                job.checkOverrideOnExpire = false;
                job.canBashDoors = true;

                p.jobs.StartJob(job, JobCondition.InterruptForced, null, false, true);
                p.mindState.enemyTarget = null;
                e.lastIssueTick = now;
                e.issueFails = 0;   // L2：成功即清零失败计数
            }
            catch (Exception ex)
            {
                Warn("下发撤退 Job 失败：" + ex.Message, 962214);
                // L2：计数重试，连续失败达到上限才放手，不再一异常就移出
                e.issueFails++;
                e.lastIssueTick = now;
                if (e.issueFails >= IssueFailsToRelease)
                {
                    Release(p);
                    e.done = true;
                }
            }
        }

        private static void Detach(Pawn p)
        {
            try
            {
                Lord lord = p.GetLord();
                if (lord != null)
                {
                    lord.RemovePawn(p);
                }
            }
            catch (Exception)
            {
            }
        }

        private static void Release(Pawn p)
        {
            try
            {
                if (p.jobs != null && p.CurJob != null)
                {
                    p.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                }
            }
            catch (Exception)
            {
            }
        }

        // ---------------- 移出 / 阵营 ----------------

        private static void Remove(Entry e)
        {
            Pawn p = e.pawn;
            if (p == null || p.Destroyed)
            {
                return;
            }

            try
            {
                removedIds.Add(p.thingIDNumber);
                if (removedIds.Count > MaxRemovedIds)
                {
                    removedIds.Clear();
                }

                // S2：先处理携带物，避免被背着的殖民者随载体一起消失
                if (p.Spawned && p.carryTracker != null && p.carryTracker.CarriedThing != null)
                {
                    Thing carried;
                    if (!p.carryTracker.TryDropCarriedThing(p.Position, ThingPlaceMode.Near, out carried))
                    {
                        Warn("移出前放下携带物失败：" + p.LabelShort, 962219);
                    }
                }

                // S2：征召中的先解除征召
                if (p.Drafted && p.drafter != null)
                {
                    p.drafter.Drafted = false;
                }

                // S2：走原版离场通道，lord 通知 / world pawn 接收与丢弃判定由原版统一完成
                if (p.Spawned)
                {
                    p.ExitMap(false, Rot4.Invalid);
                }
                else if (!p.Destroyed)
                {
                    // 已不在地图上的，确保进入 world pawn 池
                    Find.WorldPawns.PassToWorld(p);
                }

                Log("已将 " + p.LabelShort + " 移出地图。");
            }
            catch (Exception ex)
            {
                Warn("移出地图失败：" + ex.Message, 962215);
            }
        }

        /// <returns>是否已完成转换。</returns>
        private static bool Neutralize(Pawn p)
        {
            if (!IsHumanlike(p))
            {
                return true;
            }

            // M2：转派系前再确认一次敌意，避免误改友好回归者
            if (!IsTarget(p))
            {
                return false;
            }

            try
            {
                Faction target = RefugeeFaction();
                if (target == null || p.Faction == target)
                {
                    return true;
                }

                Lord lord = p.GetLord();
                if (lord != null)
                {
                    lord.Notify_PawnLost(p, PawnLostCondition.Undefined);
                }

                string old = p.Faction != null ? p.Faction.Name : "无";
                p.SetFaction(target);
                p.mindState.enemyTarget = null;
                Log(p.LabelShort + " 由「" + old + "」转入难民阵营。");
                return true;
            }
            catch (Exception ex)
            {
                Warn("转中立失败：" + ex.Message, 962216);
                return false;
            }
        }

        private static Faction RefugeeFaction()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail("OutlanderRefugee");
            if (def == null)
            {
                return null;
            }

            if (refugeeFaction != null && refugeeFaction.def == def && !refugeeFaction.defeated)
            {
                return refugeeFaction;
            }

            Faction existing = Find.FactionManager.FirstFactionOfDef(def);
            if (existing != null && !existing.defeated)
            {
                refugeeFaction = existing;
                return existing;
            }

            try
            {
                Faction created = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def));
                if (created != null)
                {
                    Find.FactionManager.Add(created);
                    refugeeFaction = created;
                }
                return created;
            }
            catch (Exception ex)
            {
                Warn("生成难民派系失败：" + ex.Message, 962218);
                return null;
            }
        }

        private static void Log(string msg)
        {
            BinguinLogUtility.Log("强制撤退：" + msg, isDebug: false);
        }

        private static void Warn(string msg, int key)
        {
            BinguinLogUtility.WarningOnce("强制撤退：" + msg, key);
        }

        // ---------------- 调试 ----------------

        [DebugAction("冰鹅族", "技能对抗：全图强制撤退",
            actionType = DebugActionType.Action,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugRetreat()
        {
            int n = RetreatAll(Find.CurrentMap);
            Messages.Message("已强制 " + n + " 个单位开始撤退。", MessageTypeDefOf.NeutralEvent);
        }

        [DebugAction("冰鹅族", "技能对抗：撤退（单次，无压制）",
            actionType = DebugActionType.Action,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugRetreatOnce()
        {
            int n = RetreatAll(Find.CurrentMap, 0);
            Messages.Message("已强制 " + n + " 个单位开始撤退（单次）。", MessageTypeDefOf.NeutralEvent);
        }
    }

    /// <summary>逐帧驱动 + 存档压制窗口与撤退条目（M4）。</summary>
    public class GameComponent_BinguinForcedRetreat : GameComponent
    {
        // S1：标记本次是读档（LoadingVars 置位），FinalizeInit 据此跳过全量清理
        private bool loadedFromSave;

        public GameComponent_BinguinForcedRetreat(Game game)
            : base()
        {
        }

        /// <summary>
        /// S1：新开游戏时全量清理静态残留（含 refugeeFaction）。
        /// 读档时 ResumeAfterLoad 已完成同等清理并重建条目，且 FinalizeInit 在 PostLoadInit 之后运行，
        /// 此时再 Clear 会抹掉刚恢复的窗口与条目，故读档路径跳过。
        /// </summary>
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            if (loadedFromSave)
            {
                loadedFromSave = false;
                return;
            }
            ForcedRetreat_Binguin.Clear();
        }

        public override void GameComponentTick()
        {
            // M-4：改为每 game tick 驱动（GameComponentUpdate 是每渲染帧）
            ForcedRetreat_Binguin.Tick();
        }

        public override void ExposeData()
        {
            base.ExposeData();

            int until = ForcedRetreat_Binguin.SuppressUntilTick;
            Scribe_Values.Look<int>(ref until, "binguinForcedRetreatUntil", -1);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                ForcedRetreat_Binguin.SuppressUntilTick = until;
                loadedFromSave = true;
            }

            // M4：撤退条目 / 撤离组随存档保存与恢复
            if (Scribe.mode == LoadSaveMode.Saving || Scribe.mode == LoadSaveMode.LoadingVars)
            {
                ForcedRetreat_Binguin.ExposeRetreatData();
            }

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ForcedRetreat_Binguin.ResumeAfterLoad();
            }
        }
    }
}
