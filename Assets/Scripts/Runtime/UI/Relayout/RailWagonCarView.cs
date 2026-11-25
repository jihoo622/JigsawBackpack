using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// S3/S3b: 중앙 선로의 가상화 화차 슬롯(R8 7×5 미니 격자 포함, H20 순서 드래그 + H17 판매 드래그).
// 목업 concept-3b: 미니 격자 아래에 '번호 · 적재 · 가치' 한 줄 라벨, 선택 차량은 금색 테두리(상하좌우 4개 평면 사각형).
[DisallowMultipleComponent]
public sealed class RailWagonCarView : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
    IPointerEnterHandler, IPointerMoveHandler, IPointerExitHandler
{
    public const int MINI_COLS = 7;
    // 화차 보드는 7×5(PuzzleTableData train)라서 목업과 같이 5행만 그린다.
    public const int MINI_ROWS = 5;
    public const int MINI_CELL_COUNT = MINI_COLS * MINI_ROWS;

    [SerializeField] RectTransform rectTransform;
    [SerializeField] Button button;
    [SerializeField] Image background;
    [SerializeField] Image highlightBorder;
    // 테두리 4변(위·오른쪽·아래·왼쪽) 순서. 선택·호버 때만 켠다. 외곽선(Outline)은 칸 틴트 알파에 곱해져 흐려지므로 쓰지 않는다.
    [SerializeField] Image[] borderEdges;
    [SerializeField] TextMeshProUGUI label;
    [SerializeField] Image[] miniGridCells;
    [SerializeField] UIPalette palette;
    // v5.3 벨 에포크 하단 가로 장대 화차 카드 필드 (프리팹에 있으면 자동 바인딩)
    [SerializeField] TextMeshProUGUI headerTitleText;
    [SerializeField] TextMeshProUGUI loadMultiplierText;
    [SerializeField] TextMeshProUGUI cargoSummaryText;
    [SerializeField] TextMeshProUGUI turnYieldText;
    [SerializeField] TextMeshProUGUI loadStatsText;
    [SerializeField] TextMeshProUGUI totalValueText;
    [SerializeField] RectTransform loadBarFill;
    [SerializeField] Image loadBarFillImage;
    [SerializeField] GameObject fitTagBadge;
    [SerializeField] Button moveLeftButton;
    [SerializeField] Button moveRightButton;

    static readonly Color[] CargoPieceTones =
    {
        new Color(0.79f, 0.59f, 0.25f, 1f), // 황동
        new Color(0.64f, 0.34f, 0.23f, 1f), // 테라코타
        new Color(0.28f, 0.53f, 0.56f, 1f), // 청록
        new Color(0.45f, 0.64f, 0.38f, 1f), // 세이지
        new Color(0.56f, 0.38f, 0.62f, 1f), // 보라
        new Color(0.74f, 0.48f, 0.22f, 1f)  // 구리
    };

    readonly Dictionary<int, int> placementToneById = new();
    // 8단계: 화차 보드가 7×5를 넘어 7×7·6×8로 커졌다. 미니 격자 자리(프리팹 7×5칸)는 그대로 두고
    // 칸 간격·칸 크기만 줄여 그린다. 필요한 칸이 프리팹보다 많으면 칸 이미지를 복제해 늘린다.
    readonly List<Image> miniCells = new();
    Vector2 miniCellPitch;
    Vector2 miniAreaCenter;
    float miniCellSize;
    int miniLayoutWidth = -1, miniLayoutHeight = -1;
    readonly List<int> neighborTones = new();
    bool isDragging;
    int dragCapturedWagonIndex = -1;
    bool isHovered;
    Vector2 lastHoverScreenPos;

    public event Action<int> Selected;
    public event Action<int, int> MoveRequested;
    public event Action<int, PointerEventData> DragStarted;
    public event Action<int, PointerEventData> Dragged;
    public event Action<int, PointerEventData> DragEnded;
    public event Action<int, Vector2> Hovered;
    public event Action HoverEnded;

    public int BoundWagonIndex { get; private set; } = -1;
    public RectTransform RectTransform => rectTransform ? rectTransform : (RectTransform)transform;

    void OnEnable()
    {
        if (button)
        {
            button.onClick.AddListener(OnClicked);
        }
        if (moveLeftButton)
        {
            moveLeftButton.onClick.AddListener(OnMoveLeftClicked);
        }
        if (moveRightButton)
        {
            moveRightButton.onClick.AddListener(OnMoveRightClicked);
        }
    }

    void OnDisable()
    {
        ClearHover();
        isDragging = false;
        dragCapturedWagonIndex = -1;
        if (button)
        {
            button.onClick.RemoveListener(OnClicked);
        }
        if (moveLeftButton)
        {
            moveLeftButton.onClick.RemoveListener(OnMoveLeftClicked);
        }
        if (moveRightButton)
        {
            moveRightButton.onClick.RemoveListener(OnMoveRightClicked);
        }
    }

    void OnMoveLeftClicked()
    {
        if (BoundWagonIndex > 0)
        {
            MoveRequested?.Invoke(BoundWagonIndex, BoundWagonIndex - 1);
        }
    }

    void OnMoveRightClicked()
    {
        if (BoundWagonIndex >= 0)
        {
            MoveRequested?.Invoke(BoundWagonIndex, BoundWagonIndex + 1);
        }
    }

    public void SetFitHighlight(bool _fits)
    {
        if (fitTagBadge)
        {
            fitTagBadge.SetActive(_fits);
        }
        if (_fits)
        {
            var pal = palette ? palette : (palette = Resources.Load<UIPalette>("UI/UIPalette"));
            SetBorderEdges(true, true, pal);
        }
    }

    public void Bind(PuzzleInventory _wagon, int _index, bool _selected, bool _hovered, int _totalWagons = 0, bool _fitHighlight = false)
    {
        bool indexChanged = BoundWagonIndex != _index;
        BoundWagonIndex = _index;
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        var pal = palette ? palette : (palette = Resources.Load<UIPalette>("UI/UIPalette"));

        if (_wagon != null)
        {
            decimal rawVal = _wagon.Placements.Sum(_p => _p.FreshnessAdjustedValue);
            long value = Decimal.ToInt64(Decimal.Round(rawVal, 0, MidpointRounding.AwayFromZero));
            int occ = _wagon.OccupiedCells;
            int cap = Math.Max(1, _wagon.UsableCellCount);
            float ratio = Mathf.Clamp01((float)occ / cap);
            int pct = Mathf.RoundToInt(ratio * 100f);
            int loadBonus = _wagon.LoadBonusPercent;
            string multLabel = loadBonus >= 200 ? "만재 ×2.0"
                : loadBonus >= 150 ? "75% ×1.5"
                : loadBonus >= 125 ? "50% ×1.25"
                : "×1.0";
            long gain = Decimal.ToInt64(Decimal.Round(_wagon.SettlementGain, 0, MidpointRounding.AwayFromZero));
            string wagonName = _wagon.WagonProduct?.displayName ?? _wagon.DisplayName ?? "기본 화차";

            if (label)
            {
                label.text = Presentation.RailWagonLabel(_wagon.WagonNumber, occ, _wagon.UsableCellCount, value)
                    .Replace("\n", " · ");
            }
            if (headerTitleText)
            {
                headerTitleText.text = $"{_index + 1:00} · {wagonName}";
            }
            if (loadMultiplierText)
            {
                loadMultiplierText.text = multLabel;
            }
            if (cargoSummaryText)
            {
                if (_wagon.Placements.Count == 0)
                {
                    cargoSummaryText.text = "비어 있음";
                }
                else
                {
                    var grouped = _wagon.Placements
                        .GroupBy(_p => _p.Definition.DisplayName)
                        .OrderByDescending(_g => _g.Count())
                        .Take(3)
                        .Select(_g => _g.Count() > 1 ? $"{_g.Key}×{_g.Count()}" : _g.Key);
                    cargoSummaryText.text = string.Join(" · ", grouped);
                }
            }
            if (turnYieldText)
            {
                turnYieldText.text = gain > 0 ? $"정산 +{gain:N0}$/턴" : "정산 +0$/턴";
            }
            if (loadStatsText)
            {
                loadStatsText.text = $"{occ}/{cap}칸 ({pct}%)";
            }
            if (totalValueText)
            {
                totalValueText.text = $"{value:N0}$";
            }
            if (loadBarFill)
            {
                loadBarFill.anchorMin = Vector2.zero;
                loadBarFill.anchorMax = new Vector2(ratio, 1f);
                loadBarFill.offsetMin = Vector2.zero;
                loadBarFill.offsetMax = Vector2.zero;
            }
            if (loadBarFillImage)
            {
                loadBarFillImage.color = loadBonus >= 200
                    ? new Color(0.42f, 0.91f, 0.64f, 1f)
                    : loadBonus >= 150
                        ? new Color(0.95f, 0.79f, 0.40f, 1f)
                        : new Color(0.79f, 0.59f, 0.25f, 1f);
            }
            if (moveLeftButton)
            {
                moveLeftButton.interactable = _index > 0;
            }
            if (moveRightButton)
            {
                moveRightButton.interactable = _totalWagons <= 0 || _index < _totalWagons - 1;
            }
            if (fitTagBadge)
            {
                fitTagBadge.SetActive(_fitHighlight);
            }
        }

        bool showHighlight = _selected || _hovered || _fitHighlight;
        if (highlightBorder)
        {
            highlightBorder.enabled = showHighlight;
            if (pal)
            {
                var c = (_selected || _fitHighlight) ? pal.GoldAccent : pal.BorderBright;
                c.a = 0.16f;
                highlightBorder.color = c;
            }
        }
        SetBorderEdges(showHighlight, _selected || _fitHighlight, pal);
        if (background && pal)
        {
            background.color = _selected
                ? new Color(0.36f, 0.23f, 0.16f, 1f)
                : new Color(0.28f, 0.18f, 0.13f, 1f);
        }

        RenderMiniGrid(_wagon, pal);
        if (isHovered && indexChanged && BoundWagonIndex >= 0 && !isDragging && !PuzzleWagonProductRow.IsDraggingProduct &&
            !PuzzleInventoryPresenter.HasActiveDrag)
        {
            Hovered?.Invoke(BoundWagonIndex, lastHoverScreenPos);
        }
    }

    // 선택은 금색, 호버는 밝은 테두리 색으로 4변을 켠다.
    void SetBorderEdges(bool _visible, bool _selected, UIPalette _pal)
    {
        if (borderEdges == null || !_pal)
        {
            return;
        }
        var edgeColor = _selected ? _pal.GoldAccent : _pal.BorderBright;
        edgeColor.a = 1f;
        for (int i = 0; i < borderEdges.Length; i++)
        {
            var edge = borderEdges[i];
            if (!edge)
            {
                continue;
            }
            edge.color = edgeColor;
            edge.enabled = _visible;
        }
    }

    public void Unbind()
    {
        ClearHover();
        BoundWagonIndex = -1;
        if (gameObject.activeSelf)
        {
            gameObject.SetActive(false);
        }
    }

    public void OnPointerEnter(PointerEventData _eventData) => UpdateHover(_eventData);

    public void OnPointerMove(PointerEventData _eventData) => UpdateHover(_eventData);

    public void OnPointerExit(PointerEventData _eventData) => ClearHover();

    void UpdateHover(PointerEventData _eventData)
    {
        if (BoundWagonIndex < 0 || isDragging || _eventData == null || _eventData.dragging ||
            PuzzleWagonProductRow.IsDraggingProduct || PuzzleInventoryPresenter.HasActiveDrag)
        {
            ClearHover();
            return;
        }
        isHovered = true;
        lastHoverScreenPos = _eventData.position;
        Hovered?.Invoke(BoundWagonIndex, lastHoverScreenPos);
    }

    void ClearHover()
    {
        if (!isHovered)
        {
            return;
        }
        isHovered = false;
        HoverEnded?.Invoke();
    }

    void RenderMiniGrid(PuzzleInventory _wagon, UIPalette _pal)
    {
        if (miniGridCells == null || miniGridCells.Length < MINI_CELL_COUNT || _wagon == null || !_pal)
        {
            return;
        }

        AssignCargoTones(_wagon);

        int w = Mathf.Max(1, _wagon.Width);
        int h = Mathf.Max(1, _wagon.Height);
        ApplyMiniLayout(w, h);

        int cellCount = w * h;
        for (int index = 0; index < miniCells.Count; index++)
        {
            var img = miniCells[index];
            if (!img)
            {
                continue;
            }
            if (index >= cellCount)
            {
                img.enabled = false;
                continue;
            }

            {
                img.enabled = true;
                var cell = new Vector2Int(index % w, index / w);
                if (_wagon.BlockedCells.Contains(cell))
                {
                    img.color = _pal.MiniGridBlocked;
                }
                else
                {
                    if (!_wagon.TryGetCell(cell, out var placement, out _))
                    {
                        img.color = _pal.MiniGridEmpty;
                    }
                    else
                    {
                        int tone = placementToneById.TryGetValue(placement.InstanceId, out int t) ? t : 0;
                        int paletteIndex = Mathf.Abs(placement.InstanceId + tone) % CargoPieceTones.Length;
                        img.color = headerTitleText ? CargoPieceTones[paletteIndex] : (tone == 0 ? _pal.MiniGridCargoA : _pal.MiniGridCargoB);
                    }
                }
            }
        }
    }

    // 8단계: 미니 격자의 칸 간격과 칸 크기를 화차 크기에 맞춘다. 차의 자리(프리팹 7×5칸)는 그대로 두고
    // 칸만 고르게 줄이며, 보드가 35칸을 넘으면 프리팹 칸을 복제해 늘린다.
    void ApplyMiniLayout(int _width, int _height)
    {
        if (miniLayoutWidth == _width && miniLayoutHeight == _height)
        {
            return;
        }
        if (!TryReadMiniGeometry())
        {
            return;
        }
        miniLayoutWidth = _width;
        miniLayoutHeight = _height;

        float scaleX = _width * Mathf.Abs(miniCellPitch.x);
        float scaleY = _height * Mathf.Abs(miniCellPitch.y);
        float scale = Mathf.Min(1f, MINI_COLS * Mathf.Abs(miniCellPitch.x) / scaleX,
            MINI_ROWS * Mathf.Abs(miniCellPitch.y) / scaleY);
        var pitch = miniCellPitch * scale;
        var first = miniAreaCenter - new Vector2((_width - 1) * pitch.x, (_height - 1) * pitch.y) * 0.5f;
        var size = Vector2.one * (miniCellSize * scale);

        for (int index = 0; index < _width * _height; index++)
        {
            var rect = MiniCellAt(index).rectTransform;
            rect.localPosition = first + new Vector2(index % _width * pitch.x, index / _width * pitch.y);
            rect.sizeDelta = size;
        }
        for (int index = _width * _height; index < miniCells.Count; index++)
        {
            miniCells[index].enabled = false;
        }
    }

    // 칸을 index 순으로 보장한다. 프리팹 칸이 부족하면 첫 칸을 복제해 같은 자리에 늘린다.
    Image MiniCellAt(int _index)
    {
        while (miniCells.Count <= _index)
        {
            int at = miniCells.Count;
            if (at < miniGridCells.Length && miniGridCells[at])
            {
                miniCells.Add(miniGridCells[at]);
                continue;
            }
            var clone = Instantiate(miniGridCells[0].gameObject, miniGridCells[0].transform.parent);
            clone.name = miniGridCells[0].name + "_Extended" + at;
            miniCells.Add(clone.GetComponent<Image>());
        }
        return miniCells[_index];
    }

    // 프리팹의 첫 칸·둘째 칸·둘째 열에서 칸 간격과 격자 중심을 읽는다. 레이아웃이 바뀌어도 다시 읽지 않는다.
    bool TryReadMiniGeometry()
    {
        if (miniCells.Count > 0)
        {
            return true;
        }
        if (miniGridCells == null || miniGridCells.Length < MINI_CELL_COUNT ||
            miniGridCells[0] == null || miniGridCells[1] == null || miniGridCells[MINI_COLS] == null)
        {
            return false;
        }
        var first = miniGridCells[0].rectTransform;
        var pitch = new Vector2(miniGridCells[1].rectTransform.localPosition.x - first.localPosition.x,
            miniGridCells[MINI_COLS].rectTransform.localPosition.y - first.localPosition.y);
        float size = miniGridCells[0].rectTransform.sizeDelta.x;
        if (pitch.x == 0f || pitch.y == 0f || size <= 0f)
        {
            Debug.LogError("미니 격자 칸 간격을 읽을 수 없어 화차 미니 보드 크기를 조정하지 못합니다.", this);
            return false;
        }
        miniCellPitch = pitch;
        miniCellSize = size;
        miniAreaCenter = (Vector2)first.localPosition +
            new Vector2((MINI_COLS - 1) * pitch.x, (MINI_ROWS - 1) * pitch.y) * 0.5f;
        for (int i = 0; i < miniGridCells.Length; i++)
        {
            miniCells.Add(miniGridCells[i]);
        }
        return true;
    }

    // R8: 인접한 서로 다른 화물이 같은 노란색으로 뭉치지 않도록 2단계 색상을 교대 배정한다.
    void AssignCargoTones(PuzzleInventory _wagon)
    {
        placementToneById.Clear();
        foreach (var p in _wagon.Placements)
        {
            neighborTones.Clear();
            var cells = p.Pose.Cells;
            for (int c = 0; c < cells.Count; c++)
            {
                var pos = cells[c].Position;
                CheckNeighborTone(_wagon, pos + Vector2Int.up, p.InstanceId);
                CheckNeighborTone(_wagon, pos + Vector2Int.down, p.InstanceId);
                CheckNeighborTone(_wagon, pos + Vector2Int.left, p.InstanceId);
                CheckNeighborTone(_wagon, pos + Vector2Int.right, p.InstanceId);
            }

            int chosen = 0;
            if (neighborTones.Contains(0) && !neighborTones.Contains(1))
            {
                chosen = 1;
            }
            placementToneById[p.InstanceId] = chosen;
        }
    }

    void CheckNeighborTone(PuzzleInventory _wagon, Vector2Int _pos, int _selfId)
    {
        if (_wagon.TryGetCell(_pos, out var other, out _) && other.InstanceId != _selfId &&
            placementToneById.TryGetValue(other.InstanceId, out int tone) &&
            !neighborTones.Contains(tone))
        {
            neighborTones.Add(tone);
        }
    }

    void OnClicked()
    {
        if (isDragging)
        {
            return;
        }
        if (BoundWagonIndex >= 0)
        {
            Selected?.Invoke(BoundWagonIndex);
        }
    }

    public void OnBeginDrag(PointerEventData _eventData)
    {
        if (BoundWagonIndex < 0)
        {
            return;
        }
        ClearHover();
        isDragging = true;
        dragCapturedWagonIndex = BoundWagonIndex;
        DragStarted?.Invoke(dragCapturedWagonIndex, _eventData);
    }

    public void OnDrag(PointerEventData _eventData)
    {
        if (!isDragging || dragCapturedWagonIndex < 0)
        {
            return;
        }
        Dragged?.Invoke(dragCapturedWagonIndex, _eventData);
    }

    public void OnEndDrag(PointerEventData _eventData)
    {
        if (!isDragging)
        {
            return;
        }
        isDragging = false;
        int captured = dragCapturedWagonIndex;
        dragCapturedWagonIndex = -1;
        if (captured >= 0)
        {
            DragEnded?.Invoke(captured, _eventData);
        }
    }
}
