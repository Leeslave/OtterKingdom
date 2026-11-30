using System;
using System.Collections.Generic;

/// <summary>보드 · 보관함의 물품 한 개. instanceId 0 = 빈 칸</summary>
[Serializable]
public class MergeItemState
{
    public int instanceId;
    public string itemId = "";
    /// <summary>플레이어가 잠근 물품: 합성 · 되돌리기 · 치우기 안 됨 (납품은 됨)</summary>
    public bool locked;

    public bool IsEmpty => instanceId == 0;

    public MergeItemState Clone() => new MergeItemState { instanceId = instanceId, itemId = itemId, locked = locked };
}

[Serializable]
public class MergeOrderState
{
    public string orderId;
    public bool completed;
    /// <summary>보상을 줬는지 (같은 주문 보상을 두 번 주지 않음)</summary>
    public bool rewardClaimed;
    /// <summary>한 번만 쓰는 완료 기록 id (P1에서 본 게임 완료 이벤트와 맞출 자리)</summary>
    public string completionEventId = "";
    /// <summary>선택 주문에서 고른 방법</summary>
    public int choice;
    /// <summary>미루기 순서 (0 = 안 미룸, 클수록 뒤로)</summary>
    public int deferStamp;
}

/// <summary>세션 지표 (기획서 11.1 · 로컬 기록)</summary>
[Serializable]
public class MergeWorkshopStats
{
    public int supplies;
    public int merges;
    public int moves;
    public int deliveries;
    public int discards;
    public int returns;
    public float playSeconds;
    /// <summary>첫 합성 · 첫 납품까지 걸린 시간 (초, -1 = 아직)</summary>
    public float firstMergeAt = -1f;
    public float firstDeliveryAt = -1f;
    public float firstDevelopmentAt = -1f;
    /// <summary>개발 버튼으로 주문 물품을 채운 횟수 (0이 아니면 지표를 그대로 믿으면 안 됨)</summary>
    public int devFills;
    public int sessions;
}

/// <summary>
/// 작업장 P0 프로토타입 저장 (본 게임 세이브와 따로, PlayerPrefs "MergeWorkshopPrototype.v1").
/// 재화도 테스트 골드 · 테스트 재고만 쓴다.
/// </summary>
[Serializable]
public class MergeWorkshopState
{
    public const int CurrentSchema = 1;
    public const int DefaultWidth = 6;
    public const int DefaultHeight = 8;
    public const int DefaultStorage = 8;

    public int schemaVersion = CurrentSchema;
    public int width = DefaultWidth;
    public int height = DefaultHeight;
    /// <summary>width × height 칸, 왼쪽 위부터 줄 순서</summary>
    public List<MergeItemState> slots = new List<MergeItemState>();
    /// <summary>보관함 (찬 것만, 최대 storageCapacity)</summary>
    public List<MergeItemState> storage = new List<MergeItemState>();
    public int storageCapacity = DefaultStorage;
    public int nextInstanceId = 1;

    /// <summary>공급 트레이 원재료 (MergeChain 순서: 목재 · 돌 · 금속 조각)</summary>
    public List<int> stock = new List<int>();
    public long gold;

    public List<MergeOrderState> orders = new List<MergeOrderState>();
    public int deferCounter;
    public List<string> discovered = new List<string>();
    /// <summary>광장에 생긴 것 (MergeOrderDefinition.ResultId)</summary>
    public List<string> builds = new List<string>();
    public bool testBundleClaimed;
    public bool finished;

    public MergeWorkshopStats stats = new MergeWorkshopStats();
    /// <summary>테스트 기록 (최근 MaxEvents줄, "초 내용")</summary>
    public List<string> events = new List<string>();
    public const int MaxEvents = 300;

    public static MergeWorkshopState CreateNew()
    {
        var state = new MergeWorkshopState();
        for (int i = 0; i < MergeCatalog.ChainCount; i++)
            state.stock.Add(MergeOrders.StartStock[i]);
        state.Normalize();
        return state;
    }

    /// <summary>본 게임 작업장 처음 상태: 재고 칸은 0 (재료는 가방에서), 주문은 왕국 목록 기준</summary>
    public static MergeWorkshopState CreateKingdom()
    {
        var state = new MergeWorkshopState();
        for (int i = 0; i < MergeCatalog.ChainCount; i++)
            state.stock.Add(0);
        state.testBundleClaimed = true;
        state.Normalize(MergeKingdomOrders.Definitions);
        return state;
    }

    /// <summary>불러온 뒤 목록 길이 · 빠진 값 맞추기 (옛 저장 · 손상 대비). 주문 칸은 쓰는 주문 목록 기준 (기본 P0 12개)</summary>
    public void Normalize(IReadOnlyList<MergeOrderDefinition> orderBook = null)
    {
        orderBook ??= MergeOrders.All;
        if (width <= 0) width = DefaultWidth;
        if (height <= 0) height = DefaultHeight;
        if (storageCapacity <= 0) storageCapacity = DefaultStorage;
        if (slots == null) slots = new List<MergeItemState>();
        if (storage == null) storage = new List<MergeItemState>();
        if (stock == null) stock = new List<int>();
        if (orders == null) orders = new List<MergeOrderState>();
        if (discovered == null) discovered = new List<string>();
        if (builds == null) builds = new List<string>();
        if (stats == null) stats = new MergeWorkshopStats();
        if (events == null) events = new List<string>();
        if (events.Count > MaxEvents) events.RemoveRange(0, events.Count - MaxEvents);

        int count = width * height;
        while (slots.Count < count) slots.Add(new MergeItemState());
        if (slots.Count > count) slots.RemoveRange(count, slots.Count - count);
        int maxId = 0;
        for (int i = 0; i < slots.Count; i++)
        {
            // 알 수 없는 물품은 빈 칸으로 (지워진 계열 등)
            if (slots[i] == null || (!slots[i].IsEmpty && MergeCatalog.Get(slots[i].itemId) == null))
                slots[i] = new MergeItemState();
            if (slots[i].IsEmpty)
            {
                slots[i].itemId = "";
                slots[i].locked = false;
            }
            maxId = Math.Max(maxId, slots[i].instanceId);
        }
        storage.RemoveAll(s => s == null || s.IsEmpty || MergeCatalog.Get(s.itemId) == null);
        foreach (var s in storage)
            maxId = Math.Max(maxId, s.instanceId);
        if (nextInstanceId <= maxId) nextInstanceId = maxId + 1;
        // 같은 id가 두 번 나오면 (손상) 뒤의 것에 새 id
        var seen = new HashSet<int>();
        foreach (var s in slots)
            if (!s.IsEmpty && !seen.Add(s.instanceId))
                s.instanceId = nextInstanceId++;
        foreach (var s in storage)
            if (!seen.Add(s.instanceId))
                s.instanceId = nextInstanceId++;

        while (stock.Count < MergeCatalog.ChainCount) stock.Add(0);
        for (int i = 0; i < stock.Count; i++)
            if (stock[i] < 0) stock[i] = 0;
        if (gold < 0) gold = 0;

        var known = new HashSet<string>();
        foreach (var order in orderBook)
        {
            known.Add(order.OrderId);
            if (orders.Find(o => o != null && o.orderId == order.OrderId) == null)
                orders.Add(new MergeOrderState { orderId = order.OrderId });
        }
        orders.RemoveAll(o => o == null || !known.Contains(o.orderId));
        schemaVersion = CurrentSchema;
    }

    public MergeOrderState Order(string orderId) => orders.Find(o => o.orderId == orderId);
}
