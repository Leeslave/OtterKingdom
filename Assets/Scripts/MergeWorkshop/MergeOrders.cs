using System.Collections.Generic;

/// <summary>주문 종류 (기획서 5.1 · 5.2). 안내 · 발전 · 선택은 '다음 발전' 자리, 주민은 부탁 자리</summary>
public enum MergeOrderKind { Guide, Development, Resident, Choice }

public readonly struct MergeRequirement
{
    public readonly string ItemId;
    public readonly int Count;

    public MergeRequirement(string itemId, int count)
    {
        ItemId = itemId;
        Count = count;
    }

    public MergeItemDefinition Item => MergeCatalog.Get(ItemId);
}

/// <summary>건설비에서 빠지는 원재료 한 줄 (가방 아이템 id)</summary>
public readonly struct MergeWaive
{
    public readonly string ItemId;
    public readonly int Amount;

    public MergeWaive(string itemId, int amount)
    {
        ItemId = itemId;
        Amount = amount;
    }
}

public sealed class MergeOrderDefinition
{
    public string OrderId;
    public int Index;
    public MergeOrderKind Kind;
    public string Title;
    /// <summary>부탁한 해달 (정착 해달 에셋 이름, 예: Otter_Miner)</summary>
    public string ResidentId;
    public string Line;
    /// <summary>납품 방법들. 보통 1개, 선택 주문은 여러 개 중 하나</summary>
    public MergeRequirement[][] Options;
    public int RewardGold;
    /// <summary>완료하면 광장에 생기는 것 (chair · house · stockpile · shelter), 없으면 null</summary>
    public string ResultId;
    public string ResultText;
    /// <summary>완료 후 촌장 재료 꾸러미 (목재 · 돌 · 금속 조각). 테스트 재고를 안내 단계별로 나눠 줌</summary>
    public int[] StockGrant;

    /// <summary>본 게임(P1): 이 주문이 재료를 대신 준비하는 게시판 부탁 · 건설 (P0 주문은 비어 있음)</summary>
    public string RequestId;
    public string ConstructionId;
    /// <summary>본 게임(P1): 납품하면 그 건설비에서 빠지는 원재료 (가방 아이템 id, 수량)</summary>
    public MergeWaive[] Waives;

    public bool IsKingdomLinked => !string.IsNullOrEmpty(ConstructionId);

    public bool IsMain => Kind != MergeOrderKind.Resident;
}

/// <summary>
/// P0 프로토타입 주문 12개 (기획서 5.2). 보상은 테스트 골드 전용 — 본 게임 골드 · XP · 공동사업과 연결하지 않는다.
/// 재료 총량은 W64 / S32 / T16 (기획서 10 P0): 시작 W10, 의자 뒤 W14 S12, 집 뒤 W12 S10 T8, 비축 뒤 W28 S10 T8.
/// </summary>
public static class MergeOrders
{
    public static readonly int[] StartStock = { 10, 0, 0 };
    /// <summary>재료가 모자랄 때 한 번 받는 테스트 꾸러미</summary>
    public static readonly int[] TestBundle = { 16, 8, 8 };

    private static readonly List<MergeOrderDefinition> AllOrders = new List<MergeOrderDefinition>();
    private static readonly Dictionary<string, MergeOrderDefinition> ById = new Dictionary<string, MergeOrderDefinition>();

    static MergeOrders()
    {
        Add("first_work", MergeOrderKind.Guide, "첫 작업", "Otter_Builder",
            "목재 두 개를 겹치면 판재가 돼요. 하나만 만들어 줄래요?", 30, null, null, null,
            Req("W2", 1));
        Add("chair", MergeOrderKind.Development, "쉬어 갈 의자", "Otter_Receptionist",
            "광장에 앉을 곳이 없어요. 조립 목재 하나면 의자를 짤 수 있어요.", 80, "chair", "광장에 의자가 놓였어요", new[] { 14, 12, 0 },
            Req("W3", 1));
        Add("tidy_plaza", MergeOrderKind.Resident, "광장 정리", "Otter_Sleepy",
            "광장 바닥에 울퉁불퉁한 곳이 있어서 자꾸 걸려 넘어져요.", 40, null, null, null,
            Req("S2", 1));
        Add("fence", MergeOrderKind.Resident, "고장 난 울타리", "Otter_Farmer",
            "밭 울타리가 바람에 쓰러졌어요. 판재 두 장이 필요해요.", 60, null, null, null,
            Req("W2", 2));
        Add("new_house", MergeOrderKind.Development, "새 이웃의 집", "Otter_Receptionist",
            "섬에 오고 싶다는 해달이 있어요! 작은 집을 지어 줄까요?", 150, "house", "포근이가 새 집에 들어왔어요", new[] { 12, 10, 8 },
            Req("W3", 1), Req("S3", 1));
        Add("trail", MergeOrderKind.Resident, "산책길 정비", "Otter_Painter",
            "그림 그리러 가는 길이 진흙탕이에요. 다듬은 돌을 깔고 싶어요.", 65, null, null, null,
            Req("S2", 2));
        Add("fix_tools", MergeOrderKind.Resident, "손질할 도구", "Otter_Miner",
            "곡괭이 날이 빠졌어요. 금속 부품 하나만 있으면 고칠 수 있어요.", 50, null, null, null,
            Req("T2", 1));
        Add("first_stockpile", MergeOrderKind.Development, "첫 비축", "Otter_Receptionist",
            "공사 재료를 미리 모아 두면 다음 일이 쉬워요.", 80, "stockpile", "광장 한쪽에 재료 더미가 생겼어요", new[] { 28, 10, 8 },
            Req("W2", 1), Req("S2", 1));
        Add("miner_tools", MergeOrderKind.Resident, "광부의 공구", "Otter_Miner",
            "더 깊이 파려면 제대로 된 공구가 있어야 해요.", 100, null, null, null,
            Req("T3", 1));
        Add("new_furniture", MergeOrderKind.Resident, "새로운 가구", "Otter_Neighbor",
            "새 집이 텅 비었어요. 가구 하나만 있으면 아늑할 것 같아요.", 120, null, null, null,
            Req("W4", 1));
        Add("welcome_space", MergeOrderKind.Development, "환영 공간", "Otter_Receptionist",
            "섬에 오는 손님들이 쉬어 갈 쉼터를 만들어요.", 180, "shelter", "쉼터에 해달들이 모였어요", null,
            Req("W3", 1), Req("S3", 1), Req("T2", 1));
        AddChoice("workshop_finish", "작업장 마무리", "Otter_Builder",
            "작업장을 마무리할 차례예요. 가구 세트나 작업 공구, 둘 중 하나면 돼요.", 220,
            new[] { Req("W5", 1) }, new[] { Req("T4", 1) });
    }

    public static IReadOnlyList<MergeOrderDefinition> All => AllOrders;

    /// <summary>P0 테스트 씬의 주문 목록 (바깥 조건 없음)</summary>
    public static readonly IMergeOrderBook Book = new TestBook();

    private sealed class TestBook : IMergeOrderBook
    {
        public IReadOnlyList<MergeOrderDefinition> All => AllOrders;
        public bool IsDoneOutside(MergeOrderDefinition order) => false;
        public bool IsOpenOutside(MergeOrderDefinition order) => true;
    }

    public static MergeOrderDefinition Get(string orderId) =>
        orderId != null && ById.TryGetValue(orderId, out var order) ? order : null;

    public static MergeRequirement Req(string itemId, int count) => new MergeRequirement(itemId, count);

    private static void Add(string id, MergeOrderKind kind, string title, string resident, string line, int gold,
        string result, string resultText, int[] grant, params MergeRequirement[] requirements)
    {
        Register(new MergeOrderDefinition
        {
            OrderId = id, Kind = kind, Title = title, ResidentId = resident, Line = line, RewardGold = gold,
            ResultId = result, ResultText = resultText, StockGrant = grant, Options = new[] { requirements },
        });
    }

    private static void AddChoice(string id, string title, string resident, string line, int gold, params MergeRequirement[][] options)
    {
        Register(new MergeOrderDefinition
        {
            OrderId = id, Kind = MergeOrderKind.Choice, Title = title, ResidentId = resident, Line = line, RewardGold = gold,
            ResultText = "작업장이 완성됐어요! 테스트는 여기까지예요", Options = options,
        });
    }

    private static void Register(MergeOrderDefinition order)
    {
        order.Index = AllOrders.Count;
        AllOrders.Add(order);
        ById[order.OrderId] = order;
    }
}
