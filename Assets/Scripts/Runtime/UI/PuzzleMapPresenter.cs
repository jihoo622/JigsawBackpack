using System.Collections;
using UnityEngine.UI;
using UnityEngine;

public sealed class PuzzleMapPresenter : MonoBehaviour
{
    [SerializeField] PuzzleMapView view;
    [SerializeField] Button closeButton;
    [SerializeField] PuzzleMapTravelView travelView;
    [SerializeField] TravelBannerView travelBannerView;
    [SerializeField] PuzzleRoutePlanPresenter routePlanPresenter;
    [SerializeField] bool embeddedInNotebook;
    [SerializeField] NotebookWindowView notebookWindow;

    public bool IsEmbeddedInNotebook => embeddedInNotebook;

    PuzzleInventoryService session;
    string pendingCityId;
    string hoveredCityId;
    Coroutine travelRoutine;
    Coroutine autoTravelRoutine;
    RailTrainMotion trainMotion;

    // 가운데 선로 기차 연출(개편 레이아웃에만 있다). 없으면 연출 없이 이동한다.
    RailTrainMotion TrainMotion
    {
        get
        {
            if (!trainMotion)
            {
                trainMotion = SceneServices.Find<RailTrainMotion>(gameObject.scene);
            }
            return trainMotion && trainMotion.isActiveAndEnabled ? trainMotion : null;
        }
    }
    bool stopAutoTravelRequested;
    TravelPhase phase;

    enum TravelPhase
    {
        None, Confirming, Traveling, Arrived, AutoTraveling
    }

    static readonly System.Collections.Generic.HashSet<PuzzleMapPresenter> animatingPresenters = new();
    public static bool IsAnyTravelAnimating => animatingPresenters.Count > 0;
    public static event System.Action<bool> TravelAnimatingChanged;
    public bool IsTravelAnimating => phase == TravelPhase.Traveling || phase == TravelPhase.Arrived || phase == TravelPhase.AutoTraveling;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetTravelAnimatingState()
    {
        animatingPresenters.Clear();
    }

    void UpdateTravelAnimatingState()
    {
        bool wasAny = animatingPresenters.Count > 0;
        if (IsTravelAnimating && isActiveAndEnabled) animatingPresenters.Add(this);
        else animatingPresenters.Remove(this);
        bool nowAny = animatingPresenters.Count > 0;
        if (wasAny != nowAny) TravelAnimatingChanged?.Invoke(nowAny);
    }

    void OnEnable()
    {
        session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        session.Initialize();
        // 런 생성 육각 지도를 먼저 깔아야 새 역 노드에도 클릭·호버를 연결할 수 있다(계획 5단계).
        if (view.BuildRunMap(session))
        {
            BindNodes(true);
        }
        closeButton.onClick.AddListener(CloseMap);
        // 지도 열기/닫기 토글은 고정 UI의 지도 버튼(GameEvents.MapToggleRequested)이 요청한다.
        GameEvents.MapToggleRequested += OnMapToggleRequested;
        BindNodes(true);
        GameEvents.CityArrived += OnCityArrived;
        GameEvents.TavernRumorRecorded += OnRumorRecorded;
        GameEvents.QuestChanged += OnQuestChanged;
        GameEvents.TimeAdvanced += OnTimeAdvanced;
        GameEvents.PanelVisibility += OnPanelVisibility;
        GameEvents.MapRequested += OnMapRequested;
        GameEvents.MapFocusRequested += OnMapFocusRequested;
        GameEvents.RoutePlanChanged += OnRoutePlanChanged;
        GameEvents.RoutePlanRequested += OnRoutePlanRequested;
        GameEvents.PuzzleActionCommitted += OnPuzzleActionCommitted;
        if (routePlanPresenter)
        {
            routePlanPresenter.AutoTravelRequested += StartAutoTravel;
            routePlanPresenter.StopRequested += RequestStopAutoTravel;
        }
        if (travelView)
        {
            travelView.Confirmed += ConfirmTravel;
            travelView.Canceled += AbortTravel;
        }
        if (travelBannerView)
        {
            travelBannerView.Confirmed += ConfirmTravel;
            travelBannerView.Canceled += AbortTravel;
        }
        Refresh();
    }

    void OnDisable()
    {
        closeButton.onClick.RemoveListener(CloseMap);
        GameEvents.MapToggleRequested -= OnMapToggleRequested;
        BindNodes(false);
        GameEvents.CityArrived -= OnCityArrived;
        GameEvents.TavernRumorRecorded -= OnRumorRecorded;
        GameEvents.QuestChanged -= OnQuestChanged;
        GameEvents.TimeAdvanced -= OnTimeAdvanced;
        GameEvents.PanelVisibility -= OnPanelVisibility;
        GameEvents.MapRequested -= OnMapRequested;
        GameEvents.MapFocusRequested -= OnMapFocusRequested;
        GameEvents.RoutePlanChanged -= OnRoutePlanChanged;
        GameEvents.RoutePlanRequested -= OnRoutePlanRequested;
        GameEvents.PuzzleActionCommitted -= OnPuzzleActionCommitted;
        if (routePlanPresenter)
        {
            routePlanPresenter.AutoTravelRequested -= StartAutoTravel;
            routePlanPresenter.StopRequested -= RequestStopAutoTravel;
        }
        if (travelView)
        {
            travelView.Confirmed -= ConfirmTravel;
            travelView.Canceled -= AbortTravel;
        }
        if (travelBannerView)
        {
            travelBannerView.Confirmed -= ConfirmTravel;
            travelBannerView.Canceled -= AbortTravel;
        }
        AbortTravel();
        UpdateTravelAnimatingState();
        hoveredCityId = null;
        view.Close();
    }

    // 역 노드에 클릭·호버를 잇거나 끈다. 런 육각 지도는 판이 바뀔 때마다 노드를 새로 만들므로 다시 불러야 한다.
    void BindNodes(bool _bind)
    {
        foreach (var node in view.Nodes)
        {
            if (!node)
            {
                continue;
            }
            if (_bind)
            {
                // 이미 연결된 노드를 다시 만나도 중복 구독하지 않는다.
                node.Hovered -= ShowCity;
                node.Exited -= OnNodeExited;
                node.Clicked -= OnNodeClicked;
                node.Hovered += ShowCity;
                node.Exited += OnNodeExited;
                node.Clicked += OnNodeClicked;
            }
            else
            {
                node.Hovered -= ShowCity;
                node.Exited -= OnNodeExited;
                node.Clicked -= OnNodeClicked;
            }
        }
    }

    internal void OpenFromNotebook() => OpenMap();

    internal void FocusFromNotebook(GameEvents.MapFocusInfo _info) => OnMapFocusRequested(_info);

    internal void PlanRouteFromNotebook(GameEvents.RoutePlanRequestInfo _info) => OnRoutePlanRequested(_info);

    void OpenMap()
    {
        Refresh();
        view.Open();
        RefreshRoutePlanHighlight();
        if (routePlanPresenter)
        {
            routePlanPresenter.Refresh();
        }
    }

    void OnMapToggleRequested(GameEvents.MapToggleInfo _info)
    {
        if (embeddedInNotebook)
        {
            return;
        }
        if (_info.sceneHandle != gameObject.scene.handle || phase == TravelPhase.Traveling)
        {
            return;
        }
        if (embeddedInNotebook && notebookWindow)
        {
            if (phase == TravelPhase.None)
            {
                notebookWindow.ToggleMapTab();
            }
            return;
        }
        if (view.IsOpen)
        {
            CloseMap();
        }
        else if (phase == TravelPhase.None)
        {
            OpenMap();
        }
    }

    void OnMapRequested(GameEvents.MapRequestInfo _info)
    {
        if (embeddedInNotebook)
        {
            return;
        }
        if (_info.sceneHandle == gameObject.scene.handle && phase == TravelPhase.None)
        {
            if (embeddedInNotebook && notebookWindow)
            {
                notebookWindow.OpenTab(NotebookWindowView.NotebookWindowTab.Map);
                return;
            }
            OpenMap();
        }
    }

    void OnMapFocusRequested(GameEvents.MapFocusInfo _info)
    {
        if (_info.sceneHandle != gameObject.scene.handle)
        {
            return;
        }
        if (phase != TravelPhase.None)
        {
            return;
        }

        bool hasCity = !string.IsNullOrEmpty(_info.cityId);
        bool hasRegion = !string.IsNullOrEmpty(_info.regionId);
        if (!hasCity && !hasRegion)
        {
            return;
        }

        if (hasCity)
        {
            if (!TableManager.Instance.HasCity(_info.cityId))
            {
                return;
            }
            var node = System.Array.Find(view.Nodes, _node => _node && string.Equals(_node.CityId, _info.cityId, System.StringComparison.Ordinal));
            if (!node)
            {
                return;
            }

            if (embeddedInNotebook && notebookWindow)
            {
                notebookWindow.OpenTab(NotebookWindowView.NotebookWindowTab.Map);
            }
            else if (!view.IsOpen)
            {
                OpenMap();
            }

            view.FocusCity(_info.cityId);
            // 미발견(지도에 보이지 않는) 역은 위치만 카메라로 보여 주고 강조·정보는 띄우지 않는다.
            if (session.CityVisibility(_info.cityId) == PuzzleMapVisibility.Hidden)
            {
                ClearInformation();
                return;
            }
            ShowCity(_info.cityId);
        }
        else if (hasRegion)
        {
            if (!TableManager.Instance.TryGetRegion(_info.regionId, out _))
            {
                return;
            }

            if (embeddedInNotebook && notebookWindow)
            {
                notebookWindow.OpenTab(NotebookWindowView.NotebookWindowTab.Map);
            }
            else if (!view.IsOpen)
            {
                OpenMap();
            }

            ClearInformation();
            view.FocusRegion(_info.regionId);
        }
    }

    void OnRoutePlanRequested(GameEvents.RoutePlanRequestInfo _info)
    {
        if (_info.sceneHandle != gameObject.scene.handle)
        {
            return;
        }
        // 경로 계획·자동 이동을 없앴다(로그라이크 피벗 2단계·계획 10장): 멀티홉 계획 진입을 막는다.
        // 이웃 역 클릭 이동(OnNodeClicked)은 그대로 둔다.
        if (!PuzzleInventoryService.RoutePlanningEnabled)
        {
            return;
        }
        if (phase != TravelPhase.None)
        {
            return;
        }
        if (!view.IsOpen)
        {
            OpenMap();
        }

        var planFailure = session.PlanRoute(_info.cityId);
        if (planFailure != PuzzleRoutePlanFailure.None)
        {
            view.ShowInformation(Presentation.RoutePlanFailureStatus(planFailure));
        }
        else
        {
            view.FocusCity(_info.cityId);
            ShowCity(_info.cityId);
        }
    }

    bool UseTravelBanner => RelayoutSettings.Enabled && travelBannerView;
    bool IsCompactNotebookMap => embeddedInNotebook && notebookWindow && !notebookWindow.IsMapExpanded;

    // 이동 확인·진행 팝업은 늘 지도 화면 위(가운데)에 놓는다. 수첩 미리보기·크게 보기 어느 쪽이든 지금 보이는 지도를 따라간다.
    RectTransform MapScreenRect => view && view.Navigation ? view.Navigation.Viewport : null;

    void ShowTravelConfirmation(string _quote)
    {
        if (UseTravelBanner) travelBannerView.SetFollowTarget(MapScreenRect);
        if (UseTravelBanner) travelBannerView.ShowConfirmation(_quote);
        else if (travelView) travelView.ShowConfirmation(_quote);
    }

    void BeginTravelJourney(string _fromName, string _toName, long _cost, long _departureHours, long _arrivalHours)
    {
        if (UseTravelBanner) travelBannerView.SetFollowTarget(MapScreenRect);
        if (UseTravelBanner) travelBannerView.BeginJourney(_fromName, _toName, _cost, _departureHours, _arrivalHours);
        else if (travelView) travelView.BeginJourney(_fromName, _toName, _cost, _departureHours, _arrivalHours);
    }

    void ShowTravelProgress(float _progress)
    {
        if (UseTravelBanner) travelBannerView.ShowProgress(_progress);
        else if (travelView) travelView.ShowProgress(_progress);
    }

    void ShowTravelArrival()
    {
        if (UseTravelBanner) travelBannerView.ShowArrival();
        else if (travelView) travelView.ShowArrival();
    }

    void CloseTravelView()
    {
        if (travelBannerView) travelBannerView.Close();
        if (travelView) travelView.Close();
    }

    public bool TryConsumeTravelCancel()
    {
        // 연출 중인 이동은 취소하면 확정 전에 멈춘다.
        if (phase == TravelPhase.AutoTraveling)
        {
            RequestStopAutoTravel();
            return true;
        }
        if (UseTravelBanner ? travelBannerView.TryConsumeCancel() : (travelView && travelView.TryConsumeCancel()))
        {
            AbortTravel();
            return true;
        }
        if (phase == TravelPhase.Confirming)
        {
            AbortTravel();
            return true;
        }
        return false;
    }

    public bool TryConsumeMapCancel()
    {
        if (!view || !view.IsOpen)
        {
            return false;
        }
        if (phase != TravelPhase.None)
        {
            // 이동 연출 중에는 닫지 않고 소비만 한다.
            return true;
        }
        CloseMap();
        return true;
    }

    void CloseMap()
    {
        if (phase == TravelPhase.None)
        {
            view.Close();
        }
    }

    void OnCityArrived(GameEvents.CityArrivalInfo _info)
    {
        Refresh();
        ClearInformation();
        RefreshRoutePlanHighlight();
        if (routePlanPresenter)
        {
            routePlanPresenter.Refresh();
        }
    }

    void OnRumorRecorded(GameEvents.TavernRumorInfo _info)
    {
        if (_info.session != session)
        {
            return;
        }
        Refresh();
        if (view.IsOpen && !string.IsNullOrEmpty(hoveredCityId))
        {
            ShowCity(hoveredCityId);
        }
    }

    // 의뢰 수락·완료·실패와 시간 진행은 목적지 표식과 남은 시간을 바꾼다.
    void OnQuestChanged(GameEvents.QuestInfo _info)
    {
        if (_info.session == session)
        {
            RefreshQuestMarkers();
        }
    }

    void OnTimeAdvanced(GameEvents.TimeAdvanceInfo _info)
    {
        if (_info.session == session)
        {
            RefreshQuestMarkers();
        }
    }

    void RefreshQuestMarkers()
    {
        Refresh();
        if (view.IsOpen && phase == TravelPhase.None && !string.IsNullOrEmpty(hoveredCityId))
        {
            ShowCity(hoveredCityId);
        }
    }

    // 화물을 사고팔거나 옮기면 적재 칸 요금이 바뀌므로 노선 운임 라벨만 다시 쓴다.
    void OnPuzzleActionCommitted(GameEvents.PuzzleActionInfo _info)
    {
        if (view && session != null)
        {
            view.RefreshRouteFares(session.TotalTrainOccupiedCells);
        }
    }

    void Refresh()
    {
        view.ShowGuide(Presentation.PuzzleMapGuide(session.ElapsedTime));
        // 런 생성 육각 지도(계획 5단계). 새 판이면 노드·간선을 다시 그리고 시드를 화면에 보인다.
        if (view.BuildRunMap(session))
        {
            BindNodes(true);
        }
        view.ShowRunSeed(session.RunSeed);
        string targetCityId = TableManager.Instance.Puzzle.planningTargetCityId;
        PuzzleMapNodeView currentNode = null;
        string currentCityId = session.CurrentCityId;
        foreach (var node in view.Nodes)
        {
            string cityId = node.CityId;
            // 안개를 없앤 지금은 런 생성에 있는 역이 모두 지도에 나오는다(계획 10장).
            var visibility = session.CityVisibility(cityId);
            node.gameObject.SetActive(visibility != PuzzleMapVisibility.Hidden);
            if (visibility == PuzzleMapVisibility.Hidden)
            {
                continue;
            }
            bool isCurrent = string.Equals(cityId, currentCityId, System.StringComparison.Ordinal);
            if (isCurrent)
            {
                currentNode = node;
            }
            bool isConnected = false;
            bool canAfford = false;
            if (!isCurrent)
            {
                isConnected = TableManager.Instance.HasRoute(currentCityId, cityId);
                if (isConnected)
                {
                    var eval = session.EvaluateTravel(cityId);
                    canAfford = eval.IsSuccess;
                }
            }

            node.ShowRunInfo(Presentation.RunStationTypeMarker(session, cityId, out Color typeColor), typeColor,
                Presentation.RunDepthLabel(session.CityDepthOf(cityId)));
            node.Show(TableManager.Instance.CityPrice(cityId),
                session.HasVisitedCity(cityId),
                isCurrent,
                isConnected,
                canAfford,
                !string.IsNullOrEmpty(targetCityId) && string.Equals(cityId, targetCityId, System.StringComparison.Ordinal),
                session.HasUnvisitedRumorForCity(cityId),
                view.GetNodeLayoutSettings(),
                Presentation.QuestMapBadge(session, cityId));
        }
        view.SetKnownRoutes(session.IsRouteKnown, session.IsRouteTraveled);
        view.RefreshRouteFares(session.TotalTrainOccupiedCells);
        view.ShowFog(session.IsCityExplored, session.IsRouteTraveled);
        if (currentNode)
        {
            view.ShowCurrentLocation(currentNode);
        }
        view.RefreshLayout();
    }

    void ShowCity(string _cityId)
    {
        if (phase != TravelPhase.None)
        {
            return;
        }
        hoveredCityId = _cityId;
        view.HighlightCity(_cityId);
        string currentCityId = session.CurrentCityId;
        bool isCurrent = string.Equals(_cityId, currentCityId, System.StringComparison.Ordinal);
        bool isConnected = false;
        PuzzleTravelResult eval = default;
        if (!isCurrent)
        {
            isConnected = TableManager.Instance.TryGetRoute(currentCityId, _cityId, out var route);
            if (isConnected)
            {
                eval = session.EvaluateTravel(_cityId);
            }
        }

        if (IsCompactNotebookMap)
        {
            string name = TableManager.Instance.CityPrice(_cityId).displayName;
            string summary = isCurrent ? $"{name} · 현재 위치"
                : isConnected ? $"{name} · 운임 {eval.Cost:N0}$ · {Presentation.TurnSpan(eval.TravelHours)}"
                : $"{name} · 눌러서 경로 계획";
            view.ShowInformation(summary);
            view.HideTravelPreview();
        }
        else
        {
            view.ShowInformation(Presentation.PuzzleMapHint);
            var node = System.Array.Find(view.Nodes, n => n && string.Equals(n.CityId, _cityId, System.StringComparison.Ordinal));
            view.ShowTownTooltip(_cityId, eval, isCurrent, isConnected, node ? (RectTransform)node.transform : null, session);
        }

        if (isConnected && !isCurrent)
        {
            view.HighlightRoute(currentCityId, _cityId);
        }
        else
        {
            view.ClearRouteHighlight();
        }
    }

    void ClearInformation()
    {
        if (phase != TravelPhase.None)
        {
            return;
        }
        hoveredCityId = null;
        view.HighlightCity(null);
        view.ShowInformation(Presentation.PuzzleMapHint);
        view.HideTravelPreview();
        view.ClearRouteHighlight();
    }

    void OnNodeExited(string _cityId)
    {
        if (string.Equals(hoveredCityId, _cityId, System.StringComparison.Ordinal))
        {
            ClearInformation();
        }
    }

    void OnNodeClicked(string _cityId)
    {
        if (phase != TravelPhase.None ||
            !view.IsOpen || session.RunStatus != PuzzleRunStatus.InProgress ||
            string.Equals(_cityId, session.CurrentCityId, System.StringComparison.Ordinal))
        {
            return;
        }

        var eval = session.EvaluateTravel(_cityId);
        if (!eval.IsSuccess)
        {
            if (eval.Failure == PuzzleTravelFailure.MissingRoute)
            {
                var planFailure = session.PlanRoute(_cityId);
                if (planFailure != PuzzleRoutePlanFailure.None)
                {
                    view.ShowInformation(Presentation.RoutePlanFailureStatus(planFailure));
                }
                return;
            }
            view.ShowInformation(Presentation.PuzzleTravelStatus(eval));
            return;
        }

        pendingCityId = _cityId;
        session.SetPreviewDestination(_cityId);
        phase = TravelPhase.Confirming;
        view.SetInteraction(false);
        view.HideTravelPreview();
        view.ClearRouteHighlight();
        ShowTravelConfirmation(Presentation.PuzzleTravelConfirmation(
            TableManager.Instance.CityPrice(session.CurrentCityId).displayName,
            TableManager.Instance.CityPrice(_cityId).displayName, eval));
    }

    void ConfirmTravel()
    {
        if (phase != TravelPhase.Confirming || !view.IsOpen)
        {
            return;
        }
        var evaluation = session.EvaluateTravel(pendingCityId);
        if (!evaluation.IsSuccess)
        {
            AbortTravel();
            view.ShowInformation(Presentation.PuzzleTravelStatus(evaluation));
            return;
        }
        phase = TravelPhase.Traveling;
        UpdateTravelAnimatingState();
        BeginTravelJourney(TableManager.Instance.CityPrice(session.CurrentCityId).displayName,
            TableManager.Instance.CityPrice(pendingCityId).displayName, evaluation.Cost, session.ElapsedTime,
            session.ElapsedTime + evaluation.TravelHours);
        if (embeddedInNotebook && notebookWindow && notebookWindow.FloatingWindow)
        {
            notebookWindow.FloatingWindow.CloseBlocked = true;
        }
        travelRoutine = StartCoroutine(TravelTo(pendingCityId));
    }

    // 짧은 이동 연출 뒤 이동을 한 번 확정한다(1턴). 닫힘·비활성화는 확정 전에 대기 작업을 멈춘다.
    IEnumerator TravelTo(string _cityId)
    {
        float effectSeconds = TableManager.Instance.PuzzleTrade.travelEffectSeconds;
        TrainMotion?.Depart(effectSeconds);
        yield return PlayTravelEffect(effectSeconds);

        var travelResult = session.Travel(_cityId);
        if (travelResult.IsSuccess)
        {
            TrainMotion?.Arrive(true);
            phase = TravelPhase.Arrived;
            ShowTravelArrival();
            yield return HoldArrival();
            travelRoutine = null;
            AbortTravel();
            if (embeddedInNotebook && notebookWindow && notebookWindow.FloatingWindow)
            {
                notebookWindow.FloatingWindow.Close();
            }
            else
            {
                view.Close();
            }
        }
        else
        {
            travelRoutine = null;
            AbortTravel();
            view.ShowInformation(Presentation.PuzzleTravelStatus(travelResult));
        }
    }

    IEnumerator PlayTravelEffect(float _duration)
    {
        float elapsed = 0f;
        while (elapsed < _duration)
        {
            elapsed += Time.unscaledDeltaTime;
            ShowTravelProgress(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / _duration)));
            yield return null;
        }
        ShowTravelProgress(1f);
    }

    IEnumerator HoldArrival()
    {
        float elapsed = 0f;
        float duration = TableManager.Instance.PuzzleTrade.travelArrivalHoldSeconds;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    void AbortTravel()
    {
        // 출발 연출 중에 취소·실패하면 기차를 제자리로 돌려놓는다(이미 서 있거나 도착 중이면 그대로).
        TrainMotion?.ReturnToStation();
        if (travelRoutine != null)
        {
            StopCoroutine(travelRoutine);
            travelRoutine = null;
        }
        if (autoTravelRoutine != null)
        {
            StopCoroutine(autoTravelRoutine);
            autoTravelRoutine = null;
            if (session != null && session.IsPassingThrough)
            {
                session.StopAtCurrentCity();
            }
            session?.ReportAutoTravelStopped("user_stopped");
        }
        stopAutoTravelRequested = false;
        phase = TravelPhase.None;
        UpdateTravelAnimatingState();
        pendingCityId = null;
        CloseTravelView();
        view.SetInteraction(true);
        if (notebookWindow && notebookWindow.FloatingWindow)
        {
            notebookWindow.FloatingWindow.CloseBlocked = false;
        }
        if (routePlanPresenter)
        {
            routePlanPresenter.SetAutoTraveling(false);
        }
    }

    void OnRoutePlanChanged(GameEvents.RoutePlanInfo _info)
    {
        if (_info.session != session)
        {
            return;
        }
        RefreshRoutePlanHighlight();
    }

    void RefreshRoutePlanHighlight()
    {
        if (session != null && session.RoutePlan != null && session.RoutePlan.Cities != null && session.RoutePlan.Cities.Count >= 2)
        {
            view.HighlightPath(session.RoutePlan.Cities);
        }
        else
        {
            view.ClearPathHighlight();
        }
    }

    void StartAutoTravel()
    {
        // 자동 이동을 없앴다(로그라이크 피벗 2단계·계획 10장): 경로 계획 카드의 자동 이동 진입을 막는다.
        if (!PuzzleInventoryService.RoutePlanningEnabled)
        {
            return;
        }
        if (phase != TravelPhase.None || !view.IsOpen || session == null ||
            session.RunStatus != PuzzleRunStatus.InProgress || session.RoutePlan == null ||
            session.RoutePlan.Cities == null || session.RoutePlan.Cities.Count < 2)
        {
            return;
        }

        phase = TravelPhase.AutoTraveling;
        UpdateTravelAnimatingState();
        stopAutoTravelRequested = false;
        view.SetInteraction(false);
        view.HideTravelPreview();
        view.ClearRouteHighlight();
        if (routePlanPresenter)
        {
            routePlanPresenter.SetAutoTraveling(true);
        }
        autoTravelRoutine = StartCoroutine(AutoTravelLoop());
    }

    public void RequestStopAutoTravel()
    {
        if (phase == TravelPhase.AutoTraveling)
        {
            stopAutoTravelRequested = true;
            view.ShowInformation(Presentation.RouteAutoTravelStoppingNotice);
        }
    }

    IEnumerator AutoTravelLoop()
    {
        while (true)
        {
            if (session.RunStatus != PuzzleRunStatus.InProgress)
            {
                if (session.IsPassingThrough)
                {
                    session.StopAtCurrentCity();
                }
                session.ReportAutoTravelStopped("run_ended");
                view.ShowInformation(Presentation.RouteAutoTravelStoppedMessage("run_ended"));
                EndAutoTravel();
                yield break;
            }

            if (stopAutoTravelRequested)
            {
                if (session.IsPassingThrough)
                {
                    session.StopAtCurrentCity();
                }
                session.ReportAutoTravelStopped("user_stopped");
                view.ShowInformation(Presentation.RouteAutoTravelStoppedMessage("user_stopped"));
                EndAutoTravel();
                yield break;
            }

            var plan = session.RoutePlan;
            if (plan == null || plan.Cities == null || plan.Cities.Count < 2)
            {
                if (session.IsPassingThrough)
                {
                    session.StopAtCurrentCity();
                }
                session.ReportAutoTravelStopped("failed");
                view.ShowInformation(Presentation.RouteAutoTravelStoppedMessage("failed"));
                EndAutoTravel();
                yield break;
            }

            var eval = session.EvaluateNextRouteLeg();
            if (!eval.IsSuccess)
            {
                if (session.IsPassingThrough)
                {
                    session.StopAtCurrentCity();
                }
                string reason = eval.Failure == PuzzleTravelFailure.InsufficientFunds
                    ? "insufficient_funds"
                    : "failed";
                session.ReportAutoTravelStopped(reason);
                view.ShowInformation(eval.Failure == PuzzleTravelFailure.InsufficientFunds
                    ? Presentation.PuzzleTravelStatus(eval)
                    : Presentation.RouteAutoTravelStoppedMessage(reason));
                EndAutoTravel();
                yield break;
            }

            string nextCityId = plan.NextCityId;
            if (string.IsNullOrEmpty(nextCityId))
            {
                if (session.IsPassingThrough)
                {
                    session.StopAtCurrentCity();
                }
                session.ReportAutoTravelStopped("failed");
                view.ShowInformation(Presentation.RouteAutoTravelStoppedMessage("failed"));
                EndAutoTravel();
                yield break;
            }

            bool isStopLeg = plan.IsStop(nextCityId);
            string currentCityName = TableManager.Instance.CityPrice(session.CurrentCityId).displayName;
            string nextCityName = TableManager.Instance.CityPrice(nextCityId).displayName;
            BeginTravelJourney(currentCityName, nextCityName, eval.Cost, session.ElapsedTime,
                session.ElapsedTime + eval.TravelHours);
            // 통과 구간은 연출을 절반으로 줄인다. 구간마다 1턴이 흐른다.
            float baseDuration = TableManager.Instance.PuzzleTrade.travelEffectSeconds;
            float legSeconds = isStopLeg ? baseDuration : Mathf.Max(0.2f, baseDuration * 0.5f);
            TrainMotion?.Depart(legSeconds);
            yield return PlayTravelEffect(legSeconds);
            var travelResult = session.TravelNextRouteLeg(out bool stopped);
            if (travelResult.IsSuccess)
            {
                // 정차역이면 아래에서 들어와 멈추고, 통과역이면 멈추지 않고 다음 구간에서 그대로 지나간다.
                TrainMotion?.Arrive(stopped);
            }
            if (!travelResult.IsSuccess)
            {
                if (session.IsPassingThrough)
                {
                    session.StopAtCurrentCity();
                }
                session.ReportAutoTravelStopped("failed");
                view.ShowInformation(Presentation.PuzzleTravelStatus(travelResult));
                EndAutoTravel();
                yield break;
            }

            if (stopped)
            {
                phase = TravelPhase.Arrived;
                ShowTravelArrival();
                yield return HoldArrival();
                session.ReportAutoTravelStopped("stop_reached");
                EndAutoTravel();
                if (embeddedInNotebook && notebookWindow && notebookWindow.FloatingWindow)
                {
                    notebookWindow.FloatingWindow.Close();
                }
                else
                {
                    view.Close();
                }
                yield break;
            }

            if (stopAutoTravelRequested)
            {
                if (session.IsPassingThrough)
                {
                    session.StopAtCurrentCity();
                }
                session.ReportAutoTravelStopped("user_stopped");
                view.ShowInformation(Presentation.RouteAutoTravelStoppedMessage("user_stopped"));
                EndAutoTravel();
                yield break;
            }

            if (session.RunStatus != PuzzleRunStatus.InProgress)
            {
                if (session.IsPassingThrough)
                {
                    session.StopAtCurrentCity();
                }
                session.ReportAutoTravelStopped("run_ended");
                view.ShowInformation(Presentation.RouteAutoTravelStoppedMessage("run_ended"));
                EndAutoTravel();
                yield break;
            }

            Refresh();
            RefreshRoutePlanHighlight();
            if (routePlanPresenter)
            {
                routePlanPresenter.Refresh();
            }
        }
    }

    void EndAutoTravel()
    {
        TrainMotion?.ReturnToStation();
        if (autoTravelRoutine != null)
        {
            StopCoroutine(autoTravelRoutine);
            autoTravelRoutine = null;
        }
        stopAutoTravelRequested = false;
        phase = TravelPhase.None;
        UpdateTravelAnimatingState();
        CloseTravelView();
        view.SetInteraction(true);
        if (notebookWindow && notebookWindow.FloatingWindow)
        {
            notebookWindow.FloatingWindow.CloseBlocked = false;
        }
        if (routePlanPresenter)
        {
            routePlanPresenter.SetAutoTraveling(false);
            routePlanPresenter.Refresh();
        }
        Refresh();
        RefreshRoutePlanHighlight();
    }

    void OnPanelVisibility(GameEvents.PanelInfo _info)
    {
        if (!_info.open && (_info.panel == view.PanelName ||
            (_info.panel == Presentation.PUZZLE_TRAVEL_PANEL_NAME && phase != TravelPhase.None)))
        {
            AbortTravel();
        }
    }
}
