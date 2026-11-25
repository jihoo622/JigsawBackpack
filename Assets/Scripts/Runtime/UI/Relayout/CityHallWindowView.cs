using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// S6: 시청 부동 창. 도시 물가·선호·산업·평판과 빚 상환(로그라이크 피벗 7단계·계획 3장)을 표시한다.
// 창을 열면 남은 원금·다음 청구·예상 청구액 요약(SettlementText 자리)과 납부·조기 상환·파산 버튼을 보인다.
// 버튼은 프리팹에 없으므로 첫 갱신 때 SettlementText 아래에 런타임으로 만든다(기존 프리팹 호환 유지).
[DisallowMultipleComponent]
public sealed class CityHallWindowView : MonoBehaviour
{
    [SerializeField] FloatingWindow floatingWindow;
    [SerializeField] TextMeshProUGUI titleText;
    [SerializeField] TextMeshProUGUI priceIndexText;
    [SerializeField] CityTradePreferencesView tradePreferencesView;
    [SerializeField] TextMeshProUGUI industryText;
    [SerializeField] TextMeshProUGUI reputationText;
    [SerializeField] TextMeshProUGUI settlementText;

    PuzzleInventoryService session;
    // 런타임으로 만드는 빚 조작 UI. 프리팹 직렬화 참조가 아니므로 프리팹 교체 없이 동작한다.
    bool debtUiBuilt;
    Button payButton;
    Button bankruptcyButton;
    readonly Button[] repayButtons = new Button[3];

    // SettlementText 아래 두 줄 버튼 (벨 에포크 660×520 채무 통지서 여유 배치).
    const float DebtPanelTopY = 382f;
    const float DebtRowHeight = 38f;
    const float DebtRowGap = 10f;
    const float DebtWindowHeight = 490f;
    const float DebtPanelMarginX = 24f;

    public FloatingWindow FloatingWindow => floatingWindow;
    public bool IsOpen => floatingWindow && floatingWindow.IsOpen;

    internal bool TryGetHoveredKeywordLink(Vector2 _screenPosition, out string _linkId)
    {
        _linkId = null;
        return tradePreferencesView && gameObject.activeInHierarchy &&
            tradePreferencesView.TryGetHoveredKeywordLink(_screenPosition, out _linkId);
    }

    void OnEnable()
    {
        session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        GameEvents.CityArrived += OnCityArrived;
        GameEvents.FundsChanged += OnFundsChanged;
        GameEvents.TimeAdvanced += OnTimeAdvanced;
        GameEvents.QuestChanged += OnQuestChanged;
        GameEvents.DebtBillIssued += OnDebtBillIssued;
        GameEvents.DebtBillPaid += OnDebtBillPaid;
        Refresh();
    }

    void OnDisable()
    {
        GameEvents.CityArrived -= OnCityArrived;
        GameEvents.FundsChanged -= OnFundsChanged;
        GameEvents.TimeAdvanced -= OnTimeAdvanced;
        GameEvents.QuestChanged -= OnQuestChanged;
        GameEvents.DebtBillIssued -= OnDebtBillIssued;
        GameEvents.DebtBillPaid -= OnDebtBillPaid;
    }

    public void SetOpen(bool _open, bool _persist = true)
    {
        if (floatingWindow)
        {
            floatingWindow.SetOpen(_open, _persist);
        }
        else if (gameObject.activeSelf != _open)
        {
            gameObject.SetActive(_open);
        }
        if (_open)
        {
            if (floatingWindow) floatingWindow.BringToFront();
            Refresh();
        }
    }

    public void Refresh()
    {
        session ??= SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (session == null || session.CityData == null)
        {
            return;
        }
        var city = session.CityData;
        if (titleText)
        {
            titleText.text = Presentation.CityHallWindowTitle(city.displayName);
        }
        if (priceIndexText)
        {
            string regionText = city.buyPercentOfBaseValue > 0 ? $"{city.buyPercentOfBaseValue}%" : "-";
            string sellText = city.sellPercentOfFinalValue > 0 ? $"{city.sellPercentOfFinalValue}%" : "-";
            priceIndexText.text = $"{regionText} / {sellText}";
        }
        if (tradePreferencesView)
        {
            tradePreferencesView.Show(Presentation.GetCityTradePreferences(city));
        }
        if (industryText)
        {
            string workshopName = session.HasButchery()
                ? (session.ButcheryAction()?.title ?? string.Empty)
                : session.HasModification()
                    ? (session.ModificationAction()?.title ?? string.Empty)
                    : session.HasRefining()
                        ? (session.RefiningAction()?.title ?? string.Empty)
                        : Presentation.BuildingWorkshopEmpty;
            industryText.text = Presentation.CityHallIndustryFormat(workshopName);
        }
        if (reputationText)
        {
            reputationText.text = Presentation.CityHallReputationFormat(
                session.Reputation, session.MaxActiveQuests);
        }
        // 14일 결산 목표 대신 빚 상환 요약을 보인다(로그라이크 피벗 7단계·계획 10장).
        if (settlementText && session.Time != null)
        {
            settlementText.text = BuildDebtSummary();
        }
        EnsureDebtUi();
        RefreshDebtButtons();
    }

    // 빚 요약 두 줄. 청구 미납이면 청구 내역과 납부 전 제약을 보인다.
    string BuildDebtSummary()
    {
        if (session.RunStatus != PuzzleRunStatus.InProgress)
        {
            return Presentation.PuzzleRunStatusText(session.RunStatus);
        }
        if (session.IsBillDue)
        {
            return Presentation.DebtWindowSummaryDue(session.CurrentBillIndex + 1, session.CurrentDueInterest,
                session.CurrentDuePrincipal, session.CurrentDueTotal)
                + "\n" + Presentation.DebtWindowDueHint;
        }
        if (!session.HasDebtBillsRemaining)
        {
            return Presentation.DebtWindowSummaryPrincipal(session.RemainingPrincipal, session.PrepaidPrincipalCredit)
                + "\n" + Presentation.DebtWindowNoBills;
        }
        var estimate = session.NextBillBreakdown;
        return Presentation.DebtWindowSummaryPrincipal(session.RemainingPrincipal, session.PrepaidPrincipalCredit)
            + "\n" + Presentation.DebtWindowSummaryBill(session.TurnsUntilNextBill, estimate.Interest,
                estimate.MinPrincipal, estimate.Total);
    }

    // 청구 납부. 자금이 모자라면 시장에서 팔아 마련해야 한다(미납 중에는 출발·대기가 막힌다).
    void OnPayClicked()
    {
        if (session == null || !session.PayCurrentBill())
        {
            Refresh();
            return;
        }
        Refresh();
    }

    // 파산 선언(패배). 청구를 끝내 납부하지 못하겠을 때 스스로 고른다.
    void OnBankruptcyClicked()
    {
        session?.DeclareBankruptcy();
        Refresh();
    }

    void OnRepay100Clicked()
    {
        RepayEarly(100);
    }

    void OnRepay500Clicked()
    {
        RepayEarly(500);
    }

    void OnRepayAllClicked()
    {
        if (session != null && session.RemainingPrincipal > 0)
        {
            session.RepayPrincipalEarly(session.RemainingPrincipal);
        }
        Refresh();
    }

    void RepayEarly(long _requested)
    {
        if (session == null || session.RemainingPrincipal <= 0)
        {
            return;
        }
        // 조기 상환 범위: 0 < 금액 <= min(자금, 남은 원금).
        long amount = Math.Min(_requested, Math.Min(session.Funds, session.RemainingPrincipal));
        if (amount > 0)
        {
            session.RepayPrincipalEarly(amount);
        }
        Refresh();
    }

    // 첫 갱신 때 SettlementText 아래에 납부·조기 상환·파산 버튼을 만들고 창을 늘린다.
    void EnsureDebtUi()
    {
        if (debtUiBuilt || settlementText == null || session == null || session.Time == null)
        {
            return;
        }
        var parent = settlementText.transform.parent as RectTransform;
        if (parent == null)
        {
            return;
        }
        debtUiBuilt = true;
        if (floatingWindow)
        {
            var size = floatingWindow.DefaultSize;
            if (size.y < DebtWindowHeight)
            {
                floatingWindow.SetDefaultSize(new Vector2(size.x, DebtWindowHeight));
            }
        }

        var palette = Resources.Load<UIPalette>("UI/UIPalette");
        float availW = Mathf.Max(500f, parent.rect.width - DebtPanelMarginX * 2f);
        float gap = 10f;
        float firstRowY = DebtPanelTopY;
        float payW = Mathf.Round((availW - gap) * 0.62f);
        float bankruptW = availW - gap - payW;
        payButton = CreateDebtButton(parent, "DebtPayButton", DebtPanelMarginX, firstRowY, payW, palette, OnPayClicked);
        bankruptcyButton = CreateDebtButton(parent, "DebtBankruptcyButton", DebtPanelMarginX + payW + gap, firstRowY, bankruptW,
            palette, OnBankruptcyClicked);
        float secondRowY = firstRowY + DebtRowHeight + DebtRowGap;
        float r1W = Mathf.Round((availW - gap * 2f) * 0.27f);
        float r2W = r1W;
        float r3W = availW - gap * 2f - r1W - r2W;
        repayButtons[0] = CreateDebtButton(parent, "DebtRepay100Button", DebtPanelMarginX, secondRowY, r1W,
            palette, OnRepay100Clicked);
        repayButtons[1] = CreateDebtButton(parent, "DebtRepay500Button", DebtPanelMarginX + r1W + gap, secondRowY, r2W,
            palette, OnRepay500Clicked);
        repayButtons[2] = CreateDebtButton(parent, "DebtRepayAllButton", DebtPanelMarginX + r1W + r2W + gap * 2f, secondRowY, r3W,
            palette, OnRepayAllClicked);
    }

    // SettlementText를 복제해 폰트·머티리얼을 유지하는 라벨 붙은 단색 버튼.
    Button CreateDebtButton(RectTransform _parent, string _name, float _x, float _topY, float _width,
        UIPalette _palette, UnityAction _onClick)
    {
        var go = new GameObject(_name, typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = (RectTransform)go.transform;
        rect.SetParent(_parent, false);
        // 창 내용과 같은 상단 기준 좌표계다(앵커 상단 왼쪽, 피벗 왼쪽 위).
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(_x, -_topY);
        rect.sizeDelta = new Vector2(_width, DebtRowHeight);
        var image = go.GetComponent<Image>();
        bool isEarlyCoin = _name.Contains("Repay");
        bool isBankrupt = _name.Contains("Bankruptcy");
        image.color = isEarlyCoin
            ? new Color(0.94f, 0.79f, 0.39f, 1f)
            : isBankrupt
                ? new Color(0.95f, 0.83f, 0.80f, 1f)
                : new Color(0.19f, 0.37f, 0.35f, 1f);
        var outline = go.AddComponent<Outline>();
        outline.effectColor = isBankrupt ? new Color(0.63f, 0.24f, 0.21f, 1f) : new Color(0.55f, 0.38f, 0.16f, 1f);
        outline.effectDistance = new Vector2(2f, -2f);
        var button = go.GetComponent<Button>();
        var label = Instantiate(settlementText, rect);
        label.name = "Label";
        var binder = label.GetComponent<UIPaletteBinder>();
        if (binder)
        {
            Destroy(binder);
        }
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = Vector2.zero;
        label.rectTransform.offsetMax = Vector2.zero;
        label.text = string.Empty;
        label.fontSize = 13;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.color = isEarlyCoin
            ? new Color(0.29f, 0.18f, 0.08f, 1f)
            : isBankrupt
                ? new Color(0.55f, 0.16f, 0.13f, 1f)
                : new Color(0.98f, 0.94f, 0.83f, 1f);
        button.onClick.AddListener(_onClick);
        return button;
    }

    // 런 상태·자금에 맞춰 버튼 문구와 활성화를 맞춘다. 납부는 청구 때만, 파산 선언은 청구 미납 때만 가능하다.
    void RefreshDebtButtons()
    {
        if (!debtUiBuilt)
        {
            return;
        }
        bool inProgress = session != null && session.RunStatus == PuzzleRunStatus.InProgress && session.Time != null;
        if (!inProgress)
        {
            SetButton(payButton, string.Empty, false);
            SetButton(bankruptcyButton, string.Empty, false);
            foreach (var button in repayButtons)
            {
                SetButton(button, string.Empty, false);
            }
            return;
        }

        bool due = session.IsBillDue;
        SetButton(payButton, Presentation.DebtWindowPayButton(session.CurrentDueTotal),
            due && session.Funds >= session.CurrentDueTotal);
        SetButton(bankruptcyButton, Presentation.DebtWindowBankruptcy, due);
        long repayable = Math.Min(session.Funds, session.RemainingPrincipal);
        SetButton(repayButtons[0], Presentation.DebtWindowRepay100, session.RemainingPrincipal > 0 && repayable >= 100);
        SetButton(repayButtons[1], Presentation.DebtWindowRepay500, session.RemainingPrincipal > 0 && repayable >= 500);
        SetButton(repayButtons[2], Presentation.DebtWindowRepayAll(session.RemainingPrincipal),
            session.RemainingPrincipal > 0 && repayable >= session.RemainingPrincipal);
    }

    static void SetButton(Button _button, string _label, bool _interactable)
    {
        if (!_button)
        {
            return;
        }
        _button.interactable = _interactable;
        var label = _button.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label)
        {
            label.text = _label;
        }
    }

    void OnCityArrived(GameEvents.CityArrivalInfo _info) => Refresh();
    void OnFundsChanged(GameEvents.FundsInfo _info) => Refresh();
    void OnTimeAdvanced(GameEvents.TimeAdvanceInfo _info) => Refresh();
    void OnQuestChanged(GameEvents.QuestInfo _info) => Refresh();
    void OnDebtBillIssued(GameEvents.DebtBillInfo _info) => Refresh();
    void OnDebtBillPaid(GameEvents.DebtBillInfo _info) => Refresh();
}
