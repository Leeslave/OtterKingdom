using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 머지 보드 한 칸 (그림 · 단계 숫자 · 잠금 · 강조). 누르기 · 끌기를 화면(MergeWorkshopPrototype)에 넘긴다. 규칙은 모른다.
/// 색만으로 단계를 나누지 않도록 단계 숫자를 늘 함께 보여 준다.
/// </summary>
public class MergeBoardCell : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public enum Highlight { None, Selected, Pair, Wanted }

    public int Index { get; private set; }
    public RectTransform Rect { get; private set; }
    public Image Icon { get; private set; }

    private Image _frame;
    private Image _glow;
    private RectTransform _badge;
    private TextMeshProUGUI _tierText;
    private Image _lock;

    public Action<MergeBoardCell> Clicked;
    public Action<MergeBoardCell, PointerEventData> DragStarted;
    public Action<MergeBoardCell, PointerEventData> Dragging;
    public Action<MergeBoardCell, PointerEventData> DragEnded;

    private static readonly Color SelectedColor = new Color(1f, 0.78f, 0.25f, 1f);
    private static readonly Color PairColor = new Color(0.45f, 0.82f, 0.45f, 0.9f);
    private static readonly Color WantedColor = new Color(0.35f, 0.7f, 1f, 0.9f);

    public static MergeBoardCell Create(Transform parent, int index, float size)
    {
        var style = RuntimeUIKit.Style;
        var go = new GameObject("Cell" + index, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var cell = go.AddComponent<MergeBoardCell>();
        cell.Index = index;
        cell.Rect = (RectTransform)go.transform;
        cell.Rect.anchorMin = cell.Rect.anchorMax = cell.Rect.pivot = new Vector2(0f, 1f);
        cell.Rect.sizeDelta = new Vector2(size, size);

        // 강조 테두리 (칸보다 조금 큼, 칸 뒤)
        cell._glow = Child("Glow", go.transform, null, -6f);
        cell._glow.transform.SetAsFirstSibling();
        RuntimeUIKit.ApplySprite(cell._glow, style.Card, Color.white);
        cell._glow.enabled = false;

        cell._frame = go.GetComponent<Image>();
        RuntimeUIKit.ApplySprite(cell._frame, style.Slot, new Color(0.97f, 0.92f, 0.84f));
        cell._frame.raycastTarget = true;

        cell.Icon = Child("Icon", go.transform, null, size * 0.12f);

        // 단계 숫자 (오른쪽 아래)
        var badgeGo = new GameObject("Tier", typeof(RectTransform), typeof(Image));
        badgeGo.transform.SetParent(go.transform, false);
        cell._badge = (RectTransform)badgeGo.transform;
        cell._badge.anchorMin = cell._badge.anchorMax = cell._badge.pivot = new Vector2(1f, 0f);
        cell._badge.sizeDelta = new Vector2(size * 0.34f, size * 0.3f);
        cell._badge.anchoredPosition = new Vector2(-4f, 6f);
        var badgeImage = badgeGo.GetComponent<Image>();
        RuntimeUIKit.ApplySprite(badgeImage, style.TagGold, new Color(1f, 0.85f, 0.4f));
        badgeImage.raycastTarget = false;
        cell._tierText = RuntimeUIKit.CreateLabel(badgeGo.transform, "", Mathf.RoundToInt(size * 0.2f), true);
        RuntimeUIKit.Stretch(cell._tierText.rectTransform);
        cell._tierText.rectTransform.offsetMin = new Vector2(0f, 3f);

        cell._lock = Child("Lock", go.transform, style.LockIcon, 0f);
        var lockRect = cell._lock.rectTransform;
        lockRect.anchorMin = lockRect.anchorMax = lockRect.pivot = new Vector2(0f, 1f);
        lockRect.sizeDelta = new Vector2(size * 0.32f, size * 0.32f);
        lockRect.anchoredPosition = new Vector2(4f, -4f);
        cell._lock.enabled = false;
        return cell;
    }

    private static Image Child(string name, Transform parent, Sprite sprite, float inset)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        RuntimeUIKit.Stretch(rect);
        rect.offsetMin = new Vector2(inset, inset);
        rect.offsetMax = new Vector2(-inset, -inset);
        var image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        image.enabled = sprite != null;
        return image;
    }

    public void Show(Sprite icon, int tier, bool locked, Highlight highlight, bool dragging)
    {
        bool has = icon != null;
        Icon.sprite = icon;
        Icon.enabled = has;
        Icon.color = new Color(1f, 1f, 1f, dragging ? 0.35f : 1f);
        _badge.gameObject.SetActive(has);
        if (has)
        {
            _tierText.text = tier.ToString();
        }
        _lock.enabled = has && locked;
        var style = RuntimeUIKit.Style;
        var frame = has && style.SlotFilled != null ? style.SlotFilled : style.Slot;
        if (frame != null) _frame.sprite = frame;

        _glow.enabled = highlight != Highlight.None;
        switch (highlight)
        {
            case Highlight.Selected: _glow.color = SelectedColor; break;
            case Highlight.Pair: _glow.color = PairColor; break;
            case Highlight.Wanted: _glow.color = WantedColor; break;
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.dragging) return;
        Clicked?.Invoke(this);
    }

    public void OnBeginDrag(PointerEventData eventData) => DragStarted?.Invoke(this, eventData);
    public void OnDrag(PointerEventData eventData) => Dragging?.Invoke(this, eventData);
    public void OnEndDrag(PointerEventData eventData) => DragEnded?.Invoke(this, eventData);
}
