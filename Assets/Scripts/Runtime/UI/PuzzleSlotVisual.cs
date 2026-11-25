using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class PuzzleSlotVisual : MonoBehaviour
{
    internal const int DIRECTION_COUNT = 4;

    // 북쪽부터 시계방향으로 배치한 이미지다.
    [SerializeField] Image[] fillDirections;
    [SerializeField] Image[] outlineDirections;
    [SerializeField] Image itemIcon;

    Sprite[] fillSprites;
    Sprite outlineSprite;
    Sprite dashedOutlineSprite;
    Image occupancyHatch;
    [SerializeField] GameObject deltaChip;
    [SerializeField] TextMeshProUGUI deltaLabel;
    [SerializeField] TextMeshProUGUI freshnessLabel;
    [SerializeField] TextMeshProUGUI synergyNotice;
    // 신선도 점: 글자 크기 0.45(develop), 상자는 점 하나 크기(가격 칩과 겹치지 않게 폭 0.18, 높이 = 글자 × 1.5)
    [SerializeField] float freshnessFontScale = 0.45f;
    [SerializeField] float freshnessWidthScale = 0.18f;
    [SerializeField] float freshnessHeightScale = 0.7f;
    [SerializeField] float freshnessOffsetScale = 0.43f;
    [SerializeField] float synergyNoticeFontScale = 0.24f;
    [SerializeField] float synergyNoticeSizeScale = 0.3f;
    [SerializeField] float synergyNoticeOffsetScale = 0.37f;

    RectTransform Rect => (RectTransform)transform;

    internal bool IsConfigured(Sprite _reference)
    {
        return Rect.rect.size == Vector2.one * _reference.pixelsPerUnit &&
            HasDirections(fillDirections, _reference) && HasDirections(outlineDirections, _reference) &&
            itemIcon && itemIcon.rectTransform.parent == transform && !itemIcon.raycastTarget;
    }

    bool HasDirections(Image[] _images, Sprite _reference)
    {
        return _images != null && _images.Length == DIRECTION_COUNT && _images.Distinct().Count() == DIRECTION_COUNT &&
            _images.All(image => image && image.rectTransform.parent == transform &&
                image.rectTransform.rect.size == _reference.rect.size);
    }

    internal void ConfigureSprites(Sprite _outlineSprite, Sprite[] _fillSprites = null, Sprite _dashedOutlineSprite = null)
    {
        outlineSprite = _outlineSprite;
        fillSprites = _fillSprites;
        dashedOutlineSprite = _dashedOutlineSprite;
    }

    internal void Show(Vector2 _center, float _cellSize, Color _color, int _hiddenEdges, Sprite _icon,
        Vector2 _iconOffset, Vector2 _iconSize, int _clockwiseTurns, Color? _outlineColor = null,
        bool _useDashedOutline = false, Color? _fillColor = null)
    {
        Rect.localPosition = _center;
        Rect.localScale = Vector3.one * (_cellSize / Rect.rect.width);

        bool isItemSlot = fillSprites != null;
        bool showFill = isItemSlot && _fillColor.HasValue;
        var outlineColor = !isItemSlot ? _color : _outlineColor ?? Presentation.PuzzlePieceOutline(_color.a);
        var activeOutlineSprite = (_useDashedOutline && dashedOutlineSprite) ? dashedOutlineSprite : outlineSprite;
        for (int direction = 0; direction < DIRECTION_COUNT; direction++)
        {
            var fill = fillDirections[direction];
            fill.enabled = showFill;
            if (showFill)
            {
                fill.sprite = fillSprites[direction];
                fill.color = _fillColor.Value;
            }

            var outline = outlineDirections[direction];
            outline.enabled = (_hiddenEdges & (1 << direction)) == 0;
            if (outline.enabled)
            {
                outline.sprite = activeOutlineSprite;
                outline.color = outlineColor;
            }
        }

        itemIcon.sprite = _icon;
        itemIcon.enabled = isItemSlot && _icon;
        itemIcon.preserveAspect = true;
        itemIcon.color = Presentation.PuzzleItemIcon(_color.a);
        itemIcon.rectTransform.localPosition = _iconOffset * Rect.rect.width;
        itemIcon.rectTransform.sizeDelta = _iconSize * Rect.rect.width;
        itemIcon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f * _clockwiseTurns);
        gameObject.SetActive(true);
    }

    internal void ShowOccupancyHatch(Sprite _sprite)
    {
        if (_sprite && !occupancyHatch)
        {
            var hatch = new GameObject("OccupancyHatch", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = (RectTransform)hatch.transform;
            rect.SetParent(transform, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            occupancyHatch = hatch.GetComponent<Image>();
            occupancyHatch.raycastTarget = false;
            occupancyHatch.color = new Color(1f, 1f, 1f, 0.12f);
        }
        if (occupancyHatch)
        {
            occupancyHatch.sprite = _sprite;
            occupancyHatch.enabled = _sprite;
        }
    }

    internal void ShowFreshness(int? _freshness, Vector2 _cellOffset, TMP_FontAsset _font, Material _material)
    {
        if (!_freshness.HasValue)
        {
            if (freshnessLabel)
            {
                freshnessLabel.enabled = false;
            }
            return;
        }

        float cellWidth = Rect.rect.width;
        if (!freshnessLabel)
        {
            throw new System.InvalidOperationException("신선도 표시 슬롯을 프리팹에 먼저 연결하세요.");
        }
        freshnessLabel.font = _font;
        freshnessLabel.fontSharedMaterial = _material;
        freshnessLabel.fontSize = cellWidth * Mathf.Min(freshnessFontScale, 0.34f);
        freshnessLabel.rectTransform.sizeDelta = new Vector2(cellWidth * Mathf.Max(freshnessWidthScale, 0.20f),
            cellWidth * freshnessHeightScale);

        int percent = Mathf.Clamp(_freshness.Value, 0, 100);
        freshnessLabel.text = Presentation.PuzzleFreshnessDot;
        freshnessLabel.color = Presentation.PuzzleFreshnessColor(percent);
        freshnessLabel.rectTransform.anchoredPosition =
            (_cellOffset - Vector2.one * freshnessOffsetScale) * cellWidth;
        freshnessLabel.enabled = true;
    }

    internal void ShowSynergyNotice(bool _visible, Vector2 _cellOffset)
    {
        if (!_visible)
        {
            if (synergyNotice)
            {
                synergyNotice.enabled = false;
            }
            return;
        }

        if (!synergyNotice)
        {
            throw new System.InvalidOperationException("시너지 알림 슬롯을 프리팹에 먼저 연결하세요.");
        }

        float cellWidth = Rect.rect.width;
        synergyNotice.color = Presentation.PuzzleSynergyNotice;
        synergyNotice.fontSize = cellWidth * synergyNoticeFontScale;
        synergyNotice.rectTransform.sizeDelta = Vector2.one * (cellWidth * synergyNoticeSizeScale);
        synergyNotice.rectTransform.anchoredPosition = (_cellOffset + Vector2.one * synergyNoticeOffsetScale) * cellWidth;
        synergyNotice.enabled = true;
    }

    // 가격 칩 기본 위치. 여러 칸 화물은 그림을 가진 기준 칸이 칩을 그리고, 칩만 오른쪽 아래 칸으로 옮긴다.
    Vector2 deltaChipBase;
    Vector2 deltaLabelBase;
    bool deltaBaseCached;

    internal void ShowDelta(string _text, Color _color) => ShowDelta(_text, _color, Vector2.zero);

    // _cellOffset: 이 칸에서 칩을 놓을 칸까지의 칸 단위 거리. 다른 칸을 맨 위로 올리면 그 칸의 바탕이 기준 칸의 그림을 덮으므로
    // 칩은 그림과 같은 기준 칸에서 그린다.
    internal void ShowDelta(string _text, Color _color, Vector2 _cellOffset)
    {
        CacheDeltaBase();
        Vector2 shift = _cellOffset * Rect.rect.width;
        if (deltaChip)
        {
            ((RectTransform)deltaChip.transform).anchoredPosition = deltaChipBase + shift;
            deltaChip.SetActive(true);
            // 칩은 이 칸의 채움·아이콘보다 위에 그린다.
            deltaChip.transform.SetAsLastSibling();
        }
        if (deltaLabel)
        {
            deltaLabel.text = _text;
            deltaLabel.color = _color;
            deltaLabel.enabled = true;
            if (!deltaChip || deltaLabel.transform.parent != deltaChip.transform)
            {
                deltaLabel.rectTransform.anchoredPosition = deltaLabelBase + shift;
            }
            deltaLabel.rectTransform.SetAsLastSibling();
        }
    }

    void CacheDeltaBase()
    {
        if (deltaBaseCached)
        {
            return;
        }
        deltaBaseCached = true;
        if (deltaChip)
        {
            deltaChipBase = ((RectTransform)deltaChip.transform).anchoredPosition;
        }
        if (deltaLabel)
        {
            deltaLabelBase = deltaLabel.rectTransform.anchoredPosition;
        }
    }

    internal void HideDelta()
    {
        if (deltaChip)
        {
            deltaChip.SetActive(false);
        }
        if (deltaLabel)
        {
            deltaLabel.enabled = false;
        }
    }

    internal void Hide()
    {
        HideDelta();
        gameObject.SetActive(false);
    }
}
