using System;

// 빚 상환(로그라이크 피벗 7단계·계획 3장·11장). 빚을 지고 시작해 정해진 회차마다 이자와 최소 원금을 납부한다.
// 청구 미납 중에는 출발·대기가 막히고, 그 역 시장에서 화물·화차를 팔아 자금을 마련한다.
// 원금이 0이 되면 즉시 승리, 끝내 청구를 납부하지 못하면 파산(패배)한다. 14일 결산은 빚 상환으로 대체되었다.
// 일정의 단일 원본은 TrainventoryDebtTableData이고, 상태만 여기에 둔다.
public sealed partial class PuzzleInventoryService
{
    TrainventoryDebtScheduleData debtSchedule;
    long remainingPrincipal;
    long nextBillTurn;
    int currentBillIndex;
    long prepaidPrincipalCredit;
    bool isBillDue;
    long currentDueInterest;
    long currentDuePrincipal;
    long currentDueTotal;

    // 남은 원금. 0이 되는 순간 승리다.
    public long RemainingPrincipal => remainingPrincipal;
    // 0부터 센 청구 회차. 납부가 끝난 회차 수이기도 하다.
    public int CurrentBillIndex => currentBillIndex;
    // 다음 청구가 열리는 턴(경계). 현재 청구가 밀려 있으면 다음 청구 턴은 이미 지나갔다는 뜻이다.
    public long NextBillTurn => nextBillTurn;
    // 조기 상환 누적 충당금. 다음 회차부터 최소 원금에 차례로 충당된다(계획 3장).
    public long PrepaidPrincipalCredit => prepaidPrincipalCredit;
    // 현재 청구 미납 여부. true인 동안 출발·대기가 막힌다.
    public bool IsBillDue => isBillDue;
    public long CurrentDueInterest => currentDueInterest;
    public long CurrentDuePrincipal => currentDuePrincipal;
    public long CurrentDueTotal => currentDueTotal;
    // 일정의 전체 청구 회차 수. CurrentBillIndex와 함께 "납부한 회차 / 전체"로 쓴다.
    public int DebtBillCount => debtSchedule?.minimumPrincipals.Length ?? 0;
    // 아직 열릴 청구가 남아 있는지. 런이 30턴을 지나도(무한 모드) 남은 원금이 없으면 false다.
    public bool HasDebtBillsRemaining => debtSchedule != null && currentBillIndex < DebtBillCount;
    // 다음 청구까지 남은 턴. 청구 예정이 없으면 -1이다.
    public long TurnsUntilNextBill => HasDebtBillsRemaining && Time != null
        ? Math.Max(0, nextBillTurn - Time.ElapsedTurns) : -1;
    // 다음에 내게 될 금액의 예상치. 미납 청구가 있으면 그 청구액이다.
    public long NextBillEstimate => NextBillBreakdown.Total;
    // 다음 청구의 내역(이자 + 최소 원금). 창·HUD의 예상 청구액 표시가 쓴다.
    public PuzzleDebtBillBreakdown NextBillBreakdown => isBillDue
        ? new PuzzleDebtBillBreakdown(currentDueInterest, currentDuePrincipal)
        : EstimateBreakdown(remainingPrincipal);

    // 런 시작 때 빚 일정을 잡는다. Initialize가 호출한다.
    void ResetDebt()
    {
        debtSchedule = tables.DefaultDebtSchedule;
        remainingPrincipal = debtSchedule.startingPrincipal;
        nextBillTurn = debtSchedule.billingIntervalTurns;
        currentBillIndex = 0;
        prepaidPrincipalCredit = 0;
        isBillDue = false;
        currentDueInterest = 0;
        currentDuePrincipal = 0;
        currentDueTotal = 0;
    }

    // 턴 경계마다 청구 회차를 연다. CommitTimeAdvance가 호출한다.
    // 한 행동이 여러 청구 경계를 넘어도 미납 청구는 하나만 열고, 다음 회차는 납부 직후 다시 검사해 연다(순차 납부).
    internal void DebtOnTimeAdvanced()
    {
        if (RunStatus != PuzzleRunStatus.InProgress || isBillDue || !HasDebtBillsRemaining || Time == null)
        {
            return;
        }
        if (Time.ElapsedTurns < nextBillTurn)
        {
            return;
        }
        IssueDebtBill();
    }

    void IssueDebtBill()
    {
        long scheduledMin = debtSchedule.minimumPrincipals[currentBillIndex];
        long interest = DebtInterestOf(remainingPrincipal);
        long minDue = ScheduledMinDue(scheduledMin, remainingPrincipal);
        prepaidPrincipalCredit -= Math.Min(prepaidPrincipalCredit, scheduledMin);
        currentDueInterest = interest;
        currentDuePrincipal = minDue;
        currentDueTotal = checked(interest + minDue);
        isBillDue = true;
        nextBillTurn += debtSchedule.billingIntervalTurns;
        GameEvents.RaiseDebtBillIssued(this, currentBillIndex, currentDueInterest, currentDuePrincipal,
            currentDueTotal, remainingPrincipal, Time.ElapsedTurns);
    }

    // 이자 = 남은 원금 × 이율 / 100, 소수 첫째 자리 반올림(AwayFromZero). 2,050×5% = 102.5 → 103이다.
    long DebtInterestOf(long _principal)
    {
        decimal raw = _principal * debtSchedule.interestRatePercent / 100m;
        return (long)Math.Round(raw, 0, MidpointRounding.AwayFromZero);
    }

    // 이번 회차의 최소 원금. 조기 상환 충당금을 차례로 차감하고 남은 원금을 넘지 않게 한다.
    // 마지막 회차는 남은 원금을 전부 청구한다(계획 3장: 조기 상환이 없으면 마지막 회차에 원금이 0이 된다).
    long ScheduledMinDue(long _scheduledMin, long _principal)
    {
        if (currentBillIndex == DebtBillCount - 1)
        {
            return _principal;
        }
        long credited = Math.Max(0, _scheduledMin - Math.Min(prepaidPrincipalCredit, _scheduledMin));
        return Math.Min(credited, _principal);
    }

    PuzzleDebtBillBreakdown EstimateBreakdown(long _principal)
    {
        if (!HasDebtBillsRemaining || debtSchedule == null)
        {
            return new PuzzleDebtBillBreakdown(0, 0);
        }
        return new PuzzleDebtBillBreakdown(DebtInterestOf(_principal),
            ScheduledMinDue(debtSchedule.minimumPrincipals[currentBillIndex], _principal));
    }

    // 현재 청구를 납부한다. 자금이 모자라면 실패하고, 그 역 시장에서 팔아 자금을 마련해야 한다.
    internal bool PayCurrentBill()
    {
        string failure = RunStatus != PuzzleRunStatus.InProgress ? "run_finished"
            : !isBillDue ? "no_due_bill"
            : Funds < currentDueTotal ? "insufficient_funds"
            : null;
        if (failure != null)
        {
            RecordAction(PuzzleActionKind.PayDebtBill, failure);
            return false;
        }

        long previousFunds = Funds;
        Funds = checked(Funds - currentDueTotal);
        remainingPrincipal = checked(remainingPrincipal - currentDuePrincipal);
        int paidIndex = currentBillIndex;
        long paidInterest = currentDueInterest;
        long paidPrincipal = currentDuePrincipal;
        long paidTotal = currentDueTotal;
        isBillDue = false;
        currentDueInterest = 0;
        currentDuePrincipal = 0;
        currentDueTotal = 0;
        currentBillIndex++;
        GameEvents.RaiseFundsChanged(this, previousFunds);
        RecordAction(PuzzleActionKind.PayDebtBill, _targetCityId: CurrentCityId);
        // 청구 보상 훅(계획 3장: 회차를 내면 화차 3택 1 보상). 8단계가 이 이벤트에 선택 창을 연결한다.
        GameEvents.RaiseDebtBillPaid(this, paidIndex, paidInterest, paidPrincipal, paidTotal,
            remainingPrincipal, Time.ElapsedTurns);
        if (remainingPrincipal <= 0)
        {
            FinishDebtRun(PuzzleRunStatus.Won);
        }
        else
        {
            // 마지막이 아닌 청구를 냈으면 보상으로 화차 3택 1을 연다(계획 9장).
            OpenWagonRewardChoices(WagonRewardSource.DebtBillPaid);
        }
        return true;
    }

    // 원금 조기 상환. 언제든 가능하고(미납 청구가 있을 때도), 남은 원금과 이자 계산 기준을 바로 줄인다.
    // 미리 갚은 금액은 충당금으로 쌓여 다음 회차부터 최소 원금에 차례로 충당된다.
    internal bool RepayPrincipalEarly(long _amount)
    {
        string failure = RunStatus != PuzzleRunStatus.InProgress ? "run_finished"
            : _amount <= 0 ? "invalid_amount"
            : _amount > Funds ? "insufficient_funds"
            : _amount > remainingPrincipal ? "exceeds_principal"
            : null;
        if (failure != null)
        {
            RecordAction(PuzzleActionKind.RepayDebtPrincipal, failure);
            return false;
        }

        long previousFunds = Funds;
        Funds -= _amount;
        remainingPrincipal -= _amount;
        prepaidPrincipalCredit += _amount;
        GameEvents.RaiseFundsChanged(this, previousFunds);
        RecordAction(PuzzleActionKind.RepayDebtPrincipal, _targetCityId: CurrentCityId);
        if (remainingPrincipal <= 0)
        {
            FinishDebtRun(PuzzleRunStatus.Won);
        }
        return true;
    }

    // 파산 선언. 청구를 끝내 납부하지 못하겠을 때 스스로 패배를 고른다.
    internal void DeclareBankruptcy()
    {
        if (RunStatus != PuzzleRunStatus.InProgress || !isBillDue)
        {
            RecordAction(PuzzleActionKind.DeclareBankruptcy,
                RunStatus != PuzzleRunStatus.InProgress ? "run_finished" : "no_due_bill");
            return;
        }
        RecordAction(PuzzleActionKind.DeclareBankruptcy);
        FinishDebtRun(PuzzleRunStatus.Lost);
    }

    // 빚 완납(승리)·파산(패배)의 공통 결산. 결과 패널은 PuzzleRunSettled를 받아 연다.
    void FinishDebtRun(PuzzleRunStatus _status)
    {
        RunStatus = _status;
        isBillDue = false;
        HandleRunStatusChanged();
        GameEvents.RaisePuzzleRunSettled(this);
    }
}

// 청구액 내역: 이자 + 최소 원금 = 청구액. 창·HUD가 그대로 보인다.
public readonly struct PuzzleDebtBillBreakdown
{
    public long Interest { get; }
    public long MinPrincipal { get; }
    public long Total { get; }

    public PuzzleDebtBillBreakdown(long _interest, long _minPrincipal)
    {
        Interest = _interest;
        MinPrincipal = _minPrincipal;
        Total = checked(_interest + _minPrincipal);
    }
}
