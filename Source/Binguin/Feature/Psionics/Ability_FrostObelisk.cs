// ============================================================================
// 6 级灵能「永冻方尖碑」（2026-12-21，建筑类技能）v2
//
//   2026-12-21 用户追加要求：
//     · 2×2 建筑、耐久 900、持续 3 小时（7500 tick）
//     · 落地时摧毁下方建筑
//     · 落地立即释放一次「冰冻龙卷风」，之后每小时一次，共 3 次
//       （age = 0 / 2500 / 5000 tick）
//     · 冰冻龙卷风参考原版靶向飓风（TornadoGenerator → Tornado），但更小，
//       并且会朝敌人方向移动
//
//   · 能力：40% 精神力、50 心灵熵、瞄准 3 秒、冷却 1 天、射程 31.9（2026-12-21 调）
//   · 方尖碑：800→900 HP（XML），Faction = 施法者阵营
//   · 冰冻龙卷风 IceTornado_Binguin：见本文件后半
// ============================================================================

using System;
using System.Collections.Generic;
using UnityEngine;
using RimWorld;
using Verse;
using Verse.Sound;

using Binguin.Helper;
using Binguin.Util;

namespace Binguin.Feature.Psionics
{
    // ==================== 能力效果：召唤方尖碑 ====================
    public class CompProperties_BinguinFrostObeliskAbility : CompProperties_AbilityEffect
    {
        public string buildingDefName = "Binguin_FrostObelisk";

        public CompProperties_BinguinFrostObeliskAbility()
        {
            compClass = typeof(CompAbilityEffect_BinguinFrostObelisk);
        }
    }

    public class CompAbilityEffect_BinguinFrostObelisk : CompAbilityEffect
    {
        public new CompProperties_BinguinFrostObeliskAbility Props
        {
            get { return (CompProperties_BinguinFrostObeliskAbility)props; }
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn caster = parent.pawn;
            if (caster == null || caster.Map == null)
            {
                return false;
            }
            Map map = caster.Map;
            if (!target.IsValid || !target.Cell.InBounds(map))
            {
                return false;
            }
            // 占地检查与 Apply 的生成矩形保持同一来源（按建筑 def.size，当前 2×2，目标格为左下角）：
            // 四格都要在地图内、不是水/无地形。
            foreach (IntVec3 c in FootprintRect(target.Cell))
            {
                if (!c.InBounds(map))
                {
                    return false;
                }
                TerrainDef terrain = c.GetTerrain(map);
                if (terrain == null || terrain.IsWater)
                {
                    if (throwMessages)
                    {
                        Messages.Message("Binguin_FrostObelisk_BadCell".Translate(), caster, MessageTypeDefOf.RejectInput, false);
                    }
                    BinguinLogUtility.Log("永冻方尖碑目标格无效（水/无地形）：" + c, severity: 1, isDebug: false);
                    return false;
                }
            }
            return base.Valid(target, throwMessages);
        }

        // ★ 性能：Valid 在瞄准期间每帧被调用（Verb_CastAbility.OnGUI → ValidateTarget），
        //   而 buildingDefName 不会变 → 懒加载缓存（缺失时保留原来的重试语义）。
        private DefLookup<ThingDef> buildingDefLookup;

        private ThingDef BuildingDef
        {
            get
            {
                if (buildingDefLookup == null)
                {
                    buildingDefLookup = new DefLookup<ThingDef>(Props.buildingDefName, true);
                }
                return buildingDefLookup.Value;
            }
        }

        /// <summary>方尖碑占地矩形：目标格为左下角，尺寸取建筑 ThingDef.size（缺省按 2×2）。</summary>
        private CellRect FootprintRect(IntVec3 origin)
        {
            ThingDef def = BuildingDef;
            IntVec2 size = (def != null && def.size.x > 0 && def.size.z > 0)
                ? def.size
                : new IntVec2(2, 2);
            return GenAdj.OccupiedRect(origin, Rot4.North, size);
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
        {
            return Valid(target, false);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            try
            {
                base.Apply(target, dest);
                Pawn caster = parent.pawn;
                if (caster == null || caster.Map == null)
                {
                    return;
                }
                Map map = caster.Map;
                ThingDef def = BuildingDef;
                if (def == null)
                {
                    BinguinLogUtility.Log("永冻方尖碑：找不到建筑 ThingDef " + Props.buildingDefName, severity: 1, isDebug: false);
                    return;
                }
                IntVec3 origin = target.Cell;
                // 与 Valid 使用同一占地矩形，避免校验格与实际生成格不一致
                CellRect rect = FootprintRect(origin);

                // ★ 落地时摧毁下方建筑（先摧毁再生成）
                int destroyed = DestroyBuildingsInRect(rect, map, def);

                Building obelisk = ThingMaker.MakeThing(def, null) as Building;
                if (obelisk == null)
                {
                    BinguinLogUtility.Log("永冻方尖碑：建筑 def 不是 Building", severity: 1, isDebug: false);
                    return;
                }
                GenSpawn.Spawn(obelisk, origin, map, Rot4.North);
                if (caster.Faction != null)
                {
                    obelisk.SetFaction(caster.Faction);
                }
                FleckDef fleck = DefDatabase<FleckDef>.GetNamedSilentFail("Binguin_IceDust");
                if (fleck != null)
                {
                    FleckMaker.Static(origin, map, fleck, 2.5f);
                }
                BinguinLogUtility.Log("永冻方尖碑：在 " + origin + " 召唤成功（摧毁下方建筑 " + destroyed + " 个）");
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("永冻方尖碑施放异常：" + e.Message, severity: 2, isDebug: false);
            }
        }

        private static int DestroyBuildingsInRect(CellRect rect, Map map, ThingDef obeliskDef)
        {
            int destroyed = 0;
            List<Thing> tmp = new List<Thing>();
            foreach (IntVec3 c in rect)
            {
                if (!c.InBounds(map))
                {
                    continue;
                }
                tmp.Clear();
                tmp.AddRange(c.GetThingList(map));
                for (int i = 0; i < tmp.Count; i++)
                {
                    Thing t = tmp[i];
                    if (t == null || t.Destroyed)
                    {
                        continue;
                    }
                    if (t.def == obeliskDef)
                    {
                        continue; // 不摧毁同类（比如自己）
                    }
                    // 只摧毁「建筑」类：Building 或 edifices（墙、门等）
                    if (!(t is Building) && t.def.category != ThingCategory.Building)
                    {
                        continue;
                    }
                    try
                    {
                        t.Destroy(DestroyMode.KillFinalize);
                        destroyed++;
                    }
                    catch (Exception e)
                    {
                        BinguinLogUtility.Log("永冻方尖碑摧毁下方建筑异常：" + e.Message, severity: 1, isDebug: false);
                    }
                }
            }
            return destroyed;
        }
    }

    // ==================== 方尖碑建筑组件：寿命 + 召唤冰冻龙卷风 ====================
    public class CompProperties_BinguinFrostObelisk : CompProperties
    {
        public int lifetimeTicks = 7500;          // 3 小时
        public int tornadoIntervalTicks = 2500;   // 每小时一次（1 小时 = 2500 tick）
        public int tornadoCount = 3;              // 落地那次 + 之后两次 = 共 3 次
        public string tornadoDefName = "Binguin_IceTornado";

        public CompProperties_BinguinFrostObelisk()
        {
            compClass = typeof(CompBinguinFrostObelisk);
        }
    }

    public class CompBinguinFrostObelisk : ThingComp
    {
        private int ageTicks;
        private int tornadosSpawned;

        public CompProperties_BinguinFrostObelisk Props
        {
            get { return (CompProperties_BinguinFrostObelisk)props; }
        }

        public int TicksLeft
        {
            get { return Props.lifetimeTicks - ageTicks; }
        }

        public override void CompTick()
        {
            base.CompTick();
            if (parent == null || !parent.Spawned)
            {
                return;
            }
            ageTicks++;
            // 到点召唤：落地（age≈1）→ 之后每 tornadoIntervalTicks 一次，共 tornadoCount 次
            while (tornadosSpawned < Props.tornadoCount
                && ageTicks >= tornadosSpawned * Props.tornadoIntervalTicks + 1)
            {
                SpawnTornado();
                tornadosSpawned++;
            }
            if (ageTicks >= Props.lifetimeTicks)
            {
                Melt();
            }
        }

        private void SpawnTornado()
        {
            try
            {
                Map map = parent.Map;
                if (map == null)
                {
                    return;
                }
                ThingDef td = DefDatabase<ThingDef>.GetNamedSilentFail(Props.tornadoDefName);
                if (td == null)
                {
                    BinguinLogUtility.Log("永冻方尖碑：找不到龙卷风 ThingDef " + Props.tornadoDefName, severity: 1, isDebug: false);
                    return;
                }
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(parent.Position, map, 4);
                if (!cell.InBounds(map))
                {
                    cell = parent.Position;
                }
                Thing tornado = ThingMaker.MakeThing(td, null);
                GenSpawn.Spawn(tornado, cell, map, Rot4.North);
                if (parent.Faction != null)
                {
                    tornado.SetFaction(parent.Faction);
                }
                BinguinLogUtility.Log("永冻方尖碑：在 " + cell + " 释放冰冻龙卷风（第 " + (tornadosSpawned + 1) + " 次）");
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("永冻方尖碑释放龙卷风异常：" + e.Message, severity: 1, isDebug: false);
            }
        }

        private void Melt()
        {
            try
            {
                if (parent == null || parent.Destroyed)
                {
                    return;
                }
                FleckDef fleck = DefDatabase<FleckDef>.GetNamedSilentFail("Binguin_IceDust");
                if (fleck != null && parent.Spawned)
                {
                    FleckMaker.Static(parent.Position, parent.Map, fleck, 2f);
                }
                parent.Destroy(DestroyMode.Vanish);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("永冻方尖碑融化异常：" + e.Message, severity: 1, isDebug: false);
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look<int>(ref ageTicks, "binguinObeliskAgeTicks", 0, false);
            Scribe_Values.Look<int>(ref tornadosSpawned, "binguinObeliskTornadosSpawned", 0, false);
        }

        public override string CompInspectStringExtra()
        {
            int left = TicksLeft;
            if (left < 0)
            {
                left = 0;
            }
            return "Binguin_FrostObelisk_Inspect".Translate((left / 2500f).ToString("0.0"))
                + "\n" + "Binguin_FrostObelisk_Tornadoes".Translate(tornadosSpawned, Props.tornadoCount);
        }
    }

    // ==================== 霜寒 Hediff：被冰冻龙卷风命中后 Moving ×30% ====================
    public class Hediff_BinguinFrostChill : HediffWithComps
    {
        private int ticksLeft = 180;

        public void SetTicksLeft(int ticks)
        {
            ticksLeft = ticks;
        }

        public override void Tick()
        {
            base.Tick();
            if (ticksLeft > 0)
            {
                ticksLeft--;
            }
            if (ticksLeft <= 0)
            {
                Severity = 0f;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look<int>(ref ticksLeft, "binguinFrostChillTicksLeft", 0, false);
        }
    }

    // ==================== 冰冻龙卷风 ====================
    // 参考原版 Tornado（靶向飓风 TornadoGenerator 的产物）的结构，
    // 但半径更小、持续时间更短，且会朝最近的敌人移动。
    // 关键差异：
    //   · 伤害类型改为冻伤，并附加「霜寒」减速
    //   · 不伤害施法者同阵营的物体
    //   · 半径：近 2.6（原版 4.2），远 5.5（原版 10）
    //   · 持续 3600 tick（60 秒；2026-12-21 用户要求加长，原 1500 太短打不到人）；移动 1.6 格/秒，向最近敌人转向
    public class IceTornado_Binguin : ThingWithComps
    {
        private Vector2 realPosition;
        private float direction;
        private int spawnTick;
        private int leftFadeOutTicks = -1;
        private int ticksLeftToDisappear = -1;
        private Sustainer sustainer;

        // ★ 性能：龙卷风 tickerType=Normal（每 tick 跑），原来每 tick 都遍历
        //   map.mapPawns.AllPawnsSpawned 找最近敌人。改为缓存追击目标、每
        //   TargetSearchIntervalTicks 才重扫一次全图；中间每 tick 仍朝缓存目标
        //   按原速度转向（轨迹几乎不变）。目标失效时立即重扫。
        private const int TargetSearchIntervalTicks = 15;
        private Pawn chaseTarget;
        private int nextTargetSearchTick = -1;

        private CompWindSource windComp;
        private bool windCompLookedUp;

        // ★ 性能：被龙卷风命中的每个目标都会调 ApplyChill → 原来每发都查一次
        //   DefDatabase；def 名是常量 → 懒加载缓存一次。
        private static HediffDef cachedFrostChillDef;
        private static bool frostChillDefLookedUp;

        private static HediffDef FrostChillDef
        {
            get
            {
                if (!frostChillDefLookedUp)
                {
                    frostChillDefLookedUp = true;
                    cachedFrostChillDef = DefDatabase<HediffDef>.GetNamedSilentFail("Binguin_Hediff_FrostChill");
                }
                return cachedFrostChillDef;
            }
        }

        private static MaterialPropertyBlock matPropertyBlock = new MaterialPropertyBlock();
        private static readonly Material TornadoMaterial = MaterialPool.MatFrom("Things/Ethereal/Tornado",
            ShaderDatabase.Transparent, MapMaterialRenderQueues.Tornado);

        private const float Wind = 5f;
        private const int CloseDamageIntervalTicks = 15;
        private const float FarDamageMTBTicks = 15f;
        private const float CloseDamageRadius = 2.6f;
        private const float FarDamageRadius = 5.5f;
        private const float BaseDamage = 12f; // 原版 30，缩小
        private const float DownedPawnDamageFactor = 0.2f;
        private const float AnimalPawnDamageFactor = 0.75f;
        private const float BuildingDamageFactor = 0.8f;
        private const float PlantDamageFactor = 1.7f;
        private const float ItemDamageFactor = 0.68f;
        private const float CellsPerSecond = 1.6f;
        private const float DirectionTurnDegreesPerTick = 2.5f;
        private const float TornadoAnimationSpeed = 25f;
        private const float ThreeDimensionalEffectStrength = 4f;
        private const int FadeInTicks = 60;
        private const int FadeOutTicks = 60;
        private const int DurationTicks = 3600; // 1500→3600 tick（60 秒），能追到更远的敌人
        private const int ChillTicksOnHit = 120;

        private static readonly FloatRange PartsDistanceFromCenter = new FloatRange(0.5f, 5f);
        private static readonly float ZOffsetBias = -4f * PartsDistanceFromCenter.min;
        private static List<Thing> tmpThings = new List<Thing>();

        private float FadeInOutFactor
        {
            get
            {
                float a = Mathf.Clamp01((float)(Find.TickManager.TicksGame - spawnTick) / FadeInTicks);
                float b = leftFadeOutTicks < 0 ? 1f : Mathf.Min((float)leftFadeOutTicks / FadeOutTicks, 1f);
                return Mathf.Min(a, b);
            }
        }

        public override Vector2 DrawSize
        {
            get { return new Vector2(24f, 54f); }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look<Vector2>(ref realPosition, "realPosition", default(Vector2), false);
            Scribe_Values.Look<float>(ref direction, "direction", 0f, false);
            Scribe_Values.Look<int>(ref spawnTick, "spawnTick", 0, false);
            Scribe_Values.Look<int>(ref leftFadeOutTicks, "leftFadeOutTicks", 0, false);
            Scribe_Values.Look<int>(ref ticksLeftToDisappear, "ticksLeftToDisappear", 0, false);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad)
            {
                Vector3 vector = Position.ToVector3Shifted();
                realPosition = new Vector2(vector.x, vector.z);
                direction = Rand.Range(0f, 360f);
                spawnTick = Find.TickManager.TicksGame;
                leftFadeOutTicks = -1;
                ticksLeftToDisappear = DurationTicks;
            }
            CreateSustainer();
        }

        protected override void Tick()
        {
            if (!Spawned)
            {
                return;
            }
            base.Tick(); // 与原版 Tornado 一致，驱动 ThingWithComps 的组件逻辑
            if (sustainer != null)
            {
                sustainer.Maintain();
                sustainer.info.volumeFactor = FadeInOutFactor;
            }
            if (!windCompLookedUp)
            {
                windCompLookedUp = true;
                windComp = GetComp<CompWindSource>();
            }
            if (windComp != null)
            {
                windComp.wind = Wind * FadeInOutFactor;
            }
            if (leftFadeOutTicks > 0)
            {
                leftFadeOutTicks--;
                if (leftFadeOutTicks == 0)
                {
                    Destroy();
                }
                return;
            }
            UpdateDirection();
            realPosition = realPosition.Moved(direction, CellsPerSecond / 60f);
            IntVec3 intVec = new Vector3(realPosition.x, 0f, realPosition.y).ToIntVec3();
            if (intVec.InBounds(Map))
            {
                Position = intVec;
                if (this.IsHashIntervalTick(CloseDamageIntervalTicks))
                {
                    DamageCloseThings();
                }
                if (Rand.MTBEventOccurs(FarDamageMTBTicks, 1f, 1f))
                {
                    DamageFarThings();
                }
                if (ticksLeftToDisappear > 0)
                {
                    ticksLeftToDisappear--;
                    if (ticksLeftToDisappear == 0)
                    {
                        leftFadeOutTicks = FadeOutTicks;
                    }
                }
                if (this.IsHashIntervalTick(4) && !CellImmuneToDamage(Position))
                {
                    float num = Rand.Range(0.6f, 1f);
                    Vector3 vector = new Vector3(realPosition.x, 0f, realPosition.y);
                    vector.y = AltitudeLayer.MoteOverhead.AltitudeFor();
                    FleckMaker.ThrowTornadoDustPuff(vector + Vector3Utility.RandomHorizontalOffset(1.5f),
                        Map, Rand.Range(1f, 2f), new Color(num, num, num));
                }
            }
            else
            {
                leftFadeOutTicks = FadeOutTicks;
            }
        }

        // 朝最近的敌人转向（目标搜索按 TargetSearchIntervalTicks 节流）
        private void UpdateDirection()
        {
            if (Map == null || Faction == null)
            {
                chaseTarget = null;
                nextTargetSearchTick = -1;
                return;
            }
            int now = GenTicks.TicksGame;
            if (now >= nextTargetSearchTick
                || (chaseTarget != null && (chaseTarget.Dead || !chaseTarget.Spawned || chaseTarget.Map != Map
                    || chaseTarget.Faction == null || !chaseTarget.HostileTo(Faction))))
            {
                chaseTarget = FindNearestHostilePawn();
                nextTargetSearchTick = now + TargetSearchIntervalTicks;
            }
            if (chaseTarget == null)
            {
                return;
            }
            Vector3 target = chaseTarget.Position.ToVector3Shifted();
            float targetAngle = Mathf.Atan2(target.x - realPosition.x, target.z - realPosition.y) * Mathf.Rad2Deg;
            direction = Mathf.MoveTowardsAngle(direction, targetAngle, DirectionTurnDegreesPerTick);
        }

        private Pawn FindNearestHostilePawn()
        {
            Pawn best = null;
            float bestDist = float.MaxValue;
            IReadOnlyList<Pawn> all = Map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count; i++)
            {
                Pawn p = all[i];
                if (p == null || !p.Spawned || p.Dead || p.Faction == null)
                {
                    continue;
                }
                if (!p.HostileTo(Faction))
                {
                    continue;
                }
                float d = p.Position.DistanceToSquared(Position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = p;
                }
            }
            return best;
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            Rand.PushState();
            Rand.Seed = thingIDNumber;
            for (int i = 0; i < 110; i++)
            {
                DrawTornadoPart(PartsDistanceFromCenter.RandomInRange, Rand.Range(0f, 360f),
                    Rand.Range(0.9f, 1.1f), Rand.Range(0.52f, 0.88f));
            }
            Rand.PopState();
        }

        private void DrawTornadoPart(float distanceFromCenter, float initialAngle, float speedMultiplier, float colorMultiplier)
        {
            int ticksGame = Find.TickManager.TicksGame;
            float num = 1f / distanceFromCenter;
            float num2 = TornadoAnimationSpeed * speedMultiplier * num;
            float num3 = (initialAngle + (float)ticksGame * num2) % 360f;
            Vector2 vector = realPosition.Moved(num3, AdjustedDistanceFromCenter(distanceFromCenter));
            vector.y += distanceFromCenter * ThreeDimensionalEffectStrength;
            vector.y += ZOffsetBias;
            Vector3 vector2 = new Vector3(vector.x, AltitudeLayer.Weather.AltitudeFor() + 0.03658537f * Rand.Range(0f, 1f), vector.y);
            float num4 = distanceFromCenter * 2f;
            float num5 = 1f;
            if (num3 > 270f)
            {
                num5 = GenMath.LerpDouble(270f, 360f, 0f, 1f, num3);
            }
            else if (num3 > 180f)
            {
                num5 = GenMath.LerpDouble(180f, 270f, 1f, 0f, num3);
            }
            float num6 = Mathf.Min(distanceFromCenter / (PartsDistanceFromCenter.max + 2f), 1f);
            float num7 = Mathf.InverseLerp(0.18f, 0.4f, num6);
            Vector3 vector3 = new Vector3(Mathf.Sin((float)ticksGame / 1000f + (float)(thingIDNumber * 10)) * 2f, 0f, 0f);
            Vector3 pos = vector2 + vector3 * num7;
            float a = Mathf.Max(1f - num6, 0f) * num5 * FadeInOutFactor;
            // 冰蓝色调
            Color value = new Color(colorMultiplier * 0.7f, colorMultiplier * 0.9f, colorMultiplier, a);
            matPropertyBlock.SetColor(ShaderPropertyIDs.Color, value);
            Matrix4x4 matrix = Matrix4x4.TRS(pos, Quaternion.Euler(0f, num3, 0f), new Vector3(num4, 1f, num4));
            Graphics.DrawMesh(MeshPool.plane10, matrix, TornadoMaterial, 0, null, 0, matPropertyBlock);
        }

        private float AdjustedDistanceFromCenter(float distanceFromCenter)
        {
            float num = Mathf.Min(distanceFromCenter / 4f, 1f);
            num *= num;
            return distanceFromCenter * num;
        }

        private void CreateSustainer()
        {
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                SoundDef tornado = SoundDefOf.Tornado;
                sustainer = tornado.TrySpawnSustainer(SoundInfo.InMap(this, MaintenanceType.PerTick));
                if (sustainer != null)
                {
                    sustainer.info.volumeFactor = FadeInOutFactor;
                }
            });
        }

        private void DamageCloseThings()
        {
            int num = GenRadial.NumCellsInRadius(CloseDamageRadius);
            for (int i = 0; i < num; i++)
            {
                IntVec3 intVec = Position + GenRadial.RadialPattern[i];
                if (intVec.InBounds(Map) && !CellImmuneToDamage(intVec))
                {
                    Pawn firstPawn = intVec.GetFirstPawn(Map);
                    if (firstPawn == null || !firstPawn.Downed || !Rand.Bool)
                    {
                        float damageFactor = GenMath.LerpDouble(0f, CloseDamageRadius, 1f, 0.2f, intVec.DistanceTo(Position));
                        DoDamage(intVec, damageFactor);
                    }
                }
            }
        }

        private void DamageFarThings()
        {
            IntVec3 c = GenRadial.RadialCellsAround(Position, FarDamageRadius, true).RandomElement();
            if (c.InBounds(Map) && !CellImmuneToDamage(c))
            {
                DoDamage(c, 0.5f);
            }
        }

        private bool CellImmuneToDamage(IntVec3 c)
        {
            if (c.Roofed(Map) && c.GetRoof(Map).isThickRoof)
            {
                return true;
            }
            Building edifice = c.GetEdifice(Map);
            if (edifice != null && edifice.def.category == ThingCategory.Building
                && (edifice.def.building.isNaturalRock || (edifice.def == ThingDefOf.Wall && edifice.Faction == null)))
            {
                return true;
            }
            return false;
        }

        private void DoDamage(IntVec3 c, float damageFactor)
        {
            tmpThings.Clear();
            tmpThings.AddRange(c.GetThingList(Map));
            Vector3 vector = c.ToVector3Shifted();
            float angle = 0f - Vector2Utility.AngleTo(b: new Vector2(vector.x, vector.z), a: realPosition) + 180f;
            for (int i = 0; i < tmpThings.Count; i++)
            {
                Thing t = tmpThings[i];
                if (t == null || t.Destroyed || t is IceTornado_Binguin)
                {
                    continue;
                }
                if (Faction != null && t.Faction == Faction)
                {
                    continue; // 不伤施法者同阵营
                }
                float factor = damageFactor;
                switch (t.def.category)
                {
                    case ThingCategory.Pawn:
                    {
                        Pawn pawn = (Pawn)t;
                        if (pawn.RaceProps.baseHealthScale < 1f)
                        {
                            factor *= pawn.RaceProps.baseHealthScale;
                        }
                        if (pawn.RaceProps.Animal)
                        {
                            factor *= AnimalPawnDamageFactor;
                        }
                        if (pawn.Downed)
                        {
                            factor *= DownedPawnDamageFactor;
                        }
                        break;
                    }
                    case ThingCategory.Building:
                        factor *= BuildingDamageFactor;
                        break;
                    case ThingCategory.Item:
                        factor *= ItemDamageFactor;
                        break;
                    case ThingCategory.Plant:
                        factor *= PlantDamageFactor;
                        break;
                }
                int num = Mathf.Max(GenMath.RoundRandom(BaseDamage * factor), 1);
                t.TakeDamage(new DamageInfo(DamageDefOf.Frostbite, num, 0f, angle, this));
                if (t is Pawn && !((Pawn)t).Dead && ((Pawn)t).health != null)
                {
                    ApplyChill((Pawn)t);
                }
            }
            tmpThings.Clear();
        }

        private static void ApplyChill(Pawn p)
        {
            HediffDef def = FrostChillDef;
            if (def == null || p.health == null)
            {
                return;
            }
            Hediff_BinguinFrostChill h = p.health.hediffSet.GetFirstHediffOfDef(def) as Hediff_BinguinFrostChill;
            if (h == null)
            {
                h = (Hediff_BinguinFrostChill)HediffMaker.MakeHediff(def, p, null);
                p.health.AddHediff(h);
            }
            // 同时刷新 Severity：旧 hediff 若恰在“到期移除”的同一 tick 被再次命中，
            // 只续 ticksLeft 不续 Severity 会被原版按 Severity<=min 直接移除，霜寒丢失。
            h.Severity = def.maxSeverity > 0f ? def.maxSeverity : 1f;
            h.SetTicksLeft(ChillTicksOnHit);
        }
    }
}
