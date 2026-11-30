using System.Linq;
using NUnit.Framework;

/// <summary>작업장 P0 규칙 (기획서 11장 기능 합격 조건)</summary>
public class MergeWorkshopTests
{
    private static MergeWorkshop NewWorkshop(int wood = 64, int stone = 32, int tool = 16)
    {
        var state = MergeWorkshopState.CreateNew();
        state.stock[0] = wood;
        state.stock[1] = stone;
        state.stock[2] = tool;
        return new MergeWorkshop(state);
    }

    private static void Put(MergeWorkshop w, int slot, string itemId, bool locked = false)
    {
        w.State.slots[slot] = new MergeItemState { instanceId = w.State.nextInstanceId++, itemId = itemId, locked = locked };
    }

    private static void CompleteDirect(MergeWorkshop w, string orderId)
    {
        var s = w.State.Order(orderId);
        s.completed = true;
        s.rewardClaimed = true;
    }

    // ---------------------------------------------------------------- 목록

    [Test]
    public void Catalog_Has18ItemsWithDoublingValue()
    {
        Assert.AreEqual(18, MergeCatalog.All.Count);
        Assert.AreEqual("판재", MergeCatalog.Get("W2").Name);
        Assert.AreEqual("W3", MergeCatalog.Get("W2").NextItemId);
        Assert.IsNull(MergeCatalog.Get("T6").Next);
        Assert.AreEqual(32, MergeCatalog.Get("S6").BaseEquivalent);
    }

    [Test]
    public void NewState_Has48EmptySlotsAndStartStock()
    {
        var w = new MergeWorkshop(MergeWorkshopState.CreateNew());
        Assert.AreEqual(48, w.SlotCount);
        Assert.AreEqual(48, w.EmptySlotCount);
        Assert.AreEqual(MergeOrders.StartStock[0], w.Stock(MergeChain.Wood));
        Assert.AreEqual(12, MergeOrders.All.Count);
    }

    // ---------------------------------------------------------------- 공급

    [Test]
    public void Supply_TakesStockAndFillsFirstEmptySlot()
    {
        var w = NewWorkshop(wood: 2);
        Assert.AreEqual(MergeResult.Supplied, w.Supply(MergeChain.Wood));
        Assert.AreEqual("W1", w.At(0).itemId);
        Assert.AreEqual(1, w.Stock(MergeChain.Wood));
        Assert.AreEqual(MergeResult.Supplied, w.Supply(MergeChain.Wood, 10));
        Assert.AreEqual("W1", w.At(10).itemId);
        Assert.AreEqual(MergeResult.NoStock, w.Supply(MergeChain.Wood));
        Assert.AreEqual(0, w.Stock(MergeChain.Wood));
    }

    [Test]
    public void Supply_FullBoard_DoesNotConsumeStock()
    {
        var w = NewWorkshop();
        for (int i = 0; i < w.SlotCount; i++) Put(w, i, "S6");
        int before = w.Stock(MergeChain.Wood);
        Assert.AreEqual(MergeResult.BoardFull, w.Supply(MergeChain.Wood));
        Assert.AreEqual(before, w.Stock(MergeChain.Wood));
    }

    [Test]
    public void Supply_RepeatedTaps_NeverDuplicate()
    {
        var w = NewWorkshop(wood: 5);
        int total = w.TotalEquivalent(MergeChain.Wood);
        for (int i = 0; i < 20; i++) w.Supply(MergeChain.Wood);
        Assert.AreEqual(5, w.Owned("W1"));
        Assert.AreEqual(total, w.TotalEquivalent(MergeChain.Wood));
    }

    // ---------------------------------------------------------------- 이동 · 합성

    [Test]
    public void Move_ToEmpty_Moves()
    {
        var w = NewWorkshop();
        Put(w, 0, "W1");
        int id = w.At(0).instanceId;
        Assert.AreEqual(MergeResult.Moved, w.Move(0, 5));
        Assert.IsTrue(w.At(0).IsEmpty);
        Assert.AreEqual(id, w.At(5).instanceId);
    }

    [Test]
    public void Move_DifferentItems_Swap()
    {
        var w = NewWorkshop();
        Put(w, 0, "W1");
        Put(w, 1, "S1");
        Assert.AreEqual(MergeResult.Swapped, w.Move(0, 1));
        Assert.AreEqual("S1", w.At(0).itemId);
        Assert.AreEqual("W1", w.At(1).itemId);
    }

    [Test]
    public void Move_SameTierDifferentChain_Swaps_NotMerges()
    {
        var w = NewWorkshop();
        Put(w, 0, "W2");
        Put(w, 1, "S2");
        Assert.AreEqual(MergeResult.Swapped, w.Move(0, 1));
        Assert.AreEqual(0, w.Owned("W3") + w.Owned("S3"));
    }

    [Test]
    public void Move_SameChainDifferentTier_Swaps()
    {
        var w = NewWorkshop();
        Put(w, 0, "W1");
        Put(w, 1, "W2");
        Assert.AreEqual(MergeResult.Swapped, w.Move(0, 1));
        Assert.AreEqual(0, w.Owned("W3"));
    }

    [Test]
    public void Merge_SameItem_MakesNextTierAtTarget_AndKeepsValue()
    {
        var w = NewWorkshop(wood: 2);
        w.Supply(MergeChain.Wood);
        w.Supply(MergeChain.Wood);
        int total = w.TotalEquivalent(MergeChain.Wood);
        MergeItemDefinition merged = null;
        w.Merged += (slot, item) => merged = item;
        Assert.AreEqual(MergeResult.Merged, w.Move(0, 1));
        Assert.IsTrue(w.At(0).IsEmpty);
        Assert.AreEqual("W2", w.At(1).itemId);
        Assert.AreEqual("W2", merged.ItemId);
        Assert.AreEqual(total, w.TotalEquivalent(MergeChain.Wood));
        Assert.AreEqual(1, w.State.stats.merges);
    }

    [Test]
    public void Merge_ThirtyTwoWood_MakesOneW6In31Merges()
    {
        var w = NewWorkshop(wood: 32);
        for (int i = 0; i < 32; i++) w.Supply(MergeChain.Wood);
        // 같은 단계끼리 계속 합침
        bool merged;
        do
        {
            merged = false;
            for (int a = 0; a < w.SlotCount && !merged; a++)
            for (int b = a + 1; b < w.SlotCount && !merged; b++)
                if (w.CanMerge(a, b))
                {
                    Assert.AreEqual(MergeResult.Merged, w.Move(a, b));
                    merged = true;
                }
        } while (merged);
        Assert.AreEqual(1, w.Owned("W6"));
        Assert.AreEqual(31, w.State.stats.merges);
        Assert.AreEqual(32, w.TotalEquivalent(MergeChain.Wood));
    }

    [Test]
    public void Merge_MaxTier_Fails()
    {
        var w = NewWorkshop();
        Put(w, 0, "T6");
        Put(w, 1, "T6");
        Assert.IsFalse(w.CanMerge(0, 1));
        Assert.AreEqual(MergeResult.MaxTier, w.Move(0, 1));
        Assert.AreEqual(2, w.Owned("T6"));
    }

    [Test]
    public void Merge_Locked_Fails()
    {
        var w = NewWorkshop();
        Put(w, 0, "W2", locked: true);
        Put(w, 1, "W2");
        Assert.AreEqual(MergeResult.Locked, w.Move(1, 0));
        Assert.AreEqual(MergeResult.Locked, w.Move(0, 1));
        Assert.AreEqual(2, w.Owned("W2"));
        w.ToggleLock(0);
        Assert.AreEqual(MergeResult.Merged, w.Move(1, 0));
    }

    [Test]
    public void Merge_Discovery_FiresOncePerItem()
    {
        var w = NewWorkshop(wood: 4);
        int found = 0;
        w.Discovered += _ => found++;
        for (int i = 0; i < 4; i++) w.Supply(MergeChain.Wood);   // W1 한 번
        w.Move(0, 1);   // W2
        w.Move(2, 3);   // W2 다시 (기록 안 함)
        w.Move(1, 3);   // W3
        Assert.AreEqual(3, found);
        CollectionAssert.AreEquivalent(new[] { "W1", "W2", "W3" }, w.State.discovered);
    }

    [Test]
    public void Move_InvalidOrEmpty_NoChange()
    {
        var w = NewWorkshop();
        Assert.AreEqual(MergeResult.InvalidSlot, w.Move(-1, 3));
        Assert.AreEqual(MergeResult.InvalidSlot, w.Move(0, 48));
        Assert.AreEqual(MergeResult.EmptySlot, w.Move(0, 1));
        Put(w, 0, "W1");
        Assert.AreEqual(MergeResult.NoChange, w.Move(0, 0));
    }

    // ---------------------------------------------------------------- 보관 · 되돌리기 · 치우기

    [Test]
    public void Storage_StoreAndRetrieve_KeepsInstance()
    {
        var w = NewWorkshop();
        Put(w, 3, "S2");
        int id = w.At(3).instanceId;
        Assert.AreEqual(MergeResult.Stored, w.Store(3));
        Assert.IsTrue(w.At(3).IsEmpty);
        Assert.AreEqual(1, w.Owned("S2"));
        Assert.AreEqual(MergeResult.Retrieved, w.Retrieve(0));
        Assert.AreEqual(id, w.At(0).instanceId);
        Assert.AreEqual(0, w.State.storage.Count);
    }

    [Test]
    public void Storage_Full_Refuses()
    {
        var w = NewWorkshop();
        for (int i = 0; i < 9; i++) Put(w, i, "W2");
        for (int i = 0; i < 8; i++) Assert.AreEqual(MergeResult.Stored, w.Store(i));
        Assert.AreEqual(MergeResult.StorageFull, w.Store(8));
        Assert.AreEqual("W2", w.At(8).itemId);
    }

    [Test]
    public void Retrieve_FullBoard_KeepsItemInStorage()
    {
        var w = NewWorkshop();
        Put(w, 0, "T3");
        w.Store(0);
        for (int i = 0; i < w.SlotCount; i++) Put(w, i, "S6");
        Assert.AreEqual(MergeResult.BoardFull, w.Retrieve(0));
        Assert.AreEqual(1, w.State.storage.Count);
    }

    [Test]
    public void Return_OnlyTierOne_GoesBackToStock()
    {
        var w = NewWorkshop(wood: 0);
        Put(w, 0, "W1");
        Put(w, 1, "W2");
        Assert.AreEqual(MergeResult.Returned, w.ReturnToStock(0));
        Assert.AreEqual(1, w.Stock(MergeChain.Wood));
        Assert.AreEqual(MergeResult.NotTierOne, w.ReturnToStock(1));
        Assert.AreEqual("W2", w.At(1).itemId);
    }

    [Test]
    public void SupplyThenReturn_CannotCopyMaterials()
    {
        var w = NewWorkshop(wood: 3);
        for (int round = 0; round < 10; round++)
        {
            w.Supply(MergeChain.Wood);
            w.ReturnToStock(0);
        }
        Assert.AreEqual(3, w.Stock(MergeChain.Wood));
        Assert.AreEqual(3, w.TotalEquivalent(MergeChain.Wood));
    }

    [Test]
    public void Discard_ProtectsOrderItemsLockedAndTierOne()
    {
        var w = NewWorkshop();
        // 첫 주문은 W2
        Put(w, 0, "W2");
        Put(w, 1, "S4");
        Put(w, 2, "S4", locked: true);
        Put(w, 3, "S1");
        Assert.AreEqual(MergeResult.Protected, w.Discard(0));
        Assert.AreEqual(MergeResult.Locked, w.Discard(2));
        Assert.AreEqual(MergeResult.NotAllowed, w.Discard(3));
        Assert.AreEqual(MergeResult.Discarded, w.Discard(1));
        Assert.IsTrue(w.At(1).IsEmpty);
    }

    [Test]
    public void JammedBoard_AlwaysHasRecovery()
    {
        var w = NewWorkshop();
        // 모두 다른 물품 + 최대 단계로 가득, 보관함도 가득
        string[] fill = { "W4", "W5", "S4", "S5", "T5", "W6", "S6", "T6" };
        for (int i = 0; i < w.SlotCount; i++) Put(w, i, i < fill.Length ? fill[i] : (i % 3 == 0 ? "W6" : i % 3 == 1 ? "S6" : "T6"));
        for (int i = 0; i < 8; i++) w.State.storage.Add(new MergeItemState { instanceId = w.State.nextInstanceId++, itemId = "T6" });
        Assert.IsTrue(w.IsBoardJammed());
        Assert.IsTrue(w.HasRecoveryMove());
        // 보호 안 되는 물품을 치우면 빈 칸이 생김
        Assert.AreEqual(MergeResult.Discarded, w.Discard(0));
        Assert.IsFalse(w.IsBoardJammed());
    }

    // ---------------------------------------------------------------- 주문

    [Test]
    public void Orders_StartWithGuideOnly_ThenMainAndResidents()
    {
        var w = NewWorkshop();
        var active = w.ActiveOrders();
        Assert.AreEqual(1, active.Count);
        Assert.AreEqual("first_work", active[0].OrderId);

        CompleteDirect(w, "first_work");
        CollectionAssert.AreEqual(new[] { "chair" }, w.ActiveOrders().Select(o => o.OrderId).ToArray());

        CompleteDirect(w, "chair");
        CollectionAssert.AreEqual(new[] { "new_house", "tidy_plaza", "fence" }, w.ActiveOrders().Select(o => o.OrderId).ToArray());

        CompleteDirect(w, "new_house");
        CompleteDirect(w, "tidy_plaza");
        CollectionAssert.AreEqual(new[] { "first_stockpile", "fence", "trail" }, w.ActiveOrders().Select(o => o.OrderId).ToArray());
    }

    [Test]
    public void Deliver_ExactItems_RewardsOnceAndGrantsStock()
    {
        var w = NewWorkshop(wood: 0, stone: 0, tool: 0);
        CompleteDirect(w, "first_work");
        Put(w, 0, "W3");
        Put(w, 1, "W3");
        int completed = 0;
        w.OrderCompleted += _ => completed++;
        Assert.AreEqual(MergeResult.Delivered, w.Deliver("chair"));
        Assert.AreEqual(80, w.State.gold);
        Assert.AreEqual(1, w.Owned("W3"));
        Assert.AreEqual(14, w.Stock(MergeChain.Wood));
        Assert.AreEqual(12, w.Stock(MergeChain.Stone));
        Assert.Contains("chair", w.State.builds);
        Assert.AreEqual(MergeResult.AlreadyDone, w.Deliver("chair"));
        Assert.AreEqual(80, w.State.gold);
        Assert.AreEqual(1, completed);
    }

    [Test]
    public void Deliver_HigherTierDoesNotSubstitute()
    {
        var w = NewWorkshop();
        Put(w, 0, "W3");
        Assert.AreEqual(MergeResult.NotEnough, w.Deliver("first_work"));
        Assert.AreEqual(1, w.Owned("W3"));
        Assert.AreEqual(0, w.State.gold);
    }

    [Test]
    public void Deliver_NotActive_Refused()
    {
        var w = NewWorkshop();
        Put(w, 0, "S2");
        Assert.AreEqual(MergeResult.NotActive, w.Deliver("tidy_plaza"));
        Assert.AreEqual(1, w.Owned("S2"));
    }

    [Test]
    public void Deliver_UsesStorageWhenBoardShort_AndLockedItems()
    {
        var w = NewWorkshop();
        CompleteDirect(w, "first_work");
        CompleteDirect(w, "chair");
        Put(w, 0, "W2", locked: true);
        Put(w, 1, "W2");
        w.Store(1);
        Assert.AreEqual(MergeResult.Delivered, w.Deliver("fence"));
        Assert.AreEqual(0, w.Owned("W2"));
        Assert.AreEqual(0, w.State.storage.Count);
    }

    [Test]
    public void Deliver_PartialItems_ChangesNothing()
    {
        var w = NewWorkshop();
        CompleteDirect(w, "first_work");
        CompleteDirect(w, "chair");
        Put(w, 0, "W3");   // 집은 W3 + S3
        Assert.AreEqual(MergeResult.NotEnough, w.Deliver("new_house"));
        Assert.AreEqual(1, w.Owned("W3"));
        Assert.IsFalse(w.State.Order("new_house").completed);
    }

    [Test]
    public void Progress_SharedItem_NotCountedTwice()
    {
        var w = NewWorkshop();
        CompleteDirect(w, "first_work");
        CompleteDirect(w, "chair");
        CompleteDirect(w, "new_house");
        CompleteDirect(w, "tidy_plaza");
        CompleteDirect(w, "fence");
        // 첫 비축(W2 + S2)과 산책길(S2 × 2)이 S2를 같이 원함
        Put(w, 0, "W2");
        Put(w, 1, "S2");
        Put(w, 2, "S2");
        var progress = w.ActiveProgress();
        var stockpile = progress.First(p => p.Order.OrderId == "first_stockpile");
        var trail = progress.First(p => p.Order.OrderId == "trail");
        Assert.IsTrue(stockpile.Ready);
        Assert.AreEqual(1, trail.Lines[0].Allocated);
        Assert.AreEqual(2, trail.Lines[0].Owned);
        Assert.IsFalse(trail.Ready);
        Assert.IsTrue(trail.DeliverableRaw);
    }

    [Test]
    public void ChoiceOrder_EitherOptionCompletes()
    {
        var w = NewWorkshop();
        foreach (var o in MergeOrders.All)
            if (o.OrderId != "workshop_finish") CompleteDirect(w, o.OrderId);
        Put(w, 0, "T4");
        Assert.AreEqual(MergeResult.Delivered, w.Deliver("workshop_finish"));
        Assert.AreEqual(1, w.State.Order("workshop_finish").choice);
        Assert.IsTrue(w.State.finished);
        Assert.IsNull(w.MainOrder);
    }

    [Test]
    public void Defer_MovesResidentBack_MainCannotDefer()
    {
        var w = NewWorkshop();
        CompleteDirect(w, "first_work");
        CompleteDirect(w, "chair");
        CompleteDirect(w, "new_house");
        Assert.AreEqual(MergeResult.NotAllowed, w.Defer("first_stockpile"));
        Assert.AreEqual(MergeResult.Deferred, w.Defer("tidy_plaza"));
        CollectionAssert.AreEqual(new[] { "first_stockpile", "fence", "trail" }, w.ActiveOrders().Select(o => o.OrderId).ToArray());
    }

    [Test]
    public void FullPlaythrough_TestStockIsEnough()
    {
        // 주문 순서대로 필요한 것만 공급 · 합성해서 12개를 모두 끝낼 수 있는지 (공구 쪽 선택지는 W5)
        var w = new MergeWorkshop(MergeWorkshopState.CreateNew());
        int guard = 0;
        while (w.MainOrder != null || w.ActiveOrders().Count > 0)
        {
            Assert.Less(guard++, 200, "진행이 멈춤");
            var order = w.ActiveOrders()[0];
            var option = order.Options[0];
            foreach (var r in option)
                while (w.Owned(r.ItemId) < r.Count)
                    Assert.IsTrue(Make(w, r.Item), $"{order.Title}: {r.Item.Name} 재료 부족");
            Assert.AreEqual(MergeResult.Delivered, w.Deliver(order.OrderId, 0));
        }
        Assert.IsTrue(w.State.finished);
        Assert.AreEqual(MergeOrders.All.Sum(o => o.RewardGold), w.State.gold);
        Assert.IsFalse(w.State.testBundleClaimed);
    }

    /// <summary>원하는 물품 하나를 1단계부터 만들어 냄 (보드에 있는 것을 먼저 씀)</summary>
    private static bool Make(MergeWorkshop w, MergeItemDefinition item)
    {
        if (item.Tier == 1)
            return w.Supply(item.Chain) == MergeResult.Supplied;
        var lower = MergeCatalog.Get(item.Chain, item.Tier - 1);
        while (w.Owned(lower.ItemId) < 2)
            if (!Make(w, lower)) return false;
        int a = -1, b = -1;
        for (int i = 0; i < w.SlotCount; i++)
            if (w.At(i).itemId == lower.ItemId) { if (a < 0) a = i; else { b = i; break; } }
        return w.Move(a, b) == MergeResult.Merged;
    }

    [Test]
    public void TestBundle_OnlyWhenShort_AndOnce()
    {
        var w = NewWorkshop(wood: 10);
        Assert.IsFalse(w.CanClaimTestBundle);
        Assert.AreEqual(MergeResult.NotAllowed, w.ClaimTestBundle());
        w.State.stock[0] = 1;
        Assert.IsTrue(w.CanClaimTestBundle);
        Assert.AreEqual(MergeResult.BundleClaimed, w.ClaimTestBundle());
        Assert.AreEqual(1 + MergeOrders.TestBundle[0], w.Stock(MergeChain.Wood));
        Assert.AreEqual(MergeResult.AlreadyDone, w.ClaimTestBundle(true));
    }

    // ---------------------------------------------------------------- 개발용 · 기록

    [Test]
    public void DevFill_AddsOnlyMissingItems_AndMarksStats()
    {
        var w = NewWorkshop(wood: 0, stone: 0, tool: 0);
        CompleteDirect(w, "first_work");
        CompleteDirect(w, "chair");
        Put(w, 0, "W3");
        Assert.AreEqual(MergeResult.Supplied, w.DevFillOrder("new_house"));
        Assert.AreEqual(1, w.Owned("W3"));
        Assert.AreEqual(1, w.Owned("S3"));
        Assert.AreEqual(1, w.State.stats.devFills);
        Assert.AreEqual(0, w.Stock(MergeChain.Stone));
        Assert.AreEqual(MergeResult.NoChange, w.DevFillOrder("new_house"));
        Assert.AreEqual(MergeResult.Delivered, w.Deliver("new_house"));
        Assert.AreEqual(MergeResult.AlreadyDone, w.DevFillOrder("new_house"));
    }

    [Test]
    public void DevFill_FullBoard_Refused()
    {
        var w = NewWorkshop();
        for (int i = 0; i < w.SlotCount; i++) Put(w, i, "S6");
        Assert.AreEqual(MergeResult.BoardFull, w.DevFillOrder("first_work"));
        Assert.AreEqual(0, w.State.stats.devFills);
    }

    [Test]
    public void EventLog_RecordsActions_AndIsCapped()
    {
        var w = NewWorkshop(wood: 2);
        w.Supply(MergeChain.Wood);
        w.Supply(MergeChain.Wood);
        w.Move(0, 1);
        w.Deliver("first_work");
        Assert.IsTrue(w.State.events.Any(e => e.EndsWith("merge W2")));
        Assert.IsTrue(w.State.events.Any(e => e.Contains("deliver first_work")));
        for (int i = 0; i < MergeWorkshopState.MaxEvents + 50; i++) w.Record("x" + i);
        Assert.AreEqual(MergeWorkshopState.MaxEvents, w.State.events.Count);
        StringAssert.EndsWith("x" + (MergeWorkshopState.MaxEvents + 49), w.State.events[w.State.events.Count - 1]);
        StringAssert.Contains("orders=1/12", w.ReportText());
        StringAssert.Contains("merges=1", w.ReportText());
    }

    // ---------------------------------------------------------------- 저장

    [Test]
    public void Save_RoundTrip_KeepsBoardStorageOrders()
    {
        var w = NewWorkshop();
        w.Supply(MergeChain.Wood);
        w.Supply(MergeChain.Wood);
        w.Move(0, 1);
        w.Deliver("first_work");
        w.Supply(MergeChain.Wood, 7);
        w.ToggleLock(7);
        w.Store(7);
        var json = MergeWorkshopSave.ToJson(w.State);
        var loaded = new MergeWorkshop(MergeWorkshopSave.FromJson(json));
        Assert.AreEqual(w.State.gold, loaded.State.gold);
        Assert.AreEqual(w.Stock(MergeChain.Wood), loaded.Stock(MergeChain.Wood));
        Assert.IsTrue(loaded.State.Order("first_work").completed);
        Assert.AreEqual(1, loaded.State.storage.Count);
        Assert.IsTrue(loaded.State.storage[0].locked);
        Assert.AreEqual(48, loaded.SlotCount);
        Assert.AreEqual("chair", loaded.MainOrder.OrderId);
        Assert.AreEqual(w.State.nextInstanceId, loaded.State.nextInstanceId);
    }

    [Test]
    public void Save_BrokenOrEmpty_ReturnsNull()
    {
        Assert.IsNull(MergeWorkshopSave.FromJson(""));
        Assert.IsNull(MergeWorkshopSave.FromJson("{not json"));
    }

    [Test]
    public void Save_Normalize_FixesUnknownItemsAndDuplicateIds()
    {
        var state = MergeWorkshopState.CreateNew();
        state.slots[0] = new MergeItemState { instanceId = 5, itemId = "X9" };
        state.slots[1] = new MergeItemState { instanceId = 7, itemId = "W1" };
        state.slots[2] = new MergeItemState { instanceId = 7, itemId = "W1" };
        state.slots.RemoveAt(47);
        state.stock[1] = -3;
        state.Normalize();
        Assert.IsTrue(state.slots[0].IsEmpty);
        Assert.AreNotEqual(state.slots[1].instanceId, state.slots[2].instanceId);
        Assert.AreEqual(48, state.slots.Count);
        Assert.AreEqual(0, state.stock[1]);
        Assert.Greater(state.nextInstanceId, state.slots[2].instanceId);
    }

    // ---------------------------------------------------------------- 합치기 경고

    private static MergeWorkshop AtWelcomeSpace()
    {
        var w = NewWorkshop();
        foreach (var id in new[] { "first_work", "chair", "tidy_plaza", "fence", "new_house", "trail", "fix_tools", "first_stockpile" })
            CompleteDirect(w, id);
        Assert.AreEqual("welcome_space", w.MainOrder.OrderId);
        return w;
    }

    [Test]
    public void MergeWarning_WhenMergingAwayOrderItem()
    {
        var w = AtWelcomeSpace();
        // 환영 공간에 쓸 금속 부품 두 개를 광부 공구(T3)용으로 합치려 함
        Put(w, 0, "T2");
        Put(w, 1, "T2");
        Assert.AreEqual("welcome_space", w.OrderHurtByMerge(0, 1)?.OrderId);
    }

    [Test]
    public void MergeWarning_NoneWhenSpareCopiesLeft()
    {
        var w = AtWelcomeSpace();
        Put(w, 0, "T2");
        Put(w, 1, "T2");
        Put(w, 2, "T2");
        Assert.IsNull(w.OrderHurtByMerge(0, 1));
        Put(w, 3, "W1");
        Put(w, 4, "W1");
        Assert.IsNull(w.OrderHurtByMerge(3, 4));
    }

    [Test]
    public void MergeWarning_NoneWhenMainOrderWantsTheResult()
    {
        var w = NewWorkshop();
        CompleteDirect(w, "first_work");
        CompleteDirect(w, "chair");
        // 울타리(W2 × 2)가 가진 판재지만, 앞의 새 이웃의 집이 조립 목재(W3)를 기다리는 중 = 정상 진행
        Put(w, 0, "W2");
        Put(w, 1, "W2");
        Assert.IsTrue(w.ActiveOrders().Any(o => o.OrderId == "fence"));
        Assert.IsNull(w.OrderHurtByMerge(0, 1));
    }

    [Test]
    public void MergeWarning_WhenMainOrderNeedsTheItemItself()
    {
        var w = NewWorkshop();
        foreach (var id in new[] { "first_work", "chair", "new_house" })
            CompleteDirect(w, id);
        // 첫 비축(W2 + S2)과 울타리(W2 × 2)가 판재를 나눠 가짐 → 둘을 합치면 첫 비축이 먼저 모자람
        Put(w, 0, "W2");
        Put(w, 1, "W2");
        Assert.AreEqual("first_stockpile", w.OrderHurtByMerge(0, 1)?.OrderId);
    }

    [Test]
    public void MergeWarning_NoneWhileClimbingTowardChoiceOrder()
    {
        var w = NewWorkshop();
        foreach (var id in new[] { "first_work", "chair", "new_house", "first_stockpile", "welcome_space" })
            CompleteDirect(w, id);
        Assert.AreEqual("workshop_finish", w.MainOrder.OrderId);
        // 마무리(가구 세트 W5)로 가는 길에 울타리 판재를 합쳐도 묻지 않음
        Put(w, 0, "W2");
        Put(w, 1, "W2");
        Assert.IsTrue(w.ActiveOrders().Any(o => o.OrderId == "fence"));
        Assert.IsNull(w.OrderHurtByMerge(0, 1));
    }
}
