using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 작업장 머지 P0 프로토타입 씬 (Assets/Scenes/Prototype/MergeWorkshopPrototype.unity, 기획서 10장 P0).
/// 본 게임과 떨어진 씬: GameManager · 본 세이브 · 본 재화를 쓰지 않고 PlayerPrefs 한 칸(MergeWorkshopSave)에 저장한다.
/// 규칙은 MergeWorkshop, 이 파일은 조작 · 흐름, 화면 부품은 MergeWorkshopPrototype.Hud.cs.
/// </summary>
public partial class MergeWorkshopPrototype : MonoBehaviour
{
    [Header("그림")]
    [Tooltip("MergeCatalog.All 순서 (W1~W6, S1~S6, T1~T6)")]
    [SerializeField] private Sprite[] _itemIcons = new Sprite[18];
    [SerializeField] private Sprite _goldIcon;
    [SerializeField] private Sprite _chairPicture;
    [SerializeField] private Sprite _housePicture;
    [SerializeField] private Sprite _stockpilePicture;
    [SerializeField] private Sprite _shelterPicture;
    [SerializeField] private Sprite _finishPicture;

    [Header("해달 (부탁한 주민의 얼굴 · 이름)")]
    [SerializeField] private SettlementOtterDefinition[] _residents;

    private MergeWorkshop _workshop;
    private int _selected = -1;
    private readonly HashSet<string> _mergeWarnAccepted = new HashSet<string>();
    private string _wanted;
    private float _wantedUntil;
    private int _dragFrom = -1;
    private float _saveTimer;
    private readonly Queue<MergeOrderDefinition> _pendingResults = new Queue<MergeOrderDefinition>();

    private void Awake()
    {
        Application.targetFrameRate = 60;
        Hook(new MergeWorkshop(MergeWorkshopSave.Load()));
        _workshop.State.stats.sessions++;
        _workshop.Record("open");
        BuildHud();
        Refresh();
        Log("open");
    }

    private void Hook(MergeWorkshop workshop)
    {
        _workshop = workshop;
        _workshop.Changed += OnChanged;
        _workshop.Merged += OnMerged;
        _workshop.Discovered += OnDiscovered;
        _workshop.OrderCompleted += OnOrderCompleted;
    }

    private void Update()
    {
        _workshop.AddPlayTime(Time.unscaledDeltaTime);
        if (_wanted != null && Time.unscaledTime > _wantedUntil)
        {
            _wanted = null;
            RefreshCells();
        }
        _saveTimer -= Time.unscaledDeltaTime;
        if (_saveTimer <= 0f)
        {
            _saveTimer = 5f;
            Save();   // 놀이 시간 지표도 같이
        }
        UpdateHud();
    }

    private void OnChanged()
    {
        Save();
        Refresh();
    }

    private void Save()
    {
        if (_workshop == null) return;
        MergeWorkshopSave.Save(_workshop.State);
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) Save();
    }

    private void OnApplicationQuit() => Save();

    private void OnDestroy()
    {
        if (_workshop != null) Save();
    }

    // ---------------------------------------------------------------- 보드 조작

    private void OnCellClicked(MergeBoardCell cell)
    {
        int index = cell.Index;
        var item = _workshop.At(index);
        if (_selected < 0)
        {
            if (!item.IsEmpty) Select(index);
            return;
        }
        if (_selected == index)
        {
            Select(-1);
            return;
        }
        // 고른 것과 같은 물품이면 합성, 빈 칸이면 이동, 다른 물품이면 그것을 고름 (자리 바꾸기는 끌어서)
        if (item.IsEmpty || item.itemId == _workshop.At(_selected).itemId)
            DoMove(_selected, index);
        else
            Select(index);
    }

    private void Select(int index)
    {
        _selected = index;
        Refresh();
    }

    private void DoMove(int from, int to)
    {
        // 주문에 채워 둔 물품을 합쳐 버리기 직전이면 한 번 묻는다 (같은 주문 · 물품은 이번 실행에서 다시 안 물음)
        var hurt = _workshop.OrderHurtByMerge(from, to);
        if (hurt != null)
        {
            var item = _workshop.ItemAt(from);
            string key = hurt.OrderId + "/" + item.ItemId;
            if (!_mergeWarnAccepted.Contains(key))
            {
                Confirm("주문에 쓸 물품이에요", $"{item.Name}{ObjectParticle(item.Name)} 합치면 '{hurt.Title}'에 모자라요.", "합치기", () =>
                {
                    _mergeWarnAccepted.Add(key);
                    ApplyMove(from, to);
                });
                return;
            }
        }
        ApplyMove(from, to);
    }

    private void ApplyMove(int from, int to)
    {
        var result = _workshop.Move(from, to);
        switch (result)
        {
            case MergeResult.Moved:
            case MergeResult.Swapped:
            case MergeResult.Merged:
                _selected = to;
                break;
            case MergeResult.MaxTier:
                Toast("가장 높은 단계라 더 합칠 수 없어요");
                break;
            case MergeResult.Locked:
                Toast("잠긴 물품은 합칠 수 없어요 (잠금을 풀어 주세요)");
                break;
        }
        Refresh();
    }

    private void OnCellDragStarted(MergeBoardCell cell, PointerEventData data)
    {
        if (_workshop.At(cell.Index).IsEmpty) return;
        _dragFrom = cell.Index;
        _selected = cell.Index;
        ShowGhost(IconFor(_workshop.At(cell.Index).itemId), data.position);
        Refresh();
    }

    private void OnCellDragging(MergeBoardCell cell, PointerEventData data)
    {
        if (_dragFrom < 0) return;
        MoveGhost(data.position);
    }

    private void OnCellDragEnded(MergeBoardCell cell, PointerEventData data)
    {
        if (_dragFrom < 0) return;
        int from = _dragFrom;
        _dragFrom = -1;
        HideGhost();
        if (IsOverStorageButton(data.position))
        {
            StoreSelected(from);
            return;
        }
        int to = SlotAt(data.position);
        if (to >= 0 && to != from)
            DoMove(from, to);
        else
            Refresh();
    }

    private void Supply(MergeChain chain)
    {
        var result = _workshop.Supply(chain);
        if (result == MergeResult.NoStock)
            Toast(_workshop.CanClaimTestBundle
                ? $"{MergeCatalog.SourceName(chain)}이(가) 없어요 — 위의 [테스트 꾸러미]를 받아 보세요"
                : $"{MergeCatalog.SourceName(chain)}이(가) 없어요 — 주문을 끝내면 촌장이 꾸러미를 줘요");
        else if (result == MergeResult.BoardFull)
            Toast("빈 칸이 없어요 — 합치거나 보관함에 넣어 보세요");
        else
            PunchSupply(chain);
    }

    private void StoreSelected(int slot)
    {
        var result = _workshop.Store(slot);
        if (result == MergeResult.StorageFull)
            Toast($"보관함이 가득 찼어요 ({_workshop.State.storageCapacity}칸)");
        else if (result == MergeResult.Stored)
            _selected = -1;
        Refresh();
    }

    private void ToggleLockSelected()
    {
        if (_selected < 0) return;
        _workshop.ToggleLock(_selected);
    }

    private void ReturnSelected()
    {
        if (_selected < 0) return;
        if (_workshop.ReturnToStock(_selected) == MergeResult.Returned)
        {
            _selected = -1;
            Refresh();
        }
    }

    /// <summary>받침 있는 글자로 끝나면 "을", 아니면 "를"</summary>
    private static string ObjectParticle(string word)
    {
        if (string.IsNullOrEmpty(word)) return "를";
        char last = word[word.Length - 1];
        if (last < '가' || last > '힣') return "를";
        return (last - '가') % 28 != 0 ? "을" : "를";
    }

    private void DiscardSelected()
    {
        if (_selected < 0) return;
        var item = _workshop.ItemAt(_selected);
        if (_workshop.IsProtected(item.ItemId))
        {
            Toast("지금 주문에 쓰는 물품은 치울 수 없어요");
            return;
        }
        int slot = _selected;
        Confirm($"{item.Name}{ObjectParticle(item.Name)} 치울까요?", "보상 없이 사라지고 되돌릴 수 없어요.", "치우기", () =>
        {
            var result = _workshop.Discard(slot);
            if (result == MergeResult.Discarded)
            {
                _selected = -1;
                Log("discard " + item.ItemId);
                Refresh();
            }
            else if (result == MergeResult.Locked)
            {
                Toast("잠긴 물품은 치울 수 없어요");
            }
        });
    }

    // ---------------------------------------------------------------- 주문

    private void Deliver(MergeOrderProgress progress)
    {
        if (!progress.DeliverableRaw)
        {
            foreach (var line in progress.Lines)
                if (line.Owned < line.Requirement.Count)
                {
                    Want(line.Requirement.ItemId);
                    Toast($"{line.Requirement.Item.Name}이(가) {line.Requirement.Count - line.Owned}개 더 필요해요");
                    return;
                }
            Toast("필요한 물품이 모자라요");
            return;
        }
        var result = _workshop.Deliver(progress.Order.OrderId);
        if (result != MergeResult.Delivered)
            Toast("지금은 납품할 수 없어요");
    }

    private void Defer(MergeOrderDefinition order)
    {
        if (_workshop.Defer(order.OrderId) == MergeResult.Deferred)
            Toast($"'{order.Title}'은(는) 나중에 할게요");
    }

    /// <summary>주문에서 물품을 누르면: 보드에 있으면 그 칸을, 없으면 만들 재료(공급 버튼)를 가리킴</summary>
    private void Want(string itemId)
    {
        var item = MergeCatalog.Get(itemId);
        _wanted = itemId;
        _wantedUntil = Time.unscaledTime + 2.5f;
        bool onBoard = false;
        for (int i = 0; i < _workshop.SlotCount; i++)
            if (_workshop.At(i).itemId == itemId) onBoard = true;
        if (!onBoard)
        {
            PunchSupply(item.Chain);
            Toast(item.Tier == 1
                ? $"아래 [{MergeCatalog.SourceName(item.Chain)}]를 눌러 꺼내요"
                : $"{MergeCatalog.SourceName(item.Chain)} {item.BaseEquivalent}개를 합치면 {item.Name}이 돼요 ({item.Tier}단계)");
        }
        RefreshCells();
    }

    private void OnMerged(int slot, MergeItemDefinition item)
    {
        if (slot >= 0 && slot < _cells.Count)
            StartCoroutine(Punch(_cells[slot].Rect, 1.22f));
        Log($"merge {item.ItemId}");
    }

    private void OnDiscovered(MergeItemDefinition item)
    {
        if (item.Tier > 1)
            Toast($"새 물품: {item.Name} ({item.Tier}단계)");
    }

    private void OnOrderCompleted(MergeOrderDefinition order)
    {
        Log("deliver " + order.OrderId);
        string grant = GrantText(order.StockGrant);
        if (!string.IsNullOrEmpty(order.ResultText))
        {
            _pendingResults.Enqueue(order);
            if (_resultPopup == null) ShowNextResult();
        }
        else
        {
            var resident = Resident(order.ResidentId);
            string name = resident != null ? resident.DisplayName : "주민";
            Toast($"{name}: 고마워요! +{order.RewardGold} 골드" + (grant != null ? " · " + grant : ""));
        }
    }

    private static string GrantText(int[] grant)
    {
        if (grant == null) return null;
        var parts = new List<string>();
        for (int c = 0; c < MergeCatalog.ChainCount; c++)
            if (grant[c] > 0) parts.Add($"{MergeCatalog.SourceName((MergeChain)c)} +{grant[c]}");
        return parts.Count == 0 ? null : "촌장 꾸러미: " + string.Join(" · ", parts);
    }

    private void ClaimBundle()
    {
        if (_workshop.ClaimTestBundle() == MergeResult.BundleClaimed)
        {
            Toast("테스트 꾸러미: " + GrantText(MergeOrders.TestBundle).Replace("촌장 꾸러미: ", ""));
            Log("test_bundle");
        }
    }

    // ---------------------------------------------------------------- 개발용

    private void ResetAll()
    {
        Confirm("처음부터 할까요?", "작업장 테스트 저장만 지워요 (본 게임 저장은 그대로).", "처음부터", () =>
        {
            MergeWorkshopSave.Delete();
            _selected = -1;
            _wanted = null;
            _pendingResults.Clear();
            CloseWindow();
            Hook(new MergeWorkshop(MergeWorkshopState.CreateNew()));
            _workshop.State.stats.sessions = 1;
            _workshop.Record("reset");
            Save();
            Refresh();
            Toast("처음부터 다시 시작해요");
            Log("reset");
        });
    }

    private void Log(string what)
    {
        var s = _workshop.State.stats;
        Debug.Log($"[MergeWorkshop] {what} t={s.playSeconds:0}s supplies={s.supplies} merges={s.merges} deliveries={s.deliveries}");
    }

    // ---------------------------------------------------------------- 찾기

    private Sprite IconFor(string itemId)
    {
        if (string.IsNullOrEmpty(itemId) || _itemIcons == null) return null;
        var item = MergeCatalog.Get(itemId);
        if (item == null) return null;
        int index = (int)item.Chain * MergeCatalog.MaxTier + item.Tier - 1;
        return index < _itemIcons.Length ? _itemIcons[index] : null;
    }

    private SettlementOtterDefinition Resident(string residentId)
    {
        if (_residents == null) return null;
        foreach (var otter in _residents)
            if (otter != null && otter.name == residentId)
                return otter;
        return null;
    }

    private Sprite ResultPicture(string resultId)
    {
        switch (resultId)
        {
            case "chair": return _chairPicture;
            case "house": return _housePicture;
            case "stockpile": return _stockpilePicture;
            case "shelter": return _shelterPicture;
            default: return _finishPicture;
        }
    }

    private static IEnumerator Punch(RectTransform rect, float scale)
    {
        const float duration = 0.2f;
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            if (rect == null) yield break;
            float k = Mathf.Sin(t / duration * Mathf.PI);
            rect.localScale = Vector3.one * (1f + (scale - 1f) * k);
            yield return null;
        }
        if (rect != null) rect.localScale = Vector3.one;
    }
}
