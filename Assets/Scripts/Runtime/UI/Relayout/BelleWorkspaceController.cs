using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// v5.3 벨 에포크 좌측 목재 이정표 + 도킹된 좌측 역 시설 부스 + 우중단 화차 2량 보기 + 수첩/노선도/채무 오버레이 통합 컨트롤러.
[DisallowMultipleComponent]
public sealed class BelleWorkspaceController : MonoBehaviour
{
    public enum StationFacilityTab
    {
        Market = 0,
        Quests = 1,
        StationHall = 2,
        Workshop = 3
    }

    [Header("Signpost Buttons")]
    [SerializeField] Button marketSignButton;
    [SerializeField] Button questsSignButton;
    [SerializeField] Button stationHallSignButton;
    [SerializeField] Button workshopSignButton;
    [SerializeField] Button notebookSignButton;
    [SerializeField] Button mapSignButton;
    [SerializeField] Image[] facilitySignBgs;
    [SerializeField] TextMeshProUGUI questsBadgeText;
    [SerializeField] GameObject questsBadgeObj;
    [SerializeField] TextMeshProUGUI shopBadgeText;
    [SerializeField] GameObject shopBadgeObj;
    [SerializeField] TextMeshProUGUI notebookBadgeText;
    [SerializeField] GameObject notebookBadgeObj;

    [Header("Docked Windows & Overlays")]
    [SerializeField] MarketWindowView marketWindow;
    [SerializeField] TavernWindowView tavernWindow;
    [SerializeField] StationHallWindowView stationHallWindow;
    [SerializeField] WorkshopWindowView workshopWindow;
    [SerializeField] CityHallWindowView cityHallWindow;
    [SerializeField] NotebookWindowView mapNotebookWindow;
    [SerializeField] BelleNotebookOverlayView tradeNotebookOverlay;
    [SerializeField] TrainWindowManager trainWindowManager;
    [SerializeField] RailStripView railStripView;
    [SerializeField] StatusBannerView statusBannerView;
    [SerializeField] PuzzleInventoryPresenter inventoryPresenter;

    static readonly Color SignNormal = new Color(0.95f, 0.85f, 0.65f, 1f);
    static readonly Color SignActive = new Color(0.19f, 0.37f, 0.35f, 1f);
    static readonly Color SignLocked = new Color(0.60f, 0.54f, 0.45f, 0.65f);
    static readonly Color SignTextNormal = new Color(0.24f, 0.16f, 0.10f, 1f);
    static readonly Color SignTextActive = new Color(1f, 0.93f, 0.72f, 1f);

    StationFacilityTab activeTab = StationFacilityTab.Market;
    bool dualWagonMode;
    bool textInputFocused;

    public bool IsDualWagonMode => dualWagonMode;

    void OnEnable()
    {
        if (marketSignButton) marketSignButton.onClick.AddListener(() => SelectFacility(StationFacilityTab.Market));
        if (questsSignButton) questsSignButton.onClick.AddListener(() => SelectFacility(StationFacilityTab.Quests));
        if (stationHallSignButton) stationHallSignButton.onClick.AddListener(() => SelectFacility(StationFacilityTab.StationHall));
        if (workshopSignButton) workshopSignButton.onClick.AddListener(() => SelectFacility(StationFacilityTab.Workshop));
        if (notebookSignButton) notebookSignButton.onClick.AddListener(ToggleNotebook);
        if (mapSignButton) mapSignButton.onClick.AddListener(ToggleMapOverlay);
        if (railStripView) railStripView.AddWagonRequested += OnRailAddWagonRequested;

        GameEvents.CityArrived += OnCityArrived;
        GameEvents.QuestChanged += OnQuestChanged;
        GameEvents.TavernRumorRecorded += OnRumorRecorded;
        GameEvents.TimeAdvanced += OnTimeAdvanced;
        GameEvents.TextInputFocusChanged += OnTextInputFocusChanged;
        GameEvents.NotebookOpenRequested += OnNotebookEventRequested;
        GameEvents.MapToggleRequested += OnMapToggleEvent;
        GameEvents.MapRequested += OnMapOpenEvent;
        RefreshSignpostState();
    }

    void Start()
    {
        // 시작 시 좌측 역 시설 부스에 시장이 깔끔하게 열려 있도록 맞춘다.
        SelectFacility(StationFacilityTab.Market, _silent: true);
        RefreshSignpostState();
    }

    void OnDisable()
    {
        if (marketSignButton) marketSignButton.onClick.RemoveAllListeners();
        if (questsSignButton) questsSignButton.onClick.RemoveAllListeners();
        if (stationHallSignButton) stationHallSignButton.onClick.RemoveAllListeners();
        if (workshopSignButton) workshopSignButton.onClick.RemoveAllListeners();
        if (notebookSignButton) notebookSignButton.onClick.RemoveAllListeners();
        if (mapSignButton) mapSignButton.onClick.RemoveAllListeners();
        if (railStripView) railStripView.AddWagonRequested -= OnRailAddWagonRequested;

        GameEvents.CityArrived -= OnCityArrived;
        GameEvents.QuestChanged -= OnQuestChanged;
        GameEvents.TavernRumorRecorded -= OnRumorRecorded;
        GameEvents.TimeAdvanced -= OnTimeAdvanced;
        GameEvents.TextInputFocusChanged -= OnTextInputFocusChanged;
        GameEvents.NotebookOpenRequested -= OnNotebookEventRequested;
        GameEvents.MapToggleRequested -= OnMapToggleEvent;
        GameEvents.MapRequested -= OnMapOpenEvent;
    }

    void Update()
    {
        if (textInputFocused)
        {
            return;
        }
        var inv = inventoryPresenter ? inventoryPresenter : SceneServices.Find<PuzzleInventoryPresenter>(gameObject.scene);
        if (inv && inv.AreShortcutsBlocked())
        {
            return;
        }
        var kb = Keyboard.current;
        if (kb == null)
        {
            return;
        }

        if (kb.digit1Key.wasPressedThisFrame) { CloseOverlays(); SelectFacility(StationFacilityTab.Market); }
        else if (kb.digit2Key.wasPressedThisFrame) { CloseOverlays(); SelectFacility(StationFacilityTab.Quests); }
        else if (kb.digit3Key.wasPressedThisFrame) { CloseOverlays(); SelectFacility(StationFacilityTab.StationHall); }
        else if (kb.digit4Key.wasPressedThisFrame) { CloseOverlays(); SelectFacility(StationFacilityTab.Workshop); }
        else if (kb.digit6Key.wasPressedThisFrame) { ToggleDebtNotice(); }
        else if (kb.nKey.wasPressedThisFrame) { ToggleNotebook(); }
        else if (kb.mKey.wasPressedThisFrame) { ToggleMapOverlay(); }
        else if (kb.escapeKey.wasPressedThisFrame)
        {
            if (tradeNotebookOverlay && tradeNotebookOverlay.IsOpen)
            {
                tradeNotebookOverlay.Close();
            }
            else if (mapNotebookWindow && mapNotebookWindow.IsMapExpanded)
            {
                CloseMapOverlay();
            }
        }
    }

    void OnTextInputFocusChanged(GameEvents.TextInputFocusInfo _info)
    {
        if (_info.sceneHandle == gameObject.scene.handle)
        {
            textInputFocused = _info.focused;
        }
    }

    void OnCityArrived(GameEvents.CityArrivalInfo _info)
    {
        CloseMapOverlay();
        SelectFacility(StationFacilityTab.Market, _silent: true);
        RefreshSignpostState();
    }

    void OnQuestChanged(GameEvents.QuestInfo _info) => RefreshSignpostState();
    void OnRumorRecorded(GameEvents.TavernRumorInfo _info) => RefreshSignpostState();
    void OnTimeAdvanced(GameEvents.TimeAdvanceInfo _info) => RefreshSignpostState();

    void OnRailAddWagonRequested()
    {
        CloseOverlays();
        SelectFacility(StationFacilityTab.StationHall);
    }

    void OnNotebookEventRequested(PuzzleNotebookTab _tab)
    {
        if (tradeNotebookOverlay)
        {
            CloseMapOverlay();
            tradeNotebookOverlay.Open();
        }
    }

    void OnMapToggleEvent(GameEvents.MapToggleInfo _info)
    {
        if (_info.sceneHandle != gameObject.scene.handle) return;
        if (tradeNotebookOverlay && tradeNotebookOverlay.IsOpen) tradeNotebookOverlay.Close();
        if (mapNotebookWindow && mapNotebookWindow.FloatingWindow && mapNotebookWindow.FloatingWindow.IsOpen &&
            mapNotebookWindow.CurrentTab == NotebookWindowView.NotebookWindowTab.Map)
        {
            mapNotebookWindow.SetMapExpanded(true);
        }
    }

    void OnMapOpenEvent(GameEvents.MapRequestInfo _info)
    {
        if (_info.sceneHandle != gameObject.scene.handle) return;
        if (tradeNotebookOverlay && tradeNotebookOverlay.IsOpen) tradeNotebookOverlay.Close();
        if (mapNotebookWindow)
        {
            mapNotebookWindow.OpenTab(NotebookWindowView.NotebookWindowTab.Map);
            mapNotebookWindow.SetMapExpanded(true);
        }
    }

    public void SelectFacility(StationFacilityTab _tab, bool _silent = false)
    {
        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (session == null || PuzzleMapPresenter.IsAnyTravelAnimating)
        {
            return;
        }

        if (_tab == StationFacilityTab.Workshop && WorkshopWindowView.ResolveKind(session) == WorkshopWindowView.WorkshopKind.None)
        {
            if (!_silent) statusBannerView?.ShowStatus(Presentation.BuildingWorkshopEmpty);
            RefreshSignpostState();
            return;
        }
        if (_tab == StationFacilityTab.Market && !session.IsMarketOpen)
        {
            if (!_silent) statusBannerView?.ShowStatus(Presentation.PuzzleNightMarket);
            RefreshSignpostState();
            return;
        }

        activeTab = _tab;

        // 좌측 역 시설 부스는 1개 시설만 깔끔하게 도킹 표시한다.
        if (marketWindow) marketWindow.SetOpen(false, false);
        if (tavernWindow) tavernWindow.SetOpen(false, false);
        if (stationHallWindow) stationHallWindow.SetOpen(false, false);
        if (workshopWindow) workshopWindow.SetOpen(false, false);

        switch (_tab)
        {
            case StationFacilityTab.Market:
                if (marketWindow && session.IsMarketOpen)
                {
                    session.TryEnterMarket();
                    marketWindow.SetOpen(true, false);
                }
                break;
            case StationFacilityTab.Quests:
                if (tavernWindow && session.TryEnterTavern())
                {
                    tavernWindow.SetOpen(true, false);
                }
                break;
            case StationFacilityTab.StationHall:
                if (stationHallWindow && session.TryEnterWagonFacility())
                {
                    stationHallWindow.SetOpen(true, false);
                }
                break;
            case StationFacilityTab.Workshop:
                if (workshopWindow)
                {
                    workshopWindow.SetOpen(true, false);
                }
                break;
        }

        RefreshSignpostState();
    }

    public void ToggleNotebook()
    {
        if (!tradeNotebookOverlay)
        {
            return;
        }
        if (tradeNotebookOverlay.IsOpen)
        {
            tradeNotebookOverlay.Close();
        }
        else
        {
            CloseMapOverlay();
            tradeNotebookOverlay.Open();
        }
    }

    public void ToggleMapOverlay()
    {
        if (!mapNotebookWindow)
        {
            GameEvents.RaiseMapToggleRequested(gameObject.scene.handle);
            return;
        }
        if (mapNotebookWindow.IsMapExpanded)
        {
            CloseMapOverlay();
            return;
        }
        if (tradeNotebookOverlay && tradeNotebookOverlay.IsOpen)
        {
            tradeNotebookOverlay.Close();
        }
        mapNotebookWindow.OpenTab(NotebookWindowView.NotebookWindowTab.Map);
        mapNotebookWindow.SetMapExpanded(true);
    }

    public void CloseMapOverlay()
    {
        if (!mapNotebookWindow) return;
        if (mapNotebookWindow.IsMapExpanded)
        {
            mapNotebookWindow.SetMapExpanded(false);
        }
        if (mapNotebookWindow.FloatingWindow && mapNotebookWindow.FloatingWindow.IsOpen)
        {
            mapNotebookWindow.FloatingWindow.SetOpen(false, false);
        }
    }

    public void ToggleDebtNotice()
    {
        if (!cityHallWindow) return;
        cityHallWindow.SetOpen(!cityHallWindow.IsOpen, false);
    }

    void CloseOverlays()
    {
        if (tradeNotebookOverlay && tradeNotebookOverlay.IsOpen) tradeNotebookOverlay.Close();
        CloseMapOverlay();
    }

    // 우중단 화차 인벤토리 '2량 동시 보기' 토글.
    public void ToggleDualWagonView()
    {
        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (session == null || !trainWindowManager)
        {
            return;
        }
        dualWagonMode = !dualWagonMode;
        if (dualWagonMode && session.WagonCount > 1)
        {
            int nextIdx = (session.CurrentWagonIndex + 1) % session.WagonCount;
            trainWindowManager.OpenOrFocusWagon(nextIdx, session, false);
        }
        else
        {
            // 단일 화차 복귀: 현재 선택 화차 외 열린 화차 창을 닫는다.
            var wins = trainWindowManager.Windows;
            for (int i = 0; i < wins.Count; i++)
            {
                var w = wins[i];
                if (w && w.FloatingWindow && w.FloatingWindow.IsOpen && !ReferenceEquals(w.BoundWagon, session.Train))
                {
                    w.FloatingWindow.SetOpen(false, false);
                }
            }
        }
    }

    public void RefreshSignpostState()
    {
        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        bool marketOk = session == null || session.IsMarketOpen;
        bool hasShop = session != null && session.WagonProductsHere != null && session.WagonProductsHere.Count > 0;
        bool hasWs = session != null && WorkshopWindowView.ResolveKind(session) != WorkshopWindowView.WorkshopKind.None;

        ApplySignVisual(0, activeTab == StationFacilityTab.Market, marketOk);
        ApplySignVisual(1, activeTab == StationFacilityTab.Quests, true);
        ApplySignVisual(2, activeTab == StationFacilityTab.StationHall, true);
        ApplySignVisual(3, activeTab == StationFacilityTab.Workshop, hasWs);

        if (questsBadgeObj && questsBadgeText && session != null)
        {
            int offerCount = session.QuestOffers != null ? session.QuestOffers.Count : 0;
            questsBadgeObj.SetActive(offerCount > 0);
            questsBadgeText.text = offerCount.ToString();
        }
        if (shopBadgeObj && shopBadgeText)
        {
            shopBadgeObj.SetActive(hasShop);
            shopBadgeText.text = "!";
        }
        if (notebookBadgeObj && notebookBadgeText && session != null)
        {
            int rumorCount = session.TavernRumors != null ? session.TavernRumors.Count : 0;
            notebookBadgeObj.SetActive(rumorCount > 0);
            notebookBadgeText.text = rumorCount.ToString();
        }
    }

    void ApplySignVisual(int _index, bool _active, bool _available)
    {
        if (facilitySignBgs == null || _index < 0 || _index >= facilitySignBgs.Length || !facilitySignBgs[_index])
        {
            return;
        }
        var bg = facilitySignBgs[_index];
        bg.color = !_available ? SignLocked : (_active ? SignActive : SignNormal);
        var lblTransform = bg.transform.Find("Label");
        var lbl = lblTransform ? lblTransform.GetComponent<TextMeshProUGUI>() : bg.GetComponentInChildren<TextMeshProUGUI>(true);
        if (lbl)
        {
            lbl.color = _active ? SignTextActive : SignTextNormal;
        }
    }
}
