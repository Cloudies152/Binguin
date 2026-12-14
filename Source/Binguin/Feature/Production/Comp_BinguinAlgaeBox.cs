// ============================================================================
// 冰鹅族【藻类种植箱】（2026-11-29）
//
// 用户需求：
//   · 2x2，用钢铁建造，放下就自动产出藻类
//   · 每 3 天产 50 藻类（每份 0.05 营养，素食）
//   · 含藻类的食物吃下去 -2 心情
//   · 科技：增冰鹅鹅（Binguin_ResearchIcyPeaks）
// ============================================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.Production
{
    public class CompProperties_BinguinAlgaeBox : CompProperties
    {
        /// <summary>产出间隔（tick），默认 3 天。</summary>
        public int produceInterval = 180000;
        /// <summary>每次产出数量。</summary>
        public int produceCount = 50;
        /// <summary>产物。</summary>
        public ThingDef productDef;

        public CompProperties_BinguinAlgaeBox()
        {
            compClass = typeof(CompBinguinAlgaeBox);
        }
    }

    public class CompBinguinAlgaeBox : ThingComp
    {
        private int ticks;
        private int pendingCount;
        // ★ 2026-12-14：产出放不下时的重试节流（之前每 tick 都 MakeThing 再试放，浪费且可能刷屏）。
        private int nextRetryTick = -1;

        public CompProperties_BinguinAlgaeBox Props
        {
            get { return (CompProperties_BinguinAlgaeBox)props; }
        }

        public override void CompTick()
        {
            try
            {
                if (parent == null || !parent.Spawned || parent.Map == null)
                {
                    return;
                }
                if (pendingCount > 0)
                {
                    if (GenTicks.TicksGame >= nextRetryTick)
                    {
                        TryProducePending();
                        nextRetryTick = GenTicks.TicksGame + 250;
                    }
                    return;
                }
                ticks++;
                if (Props.produceInterval > 0 && ticks >= Props.produceInterval)
                {
                    ticks = 0;
                    pendingCount = Props.produceCount;
                    TryProducePending();
                    nextRetryTick = GenTicks.TicksGame + 250;
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("藻类种植箱产出异常：" + e.Message, severity: 1, isDebug: false);
            }
        }

        private void TryProducePending()
        {
            if (Props.productDef == null || pendingCount <= 0)
            {
                pendingCount = 0;
                return;
            }
            Thing product = ThingMaker.MakeThing(Props.productDef);
            if (product == null)
            {
                pendingCount = 0;
                return;
            }
            product.stackCount = Math.Min(pendingCount, product.def.stackLimit);
            if (GenPlace.TryPlaceThing(product, parent.Position, parent.Map, ThingPlaceMode.Near))
            {
                pendingCount -= product.stackCount;
            }
        }

        public override string CompInspectStringExtra()
        {
            if (Props.produceInterval <= 0)
            {
                return null;
            }
            int percent = (int)(100f * ticks / Props.produceInterval);
            return "Binguin_AlgaeBox_Progress".Translate() + percent + "%";
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref ticks, "binguinAlgaeTicks", 0);
            Scribe_Values.Look(ref pendingCount, "binguinAlgaePending", 0);
        }
    }

    /// <summary>吃下含藻类的食物 → -2 心情。</summary>
    [StaticConstructorOnStartup]
    public static class Patch_BinguinAlgaeIngestion
    {
        private const string AlgaeDefName = "Binguin_Algae";
        private const string ThoughtDefName = "Binguin_AteAlgae";

        static Patch_BinguinAlgaeIngestion()
        {
            try
            {
                Harmony harmony = new Harmony("binguin.race.algae");
                MethodInfo target = AccessTools.Method(typeof(Thing), "Ingested", new Type[]
                {
                    typeof(Pawn), typeof(float)
                });
                if (target != null)
                {
                    harmony.Patch(target, new HarmonyMethod(
                        typeof(Patch_BinguinAlgaeIngestion).GetMethod("Prefix",
                            BindingFlags.Static | BindingFlags.NonPublic)), null);
                    BinguinLogUtility.Log("藻类进食心情补丁已挂载。", isDebug: false);
                }
                else
                {
                    BinguinLogUtility.Log("未找到 Thing.Ingested，藻类心情效果不会生效。",
                        severity: 1, isDebug: false);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("藻类进食补丁挂载失败：" + e, severity: 2, isDebug: false);
            }
        }

        private static bool Prefix(Thing __instance, Pawn ingester)
        {
            try
            {
                if (__instance == null || ingester == null || ingester.needs == null
                    || ingester.needs.mood == null || !ingester.RaceProps.Humanlike)
                {
                    return true;
                }
                if (!ContainsAlgae(__instance))
                {
                    return true;
                }
                ThoughtDef thought = DefDatabase<ThoughtDef>.GetNamedSilentFail(ThoughtDefName);
                if (thought != null)
                {
                    ingester.needs.mood.thoughts.memories.TryGainMemory(thought);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("藻类心情判定异常：" + e.Message, severity: 1, isDebug: false);
            }
            return true;
        }

        private static bool ContainsAlgae(Thing thing)
        {
            if (thing.def != null && thing.def.defName == AlgaeDefName)
            {
                return true;
            }
            CompIngredients ingredients = thing.TryGetComp<CompIngredients>();
            if (ingredients == null || ingredients.ingredients == null)
            {
                return false;
            }
            List<ThingDef> list = ingredients.ingredients;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].defName == AlgaeDefName)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
