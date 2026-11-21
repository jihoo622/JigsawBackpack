using System;
using System.Collections.Generic;
using System.Linq;

public enum EconomyBotPolicy
{
    // 옆 역만 본다. 팔 화물은 지금 역이 최고가일 때만 팔고, 그렇지 않으면 이웃 역으로 이동해 판다.
    // 목적지는 (두고 간 화물의 판매 차익 + 목적지 시장 후보의 기대 차익 − 운임)이 가장 큰 곳으로 고른다.
    Greedy,
    // 무작위 이동(하한 기준). 거래 판단 없이 빚 일정과 시장만 돌아가는지 확인한다.
    Random
}

[Serializable]
public sealed class EconomySimulationSettings
{
    public int runs = 100;
    public int seed = 1;
    public EconomyBotPolicy policy = EconomyBotPolicy.Greedy;
    // false면 청구 유보금보다 현금이 많어도 조기 상환하지 않고 거래를 계속한다(경제 상한 측정용).
    public bool repayEarly = true;
    // 실험용. 이번 실행 동안만 모든 품목의 유통기한을 없앤다. 테이블 파일은 바꾸지 않는다.
    public bool freezeFreshness;
    // 실험용. 이번 실행 동안만 화차 적합 가치 상승(valuePercentPerTurn)을 0으로 둔다.
    public bool disableFit;
}

// 실제 PuzzleInventoryService를 봇이 조작해 빚 상환 런을 여러 판 돌린다(로그라이크 피벗 10단계·계획 12장).
// 14일 결산(deadlineHours·targetFunds)과 고정 지도·인접 시너지 전제는 제거했고 구조는 현재 피벗과 같다.
//   · 시드 기반 육각 지도 런 생성(PuzzleRunGenerator) — 세션 Initialize가 실제 게임과 같은 경로로 만든다.
//   · 시작 보너스 3택 1과 청구 보상 3택 1을 봇이 고른다.
//   · 5턴마다 청구 6회(TrainventoryDebtTableData). 납부·조기 상환·파산·완납 승패는 서비스가 결정한다.
//   · 화차 적합 가치 상승(만재 2배)·거리 1 이웃 이동·야간 거래·도착 자동 소문은 모두 실제 서비스 규칙을 탄다.
// 집계 지표: 회차별 통과율·완납 승리율·평균 생존/완납 턴·예상 플레이 시간(계획 5장 공식)·
// 뎁스 4 이상 방문 비율·화차 적합 정산 누적 가치 평균.
public static class EconomySimulation
{
    // 계획 5장 플레이 시간 예산: 일반 턴 45초 + 청구·보상 30초 + 시작·결과 60초.
    public const int SECONDS_PER_TURN = 45;
    public const int SECONDS_PER_BILL = 30;
    public const int SECONDS_START_AND_RESULT = 60;

    public static EconomySimulationReport Run(EconomySimulationSettings _settings, Func<int, bool> _onRunFinished = null)
    {
        var report = new EconomySimulationReport { Settings = _settings };
        RunAll(_settings, _onRunFinished, report);
        report.Summarize();
        return report;
    }

    // 실험 옵션은 기본 테이블의 필드를 일시적으로 바꾼다. Session이 런 테이블을 이 기본 테이블에서
    // 직렬화해 만들므로 세션 Initialize 전에 바꿔야 품목 정의·화차 적합까지 함께 반영된다.
    static Action ApplyExperiments(TableManager _tables, EconomySimulationSettings _settings)
    {
        var undo = new List<Action>();
        if (_settings.freezeFreshness)
        {
            foreach (var piece in _tables.Pieces)
            {
                int shelfLife = piece.shelfLifeHours;
                undo.Add(() => piece.shelfLifeHours = shelfLife);
                piece.shelfLifeHours = 0;
            }
        }
        if (_settings.disableFit)
        {
            foreach (var product in _tables.PuzzleTrade.wagonProducts ?? Array.Empty<PuzzleWagonProductData>())
            {
                if (product?.fit == null)
                {
                    continue;
                }
                int percent = product.fit.valuePercentPerTurn;
                undo.Add(() => product.fit.valuePercentPerTurn = percent);
                product.fit.valuePercentPerTurn = 0;
            }
            var startingFit = _tables.PuzzleTrade.startingWagonFit;
            if (startingFit != null)
            {
                int startingPercent = startingFit.valuePercentPerTurn;
                undo.Add(() => startingFit.valuePercentPerTurn = startingPercent);
                startingFit.valuePercentPerTurn = 0;
            }
        }
        return () =>
        {
            for (int i = undo.Count - 1; i >= 0; i--)
            {
                undo[i]();
            }
        };
    }

    static void RunAll(EconomySimulationSettings _settings, Func<int, bool> _onRunFinished, EconomySimulationReport _report)
    {
        for (int i = 0; i < _settings.runs; i++)
        {
            int runSeed = unchecked(_settings.seed * 7919 + i);
            EconomyRunResult run;
            var restore = ApplyExperiments(TableManager.Instance.RequireValid(), _settings);
            try
            {
                using (var session = new EconomyProbe.Session(runSeed))
                {
                    run = new EconomyBot(session.Service, EconomyProbe.Tables, _settings,
                        new Random(unchecked(runSeed * 31 + 17))).Play();
                }
            }
            finally
            {
                restore();
            }
            run.Index = i;
            run.RunSeed = runSeed;
            _report.Runs.Add(run);
            if (_onRunFinished != null && !_onRunFinished(i + 1))
            {
                break;
            }
        }
    }
}

internal sealed class EconomyBot
{
    // 청구는 30턴 안에 모두 열린다. 행동이 멈추지 않는 한 이 상한 전에 승패가 난다.
    const int MAX_STEPS = 1500;
    // 이동 후에도 남길 최소 현금. 예상 밖 지출 여유다.
    const long CASH_FLOOR = 30;
    // 조기 상환 유보: 청구 예상액보다 이만큼 더 있으면 차액을 원금에 미리 돌린다.
    const long EARLY_REPAY_MARGIN = 150;
    // 화차 구매 최소 여유(가격의 배수)와 빈 칸 압박 기준.
    const int WAGON_FUNDS_MULTIPLIER = 3;
    const int WAGON_FREE_CELL_TRIGGER = 4;
    // 기대 차익의 실현 확률(재고 추첨·칸 제한 보정).
    const double BUY_PLAN_DISCOUNT = 0.6;
    // 목적지 탐색 반경(다리 수). 왕복 4턴 이하의 시장 차익만 계산에 넣는다.
    const int LOOKAHEAD_LEGS = 1;

    readonly PuzzleInventoryService service;
    readonly TableManager tables;
    readonly EconomySimulationSettings settings;
    readonly Random random;
    readonly EconomyRunResult result = new EconomyRunResult();

    internal EconomyBot(PuzzleInventoryService _service, TableManager _tables,
        EconomySimulationSettings _settings, Random _random)
    {
        service = _service;
        tables = _tables;
        settings = _settings;
        random = _random;
        var depths = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var pair in service.RunDepths)
        {
            depths[pair.Key] = pair.Value;
        }
        result.DepthsByCity = depths;
    }

    string CurrentCityId => service.CurrentCityId;

    internal EconomyRunResult Play()
    {
        // 적합 정산 누적 가치 집계. 현재 런의 서비스에서 나온 이벤트만 더한다.
        decimal fitValue = 0m;
        Action<GameEvents.WagonFitSettledInfo> onFitSettled = _info =>
        {
            if (!ReferenceEquals(_info.session, service))
            {
                return;
            }
            foreach (var item in _info.items)
            {
                fitValue += item.Delta;
            }
        };
        GameEvents.WagonFitSettled += onFitSettled;
        try
        {
            result.Path.Add(CurrentCityId);
            Snapshot();
            int steps = 0;
            while (service.RunStatus == PuzzleRunStatus.InProgress)
            {
                if (++steps > MAX_STEPS)
                {
                    result.Outcome = EconomyRunOutcome.StepLimit;
                    break;
                }
                if (service.HasPendingWagonRewardChoice)
                {
                    ChooseWagonReward();
                    continue;
                }
                if (service.IsBillDue)
                {
                    HandleBill();
                    continue;
                }
                EnterMarket();
                SellPass(false);
                BuyPass();
                TryBuyWagon();
                if (settings.repayEarly)
                {
                    MaybeRepayEarly();
                }
                if (!AdvanceTurn())
                {
                    result.Outcome = EconomyRunOutcome.Stuck;
                    break;
                }
                Snapshot();
            }
        }
        finally
        {
            GameEvents.WagonFitSettled -= onFitSettled;
            result.FitSettledValue = fitValue;
            FinalizeOutcome();
        }
        return result;
    }

    void FinalizeOutcome()
    {
        result.TurnsEnded = service.Time != null ? service.Time.ElapsedTurns : 0;
        result.BillsPaid = service.CurrentBillIndex;
        result.RemainingPrincipalAtEnd = service.RemainingPrincipal;
        result.EndFunds = service.Funds;
        result.Wagons = service.WagonCount;
        if (service.RunStatus == PuzzleRunStatus.Won)
        {
            result.Outcome = EconomyRunOutcome.Won;
            result.WonAtTurn = result.TurnsEnded;
        }
        else if (service.RunStatus == PuzzleRunStatus.Lost)
        {
            result.Outcome = EconomyRunOutcome.Bankrupt;
            // 패배가 청구 자리에서 났으면 그 회차를 미달로 남긴다.
            if (result.BankruptRound == 0)
            {
                result.BankruptRound = service.CurrentBillIndex + 1;
            }
        }
    }

    // 시작 보너스·청구 보상 3택 1(계획 9장). 선택 목록은 미보유 화차 우선이라 첫 가치형 적합 화차를
    // 선호하고, 없으면 무작위로 고른다. 객차 한도 등으로 실패하면 선택을 건너뛴다(막힘 방지).
    void ChooseWagonReward()
    {
        var choices = service.PendingWagonRewardChoices;
        int pick = -1;
        for (int i = 0; i < choices.Count; i++)
        {
            var fit = choices[i]?.fit;
            if (fit != null && fit.valuePercentPerTurn > 0)
            {
                pick = i;
                break;
            }
        }
        if (pick < 0)
        {
            pick = random.Next(Math.Max(1, choices.Count));
        }
        if (!service.TryChooseWagonReward(pick, out _) && service.HasPendingWagonRewardChoice)
        {
            service.SkipWagonReward();
        }
    }

    // 청구 회차(계획 3장). 이 역에서 화물을 팔아 납부하고, 그래도 모자라면 빈 화차를 판다.
    // 끝내 모자라면 파산(패배)한다.
    void HandleBill()
    {
        int round = service.CurrentBillIndex + 1;
        EnterMarket();
        SellPass(true);
        if (service.Funds < service.CurrentDueTotal)
        {
            SellWagonsForCash(service.CurrentDueTotal);
        }
        if (service.Funds >= service.CurrentDueTotal)
        {
            long before = service.Funds;
            if (service.PayCurrentBill())
            {
                result.BillPaidTotal += before - service.Funds;
                return;
            }
        }
        result.BankruptRound = round;
        service.DeclareBankruptcy();
    }

    // 조기에 원금을 갚아 이자를 줄인다(계획 3장). 청구 유보금 + 여유보다 많으면 그 차액만 갚는다.
    void MaybeRepayEarly()
    {
        long reserve = Math.Max(CASH_FLOOR, service.NextBillEstimate) + EARLY_REPAY_MARGIN;
        long spare = service.Funds - reserve;
        if (spare <= 0 || service.RemainingPrincipal <= 0)
        {
            return;
        }
        long amount = Math.Min(spare, service.RemainingPrincipal);
        long before = service.Funds;
        if (service.RepayPrincipalEarly(amount))
        {
            result.RepaidEarly += before - service.Funds;
        }
    }

    void EnterMarket()
    {
        if (!service.CanTradeInMarket)
        {
            service.TryEnterMarket();
        }
    }

    // _forCash가 true면 현금 마련이 급하므로 최고가가 아니라 지금 역의 판매가라도 판다.
    void SellPass(bool _forCash)
    {
        bool billSoon = service.TurnsUntilNextBill >= 0 && service.TurnsUntilNextBill <= 1;
        bool cashShort = billSoon && service.Funds < service.NextBillEstimate;
        foreach (var item in Cargo())
        {
            if (!service.TryQuoteTrade(item, PuzzleTradeDirection.Sell, out long price))
            {
                continue;
            }
            bool sell;
            if (item.FreshnessAdjustedValue < 0)
            {
                // 저주 화물(똥·폐기물)은 처분이 우선. 처분비를 낼 형편이 아니면 두고 본다.
                sell = price >= 0 || service.Funds >= -price;
            }
            else if (_forCash || cashShort)
            {
                sell = price > 0;
            }
            else if (price >= BestNeighborSellPrice(item))
            {
                sell = true;
            }
            else
            {
                // 이웃 역이 더 좋다. 적합 가치 상승 중이면 턴을 더 태우고 아니면 이동해 판다.
                // 단 다음 턴에 썩어 없어질 것이라면 지금 판다.
                sell = ExpiresSoon(item) && price > 0;
            }
            if (sell)
            {
                Sell(item);
            }
        }
    }

    void Sell(PuzzlePlacement _item)
    {
        long before = service.Funds;
        string itemId = _item.Definition.Id;
        if (!service.QuickTransfer(_item).CanDrop)
        {
            return;
        }
        long delta = service.Funds - before;
        if (delta < 0)
        {
            result.Disposed += -delta;
        }
        else
        {
            result.Sold += delta;
        }
        result.Flow(itemId).AddSale(delta);
        Record(itemId, delta);
    }

    void BuyPass()
    {
        long billReserve = service.TurnsUntilNextBill >= 0 && service.TurnsUntilNextBill <= 2
            ? service.NextBillEstimate : 0;
        long reserve = CASH_FLOOR + billReserve;
        long cheapestFare = tables.RoutesFrom(CurrentCityId)
            .Select(_route => EconomyProbe.RouteCost(_route, service.TotalTrainOccupiedCells))
            .DefaultIfEmpty(0).Min();
        var scored = new List<(PuzzlePlacement Item, long Buy, double PerCell)>();
        var resaleCities = Horizon(LOOKAHEAD_LEGS).Select(_entry => _entry.City).ToList();
        foreach (var item in service.Market.Placements.ToList())
        {
            if (!service.TryQuoteTrade(item, PuzzleTradeDirection.Buy, out long buy))
            {
                continue;
            }
            long sell = long.MinValue;
            foreach (string city in resaleCities)
            {
                if (service.TryQuoteTradeAt(city, item.Definition, item.Definition.BaseValue,
                        PuzzleTradeDirection.Sell, out long price))
                {
                    sell = Math.Max(sell, price);
                }
            }
            if (sell == long.MinValue)
            {
                continue;
            }
            long margin = sell - buy;
            if (margin > 0)
            {
                scored.Add((item, buy, margin / (double)item.Definition.Cells.Count));
            }
        }
        int free = FreeCells();
        foreach (var entry in scored.OrderByDescending(_entry => _entry.PerCell))
        {
            int cells = entry.Item.Definition.Cells.Count;
            if (cells > free || service.Funds - entry.Buy < reserve + cheapestFare)
            {
                continue;
            }
            if (Buy(entry.Item))
            {
                free -= cells;
            }
        }
    }

    bool Buy(PuzzlePlacement _item)
    {
        if (!service.TryQuoteTrade(_item, PuzzleTradeDirection.Buy, out long price))
        {
            return false;
        }
        string itemId = _item.Definition.Id;
        long before = service.Funds;
        for (int wagon = 0; wagon < service.WagonCount; wagon++)
        {
            if (service.QuickTransferToWagon(_item, wagon, _item.Pose.ClockwiseTurns).CanDrop)
            {
                result.Bought += before - service.Funds;
                result.Flow(itemId).AddPurchase(before - service.Funds);
                Record(itemId, service.Funds - before);
                return true;
            }
        }
        return false;
    }

    // 화차고역에서 빈 칸이 부족하고 자금에 여유가 있으면 가장 싼 화차를 산다(계획 8장: 증차는 선택의 축).
    void TryBuyWagon()
    {
        // 객차 칸이 부족하거나 자금에 여유가 있으면 증차한다. 운임은 점유 칸 기준이라 칸 확대는 거래량 확대다.
        bool tight = FreeCells() <= WAGON_FREE_CELL_TRIGGER;
        bool fundWiggle = service.NextWagonCost > 0 && service.Funds >= service.NextWagonCost * WAGON_FUNDS_MULTIPLIER;
        if (!service.CanAddWagon || !(tight || fundWiggle) || service.WagonCount >= service.MaxWagonCount ||
            service.NextWagonCost <= 0 || service.Funds < service.NextWagonCost * 2)
        {
            return;
        }
        // 청구가 임박한데 화차값을 제우고 나면 납부가 위태로워진다.
        long billReserve = service.TurnsUntilNextBill >= 0 && service.TurnsUntilNextBill <= 2 ? service.NextBillEstimate : 0;
        if (service.Funds - service.NextWagonCost < CASH_FLOOR + billReserve)
        {
            return;
        }
        long before = service.Funds;
        if (service.TryAddWagon(out _))
        {
            result.WagonCost += before - service.Funds;
        }
    }

    // 화차를 팔아 청구 자금을 채운다. SellPass로 비운 뒤 싣힌 것 없는 화차부터 판다(계획 3장: 납부 전
    // 그 역에서 화물·화차를 팔아 마련한다). 객차 1량은 남긴다.
    void SellWagonsForCash(long _target)
    {
        if (service.WagonCount <= 1)
        {
            return;
        }
        var order = Enumerable.Range(0, service.WagonCount)
            .Where(_index => service.WagonSaleFailure(_index) == null)
            .OrderByDescending(_index => service.TrainWagons[_index].WagonSalePrice)
            .ToList();
        foreach (int index in order)
        {
            if (service.Funds >= _target || service.WagonCount <= 1)
            {
                return;
            }
            long before = service.Funds;
            if (service.TrySellWagon(index, out _))
            {
                result.WagonSaleFunds += service.Funds - before;
            }
        }
    }

    // 1턴을 흘리는 행동: 이웃 역 이동(거리 1) 또는 대기. 밤에도 이동·거래할 수 있다(계획 6장).
    // false면 어떤 1턴 행동도 못 하는 막다른 판.
    bool AdvanceTurn()
    {
        var options = tables.RoutesFrom(CurrentCityId).ToList();
        if (options.Count == 0)
        {
            return service.Wait();
        }
        if (settings.policy == EconomyBotPolicy.Random)
        {
            var route = options[random.Next(options.Count)];
            return Travel(route) || service.Wait();
        }

        // 2다리 안의 목적지 중 (화물 판매 차익 + 시장 후보 되팔 기대 − 다리당 운임)이 큰 곳으로 향한다.
        // 왕복이 비싼 뎁스 4 이상 역의 큰 시세 이상값(계획 6장 U15)도 2다리 안이면 선택된다.
        string targetCity = null;
        double bestScore = 0;
        foreach (var (city, legs) in Horizon(LOOKAHEAD_LEGS))
        {
            if (string.Equals(city, CurrentCityId, StringComparison.Ordinal))
            {
                continue;
            }
            double score = TargetScore(city, legs) - legs * FarePerLeg();
            if (score > bestScore)
            {
                bestScore = score;
                targetCity = city;
            }
        }

        if (targetCity == null)
        {
            // 거래 기회가 없다. 키우는 화물이 있으면 그 자리에서 적합·만재 상승을 돌리고(대기),
            // 없으면 싼 이동으로 새 시장(도착 재입고)을 노린다.
            if (HasGrowingCargo())
            {
                return service.Wait();
            }
            return TravelAny(CheapestRoute(options), options);
        }
        return TravelAny(RouteToward(targetCity), options);
    }

    // 원하는 방향 이동이 막히면(자금 등) 싼 이동→현금 확보 후 재시도→대기 순으로 후퇴한다.
    bool TravelAny(PuzzleRouteData _preferred, List<PuzzleRouteData> _options)
    {
        if (Travel(_preferred))
        {
            return true;
        }
        if (Travel(CheapestRoute(_options)))
        {
            return true;
        }
        SellPass(true);
        return Travel(_preferred) || Travel(CheapestRoute(_options)) || service.Wait();
    }

    // 다리당 운임 추정(간선 모두 거리 1, 기본요금+적재 칸). 다리 수만큼 곱한다.
    long FarePerLeg()
    {
        var route = tables.RoutesFrom(CurrentCityId).FirstOrDefault();
        return route == null ? 0 : EconomyProbe.RouteCost(route, service.TotalTrainOccupiedCells);
    }

    // 지금 역에서 다리 수 ≤_depth인 역 목록(시작 역 0). BFS라 간선이 적어도 안전하다.
    List<(string City, int Legs)> Horizon(int _depth)
    {
        var legs = new Dictionary<string, int>(StringComparer.Ordinal) { [CurrentCityId] = 0 };
        var frontier = new List<string> { CurrentCityId };
        for (int d = 0; d < _depth; d++)
        {
            var next = new List<string>();
            foreach (string city in frontier)
            {
                foreach (var route in tables.RoutesFrom(city))
                {
                    if (!legs.ContainsKey(route.toCityId))
                    {
                        legs[route.toCityId] = d + 1;
                        next.Add(route.toCityId);
                    }
                }
            }
            frontier = next;
        }
        return legs.OrderBy(_pair => _pair.Value).ThenBy(_pair => _pair.Key, StringComparer.Ordinal)
            .Select(_pair => (_pair.Key, _pair.Value)).ToList();
    }

    // 목표 역으로 가는 첫 구간(이웃). BFS 부모 추적. 같은 역이면 null.
    PuzzleRouteData RouteToward(string _cityId)
    {
        if (string.Equals(_cityId, CurrentCityId, StringComparison.Ordinal))
        {
            return null;
        }
        var parent = new Dictionary<string, string>(StringComparer.Ordinal) { [CurrentCityId] = null };
        var frontier = new List<string> { CurrentCityId };
        while (frontier.Count > 0)
        {
            var next = new List<string>();
            foreach (string city in frontier)
            {
                foreach (var route in tables.RoutesFrom(city))
                {
                    if (parent.ContainsKey(route.toCityId))
                    {
                        continue;
                    }
                    parent[route.toCityId] = city;
                    if (string.Equals(route.toCityId, _cityId, StringComparison.Ordinal))
                    {
                        string hop = route.toCityId;
                        while (parent[hop] != CurrentCityId)
                        {
                            hop = parent[hop];
                        }
                        return tables.RoutesFrom(CurrentCityId).First(_route =>
                            string.Equals(_route.toCityId, hop, StringComparison.Ordinal));
                    }
                    next.Add(route.toCityId);
                }
            }
            frontier = next;
        }
        return null;
    }

    // 목적지(≤2다리)의 기대 수익: 두고 간 화물을 목적지에서 팔 차익(다리 중 썩는 것 제외)
    // + 목적지 시장 후보를 사 와 되팔 기대(재고 추첨 보정).
    double TargetScore(string _destination, int _legs)
    {
        double gain = 0;
        foreach (var item in Cargo())
        {
            if (!service.TryQuoteTrade(item, PuzzleTradeDirection.Sell, out long here))
            {
                continue;
            }
            long there = SellPriceAt(_destination, item);
            if (there == long.MinValue || there <= here)
            {
                continue;
            }
            long? remaining = item.RemainingShelfLifeHours;
            if (remaining.HasValue && remaining.Value <= _legs * PuzzleTimeManager.HOURS_PER_TURN)
            {
                continue;
            }
            gain += there - here;
        }
        return gain + ExpectedPurchaseGain(_destination) * BUY_PLAN_DISCOUNT;
    }

    PuzzleRouteData CheapestRoute(List<PuzzleRouteData> _options)
    {
        int cells = service.TotalTrainOccupiedCells;
        return _options.OrderBy(_route => EconomyProbe.RouteCost(_route, cells)).First();
    }

    bool Travel(PuzzleRouteData _route)
    {
        if (_route == null)
        {
            return false;
        }
        long before = service.Funds;
        if (!service.Travel(_route.toCityId).IsSuccess)
        {
            return false;
        }
        result.TravelCost += before - service.Funds;
        result.Travels++;
        result.Path.Add(_route.toCityId);
        return true;
    }

    IEnumerable<PuzzlePlacement> Cargo()
    {
        return service.TrainWagons.SelectMany(_wagon => _wagon.Placements).ToList();
    }

    int FreeCells()
    {
        return service.TrainWagons.Sum(_wagon => _wagon.UsableCellCount - _wagon.OccupiedCells);
    }

    bool HasGrowingCargo()
    {
        return Cargo().Any(IsGrowing);
    }

    // 이 화물이 타는 화차에서 적합 가치 상승으로 계속 오를 수 있는지(계획 8장 가치형).
    bool IsGrowing(PuzzlePlacement _item)
    {
        var wagon = _item.Owner;
        var fit = wagon?.Fit;
        if (wagon == null || fit == null || fit.valuePercentPerTurn <= 0 || _item.Definition.BaseValue <= 0)
        {
            return false;
        }
        if (!fit.allCargo && !(fit.tags ?? Array.Empty<string>()).Any(_tag => _item.Definition.Tags.Contains(_tag)))
        {
            return false;
        }
        decimal cap = _item.Definition.BaseValue * (100m + fit.valueCapPercent) / 100m;
        return _item.ActualValue < cap;
    }

    bool ExpiresSoon(PuzzlePlacement _item)
    {
        long? remaining = _item.RemainingShelfLifeHours;
        return remaining.HasValue && remaining.Value <= PuzzleTimeManager.HOURS_PER_TURN;
    }

    long SellPriceAt(string _cityId, PuzzlePlacement _item)
    {
        return service.TryQuoteTradeAt(_cityId, _item.Definition, _item.FreshnessAdjustedValue,
            PuzzleTradeDirection.Sell, out long price) ? price : long.MinValue;
    }

    long BestNeighborSellPrice(PuzzlePlacement _item)
    {
        // 탐색 반경(≤2다리) 최고가. 가는 중 썩는 역은 제외하고 계산한다.
        return BestHorizonSellPrice(_item, LOOKAHEAD_LEGS, out _);
    }

    // 반경(_depth다리) 안에서 이 화물의 최고 판매가와 다리 수. 도착 전 썩는 역은 후보에서 뺀다.
    long BestHorizonSellPrice(PuzzlePlacement _item, int _depth, out int _legs)
    {
        long best = long.MinValue;
        _legs = 0;
        foreach (var (city, legs) in Horizon(_depth))
        {
            long? remaining = _item.RemainingShelfLifeHours;
            if (legs > 0 && remaining.HasValue && remaining.Value <= legs * PuzzleTimeManager.HOURS_PER_TURN)
            {
                continue;
            }
            long price = SellPriceAt(city, _item);
            if (price > best)
            {
                best = price;
                _legs = legs;
            }
        }
        return best;
    }

    double ExpectedPurchaseGain(string _destination)
    {
        int budget = Math.Max(0, (int)(FreeCells() * 0.8));
        if (budget <= 0)
        {
            return 0;
        }
        var scored = new List<(long Margin, int Cells)>();
        foreach (var pair in EconomyProbe.MarketCandidates(_destination))
        {
            var definition = service.ItemDefinitions.FirstOrDefault(_item => _item.Id == pair.Key);
            if (definition == null ||
                !service.TryQuoteTradeAt(_destination, definition, definition.BaseValue,
                    PuzzleTradeDirection.Buy, out long buy))
            {
                continue;
            }
            long sell = long.MinValue;
            foreach (var route in tables.RoutesFrom(_destination))
            {
                if (service.TryQuoteTradeAt(route.toCityId, definition, definition.BaseValue,
                        PuzzleTradeDirection.Sell, out long price))
                {
                    sell = Math.Max(sell, price);
                }
            }
            if (sell > buy)
            {
                scored.Add((sell - buy, definition.Cells.Count));
            }
        }
        double total = 0;
        foreach (var entry in scored.OrderByDescending(_entry => _entry.Margin / (double)_entry.Cells))
        {
            if (budget <= 0)
            {
                break;
            }
            budget -= entry.Cells;
            total += entry.Margin;
        }
        return total;
    }

    void Record(string _itemId, long _amount)
    {
        result.Events.Add(new EconomyRunEvent(service.Time.ElapsedTurns, CurrentCityId, _itemId, _amount,
            service.Funds));
    }

    void Snapshot()
    {
        decimal cargo = Cargo().Sum(_item => _item.FreshnessAdjustedValue);
        result.Snapshots.Add((service.Time.ElapsedTurns, service.Funds, service.Funds + (long)Math.Round(cargo)));
    }
}

public enum EconomyRunOutcome
{
    Unknown,
    // 원금 완납(조기 포함) 승리.
    Won,
    // 청구를 내지 못해 파산(패배).
    Bankrupt,
    // 이동도 대기도 못 하는 막다른 판(정상이면 발생하지 않는다).
    Stuck,
    // 행동 상한 초과(정상이면 발생하지 않는다).
    StepLimit
}

public sealed class EconomyItemFlow
{
    public int Purchases, Sales;
    public long Spent, Earned;

    internal void AddPurchase(long _amount)
    {
        Purchases++;
        Spent += _amount;
    }

    internal void AddSale(long _amount)
    {
        Sales++;
        Earned += _amount;
    }
}

// 봇이 확정한 자금 행동 한 건(이벤트 로그용). Amount는 자금 증감(지출은 음수).
public readonly struct EconomyRunEvent
{
    public readonly long Turn, Amount, FundsAfter;
    public readonly string CityId, ItemId;

    public EconomyRunEvent(long _turn, string _cityId, string _itemId, long _amount, long _fundsAfter)
    {
        Turn = _turn;
        CityId = _cityId;
        ItemId = _itemId;
        Amount = _amount;
        FundsAfter = _fundsAfter;
    }
}

public sealed class EconomyRunResult
{
    public int Index, RunSeed, Wagons, Travels;
    public EconomyRunOutcome Outcome;
    public long TurnsEnded, WonAtTurn, EndFunds;
    // 납부한 청구 회차 수와 파산 회차(0=파산 없음).
    public int BillsPaid, BankruptRound;
    public long RemainingPrincipalAtEnd;
    // 지출·수입 항목.
    public long Bought, Sold, Disposed, TravelCost, WagonCost, WagonSaleFunds, BillPaidTotal, RepaidEarly;
    // 적합 정산(턴 경계)으로 쌓인 가치 합계(계획 8장 가치형).
    public decimal FitSettledValue;
    public readonly List<string> Path = new List<string>();
    public readonly List<EconomyRunEvent> Events = new List<EconomyRunEvent>();
    public readonly Dictionary<string, EconomyItemFlow> ItemFlows = new Dictionary<string, EconomyItemFlow>(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, int> DepthsByCity;
    // 턴 경계 스냅샷 (턴, 자금, 자금+화물 가치).
    internal readonly List<(long Turn, long Funds, long Assets)> Snapshots = new List<(long Turn, long Funds, long Assets)>();

    // 분석 도구(편집기 어셈블리)의 턴별 시리즈 내보내기용 읽기 접근.
    public (long Turn, long Funds, long Assets)[] SnapshotSeries() => Snapshots.ToArray();

    // 출발 역을 제외한 방문 도시.
    public IEnumerable<string> VisitedCities => Path.Skip(1);

    public int VisitsAtDepthOrAbove(int _depth)
    {
        return Path.Skip(1).Count(_city => DepthsByCity != null &&
            DepthsByCity.TryGetValue(_city, out int depth) && depth >= _depth);
    }

    public bool VisitedDepthOrAbove(int _depth)
    {
        return VisitsAtDepthOrAbove(_depth) > 0;
    }

    // 계획 5장 공식: 턴×45초 + 청구×30초 + 시작·결과 60초.
    public double ExpectedPlayTimeSeconds =>
        TurnsEnded * EconomySimulation.SECONDS_PER_TURN +
        BillsPaid * EconomySimulation.SECONDS_PER_BILL +
        EconomySimulation.SECONDS_START_AND_RESULT;

    internal EconomyItemFlow Flow(string _itemId)
    {
        if (!ItemFlows.TryGetValue(_itemId, out var flow))
        {
            flow = new EconomyItemFlow();
            ItemFlows.Add(_itemId, flow);
        }
        return flow;
    }
}

public sealed class EconomyTurnStat
{
    public int Turn, Active;
    public long FundsP10, FundsP50, FundsP90, AssetsP10, AssetsP50, AssetsP90;
}

public sealed class EconomySimulationReport
{
    public EconomySimulationSettings Settings;
    public readonly List<EconomyRunResult> Runs = new List<EconomyRunResult>();
    public EconomyTurnStat[] Turns = Array.Empty<EconomyTurnStat>();
    public readonly Dictionary<EconomyRunOutcome, int> Outcomes = new Dictionary<EconomyRunOutcome, int>();
    // 회차별(1회차부터) 통과 판 수.
    public int[] RoundPassed = Array.Empty<int>();
    public int RoundCount;
    // 방문·완납 지표.
    public int TotalVisits, Depth4PlusVisits, RunsWithDepth4Visit;
    public double AverageSurvivalTurns, AverageWinTurns, AveragePlayTimeSeconds, AverageWinPlayTimeSeconds;
    public double AverageFitSettledValue;
    public readonly Dictionary<string, EconomyItemFlow> ItemFlows = new Dictionary<string, EconomyItemFlow>(StringComparer.Ordinal);
    public readonly Dictionary<string, int> CityVisits = new Dictionary<string, int>(StringComparer.Ordinal);

    public int Count(EconomyRunOutcome _outcome)
    {
        return Outcomes.TryGetValue(_outcome, out int count) ? count : 0;
    }

    public double Average(Func<EconomyRunResult, long> _selector)
    {
        return Runs.Count == 0 ? 0 : Runs.Average(_run => (double)_selector(_run));
    }

    // 회차(_round, 1부터) 통과율. 그 회차의 청구를 냈거나 그 전에 원금을 완납한 판이 통과다.
    public int Passed(int _round)
    {
        return Runs.Count(_run => _run.Outcome == EconomyRunOutcome.Won || _run.BillsPaid >= _round);
    }

    public double RoundPassRate(int _round)
    {
        return Runs.Count == 0 ? double.NaN : Passed(_round) / (double)Runs.Count;
    }

    public double WinRate => Runs.Count == 0 ? double.NaN : Count(EconomyRunOutcome.Won) / (double)Runs.Count;

    // 전체 방문 중 뎁스 4 이상 방문의 비율.
    public double Depth4VisitShare => TotalVisits == 0 ? double.NaN : Depth4PlusVisits / (double)TotalVisits;

    // 1회 이상 뎁스 4 이상을 방문한 런의 비율.
    public double RunsWithDepth4Share => Runs.Count == 0 ? double.NaN : RunsWithDepth4Visit / (double)Runs.Count;

    internal void Summarize()
    {
        foreach (var run in Runs)
        {
            Outcomes[run.Outcome] = Count(run.Outcome) + 1;
            foreach (var pair in run.ItemFlows)
            {
                if (!ItemFlows.TryGetValue(pair.Key, out var total))
                {
                    total = new EconomyItemFlow();
                    ItemFlows.Add(pair.Key, total);
                }
                total.Purchases += pair.Value.Purchases;
                total.Sales += pair.Value.Sales;
                total.Spent += pair.Value.Spent;
                total.Earned += pair.Value.Earned;
            }
            foreach (string city in run.VisitedCities)
            {
                CityVisits[city] = (CityVisits.TryGetValue(city, out int visits) ? visits : 0) + 1;
                TotalVisits++;
                if (run.DepthsByCity != null && run.DepthsByCity.TryGetValue(city, out int depth) && depth >= 4)
                {
                    Depth4PlusVisits++;
                }
            }
            if (run.VisitedDepthOrAbove(4))
            {
                RunsWithDepth4Visit++;
            }
        }

        // 계획 11장 기준 회차는 6회. 런이 실제 겪은 최대 회차(청구 수+파산 회차)와 큰 쪽을 쓴다.
        RoundCount = Math.Max(6, Runs.Count == 0 ? 0 :
            Runs.Max(_run => _run.BillsPaid + (_run.BankruptRound > 0 ? 1 : 0)));
        RoundPassed = new int[RoundCount];
        for (int round = 1; round <= RoundCount; round++)
        {
            RoundPassed[round - 1] = Passed(round);
        }

        AverageSurvivalTurns = Runs.Count == 0 ? 0 : Runs.Average(_run => (double)_run.TurnsEnded);
        var wins = Runs.Where(_run => _run.Outcome == EconomyRunOutcome.Won).ToList();
        AverageWinTurns = wins.Count == 0 ? double.NaN : wins.Average(_run => (double)_run.WonAtTurn);
        AveragePlayTimeSeconds = Runs.Count == 0 ? 0 : Runs.Average(_run => _run.ExpectedPlayTimeSeconds);
        AverageWinPlayTimeSeconds = wins.Count == 0 ? double.NaN : wins.Average(_run => _run.ExpectedPlayTimeSeconds);
        AverageFitSettledValue = Runs.Count == 0 ? 0 : (double)Runs.Average(_run => (double)_run.FitSettledValue);

        int maxTurn = Runs.Count == 0 ? 30 : (int)Math.Max(30, Runs.Max(_run => _run.TurnsEnded) + 1);
        Turns = new EconomyTurnStat[maxTurn + 1];
        for (int turn = 0; turn <= maxTurn; turn++)
        {
            var active = Runs.Select(_run => ValueAt(_run, turn)).Where(_value => _value.HasValue)
                .Select(_value => _value.Value).ToList();
            Turns[turn] = new EconomyTurnStat
            {
                Turn = turn,
                Active = active.Count,
                FundsP10 = Percentile(active.Select(_pair => _pair.Funds).ToList(), 0.1f),
                FundsP50 = Percentile(active.Select(_pair => _pair.Funds).ToList(), 0.5f),
                FundsP90 = Percentile(active.Select(_pair => _pair.Funds).ToList(), 0.9f),
                AssetsP10 = Percentile(active.Select(_pair => _pair.Assets).ToList(), 0.1f),
                AssetsP50 = Percentile(active.Select(_pair => _pair.Assets).ToList(), 0.5f),
                AssetsP90 = Percentile(active.Select(_pair => _pair.Assets).ToList(), 0.9f)
            };
        }
    }

    // 그 턴를 끝낸 직후의 (자금, 자산). 판이 끝나면 이후 턴은 제외한다(완납 판의 빈 구간 방지).
    static (long Funds, long Assets)? ValueAt(EconomyRunResult _run, int _turn)
    {
        if (_run.Snapshots.Count == 0 || _turn > _run.TurnsEnded)
        {
            return null;
        }
        (long Funds, long Assets)? value = null;
        foreach (var snapshot in _run.Snapshots)
        {
            if (snapshot.Turn > _turn)
            {
                break;
            }
            value = (snapshot.Funds, snapshot.Assets);
        }
        return value;
    }

    // 최근접 순위 백분위. 값이 없으면 0.
    static long Percentile(List<long> _values, float _ratio)
    {
        if (_values.Count == 0)
        {
            return 0;
        }
        var sorted = _values.OrderBy(_value => _value).ToList();
        int index = Math.Min(sorted.Count - 1, Math.Max(0, (int)Math.Ceiling(_ratio * sorted.Count) - 1));
        return sorted[index];
    }
}
