using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// S4: 5탭(지도/소문/의뢰/숙련/상성표) 통합 수첩 부동 창(16, 128, 522, 928).
[DisallowMultipleComponent]
public sealed class NotebookWindowView : MonoBehaviour
{
    public enum NotebookWindowTab
    {
        Map = 0,
        Rumors = 1,
        Quests = 2,
        Proficiency = 3,
        Synergy = 4
    }

    [SerializeField] FloatingWindow floatingWindow;
    [SerializeField] TextMeshProUGUI titleText;
    [SerializeField] Button[] tabButtons;
    [SerializeField] TextMeshProUGUI[] tabLabels;
    [SerializeField] Image[] tabUnderlines;
    [SerializeField] GameObject mapTabContent;
    [SerializeField] GameObject textTabsContent;
    [SerializeField] GameObject synergyTabContent;
    [SerializeField] PuzzleTradeNotebookView embeddedNotebookView;
    [SerializeField] PuzzleTradeNotebookPresenter embeddedNotebookPresenter;
    [SerializeField] PuzzleMapView embeddedMapView;
    [SerializeField] PuzzleMapPresenter embeddedMapPresenter;
    [SerializeField] PuzzleSynergyChartView embeddedSynergyView;
    [SerializeField] RectTransform mapViewport;
    [SerializeField] MapDestinationPinView[] pinPool;
    [SerializeField] TextMeshProUGUI pinOverflowLabel;
    [SerializeField] UIPalette palette;

    readonly List<(PuzzleMapNodeView node, MapDestinationPinView pin)> activePins = new();
    readonly List<Rect> placedPinRects = new();
    readonly List<(int index, Vector2 nodePos)> pinLayoutWork = new();
    NotebookWindowTab currentTab = NotebookWindowTab.Map;
    PuzzleItemDefinition lastCargoDef;
    decimal lastCargoValue;
    bool lastCargoOnTrain;
    int? lastCargoInstanceId;

    public FloatingWindow FloatingWindow => floatingWindow;
    public NotebookWindowTab CurrentTab => currentTab;

    void Awake()
    {
        CreateMapExpandButton();
        ApplyMapDetailVisibility();
        DockRoutePlan();
        var navigation = embeddedMapView ? embeddedMapView.GetComponentInChildren<PuzzleMapNavigation>(true) : null;
        if (navigation)
        {
            // 빈 공간 더블클릭: 미리보기면 크게 보기, 크게 보기면 다시 미리보기.
            navigation.EmptySpaceDoubleClicked += () => SetMapExpanded(!mapExpanded);
        }
        if (tabButtons != null)
        {
            for (int i = 0; i < tabButtons.Length; i++)
            {
                int idx = i;
                if (tabButtons[i])
                {
                    tabButtons[i].onClick.AddListener(() => SelectTab((NotebookWindowTab)idx));
                }
            }
            // 화물끼리의 시너지를 없애 상성표 탭만 숨긴다(로그라이크 피벗 1단계). 의뢰 탭은 사용한다.
            int synergyTab = (int)NotebookWindowTab.Synergy;
            if (synergyTab < tabButtons.Length && tabButtons[synergyTab])
            {
                tabButtons[synergyTab].gameObject.SetActive(false);
            }
        }
    }

    void OnEnable()
    {
        GameEvents.TimeAdvanced += OnTimeAdvanced;
        GameEvents.CityArrived += OnCityArrived;
        GameEvents.TavernRumorRecorded += OnRumorRecorded;
        GameEvents.PuzzleActionCommitted += OnBoardOrTradeChanged;
        GameEvents.TradeCompleted += OnTradeCompleted;
        RefreshTabLabels();
        ApplyTabVisuals();
    }

    void OnDisable()
    {
        SetMapExpanded(false);
        GameEvents.TimeAdvanced -= OnTimeAdvanced;
        GameEvents.CityArrived -= OnCityArrived;
        GameEvents.TavernRumorRecorded -= OnRumorRecorded;
        GameEvents.PuzzleActionCommitted -= OnBoardOrTradeChanged;
        GameEvents.TradeCompleted -= OnTradeCompleted;
    }

    void LateUpdate()
    {
        FitExpandedMapFrame();
        if (activePins.Count == 0 || !mapTabContent || !mapTabContent.activeInHierarchy || !mapViewport)
        {
            return;
        }
        LayoutActivePins();
    }

    void LayoutActivePins()
    {
        placedPinRects.Clear();
        pinLayoutWork.Clear();

        RectTransform pinsParent = null;
        for (int i = 0; i < activePins.Count; i++)
        {
            var (node, pin) = activePins[i];
            if (!node || !pin || !node.gameObject.activeInHierarchy)
            {
                if (pin) pin.Hide();
                continue;
            }
            if (!pinsParent)
            {
                pinsParent = pin.transform.parent as RectTransform;
            }
            if (!pinsParent)
            {
                continue;
            }
            Vector2 nodeLocal = pinsParent.InverseTransformPoint(node.transform.position);
            pinLayoutWork.Add((i, nodeLocal));
            // 도시 노드·라벨 영역(110×26)도 겹침 회피 대상으로 등록한다.
            placedPinRects.Add(new Rect(nodeLocal.x - 55f, nodeLocal.y - 14f, 110f, 28f));
        }

        if (pinLayoutWork.Count == 0)
        {
            return;
        }

        // 아래쪽 노드부터 배치한 뒤 위로 26px씩 스태킹해 겹침을 방지한다.
        pinLayoutWork.Sort((_a, _b) =>
        {
            int cmp = _a.nodePos.y.CompareTo(_b.nodePos.y);
            return cmp != 0 ? cmp : _a.nodePos.x.CompareTo(_b.nodePos.x);
        });

        const float pinW = 180f;
        const float pinH = 22f;
        const float padX = 4f;
        const float stepY = 26f;

        for (int k = 0; k < pinLayoutWork.Count; k++)
        {
            var (idx, nodeLocal) = pinLayoutWork[k];
            var pin = activePins[idx].pin;
            float x = nodeLocal.x;
            float y = nodeLocal.y + 22f;

            for (int guard = 0; guard < 12; guard++)
            {
                var candidate = new Rect(x - pinW * 0.5f - padX, y, pinW + padX * 2f, pinH + 2f);
                bool overlaps = false;
                for (int r = 0; r < placedPinRects.Count; r++)
                {
                    if (candidate.Overlaps(placedPinRects[r]))
                    {
                        overlaps = true;
                        break;
                    }
                }
                if (!overlaps)
                {
                    break;
                }
                y += stepY;
            }

            pin.transform.position = pinsParent.TransformPoint(new Vector3(x, y, 0f));
            pin.SetLeader(Mathf.Max(0f, y - nodeLocal.y), pin.BorderColor);
            placedPinRects.Add(new Rect(x - pinW * 0.5f - padX, y, pinW + padX * 2f, pinH + 2f));
        }
    }

    public void ToggleLastTab()
    {
        if (floatingWindow && floatingWindow.IsOpen)
        {
            floatingWindow.Close();
        }
        else
        {
            OpenTab(currentTab);
        }
    }

    public void ToggleMapTab()
    {
        if (floatingWindow && floatingWindow.IsOpen && currentTab == NotebookWindowTab.Map)
        {
            floatingWindow.Close();
        }
        else
        {
            OpenTab(NotebookWindowTab.Map);
        }
    }

    public void OpenTab(PuzzleNotebookTab _tab)
    {
        NotebookWindowTab windowTab = _tab switch
        {
            PuzzleNotebookTab.Quests => NotebookWindowTab.Quests,
            PuzzleNotebookTab.Proficiency => NotebookWindowTab.Proficiency,
            PuzzleNotebookTab.Synergy => NotebookWindowTab.Synergy,
            _ => NotebookWindowTab.Rumors
        };
        OpenTab(windowTab);
    }

    public void OpenTab(NotebookWindowTab _tab)
    {
        if (floatingWindow)
        {
            floatingWindow.Open();
        }
        SelectTab(_tab);
    }

    public void SelectTab(NotebookWindowTab _tab)
    {
        // 상성표 탭은 숨겼다. 다른 경로(단축키·링크)로 열려 해도 지도로 보낸다.
        if (_tab == NotebookWindowTab.Synergy) _tab = NotebookWindowTab.Map;
        if (_tab != NotebookWindowTab.Map) SetMapExpanded(false);
        currentTab = _tab;
        bool isMap = _tab == NotebookWindowTab.Map;
        bool isSynergy = _tab == NotebookWindowTab.Synergy;
        bool isText = !isMap && !isSynergy;

        if (mapTabContent)
        {
            mapTabContent.SetActive(isMap);
        }
        if (textTabsContent)
        {
            textTabsContent.SetActive(isText);
        }
        if (synergyTabContent)
        {
            synergyTabContent.SetActive(isSynergy);
        }

        if (isMap)
        {
            if (embeddedMapPresenter)
            {
                embeddedMapPresenter.OpenFromNotebook();
            }
            RefreshDestinationPins();
        }
        else if (isSynergy)
        {
            if (embeddedSynergyView)
            {
                embeddedSynergyView.SetOpen(true);
            }
        }
        else if (embeddedNotebookView)
        {
            PuzzleNotebookTab legacyTab = _tab switch
            {
                NotebookWindowTab.Quests => PuzzleNotebookTab.Quests,
                NotebookWindowTab.Proficiency => PuzzleNotebookTab.Proficiency,
                _ => PuzzleNotebookTab.Rumors
            };
            embeddedNotebookView.SetOpen(true);
            embeddedNotebookView.SelectTabFromHost(legacyTab);
        }

        ApplyTabVisuals();
    }

    internal void FocusMap(GameEvents.MapFocusInfo _info)
    {
        OpenTab(NotebookWindowTab.Map);
        if (embeddedMapPresenter)
        {
            embeddedMapPresenter.FocusFromNotebook(_info);
        }
    }

    internal void PlanRouteFromMap(GameEvents.RoutePlanRequestInfo _info)
    {
        // 경로 계획·자동 이동을 없앴다(로그라이크 피벗 2단계·계획 10장): 지도만 열고 계획 요청은 흘린다.
        // 이웃 역 클릭 이동은 지도 화면에서 그대로 받는다(PuzzleMapPresenter).
        if (!PuzzleInventoryService.RoutePlanningEnabled)
        {
            OpenTab(NotebookWindowTab.Map);
            return;
        }
        OpenTab(NotebookWindowTab.Map);
        SetMapExpanded(true);
        if (embeddedMapPresenter)
        {
            embeddedMapPresenter.PlanRouteFromNotebook(_info);
        }
    }

    // R6: 마지막으로 선택한 화물 기준으로 지도 탭 목적지 핀을 갱신한다.
    public void SetLastSelectedCargo(PuzzleItemDefinition _definition, decimal _value, bool _itemOnTrain, int? _instanceId = null)
    {
        lastCargoDef = _definition;
        lastCargoValue = _value;
        lastCargoOnTrain = _itemOnTrain;
        lastCargoInstanceId = _definition != null ? _instanceId : null;
        if (mapTabContent && mapTabContent.activeInHierarchy)
        {
            RefreshDestinationPins();
        }
    }

    public void ClearLastSelectedCargo()
    {
        if (lastCargoDef == null && !lastCargoInstanceId.HasValue && activePins.Count == 0)
        {
            return;
        }
        lastCargoDef = null;
        lastCargoValue = 0m;
        lastCargoOnTrain = false;
        lastCargoInstanceId = null;
        RefreshDestinationPins();
    }

    public void RefreshDestinationPins()
    {
        activePins.Clear();
        if (pinOverflowLabel)
        {
            pinOverflowLabel.gameObject.SetActive(false);
        }
        if (pinPool == null)
        {
            return;
        }
        for (int i = 0; i < pinPool.Length; i++)
        {
            if (pinPool[i]) pinPool[i].Hide();
        }

        if (!mapExpanded) return;

        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (session != null)
        {
            SyncLastSelectedCargo(session);
        }
        if (lastCargoDef == null || !embeddedMapView || !mapViewport || session == null)
        {
            return;
        }

        var pal = palette ? palette : Resources.Load<UIPalette>("UI/UIPalette");
        var destinations = session.LensDestinations(lastCargoDef, lastCargoValue, lastCargoOnTrain);
        int pinIdx = 0;
        int overflowCount = 0;
        for (int i = 0; i < destinations.Count; i++)
        {
            var dest = destinations[i];
            // 안개를 없앤 지금은 지도에 있는 역은 모두 안다. 운임조차 없는 후보는 표식을 달지 않는다.
            if (dest.Level == PuzzleLensLevel.Unknown)
            {
                continue;
            }
            var node = Array.Find(embeddedMapView.Nodes,
                _n => _n && string.Equals(_n.CityId, dest.CityId, StringComparison.Ordinal));
            if (!node || !node.gameObject.activeInHierarchy)
            {
                continue;
            }
            if (pinIdx >= pinPool.Length)
            {
                overflowCount++;
                continue;
            }

            // 견적이 계산된 역(방문·이웃)은 금액을, 그 외는 소문 문구를 표식에 쓴다.
            bool quoted = dest.Level == PuzzleLensLevel.Visited || dest.Level == PuzzleLensLevel.Neighbor;
            string text = quoted
                ? Presentation.NotebookMapPinVisited(dest.SellPercent ?? 100, dest.Quote, dest.Fare)
                : Presentation.NotebookMapPinRumor(dest.RumorMessage, dest.Fare);

            var pin = pinPool[pinIdx++];
            Color bgCol = pal ? pal.Panel : new Color(0.06f, 0.09f, 0.14f, 0.96f);
            Color borderCol = quoted
                ? (pal ? pal.GoldAccent : Color.yellow)
                : (pal ? pal.BorderBright : Color.cyan);
            Color textCol = pal ? pal.Text : Color.white;

            pin.Show(text, bgCol, borderCol, textCol);
            activePins.Add((node, pin));
        }

        LayoutActivePins();

        if (overflowCount > 0 && pinOverflowLabel)
        {
            pinOverflowLabel.text = Presentation.NotebookMapPinOverflow(overflowCount);
            pinOverflowLabel.gameObject.SetActive(true);
        }
    }

    void SyncLastSelectedCargo(PuzzleInventoryService _session)
    {
        if (!lastCargoInstanceId.HasValue || lastCargoDef == null)
        {
            return;
        }

        int targetId = lastCargoInstanceId.Value;
        var wagons = _session.TrainWagons;
        if (wagons != null)
        {
            for (int w = 0; w < wagons.Count; w++)
            {
                var wagon = wagons[w];
                if (wagon != null && wagon.TryGetPlacement(targetId, out var trainPlacement))
                {
                    lastCargoDef = trainPlacement.Definition;
                    lastCargoValue = trainPlacement.FreshnessAdjustedValue;
                    lastCargoOnTrain = true;
                    return;
                }
            }
        }

        if (_session.Market != null && _session.Market.TryGetPlacement(targetId, out var marketPlacement))
        {
            lastCargoDef = marketPlacement.Definition;
            lastCargoValue = marketPlacement.FreshnessAdjustedValue;
            lastCargoOnTrain = false;
            return;
        }

        lastCargoDef = null;
        lastCargoValue = 0m;
        lastCargoOnTrain = false;
        lastCargoInstanceId = null;
    }

    void RefreshTabLabels()
    {
        if (titleText) titleText.text = Presentation.NotebookTitle;
        if (tabLabels == null || tabLabels.Length < 5) return;
        if (tabLabels[0]) tabLabels[0].text = Presentation.NotebookTabMap;
        if (tabLabels[1]) tabLabels[1].text = Presentation.RumorLogRumorTab;
        if (tabLabels[2]) tabLabels[2].text = Presentation.RumorLogQuestTab;
        if (tabLabels[3]) tabLabels[3].text = Presentation.RumorLogProficiencyTab;
        if (tabLabels[4]) tabLabels[4].text = Presentation.RumorLogSynergyTab;
    }

    void ApplyTabVisuals()
    {
        var pal = palette ? palette : Resources.Load<UIPalette>("UI/UIPalette");
        if (tabButtons == null) return;
        for (int i = 0; i < tabButtons.Length; i++)
        {
            bool selected = i == (int)currentTab;
            if (tabButtons[i] && tabButtons[i].targetGraphic is Image bg)
            {
                bg.color = selected
                    ? (pal ? pal.Panel2 : new Color(0.08f, 0.13f, 0.20f, 1f))
                    : (pal ? pal.Panel : new Color(0.06f, 0.09f, 0.14f, 1f));
            }
            if (tabLabels != null && i < tabLabels.Length && tabLabels[i])
            {
                tabLabels[i].color = selected
                    ? (pal ? pal.GoldAccent : Color.yellow)
                    : (pal ? pal.TextSub : Color.gray);
            }
            if (tabUnderlines != null && i < tabUnderlines.Length && tabUnderlines[i])
            {
                tabUnderlines[i].enabled = selected;
                if (pal) tabUnderlines[i].color = pal.GoldAccent;
            }
        }
    }

    void OnTimeAdvanced(GameEvents.TimeAdvanceInfo _info)
    {
        if (mapTabContent && mapTabContent.activeInHierarchy) RefreshDestinationPins();
    }

    void OnCityArrived(GameEvents.CityArrivalInfo _info)
    {
        if (mapTabContent && mapTabContent.activeInHierarchy) RefreshDestinationPins();
    }

    void OnRumorRecorded(GameEvents.TavernRumorInfo _info)
    {
        if (mapTabContent && mapTabContent.activeInHierarchy) RefreshDestinationPins();
    }

    void OnBoardOrTradeChanged(GameEvents.PuzzleActionInfo _info)
    {
        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (session != null) SyncLastSelectedCargo(session);
        if (mapTabContent && mapTabContent.activeInHierarchy) RefreshDestinationPins();
    }

    void OnTradeCompleted(GameEvents.TradeInfo _info)
    {
        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (session != null) SyncLastSelectedCargo(session);
        if (mapTabContent && mapTabContent.activeInHierarchy) RefreshDestinationPins();
    }

    // Keep one map/presenter alive so expanding preserves route selection and travel.
    readonly List<MapRectState> compactMapRects = new();
    RectTransform expandedMapLayer;
    RectTransform expandedMapFrame;
    Transform compactMapParent;
    int compactMapSibling;
    Button mapExpandButton;
    bool mapExpanded;
    GridLayoutGroup mapLegendGrid;
    int compactLegendColumns;
    PuzzleItemTooltipView expandedTownTooltip;
    Transform townTooltipParent;

    const float ROUTE_PLAN_MARGIN = 8f;

    // 경로 계획 카드는 미리보기·크게 보기 모두 지도 화면 우하단에 고정한다.
    void DockRoutePlan()
    {
        var routePlan = embeddedMapView ? embeddedMapView.GetComponentInChildren<PuzzleRoutePlanView>(true) : null;
        if (routePlan)
        {
            routePlan.DockPanelBottomRight(ROUTE_PLAN_MARGIN);
        }
    }

    void ApplyMapDetailVisibility()
    {
        if (!embeddedMapView) return;
        // Keep presenters active so route/travel state continues updating while compact.
        foreach (var rt in embeddedMapView.GetComponentsInChildren<RectTransform>(true))
        {
            // 경로 계획(RoutePlan)은 미리보기에서도 지도 우하단에 보인다(계획이 없으면 뷰가 스스로 숨긴다).
            if (rt.name != "MapTravelPanel" &&
                rt.name != "MapTradePreferences" && rt.name != "CityQuestInformation") continue;
            var group = rt.GetComponent<CanvasGroup>();
            // Unity's missing-component objects can compare equal to null without being CLR null.
            // Use Unity's existence check rather than ?? before accessing native properties.
            if (!group) group = rt.gameObject.AddComponent<CanvasGroup>();
            group.alpha = mapExpanded ? 1f : 0f;
            group.blocksRaycasts = mapExpanded;
            group.interactable = mapExpanded;
        }
    }

    struct MapRectState
    {
        public RectTransform rect;
        public Vector2 min, max, pivot, position, size;
        public MapRectState(RectTransform value)
        {
            rect = value;
            min = value.anchorMin; max = value.anchorMax; pivot = value.pivot;
            position = value.anchoredPosition; size = value.sizeDelta;
        }
        public void Restore()
        {
            if (!rect) return;
            rect.anchorMin = min; rect.anchorMax = max; rect.pivot = pivot;
            rect.anchoredPosition = position; rect.sizeDelta = size;
        }
    }

    void CreateMapExpandButton()
    {
        if (!mapViewport || !mapTabContent) return;
        var buttonObject = new GameObject("ExpandMap", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.layer = gameObject.layer;
        buttonObject.transform.SetParent(mapTabContent.transform, false);
        var rect = (RectTransform)buttonObject.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.anchoredPosition = new Vector2(-12f, -10f);
        rect.sizeDelta = new Vector2(40f, 40f);
        var btnImg = buttonObject.GetComponent<Image>();
        btnImg.color = new Color(0.15f, 0.31f, 0.31f, 1f);
        var btnOutline = buttonObject.AddComponent<Outline>();
        btnOutline.effectColor = new Color(0.82f, 0.63f, 0.29f, 1f);
        btnOutline.effectDistance = new Vector2(2f, -2f);
        mapExpandButton = buttonObject.GetComponent<Button>();
        mapExpandButton.onClick.AddListener(OnMapExpandOrCloseClicked);

        // X 닫기 아이콘 (확대 노선도에서 직관적 닫기 버튼, 폰트 글리프에 의존하지 않음)
        AddArrowStroke(rect, Vector2.zero, new Vector2(20f, 3f), 45f);
        AddArrowStroke(rect, Vector2.zero, new Vector2(20f, 3f), -45f);
    }

    void OnMapExpandOrCloseClicked()
    {
        if (mapExpanded)
        {
            var workspace = SceneServices.Find<BelleWorkspaceController>(gameObject.scene);
            if (workspace)
            {
                workspace.CloseMapOverlay();
                return;
            }
            SetMapExpanded(false);
            if (floatingWindow && floatingWindow.IsOpen)
            {
                floatingWindow.SetOpen(false, false);
            }
            return;
        }
        SetMapExpanded(true);
    }

    void AddArrowStroke(RectTransform parent, Vector2 position, Vector2 size, float angle)
    {
        var stroke = new GameObject("Arrow", typeof(RectTransform), typeof(Image));
        stroke.layer = gameObject.layer;
        stroke.transform.SetParent(parent, false);
        var rt = (RectTransform)stroke.transform;
        rt.anchoredPosition = position; rt.sizeDelta = size;
        rt.localRotation = Quaternion.Euler(0f, 0f, angle);
        var image = stroke.GetComponent<Image>();
        image.color = new Color(0.95f, 0.80f, 0.45f);
        image.raycastTarget = false;
    }

    public bool IsMapExpanded => mapExpanded;

    CanvasGroup shellCanvasGroup;

    void SetShellVisible(bool _visible)
    {
        if (!shellCanvasGroup)
        {
            shellCanvasGroup = GetComponent<CanvasGroup>();
            if (!shellCanvasGroup) shellCanvasGroup = gameObject.AddComponent<CanvasGroup>();
        }
        shellCanvasGroup.alpha = _visible ? 1f : 0f;
        shellCanvasGroup.blocksRaycasts = _visible;
        shellCanvasGroup.interactable = _visible;
    }

    public void SetMapExpanded(bool expanded)
    {
        if (mapExpanded == expanded || !mapTabContent) return;
        if (expanded)
        {
            var canvas = GetComponentInParent<Canvas>();
            if (!canvas) return;
            compactMapParent = mapTabContent.transform.parent;
            compactMapSibling = mapTabContent.transform.GetSiblingIndex();
            compactMapRects.Clear();
            compactMapRects.Add(new MapRectState((RectTransform)mapTabContent.transform));
            var layer = new GameObject("ExpandedNotebookMap", typeof(RectTransform), typeof(Image));
            layer.layer = gameObject.layer;
            expandedMapLayer = (RectTransform)layer.transform;
            expandedMapLayer.SetParent(canvas.transform, false);
            // v5.3: 상단 794px 영역을 깔끔하게 덮어 상단 HUD 삐져나옴을 막고, 하단 286px 긴 2D 기차 무대는 계속 보이게 한다.
            expandedMapLayer.anchorMin = new Vector2(0f, 286f / 1080f);
            expandedMapLayer.anchorMax = Vector2.one;
            expandedMapLayer.offsetMin = expandedMapLayer.offsetMax = Vector2.zero;
            layer.GetComponent<Image>().color = new Color(0.24f, 0.17f, 0.12f, 0.98f);
            var frame = new GameObject("MapFrame", typeof(RectTransform), typeof(Image));
            frame.layer = gameObject.layer;
            expandedMapFrame = (RectTransform)frame.transform;
            expandedMapFrame.SetParent(expandedMapLayer, false);
            expandedMapSize = ExpandedMapSize(expandedMapLayer.rect.size);
            expandedMapFrame.sizeDelta = expandedMapSize;
            frame.GetComponent<Image>().color = new Color(0.93f, 0.85f, 0.66f, 1f);
            var frameOutline = frame.AddComponent<Outline>();
            frameOutline.effectColor = new Color(0.48f, 0.31f, 0.19f, 1f);
            frameOutline.effectDistance = new Vector2(6f, -6f);
            // 내부 황동 이중 테두리 느낌의 상단 띠
            var headerBar = new GameObject("MapHeaderAccent", typeof(RectTransform), typeof(Image));
            headerBar.layer = gameObject.layer;
            var hbRt = (RectTransform)headerBar.transform;
            hbRt.SetParent(expandedMapFrame, false);
            hbRt.anchorMin = new Vector2(0f, 1f);
            hbRt.anchorMax = new Vector2(1f, 1f);
            hbRt.pivot = new Vector2(0.5f, 1f);
            hbRt.anchoredPosition = Vector2.zero;
            hbRt.sizeDelta = new Vector2(0f, 56f);
            var hbImg = headerBar.GetComponent<Image>();
            hbImg.color = new Color(0.87f, 0.76f, 0.54f, 0.92f);
            hbImg.raycastTarget = false;

            mapTabContent.transform.SetParent(expandedMapFrame, false);
            var content = (RectTransform)mapTabContent.transform;
            content.anchorMin = Vector2.zero; content.anchorMax = Vector2.one;
            content.offsetMin = content.offsetMax = Vector2.zero;
            // 빈 수첩 본체 창(522×928)이 하단 기관차·화차 위를 가리지 않도록 껍데기를 숨긴다.
            SetShellVisible(false);
            ApplyExpandedMapLayout();
            StyleEmbeddedMapParchment();
            ((RectTransform)mapExpandButton.transform).anchoredPosition = new Vector2(-12f, -8f);
            mapExpanded = true;
            FitExpandedMapFrame();
            foreach (var tooltip in embeddedMapView.GetComponentsInChildren<PuzzleItemTooltipView>(true))
            {
                if (tooltip.name != "TownTooltip") continue;
                expandedTownTooltip = tooltip;
                townTooltipParent = tooltip.transform.parent;
                // Tooltip positioning uses canvas coordinates, so its parent must be that canvas.
                tooltip.Close();
                tooltip.transform.SetParent(canvas.transform, false);
                break;
            }
        }
        else
        {
            if (expandedTownTooltip)
            {
                expandedTownTooltip.Close();
                expandedTownTooltip.transform.SetParent(townTooltipParent, false);
                expandedTownTooltip = null;
            }
            // Restore while still active: reparenting must not disable the travel presenter.
            mapTabContent.transform.SetParent(compactMapParent, false);
            mapTabContent.transform.SetSiblingIndex(compactMapSibling);
            foreach (var state in compactMapRects) state.Restore();
            compactMapRects.Clear();
            if (mapLegendGrid) mapLegendGrid.constraintCount = compactLegendColumns;
            if (expandedMapLayer)
            {
                expandedMapLayer.gameObject.SetActive(false);
                Destroy(expandedMapLayer.gameObject);
            }
            SetShellVisible(true);
            mapExpanded = false;
            if (mapExpandButton) ((RectTransform)mapExpandButton.transform).anchoredPosition = new Vector2(-12f, -10f);
        }
        ApplyMapDetailVisibility();
        RefreshDestinationPins();
        Canvas.ForceUpdateCanvases();
        if (embeddedMapView)
        {
            var navigation = embeddedMapView.GetComponentInChildren<PuzzleMapNavigation>(true);
            if (navigation) navigation.RefreshLayout();
        }
        if (mapExpandButton) mapExpandButton.transform.SetAsLastSibling();
    }

    // v5.3: 기존 다크 네이비 EmbeddedMap을 벨 에포크 양피지 노선도 톤으로 일관되게 전환한다.
    void StyleEmbeddedMapParchment()
    {
        if (!embeddedMapView) return;
        Color inkDark = new Color(0.14f, 0.08f, 0.04f, 1f);
        Color tealBtn = new Color(0.14f, 0.31f, 0.31f, 1f);
        Color creamTxt = new Color(1.0f, 0.96f, 0.85f, 1f);
        Color parchmentSoft = new Color(0.95f, 0.88f, 0.71f, 1f);

        foreach (var rt in embeddedMapView.GetComponentsInChildren<RectTransform>(true))
        {
            switch (rt.name)
            {
                case "MapPanel":
                    if (rt.TryGetComponent<Image>(out var mpImg)) mpImg.color = parchmentSoft;
                    break;
                case "MapSeedLabel":
                    rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
                    rt.pivot = new Vector2(1f, 1f);
                    rt.anchoredPosition = new Vector2(-68f, -10f);
                    rt.sizeDelta = new Vector2(190f, 36f);
                    if (rt.TryGetComponent<TextMeshProUGUI>(out var seedTmp))
                    {
                        seedTmp.color = inkDark;
                        seedTmp.fontSize = 15f;
                        seedTmp.fontStyle = FontStyles.Bold;
                    }
                    break;
                case "CityInformation":
                case "CityQuestInformation":
                case "ZoomPercent":
                    if (rt.TryGetComponent<TextMeshProUGUI>(out var infoTmp))
                    {
                        infoTmp.color = inkDark;
                        infoTmp.fontStyle = FontStyles.Bold;
                    }
                    break;
                case "MapLegend":
                    if (rt.TryGetComponent<Image>(out var legImg)) legImg.color = new Color(0.92f, 0.84f, 0.65f, 0.96f);
                    // 밝은 양피지 위에서 노랑·하늘·분홍·흰색 등 연한 권역 범례 글자도 선명히 읽히도록 대비 보정한다.
                    foreach (var lTxt in rt.GetComponentsInChildren<TextMeshProUGUI>(true))
                    {
                        Color c = lTxt.color;
                        float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
                        if (lum > 0.72f)
                        {
                            lTxt.color = inkDark;
                        }
                        else if (lum > 0.45f)
                        {
                            lTxt.color = new Color(c.r * 0.52f, c.g * 0.52f, c.b * 0.52f, 1f);
                        }
                        lTxt.fontStyle = FontStyles.Bold;
                    }
                    break;
                case "ZoomOut":
                case "ZoomIn":
                case "FitMap":
                case "LocateCurrent":
                    if (rt.TryGetComponent<Image>(out var btnImg)) btnImg.color = tealBtn;
                    foreach (var lbl in rt.GetComponentsInChildren<TextMeshProUGUI>(true))
                    {
                        lbl.color = creamTxt;
                        lbl.fontStyle = FontStyles.Bold;
                    }
                    break;
            }
        }

        // 확대 노선도 좌상단 벨 에포크 표제 (최초 1회)
        if (expandedMapFrame && !expandedMapFrame.Find("BelleMapTitle"))
        {
            var titleGo = new GameObject("BelleMapTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.layer = gameObject.layer;
            var tRt = (RectTransform)titleGo.transform;
            tRt.SetParent(expandedMapFrame, false);
            tRt.anchorMin = tRt.anchorMax = new Vector2(0f, 1f);
            tRt.pivot = new Vector2(0f, 1f);
            tRt.anchoredPosition = new Vector2(24f, -10f);
            tRt.sizeDelta = new Vector2(780f, 36f);
            var tmp = titleGo.GetComponent<TextMeshProUGUI>();
            if (titleText && titleText.font) tmp.font = titleText.font;
            tmp.text = "철도 노선도  ·  인접 역을 클릭해 출발 (하단 기차 실시간 주행)";
            tmp.fontSize = 18f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = inkDark;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.raycastTarget = false;
        }
    }

    // 크게 보기 창은 화면(부동 창 캔버스)에서 좌우 40, 위 상단 정보 바 몫을 뺀 만큼 채운다. 최소는 원래 배치 1084 x 780.
    // 창을 띄운 뒤 화면이 작아지면 비율로 줄인다(FitExpandedMapFrame).
    const float EXPANDED_MIN_WIDTH = 1084f;
    const float EXPANDED_MIN_HEIGHT = 680f;
    const float EXPANDED_SIDE_MARGIN = 48f;
    const float EXPANDED_VERTICAL_MARGIN = 28f;
    Vector2 expandedMapSize = new Vector2(EXPANDED_MIN_WIDTH, EXPANDED_MIN_HEIGHT);

    static Vector2 ExpandedMapSize(Vector2 _available)
    {
        return new Vector2(Mathf.Max(EXPANDED_MIN_WIDTH, _available.x - EXPANDED_SIDE_MARGIN),
            Mathf.Max(EXPANDED_MIN_HEIGHT, _available.y - EXPANDED_VERTICAL_MARGIN));
    }

    void FitExpandedMapFrame()
    {
        if (!mapExpanded || !expandedMapLayer) return;
        var available = expandedMapLayer.rect.size;
        float scale = Mathf.Min(1f, Mathf.Min(Mathf.Max(1f, available.x - EXPANDED_SIDE_MARGIN) / expandedMapSize.x,
            Mathf.Max(1f, available.y - EXPANDED_VERTICAL_MARGIN) / expandedMapSize.y));
        expandedMapFrame.localScale = Vector3.one * scale;
        expandedMapFrame.anchorMin = expandedMapFrame.anchorMax = expandedMapFrame.pivot = new Vector2(0.5f, 0.5f);
        expandedMapFrame.anchoredPosition = Vector2.zero;
    }

    void ApplyExpandedMapLayout()
    {
        var panel = embeddedMapView ? embeddedMapView.GetComponentsInChildren<RectTransform>(true) : null;
        if (panel == null) return;
        // PuzzleWorldMap.prefab의 1084 x 780 배치를 기준으로, 창이 커진 만큼 지도 화면(가로·세로)과 아래 줄들의 위치를 늘린다.
        float w = expandedMapSize.x;
        float h = expandedMapSize.y;
        float inner = w - 48f;
        float viewportHeight = h - 198f;
        foreach (var rt in panel)
        {
            switch (rt.name)
            {
                case "MapSearch": SetExpandedRect(rt, w - 390f, -14, 214, 36); break;
                case "MapLegend": SetExpandedRect(rt, 24, -64, inner, 40); break;
                case "MapViewport": SetExpandedRect(rt, 24, -112, inner, viewportHeight); break;
                case "CityInformation": SetExpandedRect(rt, 24, -(h - 78f), inner, 26); break;
                case "MapControls": SetExpandedRect(rt, 24, -(h - 46f), inner, 40); break;
                case "MapTradePreferences": SetExpandedRect(rt, 24, -(h - 130f), inner, 56); break;
                case "CityQuestInformation": SetExpandedRect(rt, 24, -(h - 72f), inner, 22); break;
                case "ZoomOut": SetExpandedRect(rt, -294, 0, 64, 40, true); break;
                case "ZoomPercent": SetExpandedRect(rt, -206, 0, 100, 40, true); break;
                case "ZoomIn": SetExpandedRect(rt, -118, 0, 64, 40, true); break;
                case "FitMap": SetExpandedRect(rt, 56, 0, 216, 40, true); break;
                case "LocateCurrent": SetExpandedRect(rt, 304, 0, 216, 40, true); break;
                // 경로 계획은 크게 보기에서도 지도 화면(MapViewport) 영역에 맞춰 카드가 그 우하단에 오게 한다.
                case "RoutePlan": SetExpandedRect(rt, 24, -112, inner, viewportHeight); break;
                case "MapTravelPanel":
                    compactMapRects.Add(new MapRectState(rt));
                    rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                    rt.offsetMin = rt.offsetMax = Vector2.zero;
                    break;
                case "TooltipClip":
                    SetExpandedRect(rt, 24, -112, inner, viewportHeight);
                    break;
            }
        }
        mapLegendGrid = mapTabContent.GetComponentInChildren<GridLayoutGroup>(true);
        // Only the legend grid, never map/node grids.
        if (mapLegendGrid && mapLegendGrid.name == "SubwayMapLabels")
        {
            compactLegendColumns = mapLegendGrid.constraintCount;
            mapLegendGrid.constraintCount = 6;
        }
        else mapLegendGrid = null;
    }

    void SetExpandedRect(RectTransform rt, float x, float y, float width, float height, bool centered = false)
    {
        compactMapRects.Add(new MapRectState(rt));
        rt.anchorMin = rt.anchorMax = rt.pivot = centered ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(width, height);
    }
}
