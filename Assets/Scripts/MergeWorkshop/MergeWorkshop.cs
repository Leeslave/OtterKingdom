using System;
using System.Collections.Generic;

public enum MergeResult
{
    Moved,
    Swapped,
    Merged,
    Supplied,
    Stored,
    Retrieved,
    Returned,
    Discarded,
    Delivered,
    Deferred,
    LockToggled,
    BundleClaimed,

    NoChange,
    InvalidSlot,
    EmptySlot,
    MaxTier,
    Locked,
    BoardFull,
    NoStock,
    StorageFull,
    NotTierOne,
    Protected,
    NotEnough,
    NotActive,
    AlreadyDone,
    NotAllowed,
}

/// <summary>주문 한 줄의 진행 (화면용): 다른 주문과 겹치는 물품은 앞 주문이 먼저 가져감</summary>
public struct MergeRequirementProgress
{
    public MergeRequirement Requirement;
    /// <summary>앞 주문 몫을 뺀 보유 수</summary>
    public int Allocated;
    /// <summary>보드 + 보관함 전체 보유 수</summary>
    public int Owned;
}

public sealed class MergeOrderProgress
{
    public MergeOrderDefinition Order;
    public int Option;
    public MergeRequirementProgress[] Lines;
    /// <summary>앞 주문 몫까지 빼고도 다 있음</summary>
    public bool Ready;
    /// <summary>전체 보유로는 납품 가능 (앞 주문과 겹침)</summary>
    public bool DeliverableRaw;
}

/// <summary>
/// 공급 재료를 어디서 꺼내고 되돌리는지. P0 테스트 씬은 작업장 저장의 테스트 재고(MergeWorkshopState.stock),
/// 본 게임(P1)은 가방의 목재 · 돌 · 광석 (MergeKingdomBagSource)
/// </summary>
public interface IMergeMaterialSource
{
    int Count(MergeChain chain);
    /// <summary>1개를 실제로 뺌. 없으면 false (아무것도 안 바뀜)</summary>
    bool TryTake(MergeChain chain);
    /// <summary>1개를 돌려놓음 (되돌리기). 못 넣으면 false (가방이 가득 참 등)</summary>
    bool TryGive(MergeChain chain);
}

/// <summary>
/// 주문 목록과 작업장 밖의 조건. P0는 MergeOrders(12개, 바깥 조건 없음),
/// 본 게임은 MergeKingdomOrders (게시판 부탁 · 건설 상태를 봄)
/// </summary>
public interface IMergeOrderBook
{
    IReadOnlyList<MergeOrderDefinition> All { get; }
    /// <summary>작업장 밖에서 이미 끝남 (예: 게시판 부탁을 원재료로 지음) — 완료로 셈, 보상 없음</summary>
    bool IsDoneOutside(MergeOrderDefinition order);
    /// <summary>지금 작업장에 걸 수 있는지 (예: 게시판에 그 부탁이 아직 안 열림 → 숨김)</summary>
    bool IsOpenOutside(MergeOrderDefinition order);
}

/// <summary>
/// 작업장 머지 규칙 (UI · Unity 모름). 이동 · 교환 · 합성 · 공급 · 보관 · 되돌리기 · 치우기 · 주문 납품.
/// 모든 동작은 먼저 검사하고, 통과하면 한 번에 상태를 바꾼 뒤 Changed를 알린다 (실패하면 아무것도 안 바뀜).
/// </summary>
public sealed class MergeWorkshop
{
    public const int MaxActiveResidents = 2;

    public MergeWorkshopState State { get; }

    public event Action Changed;
    /// <summary>합성 결과 칸, 새로 만든 물품</summary>
    public event Action<int, MergeItemDefinition> Merged;
    /// <summary>처음 만든 물품 (도감 기록 후보)</summary>
    public event Action<MergeItemDefinition> Discovered;
    public event Action<MergeOrderDefinition> OrderCompleted;

    private readonly IMergeMaterialSource _source;
    private readonly IMergeOrderBook _book;

    /// <summary>재료 · 주문을 안 주면 P0 테스트 씬처럼 저장 안의 테스트 재고와 MergeOrders 12개</summary>
    public MergeWorkshop(MergeWorkshopState state, IMergeMaterialSource source = null, IMergeOrderBook book = null)
    {
        State = state ?? MergeWorkshopState.CreateNew();
        _book = book ?? MergeOrders.Book;
        State.Normalize(_book.All);
        _source = source ?? new StateStockSource(State);
        foreach (var slot in State.slots)
            if (!slot.IsEmpty)
                MarkDiscovered(slot.itemId, false);
    }

    public int SlotCount => State.slots.Count;
    public int Width => State.width;

    public bool IsValidSlot(int slot) => slot >= 0 && slot < State.slots.Count;

    public MergeItemState At(int slot) => IsValidSlot(slot) ? State.slots[slot] : null;

    public MergeItemDefinition ItemAt(int slot)
    {
        var s = At(slot);
        return s == null || s.IsEmpty ? null : MergeCatalog.Get(s.itemId);
    }

    public int Stock(MergeChain chain) => _source.Count(chain);

    /// <summary>지금 쓰는 주문 목록</summary>
    public IReadOnlyList<MergeOrderDefinition> Orders => _book.All;

    /// <summary>테스트 재고(P0)를 쓰는지. 본 게임에선 꾸러미 · 테스트 재고 안내를 숨김</summary>
    public bool UsesTestStock => _source is StateStockSource;

    public int EmptySlotCount
    {
        get
        {
            int n = 0;
            foreach (var s in State.slots)
                if (s.IsEmpty) n++;
            return n;
        }
    }

    public int FirstEmptySlot()
    {
        for (int i = 0; i < State.slots.Count; i++)
            if (State.slots[i].IsEmpty)
                return i;
        return -1;
    }

    // ---------------------------------------------------------------- 보드

    /// <summary>공급 트레이 재료 1개를 꺼내 1단계 물품으로 (재고 실제 차감)</summary>
    public MergeResult Supply(MergeChain chain, int preferredSlot = -1)
    {
        if (Stock(chain) <= 0)
            return MergeResult.NoStock;
        int slot = IsValidSlot(preferredSlot) && State.slots[preferredSlot].IsEmpty ? preferredSlot : FirstEmptySlot();
        if (slot < 0)
            return MergeResult.BoardFull;
        if (!_source.TryTake(chain))
            return MergeResult.NoStock;

        State.slots[slot] = NewItem(MergeCatalog.Id(chain, 1));
        State.stats.supplies++;
        MarkDiscovered(State.slots[slot].itemId, true);
        Changed?.Invoke();
        return MergeResult.Supplied;
    }

    /// <summary>from의 물품을 to로: 빈 칸이면 이동, 같은 물품이면 합성, 아니면 자리 교환</summary>
    public MergeResult Move(int from, int to)
    {
        if (!IsValidSlot(from) || !IsValidSlot(to))
            return MergeResult.InvalidSlot;
        if (from == to)
            return MergeResult.NoChange;
        var a = State.slots[from];
        var b = State.slots[to];
        if (a.IsEmpty)
            return MergeResult.EmptySlot;

        if (b.IsEmpty)
        {
            State.slots[to] = a;
            State.slots[from] = new MergeItemState();
            State.stats.moves++;
            Changed?.Invoke();
            return MergeResult.Moved;
        }

        if (a.itemId == b.itemId)
        {
            var check = CheckMerge(a, b);
            if (check != MergeResult.Merged)
                return check;
            var result = MergeCatalog.Get(a.itemId).Next;
            State.slots[to] = NewItem(result.ItemId);
            State.slots[from] = new MergeItemState();
            State.stats.merges++;
            if (State.stats.firstMergeAt < 0f) State.stats.firstMergeAt = State.stats.playSeconds;
            Record("merge " + result.ItemId);
            MarkDiscovered(result.ItemId, true);
            Merged?.Invoke(to, result);
            Changed?.Invoke();
            return MergeResult.Merged;
        }

        State.slots[to] = a;
        State.slots[from] = b;
        State.stats.moves++;
        Changed?.Invoke();
        return MergeResult.Swapped;
    }

    /// <summary>두 칸을 합칠 수 있는지 (같은 계열 · 같은 단계, 최대 단계 아님, 잠금 아님)</summary>
    public bool CanMerge(int from, int to)
    {
        if (!IsValidSlot(from) || !IsValidSlot(to) || from == to)
            return false;
        var a = State.slots[from];
        var b = State.slots[to];
        return !a.IsEmpty && !b.IsEmpty && a.itemId == b.itemId && CheckMerge(a, b) == MergeResult.Merged;
    }

    private static MergeResult CheckMerge(MergeItemState a, MergeItemState b)
    {
        var item = MergeCatalog.Get(a.itemId);
        if (item == null || item.IsMaxTier)
            return MergeResult.MaxTier;
        if (a.locked || b.locked)
            return MergeResult.Locked;
        return MergeResult.Merged;
    }

    public MergeResult ToggleLock(int slot)
    {
        var s = At(slot);
        if (s == null) return MergeResult.InvalidSlot;
        if (s.IsEmpty) return MergeResult.EmptySlot;
        s.locked = !s.locked;
        Changed?.Invoke();
        return MergeResult.LockToggled;
    }

    /// <summary>보드 → 보관함</summary>
    public MergeResult Store(int slot)
    {
        var s = At(slot);
        if (s == null) return MergeResult.InvalidSlot;
        if (s.IsEmpty) return MergeResult.EmptySlot;
        if (State.storage.Count >= State.storageCapacity)
            return MergeResult.StorageFull;
        State.storage.Add(s);
        State.slots[slot] = new MergeItemState();
        Changed?.Invoke();
        return MergeResult.Stored;
    }

    /// <summary>보관함 → 보드 (빈 칸)</summary>
    public MergeResult Retrieve(int storageIndex, int preferredSlot = -1)
    {
        if (storageIndex < 0 || storageIndex >= State.storage.Count)
            return MergeResult.InvalidSlot;
        int slot = IsValidSlot(preferredSlot) && State.slots[preferredSlot].IsEmpty ? preferredSlot : FirstEmptySlot();
        if (slot < 0)
            return MergeResult.BoardFull;
        State.slots[slot] = State.storage[storageIndex];
        State.storage.RemoveAt(storageIndex);
        Changed?.Invoke();
        return MergeResult.Retrieved;
    }

    /// <summary>미가공 1단계를 공급 재고로 되돌림 (가공품은 안 됨 · 분해 없음)</summary>
    public MergeResult ReturnToStock(int slot)
    {
        var s = At(slot);
        if (s == null) return MergeResult.InvalidSlot;
        if (s.IsEmpty) return MergeResult.EmptySlot;
        if (s.locked) return MergeResult.Locked;
        var item = MergeCatalog.Get(s.itemId);
        if (item.Tier != 1)
            return MergeResult.NotTierOne;
        if (!_source.TryGive(item.Chain))
            return MergeResult.StorageFull;
        State.slots[slot] = new MergeItemState();
        State.stats.returns++;
        Record("return " + item.ItemId);
        Changed?.Invoke();
        return MergeResult.Returned;
    }

    /// <summary>
    /// 무료 치우기 (보상 없음). 진행 불능을 막는 마지막 수단. 잠근 물품 · 지금 주문에 필요한 물품은 보호한다.
    /// 1단계는 치우지 않고 되돌리기를 쓰게 한다 (재료 유실 방지).
    /// </summary>
    public MergeResult Discard(int slot)
    {
        var s = At(slot);
        if (s == null) return MergeResult.InvalidSlot;
        if (s.IsEmpty) return MergeResult.EmptySlot;
        if (s.locked) return MergeResult.Locked;
        var item = MergeCatalog.Get(s.itemId);
        if (item.Tier == 1)
            return MergeResult.NotAllowed;
        if (IsProtected(s.itemId))
            return MergeResult.Protected;
        State.slots[slot] = new MergeItemState();
        State.stats.discards++;
        Record("discard " + item.ItemId);
        Changed?.Invoke();
        return MergeResult.Discarded;
    }

    /// <summary>지금 보이는 주문에 쓰이는 물품인지 (치우기 보호 · '주문과 상관없는 물품' 표시)</summary>
    public bool IsProtected(string itemId)
    {
        foreach (var order in ActiveOrders())
            foreach (var option in order.Options)
                foreach (var r in option)
                    if (r.ItemId == itemId)
                        return true;
        return false;
    }

    /// <summary>
    /// 이 합성이 주문에 채워 둔 물품을 줄이는지. 줄이면 모자라게 되는 주문(앞 주문이 먼저 가져가므로 가장 뒤에서 빠지는 주문), 아니면 null.
    /// 예: 환영 공간에 쓸 금속 부품 두 개를 광부 공구용으로 합치려 할 때 확인 창을 띄우는 데 씀
    /// </summary>
    public MergeOrderDefinition OrderHurtByMerge(int from, int to)
    {
        if (!CanMerge(from, to)) return null;
        string itemId = State.slots[from].itemId;
        var item = MergeCatalog.Get(itemId);
        int left = Owned(itemId) - 2;
        int allocated = 0;
        bool climbingForEarlier = false;
        foreach (var progress in ActiveProgress())
        {
            foreach (var line in progress.Lines)
            {
                if (line.Requirement.ItemId != itemId || line.Allocated <= 0) continue;
                allocated += line.Allocated;
                // 앞 주문(보통 다음 발전)이 기다리는 더 높은 단계로 올라가는 합성이면 정상 진행으로 보고 묻지 않음
                if (allocated > left) return climbingForEarlier ? null : progress.Order;
            }
            if (!progress.Ready && WantsHigherTier(progress.Order, item))
                climbingForEarlier = true;
        }
        return null;
    }

    /// <summary>주문이 같은 계열의 더 높은 단계 물품을 아직 다 갖추지 못하고 원하는지 (선택 주문은 어느 방법이든)</summary>
    private bool WantsHigherTier(MergeOrderDefinition order, MergeItemDefinition item)
    {
        foreach (var option in order.Options)
            foreach (var r in option)
            {
                var wanted = r.Item;
                if (wanted.Chain == item.Chain && wanted.Tier > item.Tier && Owned(r.ItemId) < r.Count)
                    return true;
            }
        return false;
    }

    /// <summary>어떤 주문에 쓰이는지 (선택 물품 설명용)</summary>
    public List<MergeOrderDefinition> OrdersUsing(string itemId)
    {
        var list = new List<MergeOrderDefinition>();
        foreach (var order in ActiveOrders())
        {
            bool uses = false;
            foreach (var option in order.Options)
                foreach (var r in option)
                    if (r.ItemId == itemId) uses = true;
            if (uses) list.Add(order);
        }
        return list;
    }

    /// <summary>
    /// 막힌 상태인지: 빈 칸 없음 + 합칠 짝 없음 + 납품할 주문 없음. 이때도 보관 · 되돌리기 · 치우기로 풀 수 있어야 한다
    /// </summary>
    public bool IsBoardJammed()
    {
        if (FirstEmptySlot() >= 0) return false;
        var seen = new HashSet<string>();
        foreach (var s in State.slots)
        {
            if (s.locked || MergeCatalog.Get(s.itemId).IsMaxTier) continue;
            if (!seen.Add(s.itemId)) return false;
        }
        foreach (var p in ActiveProgress())
            if (p.DeliverableRaw) return false;
        return true;
    }

    /// <summary>막힌 보드를 풀 수 있는 방법이 하나라도 있는지 (QA: 해결 불가능 상태 0건)</summary>
    public bool HasRecoveryMove()
    {
        if (!IsBoardJammed()) return true;
        if (State.storage.Count < State.storageCapacity) return true;
        foreach (var s in State.slots)
        {
            if (s.locked) return true; // 잠금을 풀면 됨
            var item = MergeCatalog.Get(s.itemId);
            if (item.Tier == 1) return true;            // 되돌리기
            if (!IsProtected(s.itemId)) return true;     // 치우기
        }
        return false;
    }

    // ---------------------------------------------------------------- 주문

    public bool IsCompleted(MergeOrderDefinition order) =>
        State.Order(order.OrderId)?.completed == true || _book.IsDoneOutside(order);

    /// <summary>작업장에서 납품해 끝냄 (밖에서 끝난 것은 빼고)</summary>
    public bool IsDeliveredHere(MergeOrderDefinition order) => State.Order(order.OrderId)?.completed == true;

    public MergeOrderDefinition FindOrder(string orderId)
    {
        if (string.IsNullOrEmpty(orderId)) return null;
        foreach (var order in _book.All)
            if (order.OrderId == orderId) return order;
        return null;
    }

    /// <summary>앞선 안내 · 발전 주문을 모두 끝냈으면 열림</summary>
    public bool IsUnlocked(MergeOrderDefinition order)
    {
        foreach (var other in _book.All)
        {
            if (other.Index >= order.Index) break;
            if (other.IsMain && !IsCompleted(other)) return false;
        }
        return true;
    }

    /// <summary>지금 '다음 발전' 자리 주문 (없으면 null = 테스트 끝 / 본 게임은 모두 끝남)</summary>
    public MergeOrderDefinition MainOrder
    {
        get
        {
            foreach (var order in _book.All)
                if (order.IsMain && !IsCompleted(order))
                    return order;
            return null;
        }
    }

    /// <summary>다음 발전이 있지만 아직 작업장에 걸 수 없음 (본 게임: 게시판에 그 부탁이 아직 안 열림)</summary>
    public bool MainOrderWaiting
    {
        get
        {
            var main = MainOrder;
            return main != null && !_book.IsOpenOutside(main);
        }
    }

    /// <summary>화면에 보이는 주문: 다음 발전 1개 + 주민 부탁 최대 2개 (미룬 것은 뒤로)</summary>
    public List<MergeOrderDefinition> ActiveOrders()
    {
        var list = new List<MergeOrderDefinition>();
        var main = MainOrder;
        if (main != null && _book.IsOpenOutside(main)) list.Add(main);
        var residents = new List<MergeOrderDefinition>();
        foreach (var order in _book.All)
            if (order.Kind == MergeOrderKind.Resident && !IsCompleted(order) && IsUnlocked(order) && _book.IsOpenOutside(order))
                residents.Add(order);
        residents.Sort((x, y) =>
        {
            int dx = State.Order(x.OrderId).deferStamp, dy = State.Order(y.OrderId).deferStamp;
            return dx != dy ? dx.CompareTo(dy) : x.Index.CompareTo(y.Index);
        });
        for (int i = 0; i < residents.Count && i < MaxActiveResidents; i++)
            list.Add(residents[i]);
        return list;
    }

    public bool IsActive(MergeOrderDefinition order) => ActiveOrders().Contains(order);

    /// <summary>보드 + 보관함에 있는 물품 수</summary>
    public int Owned(string itemId)
    {
        int n = 0;
        foreach (var s in State.slots)
            if (!s.IsEmpty && s.itemId == itemId) n++;
        foreach (var s in State.storage)
            if (s.itemId == itemId) n++;
        return n;
    }

    private Dictionary<string, int> OwnedCounts()
    {
        var counts = new Dictionary<string, int>();
        void Count(MergeItemState s)
        {
            if (s.IsEmpty) return;
            counts.TryGetValue(s.itemId, out int n);
            counts[s.itemId] = n + 1;
        }
        foreach (var s in State.slots) Count(s);
        foreach (var s in State.storage) Count(s);
        return counts;
    }

    /// <summary>
    /// 보이는 주문들의 진행. 같은 물품을 여러 주문이 원하면 앞(발전 → 주민 순) 주문이 먼저 가져가서 수량을 두 번 세지 않는다
    /// </summary>
    public List<MergeOrderProgress> ActiveProgress()
    {
        var pool = OwnedCounts();
        var raw = new Dictionary<string, int>(pool);
        var result = new List<MergeOrderProgress>();
        foreach (var order in ActiveOrders())
        {
            // 선택 주문: 다 갖춘 방법이 있으면 그것, 아니면 처음 방법을 보여 줌
            int option = 0;
            for (int o = 0; o < order.Options.Length; o++)
                if (HasAll(order.Options[o], pool)) { option = o; break; }
            var requirements = order.Options[option];
            var progress = new MergeOrderProgress { Order = order, Option = option, Lines = new MergeRequirementProgress[requirements.Length] };
            bool ready = true, rawReady = false;
            for (int i = 0; i < requirements.Length; i++)
            {
                var r = requirements[i];
                pool.TryGetValue(r.ItemId, out int left);
                raw.TryGetValue(r.ItemId, out int owned);
                int take = Math.Min(left, r.Count);
                pool[r.ItemId] = left - take;
                progress.Lines[i] = new MergeRequirementProgress { Requirement = r, Allocated = take, Owned = owned };
                if (take < r.Count) ready = false;
            }
            for (int o = 0; o < order.Options.Length; o++)
                if (HasAll(order.Options[o], raw)) rawReady = true;
            progress.Ready = ready;
            progress.DeliverableRaw = rawReady;
            result.Add(progress);
        }
        return result;
    }

    private static bool HasAll(MergeRequirement[] requirements, Dictionary<string, int> counts)
    {
        foreach (var r in requirements)
        {
            counts.TryGetValue(r.ItemId, out int n);
            if (n < r.Count) return false;
        }
        return true;
    }

    /// <summary>
    /// 납품: 정확한 종류 · 단계 · 수량 (높은 단계가 낮은 단계를 대신하지 않음). 보드 먼저, 모자라면 보관함에서.
    /// 물품 차감 · 완료 · 보상 · 꾸러미를 한 번에 처리하고, 같은 주문 보상은 한 번만 준다.
    /// </summary>
    public MergeResult Deliver(string orderId, int option = -1)
    {
        var order = FindOrder(orderId);
        if (order == null) return MergeResult.InvalidSlot;
        var orderState = State.Order(orderId);
        if (orderState.completed || orderState.rewardClaimed) return MergeResult.AlreadyDone;
        if (!IsActive(order)) return MergeResult.NotActive;

        var counts = OwnedCounts();
        if (option < 0)
        {
            for (int o = 0; o < order.Options.Length && option < 0; o++)
                if (HasAll(order.Options[o], counts)) option = o;
            if (option < 0) return MergeResult.NotEnough;
        }
        else if (option >= order.Options.Length || !HasAll(order.Options[option], counts))
        {
            return option >= order.Options.Length ? MergeResult.InvalidSlot : MergeResult.NotEnough;
        }

        // 검사 통과 → 한 번에 바꿈
        foreach (var r in order.Options[option])
        {
            int left = r.Count;
            for (int i = State.slots.Count - 1; i >= 0 && left > 0; i--)
                if (!State.slots[i].IsEmpty && State.slots[i].itemId == r.ItemId)
                {
                    State.slots[i] = new MergeItemState();
                    left--;
                }
            for (int i = State.storage.Count - 1; i >= 0 && left > 0; i--)
                if (State.storage[i].itemId == r.ItemId)
                {
                    State.storage.RemoveAt(i);
                    left--;
                }
        }
        orderState.completed = true;
        orderState.choice = option;
        orderState.completionEventId = (UsesTestStock ? "merge_p0:" : "merge_kingdom:") + order.OrderId;
        orderState.rewardClaimed = true;
        State.gold += order.RewardGold;
        if (order.StockGrant != null)
            for (int c = 0; c < MergeCatalog.ChainCount; c++)
                State.stock[c] += order.StockGrant[c];
        if (!string.IsNullOrEmpty(order.ResultId) && !State.builds.Contains(order.ResultId))
            State.builds.Add(order.ResultId);
        if (MainOrder == null) State.finished = true;

        State.stats.deliveries++;
        if (State.stats.firstDeliveryAt < 0f) State.stats.firstDeliveryAt = State.stats.playSeconds;
        if (order.Kind == MergeOrderKind.Development && State.stats.firstDevelopmentAt < 0f)
            State.stats.firstDevelopmentAt = State.stats.playSeconds;

        Record($"deliver {order.OrderId} option={option} gold+{order.RewardGold}");
        OrderCompleted?.Invoke(order);
        Changed?.Invoke();
        return MergeResult.Delivered;
    }

    /// <summary>주민 부탁 미루기 (뒤로 보냄). 다음 발전은 미루지 않는다</summary>
    public MergeResult Defer(string orderId)
    {
        var order = FindOrder(orderId);
        if (order == null) return MergeResult.InvalidSlot;
        if (order.IsMain) return MergeResult.NotAllowed;
        if (IsCompleted(order)) return MergeResult.AlreadyDone;
        if (!IsActive(order)) return MergeResult.NotActive;
        State.Order(orderId).deferStamp = ++State.deferCounter;
        Record("defer " + orderId);
        Changed?.Invoke();
        return MergeResult.Deferred;
    }

    // ---------------------------------------------------------------- 재료 부족 대비

    /// <summary>보이는 주문 중 하나라도 지금 재료(보유 물품 + 재고 환산)로 만들 수 있는지</summary>
    public bool CanFinishAnyActiveOrder()
    {
        var progress = ActiveProgress();
        if (progress.Count == 0) return true;
        foreach (var p in progress)
            foreach (var option in p.Order.Options)
                if (CanAfford(option)) return true;
        return false;
    }

    /// <summary>
    /// 이 방법을 재료로 채울 수 있는지 (계열별 1단계 환산 합으로 대강 판단: 보유 물품 중 낮은 단계 + 재고).
    /// 이미 가진 정확한 물품은 그대로 쓰고, 부족분만 환산 재료로 메운다.
    /// </summary>
    public bool CanAfford(MergeRequirement[] option)
    {
        var counts = OwnedCounts();
        var needEquivalent = new int[MergeCatalog.ChainCount];
        var needTier = new int[MergeCatalog.ChainCount];
        foreach (var r in option)
        {
            counts.TryGetValue(r.ItemId, out int have);
            int use = Math.Min(have, r.Count);
            counts[r.ItemId] = have - use;
            int missing = r.Count - use;
            if (missing > 0)
            {
                needEquivalent[(int)r.Item.Chain] += missing * r.Item.BaseEquivalent;
                needTier[(int)r.Item.Chain] = Math.Max(needTier[(int)r.Item.Chain], r.Item.Tier);
            }
        }
        for (int c = 0; c < MergeCatalog.ChainCount; c++)
        {
            if (needEquivalent[c] == 0) continue;
            int available = _source.Count((MergeChain)c);
            foreach (var pair in counts)
            {
                var item = MergeCatalog.Get(pair.Key);
                // 필요한 단계보다 낮은 물품만 재료가 될 수 있음 (분해 없음)
                if ((int)item.Chain != c || item.Tier >= needTier[c]) continue;
                available += pair.Value * item.BaseEquivalent;
            }
            if (available < needEquivalent[c]) return false;
        }
        return true;
    }

    /// <summary>테스트 꾸러미를 받을 수 있는지 (한 번, 지금 주문을 재료로 못 채울 때)</summary>
    public bool CanClaimTestBundle => UsesTestStock && !State.testBundleClaimed && !CanFinishAnyActiveOrder();

    public MergeResult ClaimTestBundle(bool force = false)
    {
        if (!UsesTestStock) return MergeResult.NotAllowed;
        if (State.testBundleClaimed) return MergeResult.AlreadyDone;
        if (!force && CanFinishAnyActiveOrder()) return MergeResult.NotAllowed;
        for (int c = 0; c < MergeCatalog.ChainCount; c++)
            State.stock[c] += MergeOrders.TestBundle[c];
        State.testBundleClaimed = true;
        Record(force ? "test_bundle (dev)" : "test_bundle");
        Changed?.Invoke();
        return MergeResult.BundleClaimed;
    }

    // ---------------------------------------------------------------- 개발용 · 기록

    /// <summary>
    /// 개발용: 주문에 필요한 물품 중 모자란 것을 빈 칸에 바로 만들어 넣음 (재고는 쓰지 않음).
    /// 지표가 섞이지 않도록 stats.devFills를 올리고 기록에 남긴다.
    /// </summary>
    public MergeResult DevFillOrder(string orderId, int option = 0)
    {
        var order = FindOrder(orderId);
        if (order == null || option < 0 || option >= order.Options.Length) return MergeResult.InvalidSlot;
        if (IsCompleted(order)) return MergeResult.AlreadyDone;
        var missing = new List<string>();
        foreach (var r in order.Options[option])
            for (int n = Owned(r.ItemId); n < r.Count; n++)
                missing.Add(r.ItemId);
        if (missing.Count == 0) return MergeResult.NoChange;
        if (missing.Count > EmptySlotCount) return MergeResult.BoardFull;
        foreach (var itemId in missing)
        {
            int slot = FirstEmptySlot();
            State.slots[slot] = NewItem(itemId);
            MarkDiscovered(itemId, false);
        }
        State.stats.devFills++;
        Record("dev_fill " + orderId);
        Changed?.Invoke();
        return MergeResult.Supplied;
    }

    /// <summary>테스트 기록 한 줄 (놀이 시간 초와 함께, 최근 MaxEvents줄만)</summary>
    public void Record(string what)
    {
        State.events.Add($"{State.stats.playSeconds:0} {what}");
        if (State.events.Count > MergeWorkshopState.MaxEvents)
            State.events.RemoveRange(0, State.events.Count - MergeWorkshopState.MaxEvents);
    }

    /// <summary>테스터가 복사해 보낼 요약 + 기록 (재미 테스트 11.1)</summary>
    public string ReportText()
    {
        var s = State.stats;
        string At(float t) => t < 0f ? "-" : t.ToString("0");
        int mains = 0, mainsDone = 0, done = 0;
        foreach (var o in _book.All)
        {
            if (IsCompleted(o)) done++;
            if (!o.IsMain) continue;
            mains++;
            if (IsCompleted(o)) mainsDone++;
        }
        var text = new System.Text.StringBuilder();
        text.AppendLine(UsesTestStock ? "[MergeWorkshop P0 report]" : "[MergeWorkshop kingdom report]");
        text.AppendLine($"play_seconds={s.playSeconds:0} sessions={s.sessions}");
        text.AppendLine($"first_merge={At(s.firstMergeAt)} first_delivery={At(s.firstDeliveryAt)} first_development={At(s.firstDevelopmentAt)}");
        text.AppendLine($"orders={done}/{_book.All.Count} developments={mainsDone}/{mains} finished={State.finished}");
        text.AppendLine($"supplies={s.supplies} merges={s.merges} moves={s.moves} deliveries={s.deliveries} returns={s.returns} discards={s.discards}");
        text.AppendLine($"gold={State.gold} stock=W{Stock(MergeChain.Wood)}/S{Stock(MergeChain.Stone)}/T{Stock(MergeChain.Tool)} board={SlotCount - EmptySlotCount}/{SlotCount} storage={State.storage.Count}/{State.storageCapacity}");
        text.AppendLine($"test_bundle={State.testBundleClaimed} dev_fills={s.devFills}");
        text.AppendLine("events:");
        foreach (var e in State.events) text.AppendLine(e);
        return text.ToString();
    }

    // ---------------------------------------------------------------- 환산 가치 (검증용)

    /// <summary>계열의 전체 값어치 (재고 + 보드 + 보관함, 1단계 환산). 합성 · 이동 · 보관으로는 바뀌지 않아야 한다</summary>
    public int TotalEquivalent(MergeChain chain)
    {
        int total = Stock(chain);
        void Add(MergeItemState s)
        {
            if (s.IsEmpty) return;
            var item = MergeCatalog.Get(s.itemId);
            if (item.Chain == chain) total += item.BaseEquivalent;
        }
        foreach (var s in State.slots) Add(s);
        foreach (var s in State.storage) Add(s);
        return total;
    }

    public void AddPlayTime(float seconds)
    {
        if (seconds > 0f && seconds < 3600f)
            State.stats.playSeconds += seconds;
    }

    // ---------------------------------------------------------------- 내부

    private MergeItemState NewItem(string itemId) =>
        new MergeItemState { instanceId = State.nextInstanceId++, itemId = itemId };

    private void MarkDiscovered(string itemId, bool notify)
    {
        if (State.discovered.Contains(itemId)) return;
        State.discovered.Add(itemId);
        if (notify)
            Discovered?.Invoke(MergeCatalog.Get(itemId));
    }
}

/// <summary>P0 테스트 재고: 작업장 저장 안의 숫자 (MergeWorkshopState.stock)</summary>
public sealed class StateStockSource : IMergeMaterialSource
{
    private readonly MergeWorkshopState _state;

    public StateStockSource(MergeWorkshopState state) => _state = state;

    public int Count(MergeChain chain) => _state.stock[(int)chain];

    public bool TryTake(MergeChain chain)
    {
        if (_state.stock[(int)chain] <= 0) return false;
        _state.stock[(int)chain]--;
        return true;
    }

    public bool TryGive(MergeChain chain)
    {
        _state.stock[(int)chain]++;
        return true;
    }
}
