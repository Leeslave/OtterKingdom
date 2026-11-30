using System.Collections.Generic;

/// <summary>
/// 본 게임(P1) 작업장이 보는 바깥 상태: 게시판 부탁 · 진행 중 건설 · 정착 플래그. SettlementManager 위의 얇은 창 (테스트는 가짜로)
/// </summary>
public interface IMergeKingdomWorld
{
    /// <summary>게시판에 지금 걸린 부탁 (앞 발전이 끝났고, 아직 안 끝났고, 짓는 중도 아님)</summary>
    bool IsRequestOpen(string requestId);
    /// <summary>부탁이 끝났거나 짓는 중</summary>
    bool IsRequestDone(string requestId);
    bool HasFlag(string flag);
}

/// <summary>
/// 본 게임 작업장 주문 (기획서 10 P1 · 초반 세로 슬라이스: 의자 → 새 이웃의 집 → 마을회관).
/// 발전 주문은 게시판 부탁의 건설비 일부를 가공품으로 미리 준비한다 — 납품하면 정착 플래그(ReadyFlag)가 켜지고,
/// 게시판에서 지을 때 그만큼 원재료를 덜 낸다 (ConstructionCosts). 원재료로 그냥 지어도 된다 (머지를 강제하지 않음).
/// 주민 부탁은 진짜 골드를 준다. 재료 꾸러미 · 테스트 재고는 없다 (재료는 가방에서).
/// </summary>
public sealed class MergeKingdomOrders : IMergeOrderBook
{
    public const string WoodItemId = "material_wood";
    public const string StoneItemId = "ore_stone";
    /// <summary>공구 계열 1단계 = 광산의 조개 구리 (가장 흔한 광석)</summary>
    public const string MetalItemId = "ore_shell_copper";

    public const string ChairRequestId = "req_chair";
    public const string NeighborHouseRequestId = "req_neighbor_house";
    public const string TownHallRequestId = "req_upgrade_board";

    private const string ReadyPrefix = "merge_ready_";

    private static readonly List<MergeOrderDefinition> AllOrders = BuildOrders();

    private readonly IMergeKingdomWorld _world;

    public MergeKingdomOrders(IMergeKingdomWorld world) => _world = world;

    public IReadOnlyList<MergeOrderDefinition> All => AllOrders;

    public static IReadOnlyList<MergeOrderDefinition> Definitions => AllOrders;

    /// <summary>작업장에서 이 건설의 재료를 준비해 뒀다는 정착 플래그</summary>
    public static string ReadyFlag(string constructionId) => ReadyPrefix + constructionId;

    /// <summary>건설 id로 연결된 발전 주문 (없으면 null)</summary>
    public static MergeOrderDefinition ForConstruction(string constructionId)
    {
        if (string.IsNullOrEmpty(constructionId)) return null;
        foreach (var order in AllOrders)
            if (order.ConstructionId == constructionId)
                return order;
        return null;
    }

    public static string SourceItemId(MergeChain chain) =>
        chain == MergeChain.Wood ? WoodItemId : chain == MergeChain.Stone ? StoneItemId : MetalItemId;

    public bool IsDoneOutside(MergeOrderDefinition order)
    {
        if (!order.IsKingdomLinked || _world == null) return false;
        return _world.HasFlag(ReadyFlag(order.ConstructionId)) || _world.IsRequestDone(order.RequestId);
    }

    public bool IsOpenOutside(MergeOrderDefinition order)
    {
        if (!order.IsKingdomLinked) return true;
        return _world != null && _world.IsRequestOpen(order.RequestId);
    }

    private static List<MergeOrderDefinition> BuildOrders()
    {
        var list = new List<MergeOrderDefinition>();
        void Add(MergeOrderDefinition order)
        {
            order.Index = list.Count;
            list.Add(order);
        }

        Add(Main("k_chair", "쉬어 갈 의자", "Otter_First", ChairRequestId, "con_chair",
            "조립 목재 하나면 의자 재료가 돼요. 게시판에서 지을 때 목재를 덜 써요.",
            "chair", "의자 재료를 준비했어요! 게시판에서 지으면 목재를 안 써요",
            new[] { new MergeWaive(WoodItemId, 6) },
            MergeOrders.Req("W3", 1)));
        Add(Resident("k_tidy_plaza", "광장 정리", "Otter_Sleepy",
            "광장 바닥에 울퉁불퉁한 곳이 있어서 자꾸 걸려 넘어져요.", 40, MergeOrders.Req("S2", 1)));
        Add(Resident("k_fence", "고장 난 울타리", "Otter_Builder",
            "공사장 울타리가 바람에 쓰러졌어요. 판재 두 장이 필요해요.", 60, MergeOrders.Req("W2", 2)));
        Add(Main("k_new_house", "새 이웃의 집", "Otter_Painter", NeighborHouseRequestId, "con_house_2",
            "조립 목재와 석재 블록을 미리 만들어 두면 집 지을 재료가 줄어요.",
            "house", "집 재료를 준비했어요! 게시판에서 지으면 목재 6 · 돌 6을 덜 써요",
            new[] { new MergeWaive(WoodItemId, 6), new MergeWaive(StoneItemId, 6) },
            MergeOrders.Req("W3", 1), MergeOrders.Req("S3", 1)));
        Add(Resident("k_trail", "산책길 정비", "Otter_Painter",
            "그림 그리러 가는 길이 진흙탕이에요. 다듬은 돌을 깔고 싶어요.", 65, MergeOrders.Req("S2", 2)));
        Add(Resident("k_fix_tools", "손질할 도구", "Otter_Miner",
            "곡괭이 날이 빠졌어요. 금속 부품 하나만 있으면 고칠 수 있어요.", 50, MergeOrders.Req("T2", 1)));
        Add(Main("k_town_hall", "마을회관", "Otter_First", TownHallRequestId, "con_board_upgrade",
            "게시판을 마을회관으로 넓혀요. 기본 가구와 석재 블록이면 목재 · 돌을 안 써요.",
            "shelter", "마을회관 재료를 준비했어요! 게시판에서 지으면 목재 · 돌을 안 써요",
            new[] { new MergeWaive(WoodItemId, 12), new MergeWaive(StoneItemId, 6) },
            MergeOrders.Req("W4", 1), MergeOrders.Req("S3", 1)));
        Add(Resident("k_miner_tools", "광부의 공구", "Otter_Miner",
            "더 깊이 파려면 제대로 된 공구가 있어야 해요.", 100, MergeOrders.Req("T3", 1)));
        Add(Resident("k_new_furniture", "새로운 가구", "Otter_Painter",
            "새 집이 텅 비었어요. 가구 하나만 있으면 아늑할 것 같아요.", 120, MergeOrders.Req("W4", 1)));
        return list;
    }

    private static MergeOrderDefinition Main(string id, string title, string resident, string requestId, string constructionId,
        string line, string resultId, string resultText, MergeWaive[] waives, params MergeRequirement[] requirements) =>
        new MergeOrderDefinition
        {
            OrderId = id, Kind = MergeOrderKind.Development, Title = title, ResidentId = resident, Line = line,
            RequestId = requestId, ConstructionId = constructionId, Waives = waives,
            ResultId = resultId, ResultText = resultText, Options = new[] { requirements },
        };

    private static MergeOrderDefinition Resident(string id, string title, string resident, string line, int gold,
        params MergeRequirement[] requirements) =>
        new MergeOrderDefinition
        {
            OrderId = id, Kind = MergeOrderKind.Resident, Title = title, ResidentId = resident, Line = line,
            RewardGold = gold, Options = new[] { requirements },
        };
}
