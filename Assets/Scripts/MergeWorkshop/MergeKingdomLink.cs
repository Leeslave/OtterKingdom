using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 본 게임 작업장(P1) 켜기 스위치. 기본은 꺼짐 — 꺼져 있으면 광장에 작업장 입구가 안 보이고 본 게임은 그대로다.
/// 켜는 법: 에디터 Tools/MergeWorkshop/In-Game Workshop, 웹 빌드는 주소에 ?workshop=1.
/// 이미 작업장에서 준비한 건설 재료(정착 플래그)는 꺼도 그대로 인정한다 (재료를 이미 냈으므로).
/// </summary>
public static class MergeWorkshopFeature
{
    public const string PrefKey = "MergeWorkshop.InGame";
    /// <summary>본 게임 씬 복사본 폴더 (에디터 실험용). 여기 광장에서는 스위치 없이 작업장이 광장 위 창으로 열린다</summary>
    public const string PrototypeFolder = "Assets/Scenes/Prototype/";

    public static bool IsPrototypeScene(Scene scene) =>
        !string.IsNullOrEmpty(scene.path) && scene.path.StartsWith(PrototypeFolder);

    public static bool Enabled
    {
        get
        {
            if (PlayerPrefs.GetInt(PrefKey, 0) == 1) return true;
            string url = Application.absoluteURL;
            return !string.IsNullOrEmpty(url) && url.Contains("workshop=1");
        }
        set
        {
            PlayerPrefs.SetInt(PrefKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}

/// <summary>정착 매니저를 작업장 규칙에 보여 주는 창 (IMergeKingdomWorld)</summary>
public sealed class SettlementMergeWorld : IMergeKingdomWorld
{
    private readonly SettlementManager _manager;

    public SettlementMergeWorld(SettlementManager manager) => _manager = manager;

    private bool Ready => _manager != null && _manager.IsLoaded;

    public bool IsRequestOpen(string requestId)
    {
        var request = Ready ? _manager.Config.FindRequest(requestId) : null;
        return request != null && _manager.GetStatus(request) == RequestStatus.Available;
    }

    public bool IsRequestDone(string requestId)
    {
        var request = Ready ? _manager.Config.FindRequest(requestId) : null;
        if (request == null) return false;
        var status = _manager.GetStatus(request);
        return status == RequestStatus.Completed || status == RequestStatus.Building;
    }

    public bool HasFlag(string flag) => Ready && _manager.Settlement.HasFlag(flag);
}

/// <summary>본 게임 가방의 목재 · 돌 · 조개 구리를 작업장 공급 재료로 (꺼내면 가방에서 빠지고, 되돌리면 다시 들어감)</summary>
public sealed class MergeKingdomBagSource : IMergeMaterialSource
{
    private readonly ItemDefinition[] _items = new ItemDefinition[MergeCatalog.ChainCount];

    public MergeKingdomBagSource()
    {
        var manager = InventoryManager.Instance;
        if (manager == null || manager.Config == null || manager.Config.ItemDatabase == null) return;
        for (int c = 0; c < MergeCatalog.ChainCount; c++)
            manager.Config.ItemDatabase.TryGet(MergeKingdomOrders.SourceItemId((MergeChain)c), out _items[c]);
    }

    public ItemDefinition Item(MergeChain chain) => _items[(int)chain];

    private static Inventory Bag => InventoryManager.Instance != null ? InventoryManager.Instance.Inventory : null;

    public int Count(MergeChain chain)
    {
        var item = _items[(int)chain];
        return item != null && Bag != null ? Bag.GetCount(item) : 0;
    }

    public bool TryTake(MergeChain chain)
    {
        var item = _items[(int)chain];
        return item != null && Bag != null && Bag.TryRemove(item, 1, ItemChangeReason.Processing);
    }

    public bool TryGive(MergeChain chain)
    {
        var item = _items[(int)chain];
        // 되돌림은 수확 · 줍기 퀘스트에 세지 않고 새 아이템 표시도 없음 (치운 가구가 돌아올 때와 같은 이유)
        return item != null && Bag != null && Bag.Add(item, 1, ItemChangeReason.DecorReturn) == 1;
    }
}

/// <summary>
/// 건설비 (작업장 반영). 작업장에서 그 건설의 재료를 준비해 뒀으면(정착 플래그) 준비한 만큼 원재료를 덜 낸다.
/// 준비하지 않았으면 ConstructionDefinition.RequiredItems 그대로 — 작업장을 쓰지 않는 본 게임은 바뀌지 않는다.
/// 건설은 부탁마다 한 번만 하므로 플래그를 따로 지우지 않는다 (완료 팝업의 '낸 재료'도 같은 값을 보여 줌).
/// </summary>
public static class ConstructionCosts
{
    public static IReadOnlyList<ItemAmount> ItemsFor(ConstructionDefinition construction)
    {
        if (construction == null) return new List<ItemAmount>();
        var order = MergeKingdomOrders.ForConstruction(construction.ConstructionId);
        var manager = SettlementManager.Instance;
        if (order == null || order.Waives == null || manager == null || !manager.IsLoaded
            || !manager.Settlement.HasFlag(MergeKingdomOrders.ReadyFlag(construction.ConstructionId)))
            return construction.RequiredItems;
        return Reduce(construction.RequiredItems, order.Waives);
    }

    /// <summary>원재료 목록에서 준비한 만큼 뺌 (0이 되면 그 줄은 없앰)</summary>
    public static List<ItemAmount> Reduce(IReadOnlyList<ItemAmount> items, MergeWaive[] waives)
    {
        var result = new List<ItemAmount>();
        foreach (var cost in items)
        {
            if (cost == null || cost.Item == null) continue;
            int amount = cost.Amount;
            foreach (var waive in waives)
                if (waive.ItemId == cost.Item.ItemId)
                    amount -= waive.Amount;
            if (amount > 0)
                result.Add(new ItemAmount(cost.Item, amount));
        }
        return result;
    }

    /// <summary>준비해 둔 건설이면 "목재 6 · 돌 6" (아니면 null). 게시판 · 작업장 안내 문구용</summary>
    public static string WaivedText(MergeOrderDefinition order)
    {
        if (order?.Waives == null || order.Waives.Length == 0) return null;
        var parts = new List<string>();
        foreach (var waive in order.Waives)
            parts.Add($"{SourceName(waive.ItemId)} {waive.Amount}");
        return string.Join(" · ", parts);
    }

    private static string SourceName(string itemId)
    {
        var manager = InventoryManager.Instance;
        if (manager != null && manager.Config != null && manager.Config.ItemDatabase != null
            && manager.Config.ItemDatabase.TryGet(itemId, out var item) && item != null)
            return item.DisplayName;
        return itemId == MergeKingdomOrders.WoodItemId ? "목재" : itemId == MergeKingdomOrders.StoneItemId ? "돌" : itemId;
    }
}
