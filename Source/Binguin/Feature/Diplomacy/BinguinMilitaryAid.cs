// ============================================================================
// 冰鹅族【军事支援小队】（2026-11-29）
//
// 用户需求：
//   · 替代原版「申请军事支援」，改为可选 5 种小队
//   · 空降到殖民地中心；小队成员由玩家操控（玩家派系，到期撤离）
//   · 全员生物编码装备；每 1 人消耗 5 好感，存活离场退还 5
//   · 支援持续 1 天，冷却 3 天（所有小队共享）
//
// 实现：
//   · Harmony 前缀替换 FactionDialogMaker.RequestMilitaryAidOption（仅冰鹅和平派）
//   · GameComponent_BinguinMilitaryAid 存冷却 / 在场名单 / 到期时间
//   · 到期用 LordJob_ExitMapBest 让小队自己走出去，离场即退好感
// ============================================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

using Binguin.Helper;

namespace Binguin.Feature.Diplomacy
{
    public class GameComponent_BinguinMilitaryAid : GameComponent
    {
        public int lastCallTick = -999999;
        public int expireTick = -1;
        public bool leaving;
        public List<Pawn> active = new List<Pawn>();
        public Map map;

        public GameComponent_BinguinMilitaryAid(Game game)
        {
        }

        public static GameComponent_BinguinMilitaryAid Instance
        {
            get
            {
                if (Current.Game == null)
                {
                    return null;
                }
                return Current.Game.GetComponent<GameComponent_BinguinMilitaryAid>();
            }
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref lastCallTick, "binguinAidLastCall", -999999);
            Scribe_Values.Look(ref expireTick, "binguinAidExpire", -1);
            Scribe_Values.Look(ref leaving, "binguinAidLeaving", false);
            Scribe_Collections.Look(ref active, "binguinAidPawns", LookMode.Reference);
            Scribe_References.Look(ref map, "binguinAidMap");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && active == null)
            {
                active = new List<Pawn>();
            }
        }

        public override void GameComponentTick()
        {
            if (active == null || active.Count == 0)
            {
                return;
            }
            Faction faction = BinguinMilitaryAid.PeacefulFaction();

            if (!leaving && expireTick > 0 && GenTicks.TicksGame >= expireTick)
            {
                leaving = true;
                BinguinMilitaryAid.OrderLeave(active, map);
            }

            for (int i = active.Count - 1; i >= 0; i--)
            {
                Pawn p = active[i];
                if (p == null || p.Destroyed)
                {
                    active.RemoveAt(i);
                    continue;
                }
                // 已离场（不是死亡）→ 每人退 5 好感
                if (!p.Spawned && !p.Dead)
                {
                    active.RemoveAt(i);
                    if (faction != null)
                    {
                        faction.TryAffectGoodwillWith(Faction.OfPlayer, BinguinMilitaryAid.RefundPerPawn,
                            true, false, null, null);
                        Messages.Message("Binguin_Aid_Returned".Translate(p.LabelShort),
                            MessageTypeDefOf.PositiveEvent, false);
                    }
                }
            }
        }
    }

    [StaticConstructorOnStartup]
    public static class BinguinMilitaryAid
    {
        public const int CostPerPawn = 5;
        public const int RefundPerPawn = 5;
        /// <summary>1 天 = 60000 tick。</summary>
        public const int DurationTicks = 60000;
        /// <summary>3 天 = 180000 tick。</summary>
        public const int CooldownTicks = 180000;

        private const string ScoutArmor = "Binguin_ScoutArmor";
        private const string ScoutHelmet = "Binguin_ScoutHelmet";
        private const string WillingArmor = "Binguin_WillingArmor";
        private const string GateShield = "Binguin_GateShield";
        private const string Rod = "Binguin_FishingRod";
        private const string AssaultRifle = "Binguin_AssaultRifle";
        private const string LightRifle = "Binguin_LightRifle";
        private const string LaserGatling = "Binguin_LaserGatling";
        private const string PrecisionRifle = "Binguin_PrecisionRifle";
        private const string PenguinKick = "Binguin_PenguinKick";
        private const string PawnKind = "Binguin_Scout";

        private enum Squad
        {
            Melee,
            Ranged,
            Mixed,
            Raid,
            Ultimate
        }

        private class Slot
        {
            public string armor;
            public bool helmet = true;
            public string shield;
            public string[] weapons;
        }

        static BinguinMilitaryAid()
        {
            try
            {
                Harmony harmony = new Harmony("binguin.race.militaryaid");
                MethodInfo target = AccessTools.Method(typeof(FactionDialogMaker), "RequestMilitaryAidOption");
                if (target != null)
                {
                    harmony.Patch(target, new HarmonyMethod(
                        typeof(BinguinMilitaryAid).GetMethod("RequestMilitaryAidPrefix",
                            BindingFlags.Static | BindingFlags.NonPublic)), null);
                    BinguinLogUtility.Log("军事支援小队补丁已挂载。", isDebug: false);
                }
                else
                {
                    BinguinLogUtility.Log("未找到 FactionDialogMaker.RequestMilitaryAidOption，军事支援补丁未挂载。",
                        severity: 1, isDebug: false);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("军事支援补丁挂载失败：" + e, severity: 2, isDebug: false);
            }
        }

        public static Faction PeacefulFaction()
        {
            return BinguinScrapTrader.PeacefulFaction();
        }

        // ---------------- 小队配置 ----------------

        private static List<Slot> SlotsFor(Squad squad)
        {
            List<Slot> list = new List<Slot>();
            switch (squad)
            {
                case Squad.Melee:
                    for (int i = 0; i < 3; i++) list.Add(MeleeSlot());
                    break;
                case Squad.Ranged:
                    for (int i = 0; i < 3; i++) list.Add(RangedSlot());
                    break;
                case Squad.Mixed:
                    list.Add(MeleeSlot());
                    list.Add(MeleeSlot());
                    list.Add(RangedSlot());
                    list.Add(RangedSlot());
                    break;
                case Squad.Raid:
                    list.Add(MeleeSlot());
                    list.Add(MeleeSlot());
                    list.Add(RangedSlot());
                    list.Add(RangedSlot());
                    list.Add(HeavySlot());
                    list.Add(ShieldSlot());
                    break;
                case Squad.Ultimate:
                    for (int i = 0; i < 3; i++) list.Add(HeavySlot());
                    for (int i = 0; i < 3; i++) list.Add(ShieldSlot());
                    for (int i = 0; i < 4; i++) list.Add(UltimateSlot());
                    break;
            }
            return list;
        }

        private static Slot MeleeSlot()
        {
            Slot s = new Slot();
            s.armor = ScoutArmor;
            s.weapons = new string[] { Rod };
            return s;
        }

        private static Slot RangedSlot()
        {
            Slot s = new Slot();
            s.armor = ScoutArmor;
            s.weapons = new string[] { AssaultRifle, LightRifle };
            return s;
        }

        private static Slot HeavySlot()
        {
            Slot s = new Slot();
            s.armor = ScoutArmor;
            s.weapons = new string[] { LaserGatling };
            return s;
        }

        private static Slot ShieldSlot()
        {
            Slot s = new Slot();
            s.armor = WillingArmor;
            s.shield = GateShield;
            s.weapons = new string[] { Rod };
            return s;
        }

        private static Slot UltimateSlot()
        {
            Slot s = new Slot();
            s.armor = ScoutArmor;
            s.weapons = new string[] { PrecisionRifle, PenguinKick };
            return s;
        }

        private static string LabelOf(Squad squad)
        {
            switch (squad)
            {
                case Squad.Melee: return "Binguin_Aid_Melee".Translate().ToString();
                case Squad.Ranged: return "Binguin_Aid_Ranged".Translate().ToString();
                case Squad.Mixed: return "Binguin_Aid_Mixed".Translate().ToString();
                case Squad.Raid: return "Binguin_Aid_Raid".Translate().ToString();
                default: return "Binguin_Aid_Ultimate".Translate().ToString();
            }
        }

        // ---------------- 对话框 ----------------

        private static DiaOption BuildSquadOption(Map map, Faction faction, Pawn negotiator, Squad squad)
        {
            int count = SlotsFor(squad).Count;
            int cost = count * CostPerPawn;
            DiaOption opt = new DiaOption(LabelOf(squad) + "  (" + count + "Binguin_Aid_People".Translate()
                + ", -" + cost + ")");
            string reason = CanCallReason(faction, cost);
            if (reason != null)
            {
                opt.Disable(reason);
                return opt;
            }
            opt.action = delegate
            {
                Call(map, faction, squad, negotiator);
            };
            return opt;
        }

        private static string CanCallReason(Faction faction, int cost)
        {
            if (faction == null)
            {
                return "Binguin_Aid_NoFaction".Translate().ToString();
            }
            if (faction.HostileTo(Faction.OfPlayer))
            {
                return "Binguin_Aid_Hostile".Translate().ToString();
            }
            GameComponent_BinguinMilitaryAid gc = GameComponent_BinguinMilitaryAid.Instance;
            if (gc != null && gc.active != null && gc.active.Count > 0)
            {
                return "Binguin_Aid_AlreadyHere".Translate().ToString();
            }
            int cooldown = 0;
            if (gc != null)
            {
                cooldown = gc.lastCallTick + CooldownTicks - GenTicks.TicksGame;
            }
            if (cooldown > 0)
            {
                return "Binguin_Aid_Cooldown".Translate(cooldown.ToStringTicksToPeriod()).ToString();
            }
            if (faction.GoodwillWith(Faction.OfPlayer) < cost)
            {
                return "Binguin_Aid_Goodwill".Translate(cost).ToString();
            }
            return null;
        }

        private static bool RequestMilitaryAidPrefix(Map map, Faction faction, Pawn negotiator,
            ref DiaOption __result)
        {
            try
            {
                if (!BinguinFactions.IsPeaceful(faction))
                {
                    return true;   // 其他派系走原版
                }
                DiaNode node = new DiaNode("Binguin_Aid_Title".Translate());
                node.options.Add(BuildSquadOption(map, faction, negotiator, Squad.Melee));
                node.options.Add(BuildSquadOption(map, faction, negotiator, Squad.Ranged));
                node.options.Add(BuildSquadOption(map, faction, negotiator, Squad.Mixed));
                node.options.Add(BuildSquadOption(map, faction, negotiator, Squad.Raid));
                node.options.Add(BuildSquadOption(map, faction, negotiator, Squad.Ultimate));
                DiaOption back = new DiaOption("GoBack".Translate());
                back.linkLateBind = delegate
                {
                    return new DiaNode("Binguin_Aid_Title".Translate());
                };
                back.resolveTree = true;
                node.options.Add(back);

                DiaOption root = new DiaOption("Binguin_Aid_Call".Translate());
                root.link = node;
                __result = root;
                return false;
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("军事支援选项构建失败，回退原版：" + e.Message,
                    severity: 1, isDebug: false);
                return true;
            }
        }

        // ---------------- 召唤 ----------------

        private static void Call(Map map, Faction faction, Squad squad, Pawn negotiator)
        {
            List<Slot> slots = SlotsFor(squad);
            int cost = slots.Count * CostPerPawn;
            if (CanCallReason(faction, cost) != null)
            {
                Messages.Message(CanCallReason(faction, cost), MessageTypeDefOf.RejectInput, false);
                return;
            }

            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(PawnKind);
            if (kind == null)
            {
                Messages.Message("Binguin_Aid_NoPawnKind".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            List<Thing> pawns = new List<Thing>();
            List<Pawn> spawned = new List<Pawn>();
            for (int i = 0; i < slots.Count; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(kind, Faction.OfPlayer);
                if (p == null)
                {
                    continue;
                }
                Equip(p, slots[i]);
                pawns.Add(p);
                spawned.Add(p);
            }
            if (pawns.Count == 0)
            {
                return;
            }

            IntVec3 center = DropCellFinder.TradeDropSpot(map);
            DropPodUtility.DropThingsNear(center, map, pawns, 110, false, false, true, false);

            faction.TryAffectGoodwillWith(Faction.OfPlayer, -cost, true, true, null, null);

            GameComponent_BinguinMilitaryAid gc = GameComponent_BinguinMilitaryAid.Instance;
            if (gc != null)
            {
                gc.lastCallTick = GenTicks.TicksGame;
                gc.expireTick = GenTicks.TicksGame + DurationTicks;
                gc.leaving = false;
                gc.map = map;
                gc.active = spawned;
            }
            Messages.Message("Binguin_Aid_Arrived".Translate(spawned.Count, faction.Name),
                MessageTypeDefOf.PositiveEvent, false);
            BinguinLogUtility.Log("军事支援：" + LabelOf(squad) + " " + spawned.Count + " 人，消耗 "
                + cost + " 好感。", isDebug: false);
        }

        private static void Equip(Pawn pawn, Slot slot)
        {
            try
            {
                if (slot.helmet)
                {
                    GiveApparel(pawn, ScoutHelmet);
                }
                if (!slot.armor.NullOrEmpty())
                {
                    GiveApparel(pawn, slot.armor);
                }
                if (!slot.shield.NullOrEmpty())
                {
                    GiveApparel(pawn, slot.shield);
                }
                if (slot.weapons != null && slot.weapons.Length > 0)
                {
                    string weapon = slot.weapons[Rand.Range(0, slot.weapons.Length)];
                    GiveWeapon(pawn, weapon);
                }
                // ★ 用户需求：自带 1~3 份食物，别去翻殖民地的口粮
                int meals = Rand.Range(1, 4);
                for (int i = 0; i < meals; i++)
                {
                    Thing meal = ThingMaker.MakeThing(ThingDefOf.MealSurvivalPack);
                    if (meal != null && pawn.inventory != null)
                    {
                        pawn.inventory.innerContainer.TryAdd(meal, 1);
                    }
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("支援小队装备失败：" + e.Message, severity: 1, isDebug: false);
            }
        }

        private static void GiveApparel(Pawn pawn, string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def == null)
            {
                return;
            }
            Apparel apparel = ThingMaker.MakeThing(def) as Apparel;
            if (apparel == null)
            {
                return;
            }
            pawn.apparel.Wear(apparel, false, true);
            CodeItem(apparel, pawn);
        }

        private static void GiveWeapon(Pawn pawn, string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def == null || def.equipmentType == EquipmentType.None)
            {
                return;
            }
            ThingWithComps weapon = ThingMaker.MakeThing(def) as ThingWithComps;
            if (weapon == null)
            {
                return;
            }
            if (pawn.equipment == null)
            {
                pawn.equipment = new Pawn_EquipmentTracker(pawn);
            }
            pawn.equipment.AddEquipment(weapon);
            CodeItem(weapon, pawn);
        }

        private static void CodeItem(Thing thing, Pawn pawn)
        {
            CompBiocodable comp = thing.TryGetComp<CompBiocodable>();
            if (comp != null)
            {
                comp.CodeFor(pawn);
            }
        }

        public static void OrderLeave(List<Pawn> pawns, Map map)
        {
            try
            {
                if (pawns == null || map == null)
                {
                    return;
                }
                List<Pawn> alive = new List<Pawn>();
                for (int i = 0; i < pawns.Count; i++)
                {
                    if (pawns[i] != null && pawns[i].Spawned && !pawns[i].Dead)
                    {
                        alive.Add(pawns[i]);
                    }
                }
                if (alive.Count == 0)
                {
                    return;
                }
                // ★ 参考绮罗「后勤支援」（QuestPart_Leave）的做法：
                //   离开前先把派系改回冰鹅族，这样走人不会触发原版
                //   「殖民者离开」的提示/心情，也不会走难民逻辑。
                Faction home = PeacefulFaction();
                for (int i = 0; i < alive.Count; i++)
                {
                    Pawn p = alive[i];
                    if (p.GetLord() != null)
                    {
                        p.GetLord().Notify_PawnLost(p, PawnLostCondition.ForcedByQuest);
                    }
                    if (home != null && p.Faction != home)
                    {
                        p.SetFaction(home);
                    }
                }
                LordMaker.MakeNewLord(home != null ? home : Faction.OfPlayer,
                    new LordJob_ExitMapBest(LocomotionUrgency.Jog, false, true), map, alive);
                Messages.Message("Binguin_Aid_Leaving".Translate(), MessageTypeDefOf.NeutralEvent, false);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("支援小队撤离失败：" + e.Message, severity: 1, isDebug: false);
            }
        }
    }
}
