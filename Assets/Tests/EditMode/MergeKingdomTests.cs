using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>본 게임 작업장 (기획서 10 P1): 게시판 부탁과 묶인 주문 · 가방 재료 · 건설비 줄이기</summary>
public class MergeKingdomTests
{
    private sealed class FakeWorld : IMergeKingdomWorld
    {
        public readonly HashSet<string> Open = new HashSet<string>();
        public readonly HashSet<string> Done = new HashSet<string>();
        public readonly HashSet<string> Flags = new HashSet<string>();
        public bool IsRequestOpen(string requestId) => Open.Contains(requestId);
        public bool IsRequestDone(string requestId) => Done.Contains(requestId);
        public bool HasFlag(string flag) => Flags.Contains(flag);
    }

    private sealed class FakeBag : IMergeMaterialSource
    {
        public readonly int[] Counts = new int[MergeCatalog.ChainCount];
        public bool Full;
        public int Count(MergeChain chain) => Counts[(int)chain];
        public bool TryTake(MergeChain chain)
        {
            if (Counts[(int)chain] <= 0) return false;
            Counts[(int)chain]--;
            return true;
        }
        public bool TryGive(MergeChain chain)
        {
            if (Full) return false;
            Counts[(int)chain]++;
            return true;
        }
    }

    private readonly List<Object> _created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (var o in _created)
            if (o != null) Object.DestroyImmediate(o);
        _created.Clear();
    }

    private ItemDefinition Item(string id)
    {
        var item = ScriptableObject.CreateInstance<ItemDefinition>();
        _created.Add(item);
        var so = new SerializedObject(item);
        so.FindProperty("_itemId").stringValue = id;
        so.ApplyModifiedPropertiesWithoutUndo();
        return item;
    }

    private static MergeWorkshop NewKingdom(FakeWorld world, FakeBag bag) =>
        new MergeWorkshop(MergeWorkshopState.CreateKingdom(), bag, new MergeKingdomOrders(world));

    private static void Put(MergeWorkshop w, int slot, string itemId)
    {
        w.State.slots[slot] = new MergeItemState { instanceId = w.State.nextInstanceId++, itemId = itemId };
    }

    [Test]
    public void CreateKingdom_HasNoTestStockAndKingdomOrders()
    {
        var state = MergeWorkshopState.CreateKingdom();
        CollectionAssert.AreEqual(new[] { 0, 0, 0 }, state.stock);
        Assert.AreEqual(MergeKingdomOrders.Definitions.Count, state.orders.Count);
        var w = NewKingdom(new FakeWorld(), new FakeBag());
        Assert.IsFalse(w.UsesTestStock);
        Assert.IsFalse(w.CanClaimTestBundle);
    }

    [Test]
    public void Definitions_LinkTheThreeBoardRequests()
    {
        Assert.AreEqual("k_chair", MergeKingdomOrders.ForConstruction("con_chair").OrderId);
        Assert.AreEqual("k_new_house", MergeKingdomOrders.ForConstruction("con_house_2").OrderId);
        Assert.AreEqual("k_town_hall", MergeKingdomOrders.ForConstruction("con_board_upgrade").OrderId);
        Assert.IsNull(MergeKingdomOrders.ForConstruction("con_well"));
        Assert.AreEqual("merge_ready_con_chair", MergeKingdomOrders.ReadyFlag("con_chair"));
        foreach (var order in MergeKingdomOrders.Definitions)
        {
            Assert.AreEqual(order.IsMain, order.IsKingdomLinked, order.OrderId);
            if (order.IsKingdomLinked) Assert.IsNotEmpty(order.Waives, order.OrderId);
            else Assert.Greater(order.RewardGold, 0, order.OrderId);
        }
    }

    [Test]
    public void MainOrder_WaitsUntilBoardRequestOpens()
    {
        var world = new FakeWorld();
        var w = NewKingdom(world, new FakeBag());
        Assert.AreEqual("k_chair", w.MainOrder.OrderId);
        Assert.IsTrue(w.MainOrderWaiting);
        Assert.IsFalse(w.ActiveOrders().Any(o => o.OrderId == "k_chair"));

        world.Open.Add(MergeKingdomOrders.ChairRequestId);
        Assert.IsFalse(w.MainOrderWaiting);
        Assert.AreEqual("k_chair", w.ActiveOrders()[0].OrderId);
    }

    [Test]
    public void BuiltWithRawMaterials_CountsAsDoneWithoutReward()
    {
        var world = new FakeWorld();
        world.Done.Add(MergeKingdomOrders.ChairRequestId);
        world.Open.Add(MergeKingdomOrders.NeighborHouseRequestId);
        var w = NewKingdom(world, new FakeBag());
        var chair = w.FindOrder("k_chair");
        Assert.IsTrue(w.IsCompleted(chair));
        Assert.IsFalse(w.IsDeliveredHere(chair));
        Assert.AreEqual("k_new_house", w.MainOrder.OrderId);
        // 의자 다음 주민 부탁이 열림
        Assert.IsTrue(w.ActiveOrders().Any(o => o.OrderId == "k_tidy_plaza"));
    }

    [Test]
    public void DeliverChair_ThenReadyFlagMovesToNextDevelopment()
    {
        var world = new FakeWorld();
        world.Open.Add(MergeKingdomOrders.ChairRequestId);
        var w = NewKingdom(world, new FakeBag());
        MergeOrderDefinition done = null;
        w.OrderCompleted += o => done = o;
        Put(w, 0, "W3");
        Assert.AreEqual(MergeResult.Delivered, w.Deliver("k_chair"));
        Assert.AreEqual("k_chair", done.OrderId);
        Assert.AreEqual("merge_kingdom:k_chair", w.State.Order("k_chair").completionEventId);
        Assert.IsTrue(w.State.slots[0].IsEmpty);

        // 화면 쪽이 플래그를 켬 → 다음 저장에서 불러와도 완료
        world.Flags.Add(MergeKingdomOrders.ReadyFlag("con_chair"));
        var reloaded = new MergeWorkshop(MergeWorkshopState.CreateKingdom(), new FakeBag(), new MergeKingdomOrders(world));
        Assert.IsTrue(reloaded.IsCompleted(reloaded.FindOrder("k_chair")));
        Assert.AreEqual("k_new_house", reloaded.MainOrder.OrderId);
    }

    [Test]
    public void Supply_TakesFromBag_ReturnGivesBack()
    {
        var bag = new FakeBag();
        bag.Counts[(int)MergeChain.Wood] = 2;
        var w = NewKingdom(new FakeWorld(), bag);
        Assert.AreEqual(2, w.Stock(MergeChain.Wood));
        Assert.AreEqual(MergeResult.Supplied, w.Supply(MergeChain.Wood, 0));
        Assert.AreEqual(1, bag.Counts[(int)MergeChain.Wood]);
        Assert.AreEqual(0, w.State.stock[0], "저장 안 테스트 재고는 안 씀");
        Assert.AreEqual(MergeResult.NoStock, w.Supply(MergeChain.Stone));

        Assert.AreEqual(MergeResult.Returned, w.ReturnToStock(0));
        Assert.AreEqual(2, bag.Counts[(int)MergeChain.Wood]);
    }

    [Test]
    public void Return_WhenBagFull_KeepsItemOnBoard()
    {
        var bag = new FakeBag();
        bag.Counts[(int)MergeChain.Stone] = 1;
        var w = NewKingdom(new FakeWorld(), bag);
        w.Supply(MergeChain.Stone, 3);
        bag.Full = true;
        Assert.AreEqual(MergeResult.StorageFull, w.ReturnToStock(3));
        Assert.AreEqual("S1", w.State.slots[3].itemId);
        Assert.AreEqual(0, bag.Counts[(int)MergeChain.Stone]);
    }

    [Test]
    public void Reduce_SubtractsWaivesAndDropsZeroLines()
    {
        var wood = Item(MergeKingdomOrders.WoodItemId);
        var stone = Item(MergeKingdomOrders.StoneItemId);
        var chair = ConstructionCosts.Reduce(new[] { new ItemAmount(wood, 6) },
            MergeKingdomOrders.ForConstruction("con_chair").Waives);
        Assert.AreEqual(0, chair.Count);

        var house = ConstructionCosts.Reduce(new[] { new ItemAmount(wood, 18), new ItemAmount(stone, 8) },
            MergeKingdomOrders.ForConstruction("con_house_2").Waives);
        Assert.AreEqual(2, house.Count);
        Assert.AreEqual(12, house[0].Amount);
        Assert.AreEqual(2, house[1].Amount);
    }

    [Test]
    public void WaivedText_ListsPreparedMaterials()
    {
        // 가방 매니저가 없으면 기본 이름
        Assert.AreEqual("목재 6 · 돌 6", ConstructionCosts.WaivedText(MergeKingdomOrders.ForConstruction("con_house_2")));
        Assert.IsNull(ConstructionCosts.WaivedText(MergeKingdomOrders.Definitions.First(o => !o.IsKingdomLinked)));
    }
}
