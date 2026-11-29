// ============================================================================
// 鱼池（2026-08-20 用户需求 v4）—— 进阶钓鱼学解锁，2x2 养殖池
//
// 功能：
//   ① 放苗：Gizmo → Dialog 选鱼种 → 殖民者搬运 1 条该鱼放入池中（JobDriver
//      Binguin_PondStock，非凭空消耗）；同种再放 = +1 条
//   ② 钓鱼：殖民者启用原版「钓鱼」工作自动来钓（WorkGiver_BinguinPondFishing）；
//      Gizmo 手动指派亦可。低于「保留鱼数」时不钓
//   ③ 鱼食：ITab_Storage 手动筛选食物（同打窝用具）+ WorkGiver 自动投喂进
//      鱼食容器（每池容器营养上限 5）；组内容器总营养 > 0 → 繁殖 +50%
//      （每池每天自然 4 / 鱼食 6），每 60000 tick 组内消耗 0.5 营养
//   ④ 蟹笼模块：Gizmo 开关，每 15000 tick 捕 池数 条；低于「保留鱼数」停捕
//   ⑤ 保留下限（keepMin）：Gizmo「保留鱼数」设置——鱼群 ≤ 保留数时停止
//      捕捞（钓鱼/蟹笼模块），让鱼繁殖恢复
//
// 连通模型（v4 改进，放置即连接）：
//   - 相邻（2x2 共享边，间距 2）的池在放置时即并入同一组（无论是否放苗）
//   - 同组判定 = 相邻 且 LeaderComp 相同（leaderThing 归并）
//   - 数据（鱼种/鱼群/开关/计时/保留下限）只存组长；组容量 = 组池数 × 20
//   - 拆组长：数据移交相邻同组员；无则鱼掉落地面
// ============================================================================

using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Binguin.Helper;

namespace Binguin.Feature.Fishing
{
    public class CompProperties_BinguinFishPond : CompProperties
    {
        public float catchIntervalTicks = 15000f;
        // ★ 2026-09：删除无人使用的 dayTicks 字段（tick 里用的是局部常量 rarePerDay）。

        public CompProperties_BinguinFishPond()
        {
            compClass = typeof(CompBinguinFishPond);
        }
    }

    public class CompBinguinFishPond : ThingComp
    {
        public const float MaxFishPerPond = 20f;

        // ---------- 组状态（组长持有；组员 fishDefName 同步存档） ----------
        public string fishDefName = "";    // 组鱼种（"" = 未放苗）
        public float fishCount;            // 组鱼群
        public bool autoCatchOn;           // 蟹笼模块
        /// <summary>
        /// 调温模块（2026-11-03）：开启后无视温度影响，每池耗电 200W。
        /// 不开启时：水温 &lt; 0℃ 或 &gt; 58℃ → 不繁殖，且每池每天死 1 条。
        /// </summary>
        public bool heaterOn;
        public float dieAccum;             // 温度不适时的死亡计时（Rare tick 累加）
        public float cachedTemp = 21f;     // 最近一次 Rare tick 的组平均温度（给检视面板用）
        public float reproAccum;           // 旧版繁殖计时（2026-11-03 起不再使用；保留仅为兼容旧存档）
        public float catchAccum;           // 蟹笼计时
        /// <summary>
        /// 已扣鱼数、还没生成到地上的"待放"数量。
        /// ★ 2026-11-02：蟹笼一次捕「池数」条，原来在同一 tick 里全部生成，
        ///   20 个池子的组会一帧冒出 20 条鱼。现在改成每个 Rare tick 放一条。
        /// </summary>
        public int pendingCatch;
        public float feedTickAccum;        // 鱼食消耗计时（每 dayTicks 组内耗 0.5）
        public float keepMinFish = 1f;     // ★ 保留下限：鱼群 ≤ 此值停捕
        //   ★ 2026-10-22 作者要求：默认 1（原来是 0）。蟹笼开着时默认 0 会把池子捞到空，
        //     而现在"只有空池才能放苗"，捞空之后这池就彻底没鱼了 —— 所以默认留 1 条。
        public int cachedGroupCount = -1;

        public Thing leaderThing;          // 组长 Thing；null/self = 组长
        private CompBinguinFishPond leaderCompCache;
        private static ThingDef cachedPondDef;

        // ★ 2026-09 性能：鱼池垂钓 job def 同样是常量 → 懒加载缓存（null 不缓存，
        //   保持 def 尚未加载时可重试的语义）。
        private static JobDef cachedPondFishJobDef;

        public static JobDef PondFishJobDef
        {
            get
            {
                if (cachedPondFishJobDef == null)
                {
                    cachedPondFishJobDef = DefDatabase<JobDef>.GetNamedSilentFail("Binguin_PondFish");
                }
                return cachedPondFishJobDef;
            }
        }

        private static ThingDef PondDef
        {
            get
            {
                if (cachedPondDef == null)
                {
                    cachedPondDef = DefDatabase<ThingDef>.GetNamedSilentFail("Binguin_FishPond");
                }
                return cachedPondDef;
            }
        }

        public CompBinguinFishPond LeaderComp
        {
            get
            {
                if (leaderThing == null || leaderThing == parent || leaderThing.Destroyed)
                {
                    return this;
                }
                if (leaderCompCache == null || leaderCompCache.parent != leaderThing)
                {
                    leaderCompCache = leaderThing.TryGetComp<CompBinguinFishPond>();
                }
                if (leaderCompCache == null)
                {
                    leaderThing = null;
                    return this;
                }
                return leaderCompCache;
            }
        }

        public bool IsLeaderComp { get { return leaderThing == null || leaderThing == parent; } }

        public CompProperties_BinguinFishPond Props
        {
            get { return (CompProperties_BinguinFishPond)props; }
        }

        // ★ 2026-09 性能：检视面板每帧读它 → 按 fishDefName 记忆化，
        //   不再每帧查一次 DefDatabase（鱼种名放苗后基本不变）。
        private string cachedFishLabelName;
        private string cachedFishLabel;

        public string FishLabel
        {
            get
            {
                CompBinguinFishPond lead = LeaderComp;
                string name = lead.fishDefName;
                if (string.IsNullOrEmpty(name))
                {
                    cachedFishLabelName = name;
                    cachedFishLabel = "Binguin_CompFishPond_01".Translate();
                    return cachedFishLabel;
                }
                if (cachedFishLabel == null || cachedFishLabelName != name)
                {
                    cachedFishLabelName = name;
                    ThingDef f = DefDatabase<ThingDef>.GetNamedSilentFail(name);
                    cachedFishLabel = f != null ? f.label : name;
                }
                return cachedFishLabel;
            }
        }

        public static bool AreAdjacent(Thing a, Thing b)
        {
            int dx = Mathf.Abs(a.Position.x - b.Position.x);
            int dz = Mathf.Abs(a.Position.z - b.Position.z);
            return (dx == 2 && dz == 0) || (dx == 0 && dz == 2);
        }

        // ================= 放置 / 拆毁 / 加载 =================

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (respawningAfterLoad)
            {
                if (leaderThing != null && leaderThing != parent && !leaderThing.Destroyed)
                {
                    CompBinguinFishPond c = leaderThing.TryGetComp<CompBinguinFishPond>();
                    if (c == null)
                    {
                        leaderThing = null;
                    }
                }
                // ★ 2026-11-03 读档：调温模块开着的话，把本组的 200W/池 重新挂上
                if (heaterOn)
                {
                    ApplyHeaterPower();
                }
                return;
            }
            // ★ 放置即连接：并入任意相邻池所在组（无论是否放苗）
            CompBinguinFishPond neighborLead = FindAdjacentLeader();
            if (neighborLead != null)
            {
                fishDefName = neighborLead.fishDefName;
                leaderThing = neighborLead.parent;
            }
            else
            {
                leaderThing = null;
            }
            // ★ 2026-11-02 错峰：新池组把蟹笼计时随机打散，避免同一批建成的池组
            //   在同一 tick 一起捕鱼（每个池组一次捕「池数」条）。
            catchAccum = Rand.Range(0f, Props.catchIntervalTicks / 250f);
            // ★ 2026-08-20 连接贴图：新池放进地图 → 自己与四邻的连接 mask
            //   都变了 → 重打地图网格（MapMeshOnly 建筑贴图在 mesh 里）
            DirtyConnectionVisuals(parent.Map);
        }

        // 连接贴图刷新：dirty 自己 2x2 与四邻格上鱼池的 2x2（放/拆时调用）
        // ★ 1.6 的 mesh 脏标记改成了 def 制（MapMeshFlagDef.Buildings.mask），
        //   不再是 MapMeshFlag 枚举 —— 用 def 查询拿 ulong mask
        private static ulong buildingsMeshMask;
        private static bool buildingsMeshMaskCached;

        private static ulong BuildingsMeshFlag()
        {
            // ★ 2026-09 性能：这个值在 def 加载完成后就是常量，但原实现每次
            //   放置/拆池都要做一遍 DefDatabase 查询 + AccessTools.Field + 反射
            //   取值。改成只算一次并缓存（拿不到值时同旧行为按第 3 位兜底）。
            if (buildingsMeshMaskCached)
            {
                return buildingsMeshMask;
            }
            // mask 是 MapMeshFlagDef 的私有字段（由 def 解析时按 index 赋值），
            // 用反射读；拿不到就按 Core 默认顺序 Buildings 在第 3 位兜底
            MapMeshFlagDef f = DefDatabase<MapMeshFlagDef>.GetNamedSilentFail("Buildings");
            if (f != null)
            {
                FieldInfo fi = AccessTools.Field(typeof(MapMeshFlagDef), "mask");
                if (fi != null)
                {
                    object v = fi.GetValue(f);
                    if (v != null && v is ulong)
                    {
                        buildingsMeshMask = (ulong)v;
                        buildingsMeshMaskCached = true;
                        return buildingsMeshMask;
                    }
                }
            }
            buildingsMeshMask = (ulong)1 << 3;
            buildingsMeshMaskCached = true;
            return buildingsMeshMask;
        }

        private void DirtyConnectionVisuals(Map map)
        {
            if (map == null || map.mapDrawer == null || parent == null)
            {
                return;
            }
            ulong flag = BuildingsMeshFlag();
            IntVec3 pos = parent.Position;
            // 自己 2x2 的四个格
            for (int dx = 0; dx < 2; dx++)
            {
                for (int dz = 0; dz < 2; dz++)
                {
                    map.mapDrawer.MapMeshDirty(pos + new IntVec3(dx, 0, dz), flag);
                }
            }
            // 四邻（间距 2）可能贴边的池：整池 2x2 dirty
            IntVec3[] offsets = new IntVec3[]
            {
                new IntVec3(0, 0, -2), new IntVec3(2, 0, 0),
                new IntVec3(0, 0, 2), new IntVec3(-2, 0, 0)
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                IntVec3 cell = pos + offsets[i];
                if (!cell.InBounds(map) || PondDef == null)
                {
                    continue;
                }
                List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
                for (int j = 0; j < things.Count; j++)
                {
                    Thing t = things[j];
                    if (t != null && !t.Destroyed && t.def == PondDef)
                    {
                        for (int dx = 0; dx < 2; dx++)
                        {
                            for (int dz = 0; dz < 2; dz++)
                            {
                                map.mapDrawer.MapMeshDirty(t.Position + new IntVec3(dx, 0, dz), flag);
                            }
                        }
                    }
                }
            }
        }

        private CompBinguinFishPond FindAdjacentLeader()
        {
            if (parent == null || parent.Map == null || PondDef == null)
            {
                return null;
            }
            List<Thing> ponds = parent.Map.listerThings.ThingsOfDef(PondDef);
            for (int i = 0; i < ponds.Count; i++)
            {
                Thing t = ponds[i];
                if (t == parent || t.Destroyed)
                {
                    continue;
                }
                CompBinguinFishPond c = t.TryGetComp<CompBinguinFishPond>();
                if (c == null)
                {
                    continue;
                }
                CompBinguinFishPond lead = c.LeaderComp;
                if (lead != null && lead.parent != null && AreAdjacent(parent, t))
                {
                    return lead;
                }
            }
            return null;
        }

        public override void PostDeSpawn(Map map, DestroyMode mode)
        {
            base.PostDeSpawn(map, mode);
            DirtyConnectionVisuals(map);
            CompBinguinFishPond oldLeader = LeaderComp;
            if (map == null || PondDef == null || oldLeader == null) return;
            float totalFish = oldLeader.fishCount + oldLeader.pendingCatch;
            string species = oldLeader.fishDefName;
            bool automatic = oldLeader.autoCatchOn;
            float reserve = oldLeader.keepMinFish;
            float repro = oldLeader.reproAccum, caught = oldLeader.catchAccum, fed = oldLeader.feedTickAccum;
            bool heated = oldLeader.heaterOn;
            List<Thing> remaining = new List<Thing>();
            foreach (Thing pond in map.listerThings.ThingsOfDef(PondDef))
            {
                if (pond == parent || pond.Destroyed) continue;
                CompBinguinFishPond c = pond.TryGetComp<CompBinguinFishPond>();
                if (c != null && (c.parent == oldLeader.parent || c.leaderThing == oldLeader.parent))
                    remaining.Add(pond);
            }
            remaining.Sort((x, y) => x.thingIDNumber.CompareTo(y.thingIDNumber));
            int count = remaining.Count;
            int retained = Mathf.FloorToInt(Mathf.Min(totalFish, count * MaxFishPerPond));
            int assigned = 0, processedPonds = 0;
            HashSet<Thing> visited = new HashSet<Thing>();
            foreach (Thing start in remaining)
            {
                if (!visited.Add(start)) continue;
                List<Thing> group = new List<Thing> { start };
                for (int i = 0; i < group.Count; i++)
                    foreach (Thing other in remaining)
                        if (!visited.Contains(other) && AreAdjacent(group[i], other))
                        { visited.Add(other); group.Add(other); }
                CompBinguinFishPond leader = start.TryGetComp<CompBinguinFishPond>();
                foreach (Thing member in group)
                {
                    CompBinguinFishPond c = member.TryGetComp<CompBinguinFishPond>();
                    c.leaderThing = member == start ? null : start;
                    c.leaderCompCache = null;
                    c.cachedGroupCount = -1;
                    c.fishDefName = species;
                    c.fishCount = 0f;
                    c.pendingCatch = 0;
                }
                processedPonds += group.Count;
                int cumulative = retained * processedPonds / count;
                leader.fishCount = cumulative - assigned;
                assigned = cumulative;
                leader.autoCatchOn = automatic;
                leader.keepMinFish = Mathf.Min(reserve, group.Count * MaxFishPerPond);
                leader.reproAccum = repro;
                leader.catchAccum = caught;
                leader.feedTickAccum = fed;
                leader.heaterOn = heated;
                leader.dieAccum = 0f;
                leader.ApplyHeaterPower();
            }
            // 分配按池数保留总量，超过剩余总容量的完整鱼掉落。
            int excess = Mathf.FloorToInt(Mathf.Max(0f, totalFish - retained));
            ThingDef fishDef = DefDatabase<ThingDef>.GetNamedSilentFail(species);
            int dropped = 0;
            while (excess > 0 && fishDef != null)
            {
                Thing fish = ThingMaker.MakeThing(fishDef);
                fish.stackCount = Mathf.Min(excess, fishDef.stackLimit);
                excess -= fish.stackCount;
                if (!GenPlace.TryPlaceThing(fish, parent.Position, map, ThingPlaceMode.Near, null)) break;
                dropped += fish.stackCount;
            }
            // ★ 2026-10-22：拆池时超出剩余容量的鱼会掉在地上 —— 给个提示，
            //   否则玩家会以为鱼被吞了。
            if (dropped > 0)
            {
                Messages.Message("Binguin_CompFishPond_31".Translate(dropped.ToString()),
                    MessageTypeDefOf.NeutralEvent, false);
            }
            leaderThing = null;
            fishCount = 0f;
            pendingCatch = 0;
        }

        // ================= 组信息（BFS：相邻 且 LeaderComp 相同） =================

        private static Texture2D pondGizmoIcon;

        private static Texture2D PondGizmoIcon
        {
            get
            {
                if (pondGizmoIcon == null)
                {
                    pondGizmoIcon = ContentFinder<Texture2D>.Get(
                        "Things/Building/Binguin/FishPond", false);
                }
                return pondGizmoIcon;
            }
        }

        public List<Thing> GetGroupThings()
        {
            List<Thing> result = new List<Thing>();
            if (parent == null || parent.Map == null || PondDef == null)
            {
                // 不能把 null 塞进列表：后续 GroupFeedNutritionOf / ConsumeGroupFeedOf
                // 会对每个元素调 TryGetComp，会直接 NRE。
                return result;
            }
            Thing myLead = LeaderComp != null ? LeaderComp.parent : parent;
            HashSet<Thing> visited = new HashSet<Thing>();
            Queue<Thing> queue = new Queue<Thing>();
            visited.Add(parent);
            queue.Enqueue(parent);
            // ★ 2026-09 性能：组内所有池必在同一张地图上（按相邻 2 格连接），
            //   原来每个出队节点都重新取一次 ThingsOfDef 列表（O(池数) 次），
            //   现在整轮 BFS 只取一次。
            List<Thing> ponds = parent.Map.listerThings.ThingsOfDef(PondDef);
            while (queue.Count > 0)
            {
                Thing cur = queue.Dequeue();
                result.Add(cur);
                for (int i = 0; i < ponds.Count; i++)
                {
                    Thing t = ponds[i];
                    if (t.Destroyed || visited.Contains(t))
                    {
                        continue;
                    }
                    CompBinguinFishPond c = t.TryGetComp<CompBinguinFishPond>();
                    if (c == null)
                    {
                        continue;
                    }
                    CompBinguinFishPond lead = c.LeaderComp;
                    if (lead == null || lead.parent == null || lead.parent != myLead)
                    {
                        continue;
                    }
                    if (AreAdjacent(cur, t))
                    {
                        visited.Add(t);
                        queue.Enqueue(t);
                    }
                }
            }
            return result;
        }

        public int GroupPondCount()
        {
            List<Thing> g = GetGroupThings();
            return g != null && g.Count > 0 ? g.Count : 1;
        }

        public int CachedGroupPondCount()
        {
            if (cachedGroupCount < 0)
            {
                cachedGroupCount = GroupPondCount();
            }
            return cachedGroupCount;
        }

        public float GroupCapacity()
        {
            return GroupPondCount() * MaxFishPerPond;
        }

        public float CachedGroupCapacity()
        {
            return CachedGroupPondCount() * MaxFishPerPond;
        }

        // ★ 2026-09 性能：检视面板每帧调用 → 用 CompTickRare 里算好的缓存值
        //   （最多滞后一个 Rare tick = 4 秒，面板显示无感）。
        public float cachedGroupFeed;

        // 组内鱼食总营养（扫描各池 CompBinguinPondFeed 容器）
        public float GroupFeedNutrition()
        {
            return GroupFeedNutritionOf(GetGroupThings());
        }

        private static float GroupFeedNutritionOf(List<Thing> group)
        {
            float total = 0f;
            if (group == null)
            {
                return 0f;
            }
            for (int i = 0; i < group.Count; i++)
            {
                CompBinguinPondFeed feed = group[i].TryGetComp<CompBinguinPondFeed>();
                if (feed != null)
                {
                    total += feed.NutritionLeft;
                }
            }
            return total;
        }

        // 组内容器营养上限 = 池数 × 5
        public float GroupFeedCapacity()
        {
            return GroupPondCount() * CompBinguinPondFeed.MaxNutrition;
        }

        // ================= Tick（组长；Rare） =================

        public override void CompTickRare()
        {
            base.CompTickRare();
            if (parent == null || parent.Map == null || !IsLeaderComp)
            {
                return;
            }
            cachedGroupCount = -1;
            if (string.IsNullOrEmpty(fishDefName))
            {
                return;
            }

            // ★ 2026-11-02：先把上一轮"待放"的鱼放掉（每个 Rare tick 一条）
            if (pendingCatch > 0)
            {
                if (SpawnOneFish())
                {
                    pendingCatch--;
                }
                else
                {
                    fishCount += pendingCatch;   // 周围放不下，把没放的还回去
                    pendingCatch = 0;
                }
            }

            const float rarePerDay = 60000f / 250f; // 240 次/天
            // ★ 2026-09 性能：这一轮 tick 原来最多跑 3 次组 BFS（GetGroupThings：
            //   一次算鱼食、CachedGroupPondCount 再跑两次）。现在整轮只跑一次，
            //   池数/鱼食/消耗全部复用同一份结果。
            List<Thing> group = GetGroupThings();
            int ponds = group.Count > 0 ? group.Count : 1;
            cachedGroupCount = ponds;
            cachedGroupFeed = GroupFeedNutritionOf(group);
            float groupFeed = cachedGroupFeed;

            // ★★ 2026-11-03 温度系统：
            //   水温 < 0℃ 或 > 58℃ → 不繁殖，且每池每天死 1 条；
            //   开了调温模块并且每个池都通着电 → 无视温度（每池 200W）。
            if (heaterOn)
            {
                // 组可能刚并入新池子：每次 Rare tick 重新下发一次供电
                ApplyHeaterPower();
            }

            float temp = GroupTemperature(group);
            cachedTemp = temp;
            bool heaterWorks = heaterOn && GroupPowered(group);
            bool tempOk = heaterWorks || (temp >= 0f && temp <= 58f);
            if (!tempOk)
            {
                dieAccum += 1f;
                if (dieAccum >= rarePerDay)
                {
                    dieAccum = 0f;
                    float die = Mathf.Min(fishCount, ponds);   // 每池每天 1 条
                    fishCount -= die;
                    BinguinLogUtility.Log("鱼池水温 " + temp.ToString("0.0")
                        + "℃ 超出 0~58℃，且未开调温模块：本次死亡 " + die.ToString("0")
                        + " 条鱼。", severity: 1, isDebug: false);
                }
            }
            else
            {
                dieAccum = 0f;
            }

            // 鱼食消耗：有营养时每 dayTicks 从组内容器耗 0.5
            if (groupFeed > 0f)
            {
                feedTickAccum += 1f;
                if (feedTickAccum >= rarePerDay)
                {
                    feedTickAccum = 0f;
                    ConsumeGroupFeedOf(group, 0.5f);
                }
            }

            // ★★ 2026-11-03 作者定稿的繁殖曲线（逻辑斯蒂式，峰值在 K/2）：
            //   每池每天 = 基础 1 条
            //             + 打窝 0.5 条（+50%，只在组内有鱼食时）
            //             + 曲线 0~1 条（4N(K−N)/K²，N=K/2 时正好 1 ⇒ 总速翻倍）
            //   ⇒ 峰值（K/2、有打窝）= 1 + 0.5 + 1 = **2.5 条/池/天**
            //   曲线两端为 0：鱼很少时不会一夜爆池，接近满池时也不会无限堆。
            //   按每个 Rare tick 分摊（perDay / 240），生长是连续的。
            //   ★ 温度不适宜时整段不执行（只死不生）。
            float cap = ponds * MaxFishPerPond;
            if (tempOk && fishCount < cap)
            {
                float k = Mathf.Max(1f, cap);
                float curve = 4f * fishCount * (k - fishCount) / (k * k);
                if (curve < 0f) curve = 0f;
                float perDayPerPond = 1f + (groupFeed > 0f ? 0.5f : 0f) + curve;
                fishCount = Mathf.Min(cap, fishCount + perDayPerPond * ponds / rarePerDay);
            }

            // 蟹笼模块：每 catchIntervalTicks 捕 池数 条；保留下限保护
            if (autoCatchOn)
            {
                catchAccum += 1f;
                float rarePerCatch = Props.catchIntervalTicks / 250f;
                if (catchAccum >= rarePerCatch)
                {
                    catchAccum = 0f;
                    int n = ponds;
                    // 不捕到低于保留数
                    int allowed = Mathf.FloorToInt(Mathf.Max(0f, fishCount - keepMinFish));
                    int take = Mathf.Min(n, allowed);
                    if (take > 0)
                    {
                        // ★ 2026-11-02：先扣鱼数，再交给 pendingCatch 分批生成
                        fishCount -= take;
                        pendingCatch += take;
                    }
                }
            }
        }

        // ================= 温度 / 调温模块（2026-11-03） =================

        /// <summary>组内所有池的平均温度（有池没图时回退 21℃）。</summary>
        private static float GroupTemperature(List<Thing> group)
        {
            if (group == null || group.Count == 0)
            {
                return 21f;
            }
            float sum = 0f;
            int n = 0;
            for (int i = 0; i < group.Count; i++)
            {
                Thing t = group[i];
                if (t == null || !t.Spawned || t.Map == null)
                {
                    continue;
                }
                sum += t.Position.GetTemperature(t.Map);
                n++;
            }
            return n > 0 ? sum / n : 21f;
        }

        /// <summary>组内**每个**池都通着电（且没断电）才算调温模块生效。</summary>
        private static bool GroupPowered(List<Thing> group)
        {
            if (group == null || group.Count == 0)
            {
                return false;
            }
            for (int i = 0; i < group.Count; i++)
            {
                Thing t = group[i];
                if (t == null || !t.Spawned)
                {
                    return false;
                }
                CompPowerTrader pt = t.TryGetComp<CompPowerTrader>();
                if (pt == null || !pt.PowerOn || pt.PowerNet == null)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>整组一起开/关调温模块（任意一个池的按钮都作用于整片连通水池）。</summary>
        public void SetHeaterForGroup(bool on)
        {
            List<Thing> group = GetGroupThings();
            for (int i = 0; i < group.Count; i++)
            {
                Thing t = group[i];
                if (t == null || !t.Spawned)
                {
                    continue;
                }
                CompBinguinFishPond c = t.TryGetComp<CompBinguinFishPond>();
                if (c != null)
                {
                    c.heaterOn = on;
                }
            }
            ApplyHeaterPower();
        }

        /// <summary>把调温模块的耗电（每池 200W）应用到组内每个池；关闭时归零。</summary>
        public void ApplyHeaterPower()
        {
            List<Thing> group = GetGroupThings();
            for (int i = 0; i < group.Count; i++)
            {
                Thing t = group[i];
                if (t == null || !t.Spawned)
                {
                    continue;
                }
                CompPowerTrader pt = t.TryGetComp<CompPowerTrader>();
                if (pt == null)
                {
                    continue;
                }
                if (heaterOn)
                {
                    pt.PowerOn = true;
                    pt.PowerOutput = -200f;   // 负数 = 耗电 200W
                }
                else
                {
                    pt.PowerOutput = 0f;
                }
            }
        }

        private void ConsumeGroupFeed(float need)
        {
            ConsumeGroupFeedOf(GetGroupThings(), need);
        }

        private void ConsumeGroupFeedOf(List<Thing> group, float need)
        {
            float left = need;
            if (group == null)
            {
                return;
            }
            for (int i = 0; i < group.Count && left > 0.001f; i++)
            {
                CompBinguinPondFeed feed = group[i].TryGetComp<CompBinguinPondFeed>();
                if (feed != null && feed.NutritionLeft > 0f)
                {
                    left -= feed.ConsumeNutrition(left);
                }
            }
        }

        // ================= 放苗（殖民者搬运由 JobDriver 完成，成功后调用） =================

        // 把一条鱼放入池中：**只有空池才能放苗**（作者 2026-10-22 要求）。
        // 空池放苗 = 定种 + 1 条；之后靠自然繁殖长大，不再支持"同种 +1"。
        public bool TryStock(string defName)
        {
            CompBinguinFishPond lead = LeaderComp;
            if (lead == null)
            {
                return false;
            }
            if (lead.fishCount > 0.01f)
            {
                return false;   // 池里已经有鱼了（要换鱼种/重新放苗只能先捞空）
            }
            lead.fishDefName = defName;
            lead.fishCount = 1f;
            return true;
        }

        /// <summary>现在能不能放苗（供对话框判断：只有空池才行）。</summary>
        public bool CanStockNow()
        {
            CompBinguinFishPond lead = LeaderComp;
            return lead != null && lead.fishCount <= 0.01f;
        }

        // 钓鱼扣 1（受保留数保护：<= keepMin 时不钓）
        public bool TryCatchOne()
        {
            CompBinguinFishPond lead = LeaderComp;
            if (lead == null || string.IsNullOrEmpty(lead.fishDefName))
            {
                return false;
            }
            if (lead.fishCount <= lead.keepMinFish + 0.01f)
            {
                return false;
            }
            lead.fishCount -= 1f;
            if (!lead.SpawnOneFish())
            {
                lead.fishCount += 1f;   // ★ 鱼放不出来就扣回去，别让鱼凭空消失
                return false;
            }
            return true;
        }

        // 自动钓鱼工作是否可以钓（供 WorkGiver 判断）
        public bool CanFishNow()
        {
            CompBinguinFishPond lead = LeaderComp;
            return lead != null
                && !string.IsNullOrEmpty(lead.fishDefName)
                && lead.fishCount > lead.keepMinFish + 0.01f;
        }

        private bool SpawnOneFish()
        {
            CompBinguinFishPond lead = LeaderComp;
            if (lead == null)
            {
                return false;
            }
            ThingDef f = DefDatabase<ThingDef>.GetNamedSilentFail(lead.fishDefName);
            if (f == null || lead.parent == null || lead.parent.Map == null)
            {
                return false;
            }
            Thing fish = ThingMaker.MakeThing(f);
            fish.stackCount = 1;
            // ★ 2026-10-22：返回值要检查 —— 周围没落点时会生成失败，
            //   调用方（手动钓/蟹笼）必须把鱼数扣回去，否则鱼就"蒸发"了。
            return GenPlace.TryPlaceThing(fish, lead.parent.Position, lead.parent.Map,
                ThingPlaceMode.Near, null);
        }

        // ================= Gizmo =================

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo g in base.CompGetGizmosExtra())
            {
                yield return g;
            }
            CompBinguinFishPond lead = LeaderComp;
            if (lead == null || lead.parent == null || lead.parent.Destroyed)
            {
                yield break;
            }

            // 放苗（★ 2026-10-22 作者要求：只有空池才能放苗）
            Texture2D pondIcon = PondGizmoIcon;
            bool canStock = lead.CanStockNow();
            Command_Action stock = new Command_Action();
            stock.defaultLabel = "Binguin_CompFishPond_02".Translate();
            stock.defaultDesc = canStock
                ? "Binguin_CompFishPond_04".Translate()
                : "Binguin_CompFishPond_32".Translate();
            stock.icon = pondIcon;
            stock.action = delegate
            {
                Find.WindowStack.Add(new Dialog_BinguinStockFish(lead));
            };
            yield return stock;

            if (!string.IsNullOrEmpty(lead.fishDefName))
            {
                // 手动钓鱼
                Command_Action fishCmd = new Command_Action();
                fishCmd.defaultLabel = "Binguin_CompFishPond_07".Translate();
                fishCmd.defaultDesc = "Binguin_CompFishPond_08".Translate()
                    + "Binguin_CompFishPond_09".Translate() + lead.keepMinFish.ToString("0") + "Binguin_CompFishPond_10".Translate()
                    + "Binguin_CompFishPond_11".Translate();
                fishCmd.icon = pondIcon;
                fishCmd.action = delegate { StartFishing(lead); };
                yield return fishCmd;

                // 保留下限
                Command_Action keep = new Command_Action();
                keep.defaultLabel = "Binguin_CompFishPond_12".Translate();
                keep.defaultDesc = "Binguin_CompFishPond_13".Translate()
                    + lead.keepMinFish.ToString("0") + "Binguin_CompFishPond_14".Translate() + lead.CachedGroupCapacity().ToString("0");
                keep.icon = pondIcon;
                keep.action = delegate
                {
                    Find.WindowStack.Add(new Dialog_BinguinPondKeep(lead));
                };
                yield return keep;

                // 蟹笼模块
                Command_Toggle toggle = new Command_Toggle();
                toggle.defaultLabel = "Binguin_CompFishPond_15".Translate();
                toggle.defaultDesc = "Binguin_CompFishPond_16".Translate();
                toggle.icon = ContentFinder<Texture2D>.Get("Things/Building/Binguin/CrabTrap", false);
                toggle.isActive = delegate { return lead.autoCatchOn; };
                toggle.toggleAction = delegate
                {
                    lead.autoCatchOn = !lead.autoCatchOn;
                    // ★ 2026-10-22：开蟹笼时保留下限至少 1 条 —— 现在"只有空池能放苗"，
                    //   捞空之后这池就再也放不进去了。
                    if (lead.autoCatchOn && lead.keepMinFish < 1f)
                    {
                        lead.keepMinFish = 1f;
                    }
                    // ★ 2026-11-02 错峰：刚打开时随机一下计时，不要和别的池组对齐
                    if (lead.autoCatchOn && lead.catchAccum <= 0f)
                    {
                        lead.catchAccum = Rand.Range(0f, lead.Props.catchIntervalTicks / 250f);
                    }
                };
                yield return toggle;
            }

            // ★ 2026-11-03 调温模块：开启后无视温度，每池 200W
            Command_Toggle heater = new Command_Toggle();
            heater.defaultLabel = "Binguin_CompFishPond_33".Translate();
            heater.defaultDesc = "Binguin_CompFishPond_34".Translate();
            heater.icon = PondGizmoIcon;
            heater.isActive = delegate { return lead.heaterOn; };
            heater.toggleAction = delegate
            {
                lead.SetHeaterForGroup(!lead.heaterOn);
            };
            yield return heater;
        }

        private void StartFishing(CompBinguinFishPond lead)
        {
            Map map = lead.parent != null ? lead.parent.Map : null;
            if (map == null)
            {
                return;
            }
            if (!lead.CanFishNow())
            {
                Messages.Message("Binguin_CompFishPond_17".Translate() + lead.keepMinFish.ToString("0")
                    + "Binguin_CompFishPond_18".Translate(), lead.parent, MessageTypeDefOf.RejectInput, false);
                return;
            }
            Pawn fisher = null;
            float best = float.MaxValue;
            for (int i = 0; i < map.mapPawns.FreeColonists.Count; i++)
            {
                Pawn p = map.mapPawns.FreeColonists[i];
                if (p.Downed || p.InMentalState || p.workSettings == null)
                {
                    continue;
                }
                float d = p.Position.DistanceTo(lead.parent.Position);
                if (d < best)
                {
                    best = d;
                    fisher = p;
                }
            }
            if (fisher == null)
            {
                Messages.Message("Binguin_CompFishPond_19".Translate(), lead.parent, MessageTypeDefOf.RejectInput, false);
                return;
            }
            JobDef jd = PondFishJobDef;
            if (jd == null)
            {
                return;
            }
            Job job = new Job(jd, lead.parent);
            job.count = 1;
            fisher.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        public override string CompInspectStringExtra()
        {
            CompBinguinFishPond lead = LeaderComp;
            if (lead == null)
            {
                return null;
            }
            if (string.IsNullOrEmpty(lead.fishDefName))
            {
                return "Binguin_CompFishPond_20".Translate()
                    + "Binguin_CompFishPond_21".Translate() + lead.CachedGroupPondCount().ToString("0");
            }
            int n = lead.CachedGroupPondCount();
            float cap = n * MaxFishPerPond;
            // ★ 2026-09 性能：面板每帧调用——鱼食读 Rare tick 缓存，容量直接由
            //   n 换算（原来又跑一次 BFS：GroupFeedNutrition + GroupFeedCapacity）。
            float feed = lead.cachedGroupFeed;
            return "Binguin_CompFishPond_22".Translate() + lead.FishLabel + "（" + n.ToString("0") + "Binguin_CompFishPond_23".Translate()
                + "Binguin_CompFishPond_24".Translate() + lead.fishCount.ToString("0") + " / " + cap.ToString("0")
                + "Binguin_CompFishPond_25".Translate() + lead.keepMinFish.ToString("0") + "）\n"
                + "Binguin_CompFishPond_26".Translate() + feed.ToString("0.0") + " / " + (n * CompBinguinPondFeed.MaxNutrition).ToString("0")
                + (feed > 0f ? (string)"Binguin_CompFishPond_27".Translate() : "") + "\n"
                + "Binguin_CompFishPond_28".Translate() + (lead.autoCatchOn ? "Binguin_CompFishPond_29".Translate() : "Binguin_CompFishPond_30".Translate())
                + "\n" + "Binguin_CompFishPond_35".Translate(
                    (lead.heaterOn ? "Binguin_CompFishPond_36" : "Binguin_CompFishPond_37").Translate(),
                    lead.cachedTemp.ToString("0.0"));
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look<string>(ref fishDefName, "pondFishDef", "", false);
            Scribe_Values.Look<float>(ref fishCount, "pondFishCount", 0f, false);
            Scribe_Values.Look<bool>(ref autoCatchOn, "pondAutoCatch", false, false);
            Scribe_Values.Look<bool>(ref heaterOn, "pondHeaterOn", false, false);
            Scribe_Values.Look<float>(ref dieAccum, "pondDieAccum", 0f, false);
            Scribe_Values.Look<float>(ref reproAccum, "pondReproAccum", 0f, false);
            Scribe_Values.Look<float>(ref catchAccum, "pondCatchAccum", 0f, false);
            Scribe_Values.Look<int>(ref pendingCatch, "pondPendingCatch", 0, false);
            Scribe_Values.Look<float>(ref feedTickAccum, "pondFeedTickAccum", 0f, false);
            Scribe_Values.Look<float>(ref keepMinFish, "pondKeepMinFish", 1f, false);
            Scribe_References.Look<Thing>(ref leaderThing, "pondLeaderThing", false);
            // ★ 2026-10-22 老存档迁移：蟹笼开着但保留下限是 0 的，抬到 1。
            //   现在"只有空池能放苗"，捞空之后池子没法再放鱼 —— 老档会直接卡死。
            if (autoCatchOn && keepMinFish < 1f)
            {
                keepMinFish = 1f;
            }
            cachedGroupCount = -1;
        }
    }
}
