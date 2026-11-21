using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// S6: 대기 부동 창. 대기 1턴(게임 6시간) 진행만 제공한다. 옛 1~4턴 휴식 선택과 아침까지 대기 버튼은 제거했다.
[DisallowMultipleComponent]
public sealed class RestWindowView : MonoBehaviour
{
    [SerializeField] FloatingWindow floatingWindow;
    [SerializeField] TextMeshProUGUI titleText;
    [SerializeField] TextMeshProUGUI turnLabel;
    [SerializeField] Button earlierButton;
    [SerializeField] Button laterButton;
    [SerializeField] Button restButton;
    [SerializeField] TextMeshProUGUI restButtonLabel;
    [SerializeField] Button waitMorningButton;
    [SerializeField] TextMeshProUGUI waitMorningLabel;
    [SerializeField] TextMeshProUGUI settlementPreviewText;
    [SerializeField] TextMeshProUGUI statusText;

    PuzzleInventoryService session;

    public FloatingWindow FloatingWindow => floatingWindow;
    public bool IsOpen => floatingWindow && floatingWindow.IsOpen;

    void OnEnable()
    {
        session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (restButton) restButton.onClick.AddListener(OnWait);
        // 턴 선택(+/-)과 아침까지 대기 버튼은 대기 1턴 단일 행동으로 대체되므로 감춘다.
        if (earlierButton) earlierButton.gameObject.SetActive(false);
        if (laterButton) laterButton.gameObject.SetActive(false);
        if (waitMorningButton) waitMorningButton.gameObject.SetActive(false);
        if (waitMorningLabel) waitMorningLabel.gameObject.SetActive(false);
        GameEvents.TimeAdvanced += OnTimeAdvanced;
        GameEvents.CityArrived += OnCityArrived;
        GameEvents.FundsChanged += OnFundsChanged;
        GameEvents.PuzzleRunSettled += OnRunEnded;
        GameEvents.PuzzleRunEnded += OnRunEnded;
        PuzzleMapPresenter.TravelAnimatingChanged += OnTravelAnimatingChanged;
        Refresh();
    }

    void OnDisable()
    {
        if (restButton) restButton.onClick.RemoveListener(OnWait);
        GameEvents.TimeAdvanced -= OnTimeAdvanced;
        GameEvents.CityArrived -= OnCityArrived;
        GameEvents.FundsChanged -= OnFundsChanged;
        GameEvents.PuzzleRunSettled -= OnRunEnded;
        GameEvents.PuzzleRunEnded -= OnRunEnded;
        PuzzleMapPresenter.TravelAnimatingChanged -= OnTravelAnimatingChanged;
    }

    public void SetOpen(bool _open, bool _persist = true)
    {
        if (_open)
        {
            session ??= SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        }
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
            Refresh();
        }
    }

    public void Refresh()
    {
        session ??= SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (session == null || session.Time == null)
        {
            return;
        }
        if (titleText)
        {
            titleText.text = Presentation.RestWindowTitle(session.CityData?.displayName ?? string.Empty);
        }
        bool inProgress = session.RunStatus == PuzzleRunStatus.InProgress && !PuzzleMapPresenter.IsAnyTravelAnimating;
        bool canWait = inProgress && session.CanWait;
        if (turnLabel)
        {
            turnLabel.text = Presentation.StationRestUntil(session.TurnSlotAfter(PuzzleInventoryService.WaitTurns),
                PuzzleInventoryService.WaitTurns);
        }
        if (restButton) restButton.interactable = canWait;
        if (restButtonLabel) restButtonLabel.text = Presentation.StationRest;

        if (settlementPreviewText)
        {
            // 목표 잔액 대신 빚 요약을 보인다(로그라이크 피벗 7단계). 미납 청구가 있으면 대기도 막힌다.
            settlementPreviewText.text = session.IsBillDue
                ? Presentation.DebtSummaryDue(session.CurrentDueTotal)
                : Presentation.DebtSummaryNext(session.RemainingPrincipal, session.TurnsUntilNextBill,
                    session.NextBillEstimate);
        }
        if (statusText)
        {
            statusText.text = Presentation.RestWindowHint;
        }
    }

    void OnWait()
    {
        if (!PuzzleMapPresenter.IsAnyTravelAnimating && session != null && session.Wait())
        {
            Refresh();
        }
    }

    void OnTimeAdvanced(GameEvents.TimeAdvanceInfo _info) => Refresh();
    void OnCityArrived(GameEvents.CityArrivalInfo _info) => Refresh();
    void OnFundsChanged(GameEvents.FundsInfo _info) => Refresh();
    void OnRunEnded(GameEvents.PuzzleRunInfo _result) => Refresh();
    void OnTravelAnimatingChanged(bool _animating) => Refresh();
}
