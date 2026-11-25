using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// S2: 상단 고정 HUD 바(16, 12, 1888, 56). PuzzleCityView에서 분리된 HUD 전용 뷰.
[DisallowMultipleComponent]
public sealed class TopHudView : MonoBehaviour
{
    [SerializeField] TextMeshProUGUI cityName;
    [SerializeField] TextMeshProUGUI timeLabel;
    [SerializeField] Image dayNightBar;
    [SerializeField] Image nightSegmentA;
    [SerializeField] Image nightSegmentB;
    [SerializeField] RectTransform clockMarker;
    [SerializeField] TextMeshProUGUI deadlineTitle;
    [SerializeField] TextMeshProUGUI deadlineLabel;
    [SerializeField] TextMeshProUGUI funds;
    [SerializeField] Button clearButton;
    [SerializeField] TextMeshProUGUI clearLabel;
    [SerializeField] Button pauseButton;
    [SerializeField] TextMeshProUGUI pauseLabel;
    [SerializeField] PuzzleInventoryPresenter inventoryPresenter;
    [SerializeField] PauseMenu pauseMenu;
    // v5.3 벨 에포크 다이제틱 상단 HUD 추가 요소 (프리팹에 있으면 자동 바인딩)
    [SerializeField] TextMeshProUGUI stationMetaText;
    [SerializeField] Button rumorTicketButton;
    [SerializeField] TextMeshProUGUI rumorTicketText;
    [SerializeField] Button pocketWatchWaitButton;
    [SerializeField] TextMeshProUGUI pocketWatchSubText;
    [SerializeField] Image[] debtWaxPips;
    [SerializeField] Image debtTagBackground;
    [SerializeField] TextMeshProUGUI debtPrincipalText;
    [SerializeField] Button reputationNotebookButton;
    [SerializeField] TextMeshProUGUI reputationSummaryText;

    long? displayedFunds;
    long targetFunds;
    Coroutine fundsAnimation;

    void OnEnable()
    {
        if (clearButton)
        {
            clearButton.onClick.AddListener(OnClearClicked);
        }
        if (pauseButton)
        {
            pauseButton.onClick.AddListener(OnPauseClicked);
        }
        if (rumorTicketButton)
        {
            rumorTicketButton.onClick.AddListener(OnNotebookRequested);
        }
        if (reputationNotebookButton)
        {
            reputationNotebookButton.onClick.AddListener(OnNotebookRequested);
        }
        if (pocketWatchWaitButton)
        {
            pocketWatchWaitButton.onClick.AddListener(OnWaitOneTurnClicked);
        }
        if (pauseLabel)
        {
            pauseLabel.text = Presentation.TopHudPause;
        }
        GameEvents.CityArrived += OnHudSessionChanged;
        GameEvents.TavernRumorRecorded += OnHudRumorChanged;
        GameEvents.TimeAdvanced += OnHudTimeChanged;
        GameEvents.ProficiencyChanged += OnHudProficiencyChanged;
        GameEvents.PuzzleActionCommitted += OnHudActionChanged;
        RefreshBelleEpoqueExtras();
    }

    void OnDisable()
    {
        StopFundsAnimation();
        if (clearButton)
        {
            clearButton.onClick.RemoveListener(OnClearClicked);
        }
        if (pauseButton)
        {
            pauseButton.onClick.RemoveListener(OnPauseClicked);
        }
        if (rumorTicketButton)
        {
            rumorTicketButton.onClick.RemoveListener(OnNotebookRequested);
        }
        if (reputationNotebookButton)
        {
            reputationNotebookButton.onClick.RemoveListener(OnNotebookRequested);
        }
        if (pocketWatchWaitButton)
        {
            pocketWatchWaitButton.onClick.RemoveListener(OnWaitOneTurnClicked);
        }
        GameEvents.CityArrived -= OnHudSessionChanged;
        GameEvents.TavernRumorRecorded -= OnHudRumorChanged;
        GameEvents.TimeAdvanced -= OnHudTimeChanged;
        GameEvents.ProficiencyChanged -= OnHudProficiencyChanged;
        GameEvents.PuzzleActionCommitted -= OnHudActionChanged;
    }

    void OnHudSessionChanged(GameEvents.CityArrivalInfo _info) => RefreshBelleEpoqueExtras();
    void OnHudRumorChanged(GameEvents.TavernRumorInfo _info) => RefreshBelleEpoqueExtras();
    void OnHudTimeChanged(GameEvents.TimeAdvanceInfo _info) => RefreshBelleEpoqueExtras();
    void OnHudProficiencyChanged(GameEvents.ProficiencyInfo _info) => RefreshBelleEpoqueExtras();
    void OnHudActionChanged(GameEvents.PuzzleActionInfo _info) => RefreshBelleEpoqueExtras();

    public void RefreshBelleEpoqueExtras()
    {
        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (session == null)
        {
            return;
        }
        if (stationMetaText && session.CityData != null)
        {
            string region = session.RegionData != null ? session.RegionData.displayName : string.Empty;
            bool hasShop = session.WagonProductsHere != null && session.WagonProductsHere.Count > 0;
            bool hasWs = session.HasButchery() || session.HasModification() || session.HasRefining();
            string fac = hasShop && hasWs ? "화차고 · 작업장"
                : hasShop ? "화차고 이용 가능"
                : hasWs ? "작업장 이용 가능"
                : "교역 거점";
            stationMetaText.text = string.IsNullOrEmpty(region) ? fac : $"{region} · {fac}";
        }
        if (rumorTicketText)
        {
            string rumor = session.CurrentTavernRumor;
            if (string.IsNullOrEmpty(rumor) && session.TavernRumors != null && session.TavernRumors.Count > 0)
            {
                rumor = session.TavernRumors[session.TavernRumors.Count - 1].Message;
            }
            rumorTicketText.text = string.IsNullOrEmpty(rumor)
                ? "역에 도착하면 역무원의 귀띔이 자동으로 기록됩니다. (클릭: 수첩 N)"
                : rumor;
        }
        if (pocketWatchWaitButton)
        {
            pocketWatchWaitButton.interactable = session.CanWait && !PuzzleMapPresenter.IsAnyTravelAnimating;
        }
        if (pocketWatchSubText && session.Time != null)
        {
            pocketWatchSubText.text = session.IsBillDue
                ? "청구 미납 · 대기 불가"
                : $"시계 클릭 · 1턴 대기 ({session.Time.ElapsedTurns}턴)";
        }
        if (reputationSummaryText)
        {
            reputationSummaryText.text = $"평판 {session.Reputation} · 편성 {session.WagonCount}/{session.MaxWagonCount}량 (수첩 N)";
        }
        UpdateDebtVisuals(session);
    }

    void UpdateDebtVisuals(PuzzleInventoryService _session)
    {
        if (_session == null)
        {
            return;
        }
        if (debtPrincipalText)
        {
            debtPrincipalText.text = _session.IsBillDue
                ? $"미납 {_session.CurrentDueTotal:N0}$ · 출발 차단"
                : $"남은 원금 {_session.RemainingPrincipal:N0}$ · {Math.Max(0, _session.TurnsUntilNextBill)}턴 후";
        }
        if (debtTagBackground)
        {
            debtTagBackground.color = _session.IsBillDue
                ? new Color(0.95f, 0.77f, 0.73f, 1f)
                : new Color(0.95f, 0.87f, 0.71f, 1f);
        }
        if (debtWaxPips != null && debtWaxPips.Length > 0)
        {
            int filled = _session.IsBillDue
                ? debtWaxPips.Length
                : Mathf.Clamp(debtWaxPips.Length - (int)Math.Max(0, _session.TurnsUntilNextBill), 0, debtWaxPips.Length);
            Color onCol = new Color(0.66f, 0.25f, 0.21f, 1f);
            Color offCol = new Color(0.75f, 0.63f, 0.45f, 0.55f);
            for (int i = 0; i < debtWaxPips.Length; i++)
            {
                if (debtWaxPips[i])
                {
                    debtWaxPips[i].color = i < filled ? onCol : offCol;
                }
            }
        }
    }

    void OnNotebookRequested()
    {
        var workspace = SceneServices.Find<BelleWorkspaceController>(gameObject.scene);
        if (workspace)
        {
            workspace.ToggleNotebook();
            return;
        }
        GameEvents.RaiseNotebookOpenRequested(PuzzleNotebookTab.Rumors);
    }

    void OnWaitOneTurnClicked()
    {
        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (session == null || PuzzleMapPresenter.IsAnyTravelAnimating)
        {
            return;
        }
        if (session.IsBillDue)
        {
            OnClearClicked();
            return;
        }
        if (!session.Wait())
        {
            var banner = SceneServices.Find<StatusBannerView>(gameObject.scene);
            banner?.ShowStatus("지금은 1턴 대기할 수 없습니다.");
            return;
        }
        RefreshBelleEpoqueExtras();
    }

    public void Initialize(long _clearCost)
    {
        if (clearLabel)
        {
            clearLabel.text = debtTagBackground ? "RMC" : Presentation.PuzzleClearButton(_clearCost);
        }
        if (pauseLabel)
        {
            pauseLabel.text = Presentation.TopHudPause;
        }
    }

    public void ShowCity(string _name)
    {
        if (cityName)
        {
            cityName.text = _name;
        }
    }

    public void ShowTime(PuzzleTimeManager _time)
    {
        if (_time == null)
        {
            return;
        }
        if (timeLabel)
        {
            timeLabel.text = Presentation.PuzzleTime(_time);
        }
        ShowDayNight(_time);
        // 남은 기한 카드는 빚 다음 청구 표시로 바뀌었다(로그라이크 피벗 7단계). 갱신은 ShowDebt가 맡는다.
    }

    // HUD 다음 청구 카드. "다음 청구 N턴 후 (금액)" 또는 미납 청구액을 경고색으로 보인다.
    public void ShowDebt(PuzzleInventoryService _session)
    {
        if (_session == null || _session.Time == null)
        {
            return;
        }
        bool isBelleTag = debtTagBackground != null;
        Color inkTitle = new Color(0.48f, 0.12f, 0.10f, 1f);
        Color inkValue = new Color(0.28f, 0.08f, 0.06f, 1f);
        Color inkDue = new Color(0.66f, 0.08f, 0.06f, 1f);

        if (_session.IsBillDue)
        {
            if (deadlineTitle)
            {
                deadlineTitle.gameObject.SetActive(true);
                deadlineTitle.text = isBelleTag ? "빚 청구 미납!" : Presentation.DebtHudDueTitle;
                deadlineTitle.color = isBelleTag ? inkDue : Presentation.PuzzleHeading;
            }
            if (deadlineLabel)
            {
                deadlineLabel.gameObject.SetActive(true);
                deadlineLabel.text = isBelleTag
                    ? $"미납 {_session.CurrentDueTotal:N0}$"
                    : Presentation.DebtHudBillDue(_session.CurrentDueTotal);
                deadlineLabel.color = isBelleTag ? inkDue : Presentation.PuzzleTooltipRed;
            }
            UpdateDebtVisuals(_session);
            return;
        }
        if (!_session.HasDebtBillsRemaining)
        {
            if (deadlineTitle)
            {
                deadlineTitle.gameObject.SetActive(false);
            }
            if (deadlineLabel)
            {
                deadlineLabel.gameObject.SetActive(false);
            }
            UpdateDebtVisuals(_session);
            return;
        }
        if (deadlineTitle)
        {
            deadlineTitle.gameObject.SetActive(true);
            deadlineTitle.text = isBelleTag ? "다음 빚 청구" : Presentation.DebtHudTitle;
            deadlineTitle.color = isBelleTag ? inkTitle : Presentation.PuzzleHeading;
        }
        if (deadlineLabel)
        {
            deadlineLabel.gameObject.SetActive(true);
            deadlineLabel.text = isBelleTag
                ? $"{_session.NextBillEstimate:N0}$"
                : Presentation.DebtHudNextBill(_session.TurnsUntilNextBill, _session.NextBillEstimate);
            deadlineLabel.color = isBelleTag ? inkValue : Presentation.PuzzleHeading;
        }
        UpdateDebtVisuals(_session);
    }

    public void ShowDayNight(PuzzleTimeManager _time)
    {
        if (!dayNightBar || !nightSegmentA || !nightSegmentB || !clockMarker)
        {
            return;
        }
        dayNightBar.color = Presentation.TimeDayBar;
        nightSegmentA.color = Presentation.TimeNightBar;
        nightSegmentB.color = Presentation.TimeNightBar;
        float day = PuzzleTimeManager.HOURS_PER_DAY;
        float now = _time.HourOfDay + PuzzleTimeManager.HOURS_PER_TURN / 2f;
        float start = Mathf.Repeat(_time.NightStartHourOfDay - now + day / 2f, day) / day;
        float end = start + _time.NightLengthHours / day;
        SetSpan(nightSegmentA, start, Mathf.Min(end, 1f));
        nightSegmentB.gameObject.SetActive(end > 1f);
        if (end > 1f)
        {
            SetSpan(nightSegmentB, 0f, end - 1f);
        }
        clockMarker.anchorMin = new Vector2(0.5f, clockMarker.anchorMin.y);
        clockMarker.anchorMax = new Vector2(0.5f, clockMarker.anchorMax.y);
        clockMarker.anchoredPosition = new Vector2(0f, clockMarker.anchoredPosition.y);
        if (clockMarker.TryGetComponent<Graphic>(out var markerGraphic))
        {
            markerGraphic.color = Presentation.PuzzleTimeAccent;
        }
    }

    public void ShowEndless()
    {
        if (clearLabel)
        {
            clearLabel.text = Presentation.PuzzleEndlessLabel;
        }
    }

    public void ShowFunds(long _funds, bool _canClear)
    {
        if (clearButton)
        {
            clearButton.interactable = _canClear;
        }
        if (!funds)
        {
            return;
        }
        funds.richText = true;
        if (!displayedFunds.HasValue)
        {
            displayedFunds = _funds;
            targetFunds = _funds;
            funds.text = Presentation.RunEndMoney(_funds);
            return;
        }
        if (fundsAnimation != null && _funds == targetFunds)
        {
            return;
        }
        if (fundsAnimation == null && _funds == displayedFunds.Value)
        {
            funds.text = Presentation.RunEndMoney(_funds);
            return;
        }
        StopFundsAnimation();

        long from = displayedFunds.Value;
        targetFunds = _funds;
        if (!isActiveAndEnabled)
        {
            displayedFunds = _funds;
            funds.text = Presentation.RunEndMoney(_funds);
            return;
        }
        fundsAnimation = StartCoroutine(AnimateFunds(from, _funds));
    }

    IEnumerator AnimateFunds(long _before, long _after)
    {
        const float countSeconds = 0.55f;
        const float holdSeconds = 0.85f;
        Color highlight = _after < _before ? Presentation.PuzzleTooltipRed : Presentation.PuzzleTooltipGreen;
        string color = ColorUtility.ToHtmlStringRGB(highlight);
        for (float elapsed = 0f; elapsed < holdSeconds; elapsed += Time.unscaledDeltaTime)
        {
            decimal progress = (decimal)Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / countSeconds));
            long value = (long)Math.Round(_before * (1m - progress) + _after * progress, MidpointRounding.AwayFromZero);
            displayedFunds = value;
            funds.text = $"<color=#{color}>{Presentation.RunEndMoney(value)}</color>";
            yield return null;
        }
        displayedFunds = _after;
        funds.text = Presentation.RunEndMoney(_after);
        fundsAnimation = null;
    }

    void StopFundsAnimation()
    {
        if (fundsAnimation != null)
        {
            StopCoroutine(fundsAnimation);
            fundsAnimation = null;
            displayedFunds = targetFunds;
            if (funds)
            {
                funds.text = Presentation.RunEndMoney(targetFunds);
            }
        }
    }

    static void SetSpan(Image _segment, float _from, float _to)
    {
        var rect = _segment.rectTransform;
        rect.anchorMin = new Vector2(_from, 0f);
        rect.anchorMax = new Vector2(_to, 1f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    void OnClearClicked()
    {
        // 14일 결산 버튼을 시청(빚 상환 창) 버튼으로 바꿨다(로그라이크 피벗 7단계·계획 10장).
        var controller = SceneServices.Find<RelayoutRootController>(gameObject.scene);
        controller?.OpenStationBuilding(TownBuildingButton.BuildingKind.CityHall);
    }

    void OnPauseClicked()
    {
        var runEnd = SceneServices.Find<RunEndPresenter>(gameObject.scene);
        if (runEnd && runEnd.IsOpen)
        {
            return;
        }
        var pause = pauseMenu ? pauseMenu : SceneServices.Find<PauseMenu>(gameObject.scene);
        pause?.Open();
    }
}
