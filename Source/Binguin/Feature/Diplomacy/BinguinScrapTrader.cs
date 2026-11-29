// ============================================================================
// 冰鹅族【垃圾回收商船】（2026-11-29）
//
// 用户需求：
//   · 通过通讯台召唤，消耗 10 点好感，冷却 3 天
//   · 什么都收（含垃圾、尸体、生物编码武器）
//   · 垃圾 / 尸体 / 生物编码武器 只给 0.1 银
//
// 实现要点：
//   · 自定义 TraderKindDef「Binguin_ScrapTrader」（orbital=true）
//   · TradeUtility.PlayerSellableNow 前缀：垃圾商船对任何物品都放行
//   · Tradeable.GetPriceFor 后缀：垃圾商船收购垃圾类物品时单价固定 0.1
//   · 冷却存 GameComponent_BinguinScrapTrader（入档）
// ============================================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.Diplomacy
{
    [StaticConstructorOnStartup]
    public static class BinguinScrapTrader
    {
        public const string TraderDefName = "Binguin_ScrapTrader";
        public const float JunkUnitPrice = 0.1f;
        public const int CallGoodwillCost = 10;
        /// <summary>3 天 = 3 × 60000 tick。</summary>
        public const int CooldownTicks = 180000;

        static BinguinScrapTrader()
        {
            try
            {
                Harmony harmony = new Harmony("binguin.race.scraptrader");

                MethodInfo sellable = AccessTools.Method(typeof(TradeUtility), "PlayerSellableNow");
                if (sellable != null)
                {
                    harmony.Patch(sellable, new HarmonyMethod(
                        typeof(BinguinScrapTrader).GetMethod("PlayerSellableNowPrefix",
                            BindingFlags.Static | BindingFlags.NonPublic)), null);
                }

                MethodInfo price = AccessTools.Method(typeof(Tradeable), "GetPriceFor");
                if (price != null)
                {
                    harmony.Patch(price, null, new HarmonyMethod(
                        typeof(BinguinScrapTrader).GetMethod("GetPriceForPostfix",
                            BindingFlags.Static | BindingFlags.NonPublic)));
                }

                BinguinLogUtility.Log("垃圾回收商船补丁已挂载。", isDebug: false);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("垃圾回收商船补丁挂载失败：" + e, severity: 2, isDebug: false);
            }
        }

        public static TraderKindDef Def
        {
            get { return DefDatabase<TraderKindDef>.GetNamedSilentFail(TraderDefName); }
        }

        public static bool IsScrapTrader(ITrader trader)
        {
            return trader != null && trader.TraderKind != null
                && trader.TraderKind.defName == TraderDefName;
        }

        /// <summary>和平派「冰鹅」；没有就返回 null。</summary>
        public static Faction PeacefulFaction()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(BinguinFactions.Peaceful);
            if (def == null)
            {
                return null;
            }
            List<Faction> all = Find.FactionManager.AllFactionsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].def == def)
                {
                    return all[i];
                }
            }
            return null;
        }

        /// <summary>垃圾 / 尸体 / 生物编码类物品：只值 0.1。</summary>
        public static bool IsJunk(Thing t)
        {
            if (t == null)
            {
                return false;
            }
            if (t is Corpse)
            {
                return true;
            }
            if (CompBiocodable.IsBiocoded(t))
            {
                return true;
            }
            if (t.IsNotFresh())
            {
                return true;
            }
            if (!TradeUtility.EverPlayerSellable(t.def))
            {
                return true;
            }
            return false;
        }

        public static int CooldownLeft()
        {
            GameComponent_BinguinScrapTrader gc = GameComponent_BinguinScrapTrader.Instance;
            if (gc == null)
            {
                return 0;
            }
            int left = gc.lastCallTick + CooldownTicks - GenTicks.TicksGame;
            return left > 0 ? left : 0;
        }

        public static bool CanCall(Map map, out string reason)
        {
            reason = null;
            if (map == null)
            {
                reason = "Binguin_ScrapTrader_NoMap".Translate().ToString();
                return false;
            }
            if (Def == null)
            {
                reason = "Binguin_ScrapTrader_NoDef".Translate().ToString();
                return false;
            }
            Faction f = PeacefulFaction();
            if (f == null)
            {
                reason = "Binguin_ScrapTrader_NoFaction".Translate().ToString();
                return false;
            }
            if (f.HostileTo(Faction.OfPlayer))
            {
                reason = "Binguin_ScrapTrader_Hostile".Translate().ToString();
                return false;
            }
            int left = CooldownLeft();
            if (left > 0)
            {
                reason = "Binguin_ScrapTrader_Cooldown".Translate(left.ToStringTicksToPeriod());
                return false;
            }
            if (f.GoodwillWith(Faction.OfPlayer) < CallGoodwillCost)
            {
                reason = "Binguin_ScrapTrader_Goodwill".Translate(CallGoodwillCost);
                return false;
            }
            return true;
        }

        public static bool TryCall(Map map)
        {
            string reason;
            if (!CanCall(map, out reason))
            {
                Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            Faction f = PeacefulFaction();
            TradeShip ship = new TradeShip(Def, f);
            ship.WasAnnounced = false;
            map.passingShipManager.AddShip(ship);

            f.TryAffectGoodwillWith(Faction.OfPlayer, -CallGoodwillCost, true, true, null, null);

            GameComponent_BinguinScrapTrader gc = GameComponent_BinguinScrapTrader.Instance;
            if (gc != null)
            {
                gc.lastCallTick = GenTicks.TicksGame;
            }
            Messages.Message("Binguin_ScrapTrader_Arrived".Translate(f.Name),
                MessageTypeDefOf.PositiveEvent);
            BinguinLogUtility.Log("垃圾回收商船已召唤：消耗 " + CallGoodwillCost + " 好感。", isDebug: false);
            return true;
        }

        // ---------------- Harmony ----------------

        private static bool PlayerSellableNowPrefix(Thing t, ITrader trader, ref bool __result)
        {
            try
            {
                if (!IsScrapTrader(trader))
                {
                    return true;
                }
                __result = t != null && t.def != null
                    && t.def.category == ThingCategory.Item;
                return false;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("垃圾商船可售判定失败：" + e.Message, severity: 1, isDebug: false);
                return true;
            }
        }

        private static void GetPriceForPostfix(Tradeable __instance, TradeAction action, ref float __result)
        {
            try
            {
                if (__result <= JunkUnitPrice)
                {
                    return;
                }
                if (action != TradeAction.PlayerSells)
                {
                    return;
                }
                if (!IsScrapTrader(TradeSession.trader))
                {
                    return;
                }
                Thing sample = __instance.FirstThingColony;
                if (sample == null)
                {
                    sample = __instance.FirstThingTrader;
                }
                if (IsJunk(sample))
                {
                    __result = JunkUnitPrice;
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("垃圾商船价格修正失败：" + e.Message, severity: 1, isDebug: false);
            }
        }
    }

    /// <summary>垃圾回收商船的召唤冷却（存档）。</summary>
    public class GameComponent_BinguinScrapTrader : GameComponent
    {
        public int lastCallTick = -999999;

        public GameComponent_BinguinScrapTrader(Game game)
        {
        }

        public static GameComponent_BinguinScrapTrader Instance
        {
            get
            {
                if (Current.Game == null)
                {
                    return null;
                }
                return Current.Game.GetComponent<GameComponent_BinguinScrapTrader>();
            }
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref lastCallTick, "binguinScrapTraderCallTick", -999999);
        }
    }
}
