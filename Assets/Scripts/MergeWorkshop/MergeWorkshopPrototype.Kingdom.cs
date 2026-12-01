using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 본 게임에서 들어온 작업장 (기획서 10 P1). 광장의 작업장 입구(MergeWorkshopEntrance)로 씬 MergeWorkshop에 오면 이 모드:
/// 재료는 가방, 주민 부탁 보상은 진짜 골드, 발전 주문은 게시판 건설비를 미리 준비 (정착 플래그 → ConstructionCosts),
/// 작업장 상태는 본 세이브(SaveData.mergeWorkshop)에 가방 · 골드 · 정착과 함께 한 번에 저장 (광산 미로와 같은 방식).
/// 씬만 따로 열면(전역 UI 없음) 지금까지처럼 P0 테스트 씬.
/// 겹쳐 열기(복사본 광장 실험): 광장 위에 이 씬을 더해 열고, 작업장 상태는 GameManager가 들고 있는 저장 객체와 같은 것을 씀
/// (GameManager.MergeWorkshopState — GameManager가 저장할 때 작업장도 같이 저장됨). 닫으면 이 씬만 내린다.
/// </summary>
public partial class MergeWorkshopPrototype
{
    public const string KingdomSceneName = "MergeWorkshop";
    /// <summary>Resources의 작업장 장소 (입구가 이 장소로 이동)</summary>
    public const string ZoneResourcePath = "MergeWorkshopZone";
    private const float KingdomSaveInterval = 10f;
    private const string HudGroupName = "HudSafeArea";
    /// <summary>겹쳐 열 때 광장 UI(입구 버튼 등)보다 위에 그림</summary>
    private const int OverlaySortingOrder = 700;

    private bool _kingdom;
    private bool _overlay;
    private bool _kingdomDirty;
    private float _kingdomSaveTimer;
    private bool _leaving;
    private readonly List<GameObject> _hiddenBars = new List<GameObject>();

    /// <summary>본 게임에서 들어옴: 전역 UI · 정착 · 가방 · 재화가 살아 있음</summary>
    private static bool InGame =>
        GlobalUIRoot.Instance != null && SettlementManager.Instance != null && SettlementManager.Instance.IsLoaded
        && InventoryManager.Instance != null && CurrencyManager.Instance != null;

    private MergeWorkshop CreateWorkshop()
    {
        bool overlayRequested = MergeWorkshopEntrance.TakeOverlayRequest();
        if (!InGame)
            return new MergeWorkshop(MergeWorkshopSave.Load());
        _kingdom = true;
        _overlay = overlayRequested;
        return new MergeWorkshop(_overlay ? OverlayState() : LoadKingdomState(), new MergeKingdomBagSource(),
            new MergeKingdomOrders(new SettlementMergeWorld(SettlementManager.Instance)));
    }

    private static MergeWorkshopState LoadKingdomState()
    {
        var service = new SaveService();
        service.Load(out var main);
        // JsonUtility는 빠진 칸을 빈 객체로 채움 → 칸이 없으면 처음 들어옴
        var state = main?.mergeWorkshop;
        return state != null && state.slots != null && state.slots.Count > 0 ? state : MergeWorkshopState.CreateKingdom();
    }

    /// <summary>겹쳐 열기: GameManager의 저장 객체 안 작업장 칸을 그대로 씀 (없으면 만들어 넣음)</summary>
    private static MergeWorkshopState OverlayState()
    {
        var game = GameManager.Instance;
        if (game == null) return LoadKingdomState();
        var state = game.MergeWorkshopState;
        // JsonUtility는 빠진 칸을 빈 객체로 채움 → 칸이 없으면 처음 들어옴
        if (state == null || state.slots == null || state.slots.Count == 0)
            game.MergeWorkshopState = state = MergeWorkshopState.CreateKingdom();
        return state;
    }

    private void EnterKingdom()
    {
        if (!_kingdom) return;
        if (_overlay)
        {
            // 광장 카메라가 그대로 Main Camera여야 함 → 이 씬 카메라는 끔. 화면은 HUD 배경이 덮음
            foreach (var root in gameObject.scene.GetRootGameObjects())
                if (root.GetComponent<Camera>() != null) root.SetActive(false);
            _canvas.sortingOrder = OverlaySortingOrder;
            if (_toast != null) _toast.GetComponent<Canvas>().sortingOrder = OverlaySortingOrder + 50;
        }
        HideGameBars(true);
        SceneNavigator.BeforeLeave += HandleBeforeLeave;
        // 이 씬엔 GameManager가 없으므로 정착 · 레벨이 저장을 부탁하면 작업장이 대신 (광산 미로와 같음)
        SettlementManager.SaveRequested += MarkKingdomDirty;
        ProfileManager.SaveRequested += MarkKingdomDirty;
        Log("enter kingdom");
    }

    private void ExitKingdom()
    {
        if (!_kingdom) return;
        SceneNavigator.BeforeLeave -= HandleBeforeLeave;
        SettlementManager.SaveRequested -= MarkKingdomDirty;
        ProfileManager.SaveRequested -= MarkKingdomDirty;
        HideGameBars(false);
        if (_overlay) MergeWorkshopEntrance.OverlayClosed();
    }

    private void HandleBeforeLeave() => FlushKingdom(true);

    private void MarkKingdomDirty() => _kingdomDirty = true;

    private void TickKingdomSave()
    {
        _kingdomSaveTimer -= Time.unscaledDeltaTime;
        if (_kingdomSaveTimer > 0f) return;
        _kingdomSaveTimer = KingdomSaveInterval;
        FlushKingdom(false);
    }

    /// <summary>작업장 · 가방 · 골드 · 정착을 본 세이브에 한 번에 (바뀐 게 없으면 force일 때만)</summary>
    private bool FlushKingdom(bool force)
    {
        if (!_kingdom || _workshop == null || (!force && !_kingdomDirty)) return false;
        if (_overlay)
        {
            // 광장의 GameManager가 같은 작업장 객체를 들고 있으므로 GameManager 저장 한 번이면 됨
            var game = GameManager.Instance;
            if (game == null) return false;
            game.SaveForMergeWorkshop();
            _kingdomDirty = false;
            return true;
        }
        var service = new SaveService();
        service.Load(out var main);
        if (main == null || service.WritesBlocked) return false;
        main.mergeWorkshop = _workshop.State;
        var settlement = SettlementManager.Instance;
        if (settlement != null && settlement.IsLoaded)
            settlement.WriteToSave(main.settlement ??= new SettlementSaveData());
        var bag = InventoryManager.Instance;
        if (bag != null)
        {
            bag.WriteToSave(main.inventory);
            main.inventoryCapacity = bag.Inventory.Capacity;
        }
        if (CurrencyManager.Instance != null)
            GameManager.WriteCurrencies(main);
        if (CollectionManager.Instance != null) CollectionManager.Instance.WriteToSave(main.collection);
        if (QuestManager.Instance != null) QuestManager.Instance.WriteToSave(main.quests);
        if (ProfileManager.Instance != null) ProfileManager.Instance.WriteToSave(main.profile ??= new ProfileSaveData());
        // 작업장에서는 시설 생산을 셈하지 않으므로 오프라인 생산 시계는 그대로 둠
        if (!service.Save(main, stampTime: false)) return false;
        _kingdomDirty = false;
        return true;
    }

    /// <summary>발전 주문: 정착 플래그로 건설비 준비 / 주민 부탁: 진짜 골드. 곧바로 저장 (보상 · 재료를 한 번에)</summary>
    private void KingdomOrderCompleted(MergeOrderDefinition order)
    {
        var settlement = SettlementManager.Instance;
        if (order.IsKingdomLinked)
        {
            if (settlement != null && settlement.IsLoaded)
                settlement.Settlement.SetFlag(MergeKingdomOrders.ReadyFlag(order.ConstructionId));
        }
        else if (order.RewardGold > 0 && CurrencyManager.Instance != null && settlement != null)
        {
            CurrencyManager.Instance.ProcessTransaction(
                new CurrencyTransaction(settlement.Config.GoldCurrency, order.RewardGold, TransactionSource.RequestReward));
        }
        FlushKingdom(true);
    }

    private long KingdomGold
    {
        get
        {
            var settlement = SettlementManager.Instance;
            return settlement != null ? settlement.GoldBalance : 0;
        }
    }

    /// <summary>광장으로 돌아감 (저장한 뒤)</summary>
    private void LeaveToPlaza()
    {
        if (!_kingdom || _leaving) return;
        if (_overlay)
        {
            // 겹쳐 연 작업장만 내림 → 아래 광장이 그대로 보임
            FlushKingdom(true);
            _leaving = true;
            SceneManager.UnloadSceneAsync(gameObject.scene);
            return;
        }
        var root = GlobalUIRoot.Instance;
        var navigator = FindAnyObjectByType<SceneNavigator>();
        var plaza = root != null ? ZoneLookup.FindByScene(root.Zones, ZoneTutorials.Plaza) : null;
        if (navigator == null || plaza == null)
        {
            Toast("광장으로 갈 수 없어요");
            return;
        }
        FlushKingdom(true);
        _leaving = navigator.TryGo(plaza);
    }

    // 작업장 화면이 위 · 아래를 다 쓰므로 전역 상단바 · 네비게이션 바를 잠시 숨김 (광산 미로와 같음)
    private void HideGameBars(bool hide)
    {
        if (!hide)
        {
            foreach (var bar in _hiddenBars)
                if (bar != null) bar.SetActive(true);
            _hiddenBars.Clear();
            return;
        }
        var root = GlobalUIRoot.Instance;
        if (root == null) return;
        foreach (var nav in root.GetComponentsInChildren<NavBarView>(true))
        {
            var hud = nav.transform;
            while (hud != null && hud.name != HudGroupName)
                hud = hud.parent;
            HideBar(hud != null ? hud.gameObject : nav.gameObject);
        }
        foreach (var top in root.GetComponentsInChildren<TopBarView>(true))
            HideBar(top.gameObject);
    }

    private void HideBar(GameObject bar)
    {
        if (!bar.activeSelf || _hiddenBars.Contains(bar)) return;
        bar.SetActive(false);
        _hiddenBars.Add(bar);
    }

    private string NoStockText(MergeChain chain)
    {
        string name = MergeCatalog.SourceName(chain);
        if (_kingdom)
            return chain == MergeChain.Tool
                ? "가방에 조개 구리가 없어요 — 광산에서 캐 와요"
                : $"가방에 {name}{SubjectParticle(name)} 없어요 — 광장에서 줍거나 시설에서 받아 와요";
        return _workshop.CanClaimTestBundle
            ? $"{name}{SubjectParticle(name)} 없어요 — 위의 [테스트 꾸러미]를 받아 보세요"
            : $"{name}{SubjectParticle(name)} 없어요 — 주문을 끝내면 촌장이 꾸러미를 줘요";
    }

    /// <summary>공급 칸 이름: 본 게임은 가방 아이템 이름 (금속 = 조개 구리)</summary>
    private string SourceLabel(MergeChain chain) =>
        _kingdom && chain == MergeChain.Tool ? "조개 구리" : MergeCatalog.SourceName(chain);

    /// <summary>받침 있으면 "이", 없으면 "가"</summary>
    private static string SubjectParticle(string word)
    {
        if (string.IsNullOrEmpty(word)) return "가";
        char last = word[word.Length - 1];
        if (last < '가' || last > '힣') return "가";
        return (last - '가') % 28 != 0 ? "이" : "가";
    }
}
