using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// S3/S3b + v5.3: 중앙 세로 선로 또는 하단 전폭 가로 장대 기차 선로(1920×286).
// 가상화 풀(R16), 드래그/◀▶ 순서 변경(H20), 판매·구매 드롭 타깃(H17/R24), 적합 화차 하이라이트.
[DisallowMultipleComponent]
public sealed class RailStripView : MonoBehaviour
{
    [SerializeField] ScrollRect scrollRect;
    [SerializeField] RectTransform viewport;
    [SerializeField] RectTransform content;
    [SerializeField] Button scrollUpButton;
    [SerializeField] Button scrollDownButton;
    [SerializeField] Image topFade;
    [SerializeField] Image bottomFade;
    [SerializeField] Image insertionLine;
    [SerializeField] RailWagonCarView[] carPool;
    [SerializeField] bool horizontalLayout;
    [SerializeField] float carWidth = 308f;
    [SerializeField] float carHeight = 96f;
    [SerializeField] float carSpacing = 8f;
    [SerializeField] float topPadding = 8f;
    [SerializeField] float bottomPadding = 8f;
    [SerializeField] float dragAutoScrollZone = 40f;
    [SerializeField] float dragAutoScrollSpeed = 320f;
    // v5.3 하단 장대 기차 기관차·승강장 리본·화차 연결 슬롯
    [SerializeField] TextMeshProUGUI platformRibbonText;
    [SerializeField] TextMeshProUGUI locoConsistText;
    [SerializeField] TextMeshProUGUI locoYieldText;
    [SerializeField] TextMeshProUGUI locoCargoCountText;
    [SerializeField] Button addWagonSlotButton;
    [SerializeField] RectTransform addWagonSlotRect;
    [SerializeField] TextMeshProUGUI addWagonSlotSubText;

    IReadOnlyList<PuzzleInventory> wagons = Array.Empty<PuzzleInventory>();
    int selectedIndex;
    int? hoveredIndex;
    PuzzleItemDefinition fitFocusDefinition;
    int lastSelectedForScroll = -1;
    Canvas rootCanvas;
    int? draggingWagonIndex;
    PuzzleInventory draggingWagon;
    Vector2 draggingScreenPos;
    int lastPoolStart = -1;
    int? tooltipHoveredIndex;

    public event Action<int> WagonSelected;
    public event Action<int, int> WagonReordered;
    public event Action<int, Vector2> WagonDraggedOutside;
    public event Action<int, Vector2> WagonDragEndedOutside;
    public event Action<int, Vector2> WagonHovered;
    public event Action WagonHoverEnded;
    public event Action AddWagonRequested;

    float CarStride => (horizontalLayout ? carWidth : carHeight) + carSpacing;
    Camera EventCamera => rootCanvas && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? rootCanvas.worldCamera : null;

    void Awake()
    {
        var c = GetComponentInParent<Canvas>();
        rootCanvas = c ? c.rootCanvas : null;
    }

    void OnEnable()
    {
        if (scrollRect)
        {
            scrollRect.onValueChanged.AddListener(OnScrollChanged);
        }
        if (scrollUpButton)
        {
            scrollUpButton.onClick.AddListener(ScrollUp);
        }
        if (scrollDownButton)
        {
            scrollDownButton.onClick.AddListener(ScrollDown);
        }
        if (addWagonSlotButton)
        {
            addWagonSlotButton.onClick.AddListener(OnAddWagonClicked);
        }
        if (carPool != null)
        {
            for (int i = 0; i < carPool.Length; i++)
            {
                if (carPool[i])
                {
                    carPool[i].Selected += OnCarSelected;
                    carPool[i].MoveRequested += OnCarMoveRequested;
                    carPool[i].DragStarted += OnCarDragStarted;
                    carPool[i].Dragged += OnCarDragged;
                    carPool[i].DragEnded += OnCarDragEnded;
                    carPool[i].Hovered += OnCarHovered;
                    carPool[i].HoverEnded += OnCarHoverEnded;
                }
            }
        }
        HideInsertionLine();
        GameEvents.PuzzleActionCommitted += OnPuzzleActionCommitted;
        GameEvents.TradeCompleted += OnTradeCompleted;
        GameEvents.CityArrived += OnCityArrived;
        GameEvents.TimeAdvanced += OnTimeAdvanced;
    }

    void OnDisable()
    {
        if (scrollRect)
        {
            scrollRect.onValueChanged.RemoveListener(OnScrollChanged);
        }
        if (scrollUpButton)
        {
            scrollUpButton.onClick.RemoveListener(ScrollUp);
        }
        if (scrollDownButton)
        {
            scrollDownButton.onClick.RemoveListener(ScrollDown);
        }
        if (addWagonSlotButton)
        {
            addWagonSlotButton.onClick.RemoveListener(OnAddWagonClicked);
        }
        if (carPool != null)
        {
            for (int i = 0; i < carPool.Length; i++)
            {
                if (carPool[i])
                {
                    carPool[i].Selected -= OnCarSelected;
                    carPool[i].MoveRequested -= OnCarMoveRequested;
                    carPool[i].DragStarted -= OnCarDragStarted;
                    carPool[i].Dragged -= OnCarDragged;
                    carPool[i].DragEnded -= OnCarDragEnded;
                    carPool[i].Hovered -= OnCarHovered;
                    carPool[i].HoverEnded -= OnCarHoverEnded;
                }
            }
        }
        OnCarHoverEnded();
        draggingWagonIndex = null;
        draggingWagon = null;
        lastPoolStart = -1;
        HideInsertionLine();
        GameEvents.PuzzleActionCommitted -= OnPuzzleActionCommitted;
        GameEvents.TradeCompleted -= OnTradeCompleted;
        GameEvents.CityArrived -= OnCityArrived;
        GameEvents.TimeAdvanced -= OnTimeAdvanced;
    }

    public void SetFitHighlightItem(PuzzleItemDefinition _definition)
    {
        if (fitFocusDefinition == _definition)
        {
            return;
        }
        fitFocusDefinition = _definition;
        UpdateVirtualPool(true);
    }

    public void Refresh(IReadOnlyList<PuzzleInventory> _wagons, int _selectedIndex, int? _hoveredIndex = null)
    {
        wagons = _wagons ?? Array.Empty<PuzzleInventory>();
        selectedIndex = _selectedIndex;
        hoveredIndex = _hoveredIndex;

        UpdateContentExtent();
        ClampScrollPosition();
        if (selectedIndex != lastSelectedForScroll)
        {
            if (EnsureIndexVisible(selectedIndex))
            {
                lastSelectedForScroll = selectedIndex;
            }
        }
        UpdateVirtualPool(true);
        UpdateScrollIndicators();
        UpdateLocomotiveAndRibbon();
    }

    void UpdateLocomotiveAndRibbon()
    {
        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        int count = wagons != null ? wagons.Count : 0;
        int maxCount = session != null ? session.MaxWagonCount : count;
        if (locoConsistText)
        {
            locoConsistText.text = $"{count}/{maxCount}량";
        }
        if (locoYieldText)
        {
            decimal gain = 0m;
            if (wagons != null)
            {
                for (int i = 0; i < wagons.Count; i++)
                {
                    gain += wagons[i].SettlementGain;
                }
            }
            long rounded = Decimal.ToInt64(Decimal.Round(gain, 0, MidpointRounding.AwayFromZero));
            locoYieldText.text = $"+{rounded:N0}$";
        }
        if (locoCargoCountText)
        {
            int bundles = 0;
            if (wagons != null)
            {
                for (int i = 0; i < wagons.Count; i++)
                {
                    bundles += wagons[i].Placements.Count;
                }
            }
            locoCargoCountText.text = $"{bundles}묶음";
        }
        if (platformRibbonText && session?.CityData != null)
        {
            platformRibbonText.text = $"{session.CityData.displayName} 1번 승강장 정차 중 · 화차 클릭 전환 · 드래그 또는 ◀▶로 편성 순서 변경";
        }
        if (addWagonSlotRect)
        {
            bool canAdd = horizontalLayout && session != null && count < maxCount;
            addWagonSlotRect.gameObject.SetActive(canAdd);
            if (canAdd)
            {
                addWagonSlotRect.anchoredPosition = new Vector2(topPadding + count * CarStride, addWagonSlotRect.anchoredPosition.y);
                if (addWagonSlotSubText)
                {
                    bool hasShop = session.WagonProductsHere != null && session.WagonProductsHere.Count > 0;
                    addWagonSlotSubText.text = hasShop ? "화차고 열기 (3)" : "역사 · 화차고";
                }
            }
        }
    }

    void Update()
    {
        if (!draggingWagonIndex.HasValue || !viewport || !content)
        {
            return;
        }
        if (!RectTransformUtility.RectangleContainsScreenPoint(viewport, draggingScreenPos, EventCamera))
        {
            return;
        }
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, draggingScreenPos, EventCamera, out var local))
        {
            return;
        }

        Rect vpRect = viewport.rect;
        float delta = 0f;
        if (horizontalLayout)
        {
            float distLeft = local.x - vpRect.xMin;
            float distRight = vpRect.xMax - local.x;
            if (distLeft >= 0f && distLeft < dragAutoScrollZone)
                delta = dragAutoScrollSpeed * Time.unscaledDeltaTime;
            else if (distRight >= 0f && distRight < dragAutoScrollZone)
                delta = -dragAutoScrollSpeed * Time.unscaledDeltaTime;

            if (!Mathf.Approximately(delta, 0f))
            {
                float maxScroll = Mathf.Max(0f, content.sizeDelta.x - vpRect.width);
                float nextX = Mathf.Clamp(content.anchoredPosition.x + delta, -maxScroll, 0f);
                content.anchoredPosition = new Vector2(nextX, content.anchoredPosition.y);
                UpdateVirtualPool();
                UpdateScrollIndicators();
                if (TryGetInsertionIndexAtScreenPosition(draggingScreenPos, out int ins))
                {
                    ShowInsertionLine(ins);
                }
            }
            return;
        }

        float distTop = vpRect.yMax - local.y;
        float distBottom = local.y - vpRect.yMin;
        if (distTop >= 0f && distTop < dragAutoScrollZone)
        {
            delta = -dragAutoScrollSpeed * Time.unscaledDeltaTime;
        }
        else if (distBottom >= 0f && distBottom < dragAutoScrollZone)
        {
            delta = dragAutoScrollSpeed * Time.unscaledDeltaTime;
        }

        if (!Mathf.Approximately(delta, 0f))
        {
            float maxScroll = Mathf.Max(0f, content.sizeDelta.y - vpRect.height);
            float nextY = Mathf.Clamp(content.anchoredPosition.y + delta, 0f, maxScroll);
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, nextY);
            UpdateVirtualPool();
            UpdateScrollIndicators();
            if (TryGetInsertionIndexAtScreenPosition(draggingScreenPos, out int ins))
            {
                ShowInsertionLine(ins);
            }
        }
    }

    public bool TryGetInsertionIndexAtScreenPosition(Vector2 _screenPosition, out int _insertionIndex)
    {
        _insertionIndex = 0;
        if (!viewport || !content ||
            !RectTransformUtility.RectangleContainsScreenPoint(viewport, _screenPosition, EventCamera))
        {
            return false;
        }
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(content, _screenPosition, EventCamera, out var local))
        {
            return false;
        }

        int count = wagons != null ? wagons.Count : 0;
        int idx = 0;
        if (horizontalLayout)
        {
            // 가로 모드 content는 pivot(0, 0.5) 또는 (0, 1)이므로 오른쪽으로 갈수록 local.x가 증가한다.
            float distFromLeft = Mathf.Max(0f, local.x);
            for (int i = 0; i < count; i++)
            {
                float mid = topPadding + i * CarStride + carWidth * 0.5f;
                if (distFromLeft > mid)
                {
                    idx = i + 1;
                }
            }
        }
        else
        {
            // content는 pivot(0, 1)이므로 아래로 내려갈수록 local.y가 음수다.
            float distFromTop = Mathf.Max(0f, -local.y);
            for (int i = 0; i < count; i++)
            {
                float mid = topPadding + i * CarStride + carHeight * 0.5f;
                if (distFromTop > mid)
                {
                    idx = i + 1;
                }
            }
        }
        _insertionIndex = Mathf.Clamp(idx, 0, count);
        return true;
    }

    public void ShowInsertionLine(int _insertionIndex)
    {
        if (!insertionLine || !content)
        {
            return;
        }
        int count = wagons != null ? wagons.Count : 0;
        int clamped = Mathf.Clamp(_insertionIndex, 0, count);
        var rt = insertionLine.rectTransform;
        if (horizontalLayout)
        {
            float x = topPadding + clamped * CarStride - carSpacing * 0.5f;
            if (clamped == 0) x = Mathf.Max(3f, topPadding * 0.5f);
            rt.anchoredPosition = new Vector2(x, rt.anchoredPosition.y);
        }
        else
        {
            float y = -(topPadding + clamped * CarStride - carSpacing * 0.5f);
            if (clamped == 0)
            {
                y = -Mathf.Max(2f, topPadding * 0.5f);
            }
            rt.anchoredPosition = new Vector2(0f, y);
        }
        insertionLine.transform.SetAsLastSibling();
        if (!insertionLine.gameObject.activeSelf)
        {
            insertionLine.gameObject.SetActive(true);
        }
    }

    public void HideInsertionLine()
    {
        if (insertionLine && insertionLine.gameObject.activeSelf)
        {
            insertionLine.gameObject.SetActive(false);
        }
    }

    void OnCarDragStarted(int _wagonIndex, PointerEventData _eventData)
    {
        OnCarHoverEnded();
        draggingWagonIndex = _wagonIndex;
        draggingWagon = (wagons != null && _wagonIndex >= 0 && _wagonIndex < wagons.Count)
            ? wagons[_wagonIndex]
            : null;
        draggingScreenPos = _eventData.position;
        if (TryGetInsertionIndexAtScreenPosition(draggingScreenPos, out int ins))
        {
            ShowInsertionLine(ins);
        }
    }

    int ResolveDraggingWagonIndex(int _fallbackIndex)
    {
        if (draggingWagon != null && wagons != null)
        {
            for (int i = 0; i < wagons.Count; i++)
            {
                if (ReferenceEquals(wagons[i], draggingWagon))
                {
                    return i;
                }
            }
            return -1;
        }
        return draggingWagonIndex ?? _fallbackIndex;
    }

    void OnCarDragged(int _wagonIndex, PointerEventData _eventData)
    {
        int sourceIndex = ResolveDraggingWagonIndex(_wagonIndex);
        if (sourceIndex < 0)
        {
            return;
        }
        draggingWagonIndex = sourceIndex;
        draggingScreenPos = _eventData.position;
        if (TryGetInsertionIndexAtScreenPosition(draggingScreenPos, out int ins))
        {
            ShowInsertionLine(ins);
        }
        else
        {
            HideInsertionLine();
        }
        WagonDraggedOutside?.Invoke(sourceIndex, draggingScreenPos);
    }

    void OnCarDragEnded(int _wagonIndex, PointerEventData _eventData)
    {
        int sourceIndex = ResolveDraggingWagonIndex(_wagonIndex);
        draggingWagonIndex = null;
        draggingWagon = null;
        HideInsertionLine();
        if (sourceIndex < 0 || wagons == null || sourceIndex >= wagons.Count)
        {
            WagonDraggedOutside?.Invoke(-1, _eventData.position);
            return;
        }
        if (TryGetInsertionIndexAtScreenPosition(_eventData.position, out int ins))
        {
            int count = wagons.Count;
            int target = ins > sourceIndex ? ins - 1 : ins;
            target = Mathf.Clamp(target, 0, Mathf.Max(0, count - 1));
            if (target != sourceIndex)
            {
                WagonReordered?.Invoke(sourceIndex, target);
            }
            WagonDraggedOutside?.Invoke(-1, _eventData.position);
            return;
        }
        WagonDragEndedOutside?.Invoke(sourceIndex, _eventData.position);
    }

    public bool TryGetWagonAtScreenPosition(Vector2 _screenPosition, out int _wagonIndex)
    {
        if (viewport && !RectTransformUtility.RectangleContainsScreenPoint(viewport, _screenPosition, EventCamera))
        {
            _wagonIndex = -1;
            return false;
        }
        if (carPool != null)
        {
            for (int i = 0; i < carPool.Length; i++)
            {
                var car = carPool[i];
                if (car && car.gameObject.activeInHierarchy && car.BoundWagonIndex >= 0 &&
                    RectTransformUtility.RectangleContainsScreenPoint(car.RectTransform, _screenPosition, EventCamera))
                {
                    _wagonIndex = car.BoundWagonIndex;
                    return true;
                }
            }
        }
        _wagonIndex = -1;
        return false;
    }

    public bool EnsureIndexVisible(int _index)
    {
        if (!viewport || !content || _index < 0 || _index >= wagons.Count)
        {
            return false;
        }
        if (horizontalLayout)
        {
            float vw = viewport.rect.width;
            if (vw <= 0.5f) return false;
            float cw = content.sizeDelta.x;
            if (cw <= vw + 0.5f)
            {
                content.anchoredPosition = new Vector2(0f, content.anchoredPosition.y);
                return true;
            }
            float itemLeft = topPadding + _index * CarStride;
            float itemRight = itemLeft + carWidth;
            float scrollX = Mathf.Max(0f, -content.anchoredPosition.x);
            float maxScroll = Mathf.Max(0f, cw - vw);
            if (itemLeft < scrollX) scrollX = itemLeft - topPadding;
            else if (itemRight > scrollX + vw) scrollX = itemRight - vw + bottomPadding;
            content.anchoredPosition = new Vector2(-Mathf.Clamp(scrollX, 0f, maxScroll), content.anchoredPosition.y);
            return true;
        }
        float vh = viewport.rect.height;
        if (vh <= 0.5f)
        {
            return false;
        }
        float ch = content.sizeDelta.y;
        if (ch <= vh + 0.5f)
        {
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, 0f);
            return true;
        }

        float itemTop = topPadding + _index * CarStride;
        float itemBottom = itemTop + carHeight;
        float scrollY = content.anchoredPosition.y;
        float maxScrollY = Mathf.Max(0f, ch - vh);

        if (itemTop < scrollY)
        {
            scrollY = itemTop - topPadding;
        }
        else if (itemBottom > scrollY + vh)
        {
            scrollY = itemBottom - vh + bottomPadding;
        }
        content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Clamp(scrollY, 0f, maxScrollY));
        return true;
    }

    void ClampScrollPosition()
    {
        if (!viewport || !content)
        {
            return;
        }
        if (horizontalLayout)
        {
            float maxScrollX = Mathf.Max(0f, content.sizeDelta.x - viewport.rect.width);
            float clampedX = Mathf.Clamp(content.anchoredPosition.x, -maxScrollX, 0f);
            content.anchoredPosition = new Vector2(clampedX, content.anchoredPosition.y);
            return;
        }
        float maxScroll = Mathf.Max(0f, content.sizeDelta.y - viewport.rect.height);
        float clamped = Mathf.Clamp(content.anchoredPosition.y, 0f, maxScroll);
        content.anchoredPosition = new Vector2(content.anchoredPosition.x, clamped);
    }

    void UpdateContentExtent()
    {
        if (!content || !viewport)
        {
            return;
        }
        if (horizontalLayout)
        {
            float extraSlot = addWagonSlotRect && addWagonSlotRect.gameObject.activeSelf ? (142f + carSpacing) : 0f;
            float totalW = wagons.Count > 0
                ? topPadding + wagons.Count * CarStride - carSpacing + extraSlot + bottomPadding
                : viewport.rect.width;
            float width = Mathf.Max(viewport.rect.width, totalW);
            content.sizeDelta = new Vector2(width, content.sizeDelta.y);
            return;
        }
        float total = wagons.Count > 0
            ? topPadding + wagons.Count * CarStride - carSpacing + bottomPadding
            : viewport.rect.height;
        float height = Mathf.Max(viewport.rect.height, total);
        content.sizeDelta = new Vector2(content.sizeDelta.x, height);
    }

    void UpdateVirtualPool(bool _force = false)
    {
        if (carPool == null || carPool.Length == 0 || !content)
        {
            return;
        }

        float scrollAxis = horizontalLayout
            ? Mathf.Max(0f, -content.anchoredPosition.x)
            : Mathf.Max(0f, content.anchoredPosition.y);
        int firstVisible = Mathf.Max(0, Mathf.FloorToInt((scrollAxis - topPadding) / CarStride));
        int maxStart = Mathf.Max(0, wagons.Count - carPool.Length);
        int start = Mathf.Min(firstVisible, maxStart);
        if (!_force && start == lastPoolStart)
        {
            return;
        }
        lastPoolStart = start;

        for (int i = 0; i < carPool.Length; i++)
        {
            var car = carPool[i];
            if (!car)
            {
                continue;
            }
            int wagonIdx = start + i;
            if (wagonIdx < wagons.Count)
            {
                var rt = car.RectTransform;
                if (horizontalLayout)
                {
                    rt.anchoredPosition = new Vector2(topPadding + wagonIdx * CarStride, rt.anchoredPosition.y);
                }
                else
                {
                    rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -(topPadding + wagonIdx * CarStride));
                }
                var wagon = wagons[wagonIdx];
                bool fitGlow = fitFocusDefinition != null && wagon.Fit != null && !wagon.Fit.allCargo &&
                    PuzzleInventoryValuation.Fits(wagon.Fit, fitFocusDefinition);
                car.Bind(wagon, wagonIdx, wagonIdx == selectedIndex, hoveredIndex == wagonIdx, wagons.Count, fitGlow);
            }
            else
            {
                car.Unbind();
            }
        }
    }

    void UpdateScrollIndicators()
    {
        if (!viewport || !content)
        {
            return;
        }
        bool canPrev;
        bool canNext;
        if (horizontalLayout)
        {
            float vw = viewport.rect.width;
            float cw = content.sizeDelta.x;
            float scrollX = -content.anchoredPosition.x;
            canPrev = scrollX > 2f;
            canNext = cw > vw + 2f && scrollX < cw - vw - 2f;
        }
        else
        {
            float vh = viewport.rect.height;
            float ch = content.sizeDelta.y;
            float scrollY = content.anchoredPosition.y;
            canPrev = scrollY > 2f;
            canNext = ch > vh + 2f && scrollY < ch - vh - 2f;
        }

        if (topFade) topFade.enabled = canPrev;
        if (bottomFade) bottomFade.enabled = canNext;
        if (scrollUpButton) scrollUpButton.interactable = canPrev;
        if (scrollDownButton) scrollDownButton.interactable = canNext;
    }

    void OnScrollChanged(Vector2 _pos)
    {
        UpdateVirtualPool(true);
        UpdateScrollIndicators();
    }

    void ScrollUp()
    {
        if (!content || !viewport) return;
        if (horizontalLayout)
        {
            float next = Mathf.Min(0f, content.anchoredPosition.x + CarStride);
            content.anchoredPosition = new Vector2(next, content.anchoredPosition.y);
        }
        else
        {
            float next = Mathf.Max(0f, content.anchoredPosition.y - CarStride);
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, next);
        }
        UpdateVirtualPool(true);
        UpdateScrollIndicators();
    }

    void ScrollDown()
    {
        if (!content || !viewport) return;
        if (horizontalLayout)
        {
            float maxScroll = Mathf.Max(0f, content.sizeDelta.x - viewport.rect.width);
            float next = Mathf.Max(-maxScroll, content.anchoredPosition.x - CarStride);
            content.anchoredPosition = new Vector2(next, content.anchoredPosition.y);
        }
        else
        {
            float maxScroll = Mathf.Max(0f, content.sizeDelta.y - viewport.rect.height);
            float next = Mathf.Min(maxScroll, content.anchoredPosition.y + CarStride);
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, next);
        }
        UpdateVirtualPool(true);
        UpdateScrollIndicators();
    }

    void OnCarSelected(int _index)
    {
        WagonSelected?.Invoke(_index);
    }

    void OnCarMoveRequested(int _from, int _to)
    {
        if (wagons == null || _from < 0 || _to < 0 || _from >= wagons.Count || _to >= wagons.Count || _from == _to)
        {
            return;
        }
        WagonReordered?.Invoke(_from, _to);
    }

    void OnAddWagonClicked()
    {
        AddWagonRequested?.Invoke();
    }

    void OnCarHovered(int _index, Vector2 _screenPos)
    {
        if (draggingWagonIndex.HasValue || wagons == null || _index < 0 || _index >= wagons.Count)
        {
            OnCarHoverEnded();
            return;
        }
        tooltipHoveredIndex = _index;
        WagonHovered?.Invoke(_index, _screenPos);
    }

    void OnCarHoverEnded()
    {
        if (!tooltipHoveredIndex.HasValue)
        {
            return;
        }
        tooltipHoveredIndex = null;
        WagonHoverEnded?.Invoke();
    }

    void RefreshFromService()
    {
        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (session != null)
        {
            Refresh(session.TrainWagons, session.CurrentWagonIndex, hoveredIndex);
        }
    }

    void OnPuzzleActionCommitted(GameEvents.PuzzleActionInfo _info) => RefreshFromService();
    void OnTradeCompleted(GameEvents.TradeInfo _info) => RefreshFromService();
    void OnCityArrived(GameEvents.CityArrivalInfo _info) => RefreshFromService();
    void OnTimeAdvanced(GameEvents.TimeAdvanceInfo _info) => RefreshFromService();
}
