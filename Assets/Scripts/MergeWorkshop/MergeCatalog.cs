using System.Collections.Generic;

/// <summary>작업장 머지 계열 (기획서 4.3 · 신규 가안)</summary>
public enum MergeChain { Wood = 0, Stone = 1, Tool = 2 }

/// <summary>머지 물품 한 종류: 계열 + 단계. 1단계는 공급 재료(목재 · 돌 · 금속 조각) 그대로</summary>
public sealed class MergeItemDefinition
{
    public readonly string ItemId;
    public readonly MergeChain Chain;
    public readonly int Tier;
    public readonly string Name;

    public MergeItemDefinition(MergeChain chain, int tier, string name)
    {
        Chain = chain;
        Tier = tier;
        Name = name;
        ItemId = MergeCatalog.Id(chain, tier);
    }

    public bool IsMaxTier => Tier >= MergeCatalog.MaxTier;
    public string NextItemId => IsMaxTier ? null : MergeCatalog.Id(Chain, Tier + 1);
    public MergeItemDefinition Next => IsMaxTier ? null : MergeCatalog.Get(NextItemId);

    /// <summary>1단계 몇 개 값어치인지 (Wn = W1 × 2^(n-1)). 합성은 이 값을 보존한다</summary>
    public int BaseEquivalent => 1 << (Tier - 1);
}

/// <summary>
/// 머지 물품 목록 (순수 데이터, 그림 · 씬 모름). itemId는 "W1"~"W6", "S1"~"S6", "T1"~"T6".
/// P0 프로토타입 전용 가안 — 본 게임 ItemDefinition과 아직 연결하지 않는다.
/// </summary>
public static class MergeCatalog
{
    public const int MaxTier = 6;
    public const int ChainCount = 3;

    private static readonly string[] Letters = { "W", "S", "T" };
    private static readonly string[] ChainNames = { "목재 계열", "석재 계열", "공구 계열" };
    private static readonly string[] SourceNames = { "목재", "돌", "금속 조각" };

    private static readonly string[][] Names =
    {
        new[] { "목재", "판재", "조립 목재", "기본 가구", "가구 세트", "목조 건축 키트" },
        new[] { "돌", "다듬은 돌", "석재 블록", "석재 자재 세트", "건축 석재 꾸러미", "석조 건축 키트" },
        new[] { "금속 조각", "금속 부품", "소형 공구", "작업 공구", "공구 상자", "전문 장비 세트" },
    };

    private static readonly List<MergeItemDefinition> AllItems = new List<MergeItemDefinition>();
    private static readonly Dictionary<string, MergeItemDefinition> ById = new Dictionary<string, MergeItemDefinition>();

    static MergeCatalog()
    {
        for (int c = 0; c < ChainCount; c++)
        for (int t = 1; t <= MaxTier; t++)
        {
            var item = new MergeItemDefinition((MergeChain)c, t, Names[c][t - 1]);
            AllItems.Add(item);
            ById[item.ItemId] = item;
        }
    }

    public static IReadOnlyList<MergeItemDefinition> All => AllItems;

    public static string Id(MergeChain chain, int tier) => Letters[(int)chain] + tier;

    public static MergeItemDefinition Get(string itemId) =>
        itemId != null && ById.TryGetValue(itemId, out var item) ? item : null;

    public static MergeItemDefinition Get(MergeChain chain, int tier) => Get(Id(chain, tier));

    public static string ChainName(MergeChain chain) => ChainNames[(int)chain];

    /// <summary>공급 트레이에 쌓이는 원재료 이름 (1단계 물품 이름과 같음)</summary>
    public static string SourceName(MergeChain chain) => SourceNames[(int)chain];
}
