using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 작업장 화면 (세로, 기획서 3.2): 위 재화 · 주문 카드 3장 · 안내 줄 · 6×8 보드 · 고른 물품 줄 · 공급 트레이.
/// </summary>
public partial class MergeWorkshopPrototype
{
    private const float Cell = 128f;
    private const float BoardPad = 12f;

    private static readonly Color Background = new Color32(0xF4, 0xE6, 0xCC, 0xFF);
    private static readonly Color GoodColor = new Color32(0x4E, 0x9A, 0x4A, 0xFF);

    private Canvas _canvas;
    private RectTransform _canvasRect;
    private RectTransform _safe;
    private TextMeshProUGUI _goldText, _progressText, _hintText;
    private RectTransform _ordersRow;
    private Button _bundleButton;
    private RectTransform _board;
    private readonly List<MergeBoardCell> _cells = new List<MergeBoardCell>();
    private Image _infoIcon;
    private TextMeshProUGUI _infoName, _infoDetail;
    private Button _lineageButton, _storeButton, _lockButton, _returnButton, _discardButton;
    private readonly RectTransform[] _supplyButtons = new RectTransform[MergeCatalog.ChainCount];
    private readonly TextMeshProUGUI[] _supplyCounts = new TextMeshProUGUI[MergeCatalog.ChainCount];
    private RectTransform _storageButton;
    private TextMeshProUGUI _storageText;
    private RectTransform _ghost;
    private RectTransform _toast;
    private TextMeshProUGUI _toastText;
    private Coroutine _toastRoutine;
    private RuntimeUIWindow _window;
    private RectTransform _resultPopup;
    private RectTransform _confirmPopup;
    private string _ordersKey;
    private Vector2 _fittedFor;
    private float _boardScale = 1f;

    // ---------------------------------------------------------------- 만들기

    private void BuildHud()
    {
        PrepareAllGlyphs();
        _canvas = RuntimeUIKit.CreateCanvas("MergeWorkshopHud", 50, false);
        _canvas.GetComponent<CanvasScaler>().screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        _canvasRect = (RectTransform)_canvas.transform;

        var bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(_canvasRect, false);
        RuntimeUIKit.Stretch((RectTransform)bg.transform);
        bg.GetComponent<Image>().color = Background;

        _safe = Rect("SafeArea", _canvasRect);
        RuntimeUIKit.Stretch(_safe);
        _safe.gameObject.AddComponent<SafeAreaFltter>();

        BuildTopBar();
        BuildOrders();
        BuildHintRow();
        BuildBoard();
        BuildInfoBar();
        BuildTray();

        _toast = RuntimeUICards.Card(_safe, true);
        // 안내 줄 자리 (주문 카드 · 보드 칸을 가리지 않게)
        Place(_toast, 1f, -460f, 1000f, 0f);
        _toast.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        // 창(기록 · 메뉴) 위에도 보이게 따로 그림 (창은 캔버스 맨 위에 붙어 안전 영역보다 앞에 그려짐)
        var toastCanvas = _toast.gameObject.AddComponent<Canvas>();
        toastCanvas.overrideSorting = true;
        toastCanvas.sortingOrder = 100;
        _toastText = RuntimeUICards.Text(_toast, "", 32, true, alignment: TextAlignmentOptions.Center);
        _toast.gameObject.SetActive(false);
    }

    private void BuildTopBar()
    {
        var top = Rect("Top", _safe);
        Place(top, 1f, -20f, 1020f, 96f);
        var row = top.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 16f;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = true;

        var gold = RuntimeUICards.Card(top, false);
        Size(gold, 300f, 96f);
        RuntimeUICards.Icon(gold, _goldIcon, 56f);
        _goldText = RuntimeUICards.Text(gold, "0", 40, true);

        var title = RuntimeUICards.Card(top, true);
        Size(title, 470f, 96f);
        title.GetComponent<VerticalLayoutGroup>().spacing = 0f;
        title.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(22, 22, 8, 14);
        RuntimeUICards.Text(title, _kingdom ? "작업장" : "작업장 (테스트)", 32, true, alignment: TextAlignmentOptions.Center);
        _progressText = RuntimeUICards.Text(title, "", 22, false, true, TextAlignmentOptions.Center);

        RuntimeUICards.Flexible(top);
        RuntimeUICards.Button(top, "메뉴", OpenMenu, RuntimeUIKit.ButtonKind.Secondary, 200f, 96f, 32);
    }

    private void BuildOrders()
    {
        _ordersRow = Rect("Orders", _safe);
        Place(_ordersRow, 1f, -128f, OrdersWidth, 330f);
        var row = _ordersRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 12f;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = true;
        row.childForceExpandHeight = true;
    }

    private void BuildHintRow()
    {
        var hint = Rect("Hint", _safe);
        Place(hint, 1f, -468f, 1020f, 64f);
        var row = hint.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 12f;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = true;
        _hintText = RuntimeUICards.Text(hint, "", 28, true);
        _hintText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
        _hintText.enableAutoSizing = true;
        _hintText.fontSizeMin = 20f;
        _hintText.fontSizeMax = 28f;
        _bundleButton = RuntimeUICards.Button(hint, "테스트 꾸러미", ClaimBundle, RuntimeUIKit.ButtonKind.Feature, 260f, 64f, 26);
        _bundleButton.gameObject.SetActive(false);
    }

    private void BuildBoard()
    {
        var state = _workshop.State;
        float width = state.width * Cell + BoardPad * 2f;
        float height = state.height * Cell + BoardPad * 2f;
        var frame = Rect("Board", _safe);
        Place(frame, 1f, -540f, width, height);
        var image = frame.gameObject.AddComponent<Image>();
        RuntimeUIKit.ApplySprite(image, RuntimeUIKit.Style.Inset, new Color(0.9f, 0.82f, 0.68f));
        image.raycastTarget = false;
        _board = frame;

        for (int i = 0; i < state.width * state.height; i++)
        {
            var cell = MergeBoardCell.Create(frame, i, Cell - 6f);
            int col = i % state.width, row = i / state.width;
            cell.Rect.anchoredPosition = new Vector2(BoardPad + col * Cell + 3f, -(BoardPad + row * Cell + 3f));
            cell.Clicked = OnCellClicked;
            cell.DragStarted = OnCellDragStarted;
            cell.Dragging = OnCellDragging;
            cell.DragEnded = OnCellDragEnded;
            _cells.Add(cell);
        }
    }

    private void BuildInfoBar()
    {
        var info = RuntimeUICards.Card(_safe, false);
        Place(info, 0f, 184f, 1020f, 108f);
        info.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(18, 18, 12, 16);
        info.GetComponent<HorizontalLayoutGroup>().spacing = 12f;
        info.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
        info.GetComponent<HorizontalLayoutGroup>().childForceExpandHeight = false;
        _infoIcon = RuntimeUICards.Icon(info, null, 76f);
        _infoIcon.GetComponent<LayoutElement>().preferredWidth = 76f;
        var column = RuntimeUICards.Column(info, 2f);
        _infoName = RuntimeUICards.Text(column, "", 28, true);
        _infoDetail = RuntimeUICards.Text(column, "", 22, false, true);
        _infoDetail.enableAutoSizing = true;
        _infoDetail.fontSizeMin = 16f;
        _infoDetail.fontSizeMax = 22f;
        _lineageButton = RuntimeUICards.Button(info, "계보", () => OpenLineage(_workshop.ItemAt(_selected)), RuntimeUIKit.ButtonKind.Option, 104f, 72f, 26);
        _storeButton = RuntimeUICards.Button(info, "보관", () => StoreSelected(_selected), RuntimeUIKit.ButtonKind.Option, 104f, 72f, 26);
        _lockButton = RuntimeUICards.Button(info, "잠금", ToggleLockSelected, RuntimeUIKit.ButtonKind.Option, 104f, 72f, 26);
        _returnButton = RuntimeUICards.Button(info, "되돌리기", ReturnSelected, RuntimeUIKit.ButtonKind.Option, 132f, 72f, 26);
        _discardButton = RuntimeUICards.Button(info, "치우기", DiscardSelected, RuntimeUIKit.ButtonKind.Secondary, 132f, 72f, 26);
    }

    private void BuildTray()
    {
        var tray = Rect("Tray", _safe);
        Place(tray, 0f, 24f, 1020f, 148f);
        var row = tray.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 12f;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = true;
        row.childForceExpandHeight = true;
        for (int c = 0; c < MergeCatalog.ChainCount; c++)
        {
            var chain = (MergeChain)c;
            var button = TrayButton(tray, IconFor(MergeCatalog.Id(chain, 1)), SourceLabel(chain), () => Supply(chain), out _supplyCounts[c]);
            _supplyButtons[c] = button;
        }
        _storageButton = TrayButton(tray, null, "보관함", OpenStorage, out _storageText);
    }

    private RectTransform TrayButton(Transform parent, Sprite icon, string name, Action onClick, out TextMeshProUGUI count)
    {
        var go = new GameObject("Tray_" + name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        RuntimeUIKit.ApplySprite(go.GetComponent<Image>(), RuntimeUIKit.ButtonSprite(RuntimeUIKit.ButtonKind.Option), Color.white);
        go.GetComponent<Button>().onClick.AddListener(() => onClick());
        var layout = go.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(16, 16, 10, 18);
        layout.spacing = 8f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        if (icon != null)
        {
            var image = RuntimeUICards.Icon(go.transform, icon, 84f);
            image.GetComponent<LayoutElement>().preferredWidth = 84f;
        }
        var column = RuntimeUICards.Column(go.transform, 0f, 0f, TextAnchor.MiddleCenter);
        RuntimeUICards.Text(column, name, 26, true, alignment: TextAlignmentOptions.Center);
        count = RuntimeUICards.Text(column, "", 34, true, alignment: TextAlignmentOptions.Center);
        return (RectTransform)go.transform;
    }

    // ---------------------------------------------------------------- 갱신

    private void Refresh()
    {
        if (_cells.Count == 0) return;
        var state = _workshop.State;
        SetText(_goldText, $"{(_kingdom ? KingdomGold : state.gold):N0}");
        int mains = 0, mainsDone = 0;
        foreach (var o in _workshop.Orders)
            if (o.IsMain) { mains++; if (_workshop.IsCompleted(o)) mainsDone++; }
        if (_kingdom)
            SetText(_progressText, _workshop.MainOrder == null ? "준비할 발전을 다 했어요" : $"발전 준비 {mainsDone}/{mains} · 재료는 가방에서");
        else
            SetText(_progressText, state.finished ? "테스트 완료!" : $"왕국 발전 {mainsDone}/{mains}");
        for (int c = 0; c < MergeCatalog.ChainCount; c++)
            SetText(_supplyCounts[c], "×" + _workshop.Stock((MergeChain)c));
        SetText(_storageText, $"{state.storage.Count}/{state.storageCapacity}");
        if (_selected >= 0 && _workshop.At(_selected).IsEmpty) _selected = -1;
        RefreshCells();
        RefreshInfo();
        RefreshOrders();
        RefreshHint();
        if (_window != null && _windowKind == WindowKind.Storage) FillStorage();
    }

    private void RefreshCells()
    {
        var selected = _selected >= 0 ? _workshop.At(_selected) : null;
        for (int i = 0; i < _cells.Count; i++)
        {
            var s = _workshop.At(i);
            var highlight = MergeBoardCell.Highlight.None;
            if (!s.IsEmpty)
            {
                if (i == _selected) highlight = MergeBoardCell.Highlight.Selected;
                else if (selected != null && !selected.IsEmpty && _workshop.CanMerge(_selected, i)) highlight = MergeBoardCell.Highlight.Pair;
                else if (_wanted != null && s.itemId == _wanted) highlight = MergeBoardCell.Highlight.Wanted;
            }
            var item = s.IsEmpty ? null : MergeCatalog.Get(s.itemId);
            _cells[i].Show(item != null ? IconFor(item.ItemId) : null, item?.Tier ?? 0, s.locked, highlight, i == _dragFrom);
        }
    }

    private void RefreshInfo()
    {
        var item = _selected >= 0 ? _workshop.ItemAt(_selected) : null;
        bool has = item != null;
        _infoIcon.sprite = has ? IconFor(item.ItemId) : null;
        _infoIcon.enabled = has;
        _lineageButton.gameObject.SetActive(has);
        _storeButton.gameObject.SetActive(has);
        _lockButton.gameObject.SetActive(has);
        _returnButton.gameObject.SetActive(has && item.Tier == 1);
        _discardButton.gameObject.SetActive(has && item.Tier > 1);
        if (!has)
        {
            SetText(_infoName, "물품을 눌러 고르세요");
            SetText(_infoDetail, "같은 물품 두 개를 겹치면 다음 단계가 돼요 · 끌어서 자리 바꾸기");
            return;
        }
        var s = _workshop.At(_selected);
        RuntimeUIKit.SetButtonLabel(_lockButton, s.locked ? "풀기" : "잠금");
        SetText(_infoName, $"{item.Name}  ·  {item.Tier}단계" + (s.locked ? "  (잠금)" : ""));
        string next = item.IsMaxTier ? "가장 높은 단계" : "다음: " + item.Next.Name;
        var uses = _workshop.OrdersUsing(item.ItemId);
        string use = uses.Count == 0 ? "지금 주문에 안 쓰여요" : "쓰는 곳: " + string.Join(", ", uses.ConvertAll(o => o.Title));
        SetText(_infoDetail, $"{MergeCatalog.ChainName(item.Chain)} · {next} · {use}");
    }

    private void RefreshOrders()
    {
        var progress = _workshop.ActiveProgress();
        // 바뀐 게 없으면 다시 만들지 않음
        var key = new StringBuilder();
        foreach (var p in progress)
        {
            key.Append(p.Order.OrderId).Append(p.Option).Append(p.Ready).Append(p.DeliverableRaw);
            foreach (var line in p.Lines) key.Append(line.Allocated).Append('/').Append(line.Owned);
            if (p.Order.Options.Length > 1)
                foreach (var option in p.Order.Options)
                    foreach (var r in option) key.Append(_workshop.Owned(r.ItemId));
        }
        if (key.ToString() == _ordersKey) return;
        _ordersKey = key.ToString();

        foreach (Transform child in _ordersRow)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
        if (progress.Count == 0)
        {
            var card = RuntimeUICards.Card(_ordersRow, true);
            if (_kingdom)
            {
                RuntimeUICards.Text(card, "지금 할 주문이 없어요", 34, true, alignment: TextAlignmentOptions.Center);
                RuntimeUICards.Text(card, "게시판에 새 부탁이 열리거나 왕국이 자라면 여기에 생겨요", 24, false, true, TextAlignmentOptions.Center);
                return;
            }
            RuntimeUICards.Text(card, "모든 주문을 끝냈어요!", 34, true, alignment: TextAlignmentOptions.Center);
            RuntimeUICards.Text(card, "메뉴 → 기록 보기에서 플레이 지표를 볼 수 있어요", 24, false, true, TextAlignmentOptions.Center);
            return;
        }
        _orderCardCount = progress.Count;
        foreach (var p in progress)
            BuildOrderCard(p);
    }

    private const float OrdersWidth = 1040f;
    private const float NeedTileMax = 116f;
    private const float NeedTileMin = 76f;
    private int _orderCardCount = 1;

    /// <summary>필요한 물품 그림 크기: 카드 폭에 들어가는 만큼 크게 (최대 116)</summary>
    private float NeedTileSize(MergeOrderDefinition order)
    {
        int cards = Math.Max(1, _orderCardCount);
        float inner = (OrdersWidth - 12f * (cards - 1)) / cards - 36f;
        int tiles = 0;
        foreach (var option in order.Options) tiles += option.Length;
        float words = (order.Options.Length - 1) * 46f;   // "또는"
        float size = (inner - words) / Math.Max(1, tiles) - 6f;
        return Mathf.Clamp(size, NeedTileMin, NeedTileMax);
    }

    private void BuildOrderCard(MergeOrderProgress p)
    {
        var order = p.Order;
        var card = RuntimeUICards.Card(_ordersRow, true);
        var layout = card.GetComponent<VerticalLayoutGroup>();
        layout.spacing = 4f;
        layout.padding = new RectOffset(18, 18, 14, 8);

        // 종류 · 미루기 (물품 그림을 크게 보이려고 위 두 줄은 낮게)
        var head = RuntimeUICards.Row(card, 6f, 36f);
        string kind = order.Kind == MergeOrderKind.Guide ? "안내" : order.Kind == MergeOrderKind.Development ? "다음 발전"
            : order.Kind == MergeOrderKind.Choice ? "마무리" : "주민 부탁";
        RuntimeUICards.Tag(head, kind, order.IsMain ? RuntimeUICards.TagKind.Gold : RuntimeUICards.TagKind.Plain, 22);
        RuntimeUICards.Flexible(head);
        if (!order.IsMain)
            RuntimeUICards.Button(head, "미루기", () => Defer(order), RuntimeUIKit.ButtonKind.Secondary, 96f, 36f, 20);

        // 누가 · 무엇
        var who = RuntimeUICards.Row(card, 8f, 40f);
        var resident = Resident(order.ResidentId);
        if (resident != null && resident.Portrait != null)
        {
            var portrait = RuntimeUICards.Icon(who, resident.Portrait, 40f);
            portrait.GetComponent<LayoutElement>().preferredWidth = 40f;
        }
        var title = RuntimeUICards.Text(who, order.Title, 28, true);
        title.enableAutoSizing = true;
        title.fontSizeMin = 18f;
        title.fontSizeMax = 28f;
        title.textWrappingMode = TextWrappingModes.NoWrap;
        title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

        // 필요한 물품
        float tileSize = NeedTileSize(order);
        var needs = RuntimeUICards.Row(card, 6f, 148f);
        needs.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
        if (order.Options.Length > 1)
        {
            for (int o = 0; o < order.Options.Length; o++)
            {
                if (o > 0) RuntimeUICards.Text(needs, "또는", 20, false, true, TextAlignmentOptions.Center);
                foreach (var r in order.Options[o])
                    NeedTile(needs, r, _workshop.Owned(r.ItemId), _workshop.Owned(r.ItemId), tileSize);
            }
        }
        else
        {
            foreach (var line in p.Lines)
                NeedTile(needs, line.Requirement, line.Allocated, line.Owned, tileSize);
        }

        // 보상 · 납품
        var foot = RuntimeUICards.Row(card, 6f, 56f);
        string waived = order.IsKingdomLinked ? ConstructionCosts.WaivedText(order) : null;
        if (waived != null)
        {
            // 발전 주문: 골드 대신 게시판 건설비가 줄어듦
            var save = RuntimeUICards.Text(foot, $"건설비 {waived} 덜 써요", 22, true);
            save.enableAutoSizing = true;
            save.fontSizeMin = 16f;
            save.fontSizeMax = 22f;
            save.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
        }
        else
        {
            RuntimeUICards.Icon(foot, _goldIcon, 34f).GetComponent<LayoutElement>().preferredWidth = 34f;
            RuntimeUICards.Text(foot, "+" + order.RewardGold, 26, true);
            RuntimeUICards.Flexible(foot);
        }
        var deliver = RuntimeUICards.Button(foot, "납품", () => Deliver(p),
            p.DeliverableRaw ? RuntimeUIKit.ButtonKind.Primary : RuntimeUIKit.ButtonKind.Option, 120f, 56f, 26);
        if (!p.DeliverableRaw)
            deliver.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.6f);
    }

    /// <summary>필요한 물품 칸: 그림 + 단계 + "가진 수/필요 수". 누르면 보드에서 찾아 줌</summary>
    private void NeedTile(Transform parent, MergeRequirement r, int allocated, int owned, float size)
    {
        var column = RuntimeUICards.Column(parent, 0f, size + 4f, TextAnchor.MiddleCenter);
        var tile = RuntimeUICards.IconTile(column, IconFor(r.ItemId), size, false, allocated >= r.Count);
        var button = tile.gameObject.AddComponent<Button>();
        button.onClick.AddListener(() => Want(r.ItemId));
        float badge = Mathf.Round(size * 0.34f);
        var tier = RuntimeUICards.Tag(tile, r.Item.Tier.ToString(), RuntimeUICards.TagKind.Gold, Mathf.RoundToInt(badge * 0.56f));
        var tierRect = (RectTransform)tier.Background.transform;
        tierRect.anchorMin = tierRect.anchorMax = tierRect.pivot = new Vector2(1f, 0f);
        tierRect.anchoredPosition = new Vector2(6f, -4f);
        tierRect.sizeDelta = new Vector2(badge, badge);
        string text = $"{Math.Min(allocated, r.Count)}/{r.Count}";
        if (owned > allocated && allocated < r.Count) text += "*";   // 다른 주문 몫과 겹침
        var label = RuntimeUICards.Text(column, text, 24, true, alignment: TextAlignmentOptions.Center);
        if (allocated >= r.Count) label.color = GoodColor;
    }

    private void RefreshHint()
    {
        var w = _workshop;
        var s = w.State.stats;
        var main = w.MainOrder;
        bool bundle = w.CanClaimTestBundle;
        _bundleButton.gameObject.SetActive(bundle);
        string hint;
        if (main != null && main.OrderId == "first_work" && w.Owned("W2") == 0)
        {
            if (w.Owned("W1") < 2) hint = "아래 [목재]를 두 번 눌러 재료를 꺼내 보세요";
            else hint = "목재 하나를 끌어서 다른 목재 위에 놓아 보세요";
        }
        else if (main != null && main.OrderId == "first_work")
        {
            hint = "판재 완성! 위 주문 카드의 [납품]을 눌러요";
        }
        else if (bundle)
        {
            hint = "재료가 모자라요 — 테스트 꾸러미를 한 번 받을 수 있어요";
        }
        else if (w.IsBoardJammed())
        {
            hint = "보드가 막혔어요 — 보관함에 넣거나, 쓰지 않는 물품을 치워 보세요";
        }
        else if (_kingdom)
        {
            if (main == null) hint = "준비할 발전을 다 했어요 — 남은 부탁은 자유롭게 해요";
            else if (w.MainOrderWaiting) hint = $"다음 발전 '{main.Title}'은(는) 게시판에 부탁이 열리면 준비할 수 있어요";
            else hint = $"'{main.Title}' 재료를 준비하면 게시판에서 덜 써요";
        }
        else if (w.State.finished)
        {
            hint = "작업장 테스트 완료! 남은 부탁은 자유롭게 해도 돼요";
        }
        else if (main != null)
        {
            hint = "다음 발전: " + main.Title;
        }
        else
        {
            hint = "";
        }
        SetText(_hintText, hint);
    }

    private void UpdateHud()
    {
        FitBoard();
        // 첫 안내: 목재 버튼을 살짝 흔들어 가리킴
        var main = _workshop.MainOrder;
        bool pointWood = main != null && main.OrderId == "first_work" && _workshop.Owned("W1") < 2 && _workshop.Owned("W2") == 0;
        var wood = _supplyButtons[0];
        if (wood != null && _supplyPunch == null)
            wood.localScale = Vector3.one * (pointWood ? 1f + 0.04f * Mathf.Sin(Time.unscaledTime * 6f) : 1f);
    }

    private Coroutine _supplyPunch;

    /// <summary>
    /// 안전 영역 높이에 맞춰 보드 크기를 바꿈: 키 큰 폰에서는 칸을 키우고(손가락 크기), 노치 등으로 짧으면 줄여서 아래 줄과 겹치지 않게
    /// </summary>
    private void FitBoard()
    {
        if (_board == null || _safe == null) return;
        var size = _safe.rect.size;
        if (size == _fittedFor || size.y <= 0f) return;
        _fittedFor = size;
        const float top = 540f, bottom = 184f + 108f + 14f;
        float available = size.y - top - bottom;
        float scale = Mathf.Min(available / _board.sizeDelta.y, (size.x - 30f) / _board.sizeDelta.x);
        _boardScale = Mathf.Clamp(scale, 0.7f, 1.3f);
        _board.localScale = new Vector3(_boardScale, _boardScale, 1f);
    }

    private void PunchSupply(MergeChain chain)
    {
        var rect = _supplyButtons[(int)chain];
        if (rect == null) return;
        if (_supplyPunch != null) StopCoroutine(_supplyPunch);
        _supplyPunch = StartCoroutine(PunchThen(rect));
    }

    private IEnumerator PunchThen(RectTransform rect)
    {
        yield return Punch(rect, 1.08f);
        _supplyPunch = null;
    }

    // ---------------------------------------------------------------- 끌기

    private void ShowGhost(Sprite icon, Vector2 screen)
    {
        if (_ghost == null)
        {
            var go = new GameObject("Ghost", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_canvasRect, false);
            _ghost = (RectTransform)go.transform;
            _ghost.sizeDelta = new Vector2(Cell, Cell) * _boardScale;
            var image = go.GetComponent<Image>();
            image.preserveAspect = true;
            image.raycastTarget = false;
        }
        _ghost.GetComponent<Image>().sprite = icon;
        _ghost.gameObject.SetActive(true);
        _ghost.SetAsLastSibling();
        MoveGhost(screen);
    }

    private void MoveGhost(Vector2 screen)
    {
        if (_ghost == null) return;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screen, null, out var local);
        _ghost.anchoredPosition = local;
    }

    private void HideGhost()
    {
        if (_ghost != null) _ghost.gameObject.SetActive(false);
    }

    /// <summary>화면 좌표 → 보드 칸 (밖이면 -1)</summary>
    private int SlotAt(Vector2 screen)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_board, screen, null, out var local))
            return -1;
        // 보드 pivot은 위 가운데
        float x = local.x + _board.rect.width * 0.5f - BoardPad;
        float y = -local.y - BoardPad;
        int col = Mathf.FloorToInt(x / Cell), row = Mathf.FloorToInt(y / Cell);
        if (x < 0f || y < 0f || col < 0 || row < 0 || col >= _workshop.State.width || row >= _workshop.State.height)
            return -1;
        return row * _workshop.State.width + col;
    }

    private bool IsOverStorageButton(Vector2 screen) =>
        _storageButton != null && RectTransformUtility.RectangleContainsScreenPoint(_storageButton, screen, null);

    // ---------------------------------------------------------------- 창 · 알림

    private enum WindowKind { None, Storage, Menu, Plaza, Stats, Lineage }
    private WindowKind _windowKind;

    private void OpenStorage()
    {
        OpenWindow(WindowKind.Storage, "보관함");
        FillStorage();
    }

    private void FillStorage()
    {
        Clear(_window.Content);
        var state = _workshop.State;
        RuntimeUICards.Text(_window.Content, $"작업장 전용 보관함 {state.storage.Count}/{state.storageCapacity}칸 · 누르면 보드로 꺼내요", 26, false, true);
        RuntimeUICards.Text(_window.Content, "보드에서 물품을 골라 [보관]을 누르거나, 아래 [보관함] 버튼으로 끌어 놓아도 돼요.", 24, false, true);
        var grid = RuntimeUICards.Grid(_window.Content, 4, 180f, 40f);
        for (int i = 0; i < state.storageCapacity; i++)
        {
            if (i >= state.storage.Count)
            {
                RuntimeUICards.Slot(grid, null, "", "", 180f);
                continue;
            }
            var item = MergeCatalog.Get(state.storage[i].itemId);
            RuntimeUICards.Slot(grid, IconFor(item.ItemId), item.Tier + "단계", item.Name, 180f);
            int index = i;
            var slot = grid.GetChild(grid.childCount - 1).gameObject;
            slot.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0f);
            slot.AddComponent<Button>().onClick.AddListener(() =>
            {
                var result = _workshop.Retrieve(index);
                if (result == MergeResult.BoardFull) Toast("보드에 빈 칸이 없어요");
            });
        }
    }

    private void OpenMenu()
    {
        OpenWindow(WindowKind.Menu, "메뉴");
        var content = _window.Content;
        if (_kingdom)
        {
            RuntimeUICards.Text(content, "재료는 가방에서 꺼내고, 되돌리면 가방으로 돌아가요. 주민 부탁은 골드를, 발전 주문은 게시판 건설비를 줄여 줘요.", 26, false, true);
            RuntimeUICards.Button(content, "광장으로 돌아가기", () => { CloseWindow(); LeaveToPlaza(); }, RuntimeUIKit.ButtonKind.Primary, -1f, 100f, 32);
            RuntimeUICards.Button(content, "물품 계보", () => OpenLineage(null), RuntimeUIKit.ButtonKind.Option, -1f, 100f, 32);
            RuntimeUICards.Button(content, "기록 보기 (플레이 지표)", OpenStats, RuntimeUIKit.ButtonKind.Option, -1f, 100f, 32);
            return;
        }
        RuntimeUICards.Text(content, "작업장 머지 P0 테스트 씬이에요. 본 게임 저장 · 재화와 따로 저장돼요.", 26, false, true);
        RuntimeUICards.Button(content, "광장 보기 (완공한 것)", OpenPlaza, RuntimeUIKit.ButtonKind.Option, -1f, 100f, 32);
        RuntimeUICards.Button(content, "물품 계보", () => OpenLineage(null), RuntimeUIKit.ButtonKind.Option, -1f, 100f, 32);
        RuntimeUICards.Button(content, "기록 보기 (플레이 지표)", OpenStats, RuntimeUIKit.ButtonKind.Option, -1f, 100f, 32);
        RuntimeUICards.Button(content, "개발: 다음 발전 물품 바로 채우기", DevFillMain, RuntimeUIKit.ButtonKind.Secondary, -1f, 100f, 28);
        RuntimeUICards.Button(content, "개발: 테스트 꾸러미 바로 받기", () =>
        {
            if (_workshop.ClaimTestBundle(true) == MergeResult.BundleClaimed) Toast("테스트 꾸러미를 받았어요");
            else Toast("이미 받았어요");
        }, RuntimeUIKit.ButtonKind.Secondary, -1f, 100f, 28);
        RuntimeUICards.Button(content, "처음부터", ResetAll, RuntimeUIKit.ButtonKind.Secondary, -1f, 100f, 32);
    }

    private void OpenPlaza() => OpenPlaza(null);

    private void DevFillMain()
    {
        // 알림이 창 뒤에 가려지지 않게 창부터 닫음
        CloseWindow();
        var main = _workshop.MainOrder;
        if (main == null) { Toast("남은 발전 주문이 없어요"); return; }
        var result = _workshop.DevFillOrder(main.OrderId);
        if (result == MergeResult.BoardFull) Toast("빈 칸이 모자라요");
        else if (result == MergeResult.NoChange) Toast("이미 다 있어요");
        else Toast($"'{main.Title}' 물품을 채웠어요 (개발용, 기록에 남음)");
    }

    /// <summary>광장 (완공한 것). justBuilt가 있으면 그것을 맨 위에 '새로 생김'으로</summary>
    private void OpenPlaza(string justBuilt)
    {
        OpenWindow(WindowKind.Plaza, "광장");
        var content = _window.Content;
        var builds = _workshop.State.builds;
        if (builds.Count == 0)
        {
            RuntimeUICards.Text(content, "아직 완공한 것이 없어요. '다음 발전' 주문을 끝내면 광장에 생겨요.", 28, false, true);
            return;
        }
        var shown = new List<MergeOrderDefinition>();
        foreach (var order in _workshop.Orders)
            if (!string.IsNullOrEmpty(order.ResultId) && builds.Contains(order.ResultId))
                shown.Add(order);
        shown.Sort((a, b) => (b.ResultId == justBuilt).CompareTo(a.ResultId == justBuilt));
        foreach (var order in shown)
        {
            var card = RuntimeUICards.Card(content, false);
            if (order.ResultId == justBuilt)
                RuntimeUICards.Tag(card, "새로 생김", RuntimeUICards.TagKind.On, 22);
            var picture = RuntimeUICards.Icon(card, ResultPicture(order.ResultId), 150f);
            picture.GetComponent<LayoutElement>().preferredWidth = 150f;
            var column = RuntimeUICards.Column(card, 4f);
            RuntimeUICards.Text(column, order.Title, 32, true);
            RuntimeUICards.Text(column, order.ResultText, 26, false, true);
        }
    }

    private void OpenStats()
    {
        OpenWindow(WindowKind.Stats, "기록");
        var s = _workshop.State.stats;
        string At(float t) => t < 0f ? "아직" : $"{t:0}초";
        var text = new StringBuilder();
        text.AppendLine($"플레이 시간: {s.playSeconds / 60f:0.0}분");
        text.AppendLine($"첫 합성: {At(s.firstMergeAt)}");
        text.AppendLine($"첫 납품: {At(s.firstDeliveryAt)}");
        text.AppendLine($"첫 발전: {At(s.firstDevelopmentAt)}");
        text.AppendLine($"꺼내기 {s.supplies} · 합성 {s.merges} · 이동 {s.moves}");
        text.AppendLine($"납품 {s.deliveries} · 되돌리기 {s.returns} · 치우기 {s.discards}");
        if (!_kingdom) text.AppendLine($"테스트 꾸러미: {(_workshop.State.testBundleClaimed ? "받음" : "안 받음")}");
        if (s.devFills > 0) text.AppendLine($"개발 채우기 {s.devFills}번 (지표에 섞임)");
        RuntimeUICards.Text(_window.Content, text.ToString(), 30, false);
        RuntimeUICards.Button(_window.Content, "기록 복사 (테스터 → 개발)", CopyReport, RuntimeUIKit.ButtonKind.Primary, -1f, 100f, 30);
        RuntimeUICards.Text(_window.Content, "최근 기록 (초 · 내용)", 28, true);
        var events = _workshop.State.events;
        var recent = new StringBuilder();
        for (int i = Mathf.Max(0, events.Count - 30); i < events.Count; i++)
            recent.AppendLine(events[i]);
        RuntimeUICards.Text(_window.Content, recent.Length > 0 ? recent.ToString() : "아직 없음", 22, false, true);
    }

    private void CopyReport()
    {
        string report = _workshop.ReportText();
        GUIUtility.systemCopyBuffer = report;
        Debug.Log(report);
        Toast("기록을 복사했어요 (콘솔에도 남겼어요)");
    }

    /// <summary>계보: 세 계열 6단계를 보여 줌 (찾은 물품만 이름 · 그림, 고른 계열이 위)</summary>
    private void OpenLineage(MergeItemDefinition focus)
    {
        OpenWindow(WindowKind.Lineage, "물품 계보");
        var content = _window.Content;
        var discovered = _workshop.State.discovered;
        RuntimeUICards.Text(content, $"같은 물품 2개 → 다음 단계 1개 · 찾은 물품 {discovered.Count}/{MergeCatalog.All.Count}", 26, false, true);
        var chains = new List<MergeChain> { MergeChain.Wood, MergeChain.Stone, MergeChain.Tool };
        if (focus != null)
        {
            chains.Remove(focus.Chain);
            chains.Insert(0, focus.Chain);
        }
        foreach (var chain in chains)
        {
            RuntimeUICards.Text(content, MergeCatalog.ChainName(chain), 32, true);
            var grid = RuntimeUICards.Grid(content, 6, 128f, 44f);
            grid.GetComponent<GridLayoutGroup>().spacing = new Vector2(16f, 10f);
            for (int tier = 1; tier <= MergeCatalog.MaxTier; tier++)
            {
                var item = MergeCatalog.Get(chain, tier);
                bool seen = discovered.Contains(item.ItemId);
                RuntimeUICards.Slot(grid, seen ? IconFor(item.ItemId) : null, tier.ToString(), seen ? item.Name : $"{tier}단계 ?", 128f);
                if (focus != null && focus.ItemId == item.ItemId)
                {
                    var slot = (RectTransform)grid.GetChild(grid.childCount - 1);
                    var mark = RuntimeUICards.Tag(slot, "지금", RuntimeUICards.TagKind.On, 18);
                    var markRect = (RectTransform)mark.Background.transform;
                    markRect.anchorMin = markRect.anchorMax = markRect.pivot = new Vector2(0f, 1f);
                    markRect.anchoredPosition = new Vector2(-4f, 4f);
                }
            }
        }
    }

    private void OpenWindow(WindowKind kind, string title)
    {
        CloseWindow();
        _windowKind = kind;
        _window = RuntimeUIWindow.Create(_canvasRect, title, null, null, 0, null, CloseWindow);
        _window.PopIn(this);
    }

    private void CloseWindow()
    {
        if (_window != null) Destroy(_window.Root.gameObject);
        _window = null;
        _windowKind = WindowKind.None;
    }

    private void ShowNextResult()
    {
        if (_pendingResults.Count == 0) return;
        var order = _pendingResults.Dequeue();
        var dim = RuntimeUIKit.CreateDim(_canvasRect, "Result");
        _resultPopup = dim;
        var panel = RuntimeUIKit.CreatePanel(dim, 800f);
        RuntimeUIKit.CreateLabel(panel, order.Title + (_kingdom ? " 재료 준비!" : " 완성!"), RuntimeUIKit.TitleFontSize, true);
        var picture = RuntimeUIKit.CreateIcon(panel, ResultPicture(order.ResultId), 320f);
        picture.GetComponent<LayoutElement>().preferredHeight = 320f;
        RuntimeUIKit.CreateLabel(panel, order.ResultText, 32);
        var buttons = RuntimeUIKit.CreateRow(panel, RuntimeUIKit.ButtonHeight);
        if (_kingdom)
        {
            RuntimeUIKit.CreateLabel(panel, $"게시판에서 지을 때 {ConstructionCosts.WaivedText(order)}을(를) 덜 써요", 28);
            buttons.SetAsLastSibling();
            RuntimeUIKit.CreateButton(buttons, "광장으로", () =>
            {
                Destroy(dim.gameObject);
                _resultPopup = null;
                _pendingResults.Clear();
                LeaveToPlaza();
            }, RuntimeUIKit.ButtonKind.Secondary, -1f, true);
            RuntimeUIKit.CreateButton(buttons, "좋아요", () =>
            {
                Destroy(dim.gameObject);
                _resultPopup = null;
                ShowNextResult();
            }, RuntimeUIKit.ButtonKind.Primary, -1f, true);
            StartCoroutine(Punch(panel, 1.06f));
            return;
        }
        string grant = GrantText(order.StockGrant);
        RuntimeUIKit.CreateLabel(panel, $"+{order.RewardGold} 골드" + (grant != null ? "\n" + grant : ""), 28);
        buttons.SetAsLastSibling();
        RuntimeUIKit.CreateButton(buttons, "광장에서 보기", () =>
        {
            Destroy(dim.gameObject);
            _resultPopup = null;
            _pendingResults.Clear();
            OpenPlaza(order.ResultId);
        }, RuntimeUIKit.ButtonKind.Secondary, -1f, true);
        RuntimeUIKit.CreateButton(buttons, "좋아요", () =>
        {
            Destroy(dim.gameObject);
            _resultPopup = null;
            ShowNextResult();
        }, RuntimeUIKit.ButtonKind.Primary, -1f, true);
        StartCoroutine(Punch(panel, 1.06f));
    }

    private void Confirm(string title, string body, string yes, Action onYes)
    {
        if (_confirmPopup != null) Destroy(_confirmPopup.gameObject);
        var dim = RuntimeUIKit.CreateDim(_canvasRect, "Confirm");
        _confirmPopup = dim;
        var panel = RuntimeUIKit.CreatePanel(dim, 760f);
        RuntimeUIKit.CreateLabel(panel, title, 40, true);
        RuntimeUIKit.CreateLabel(panel, body, 30);
        var row = RuntimeUIKit.CreateRow(panel, RuntimeUIKit.ButtonHeight);
        RuntimeUIKit.CreateButton(row, "그만두기", () => { Destroy(dim.gameObject); _confirmPopup = null; }, RuntimeUIKit.ButtonKind.Secondary, -1f, true);
        RuntimeUIKit.CreateButton(row, yes, () => { Destroy(dim.gameObject); _confirmPopup = null; onYes(); }, RuntimeUIKit.ButtonKind.Primary, -1f, true);
    }

    private void Toast(string message)
    {
        SetText(_toastText, message);
        _toast.gameObject.SetActive(true);
        _toast.SetAsLastSibling();
        if (_toastRoutine != null) StopCoroutine(_toastRoutine);
        _toastRoutine = StartCoroutine(HideToast());
    }

    private IEnumerator HideToast()
    {
        yield return new WaitForSecondsRealtime(2.2f);
        _toast.gameObject.SetActive(false);
        _toastRoutine = null;
    }

    // ---------------------------------------------------------------- 도우미

    private void PrepareAllGlyphs()
    {
        var all = new StringBuilder("0123456789,./+-×*%:·…→()[]!?~—' 작업장테스트메뉴골드왕국발전완료다음안내마무리주민부탁미루기납품보관잠금풀기되돌리기치우기함단계칸계보찾은지금새로생김광장에서보기좋아요기록복사개발채우기쓸물품이에요합치면모자라요그만두기");
        foreach (var item in MergeCatalog.All) all.Append(item.Name).Append(MergeCatalog.ChainName(item.Chain));
        foreach (var order in MergeOrders.All) all.Append(order.Title).Append(order.Line).Append(order.ResultText);
        foreach (var order in MergeKingdomOrders.Definitions) all.Append(order.Title).Append(order.Line).Append(order.ResultText);
        all.Append("재료준비건설비덜써요게시판광장으로돌아가기가방조개구리목재돌줍거나시설받아캐할주문없어요열리거나왕국자라면생겨요은는");
        for (int c = 0; c < MergeCatalog.ChainCount; c++) all.Append(SourceLabel((MergeChain)c));
        if (_residents != null)
            foreach (var otter in _residents)
                if (otter != null) all.Append(otter.DisplayName);
        RuntimeUIKit.PrepareGlyphs(all.ToString());
    }

    private static void SetText(TextMeshProUGUI label, string text)
    {
        if (label == null || label.text == text) return;
        RuntimeUIKit.PrepareGlyphs(text);
        label.text = text;
    }

    private static void Clear(Transform parent)
    {
        foreach (Transform child in parent)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    /// <summary>위(anchorY 1) 또는 아래(0) 가운데에 붙임. height 0이면 내용에 맞춤</summary>
    private static void Place(RectTransform rect, float anchorY, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, anchorY);
        rect.pivot = new Vector2(0.5f, anchorY);
        rect.anchoredPosition = new Vector2(0f, y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static void Size(RectTransform rect, float width, float height)
    {
        var element = rect.GetComponent<LayoutElement>();
        if (element == null) element = rect.gameObject.AddComponent<LayoutElement>();
        element.preferredWidth = width;
        element.minWidth = width;
        element.preferredHeight = height;
    }
}
