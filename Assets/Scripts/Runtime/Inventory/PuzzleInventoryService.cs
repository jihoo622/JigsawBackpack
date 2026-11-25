using System.Collections.Generic;
using System.Linq;
using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed partial class PuzzleInventoryService : MonoBehaviour
{
    const int PERCENT_SCALE = 100;
    const string FARM_REGION_ID = "region.farm";
    static string ExpiredFoodPieceId => BasicData.Text("rules.PuzzleInventoryService.expiredFoodPieceId");

    TableManager tables;
    Dictionary<string, PuzzleInventory> markets;
    Dictionary<string, PuzzleItemDefinition> definitions;
    IReadOnlyList<PuzzleSynergyRuleData> marketRules;
    int lastInstanceId;
    int lastWagonNumber;
    internal string RunId { get; private set; } = string.Empty;
    string currentCityId;
    readonly HashSet<string> visitedCities = new HashSet<string>(StringComparer.Ordinal);
    readonly List<TavernRumor> tavernRumors = new List<TavernRumor>();
    readonly Dictionary<string, string> tavernRumorResults = new Dictionary<string, string>(StringComparer.Ordinal);
    System.Random stockRandom = new System.Random();
    System.Random wagonShopRandom = new System.Random();
    // 도착 자동 소문(6단계)의 추첨. 런 시드에서 이어 받으므로 같은 시드는 같은 소문 순서를 낳는다.
    System.Random rumorRandom = new System.Random();
    readonly Dictionary<string, IReadOnlyList<PuzzleWagonProductData>> wagonShops = new(StringComparer.Ordinal);

    // 런 생성 결과(피벗 4단계). 같은 RunSeed면 같은 지도·역 타입·가격 보정·화차 진열이 나온다(재현·검증용).
    public int RunSeed { get; private set; }
    // 역 id → 육각 축 좌표(q, r). 5단계 육각 지도가 역 자리와 직선 간선을 배치하는 근거다(계획 6장).
    internal IReadOnlyDictionary<string, UnityEngine.Vector2Int> RunHexCells { get; private set; } =
        new Dictionary<string, UnityEngine.Vector2Int>(StringComparer.Ordinal);
    // 역 id → 역 타입 id(런 동안 고정). 5단계 지도 UI의 역 타입 표식이 읽는다.
    internal IReadOnlyDictionary<string, string> RunStationTypeOf { get; private set; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
    // 역 id → 시작 역에서의 최단 간선 수(뎁스, 런 동안 고정).
    internal IReadOnlyDictionary<string, int> RunDepths { get; private set; } =
        new Dictionary<string, int>(StringComparer.Ordinal);
    // 역 id → 태그 → 가격 보정(%p). 구매·판매에 같은 값을 더하며 런 동안 고정이다(6장).
    internal IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> RunTagPriceOffsets { get; private set; } =
        new Dictionary<string, IReadOnlyDictionary<string, int>>(StringComparer.Ordinal);
    // UseStockSeed가 지정한 분석용 시드. 지정되면 런 생성도 같은 시드를 쓴다.
    int? requestedStockSeed;

    internal readonly struct TavernRumor
    {
        public readonly PuzzleRumorKind Kind;
        public readonly string TargetCityId;
        public readonly string SourceCityId;
        public readonly string Message;
        // 특산 소문이 언급하는 품목 ID.
        public readonly string ItemId;
        // 희귀 소문은 수요 태그, 특산 소문은 대상 마을의 특산 태그다.
        public readonly string Tag;
        public readonly string ActionId;
        public readonly string WagonProductId;
        // 역 타입 소문이 밝힌 역 타입 id(6단계). 문구는 세션 없이도 되살린다.
        public readonly string StationTypeId;
        public readonly long RecordedHours;

        public TavernRumor(PuzzleRumorKind _kind, string _targetCityId, string _sourceCityId, string _message,
            string _itemId, string _tag, string _actionId, long _recordedHours, string _wagonProductId = null,
            string _stationTypeId = null)
        {
            Kind = _kind;
            TargetCityId = _targetCityId;
            SourceCityId = _sourceCityId;
            Message = _message;
            ItemId = _itemId ?? string.Empty;
            Tag = _tag ?? string.Empty;
            ActionId = _actionId ?? string.Empty;
            WagonProductId = _wagonProductId ?? string.Empty;
            StationTypeId = _stationTypeId ?? string.Empty;
            RecordedHours = _recordedHours;
        }
    }

    internal IReadOnlyList<TavernRumor> TavernRumors => tavernRumors;
    internal string CurrentTavernRumor => tavernRumorResults.TryGetValue(CurrentCityId, out var message) ? message : null;

    internal bool HasRumorForCity(string _cityId)
    {
        return tavernRumors.Any(_rumor => string.Equals(_rumor.TargetCityId, _cityId, StringComparison.Ordinal));
    }

    // 지도 배지는 소문 기록이 있고 아직 방문하지 않은 마을에만 보인다. 기록 자체는 수첩·요약·중복 방지용으로 남긴다.
    internal bool HasUnvisitedRumorForCity(string _cityId)
    {
        return HasRumorForCity(_cityId) && !HasVisitedCity(_cityId);
    }

    internal bool HasVisitedCity(string _cityId)
    {
        return visitedCities.Contains(_cityId);
    }

    readonly List<PuzzleInventory> trainWagons = new List<PuzzleInventory>();
    // 객차 번호별 번식 진행. 번식 효과(enablesBreeding)가 있는 화차 안에서 성체 2마리로 돌아가므로
    // 화물 쌍이 아니라 객차가 진행의 단위다(로그라이크 피벗 8단계·계획 8장).
    Dictionary<int, BreedingState> breedingProgress = new();
    // 동물 인스턴스 ID별 배설 진행. 대기 상태를 포함해 씬 안에서만 살며 플레이어에게 표시하지 않는다.
    Dictionary<int, WasteState> wasteProgress = new();
    // 조합 진행. 두 입력 인스턴스 ID를 작은 쪽 먼저 정렬한 키로 관리하며 씬 안에서만 산다.
    Dictionary<(int First, int Second), long> combinationProgress = new();
    // 동물 인스턴스 ID별 곡물 섭취 진행(섭취 주기 안의 경과 시간). 배설과 같이 씬 안에서만 산다.
    Dictionary<int, long> feedingProgress = new();
    // 도시별 도축대. 행동이 없는 도시는 항목을 만들지 않는다.
    readonly Dictionary<string, PuzzleButcheryState> butcheries = new Dictionary<string, PuzzleButcheryState>(StringComparer.Ordinal);
    // 도시별 정제대. 도축과 독립적인 보드·진행 상태를 가지며 행동이 없는 도시는 항목을 만들지 않는다.
    readonly Dictionary<string, PuzzleRefiningState> refinings = new Dictionary<string, PuzzleRefiningState>(StringComparer.Ordinal);
    readonly Dictionary<string, PuzzleModificationState> modifications = new Dictionary<string, PuzzleModificationState>(StringComparer.Ordinal);
    public IReadOnlyList<PuzzleInventory> TrainWagons => trainWagons;
    public int CurrentWagonIndex { get; private set; }
    public PuzzleInventory CurrentTrainWagon => (trainWagons.Count > CurrentWagonIndex && CurrentWagonIndex >= 0) ? trainWagons[CurrentWagonIndex] : null;
    public PuzzleInventory Train => CurrentTrainWagon;
    public int WagonCount => trainWagons.Count;
    // 처음부터 기본 화차와 회차별 특수 화차를 함께 진열한다. 재방문으로 다시 추첨하지 않는다.
    internal IReadOnlyList<PuzzleWagonProductData> WagonProductsHere => wagonShops[CurrentCityId];
    PuzzleWagonProductData CheapestWagonHere => WagonProductsHere.OrderBy(_product => _product.price).FirstOrDefault();
    // 이 역에서 가장 싼 화차의 가격. 화차를 팔지 않는 역이면 0이다.
    public long NextWagonCost => CheapestWagonHere?.price ?? 0;
    // 다음 정산 게이지 예상치용. 실제 6시간 정산(ApplySynergyActivations)이 읽는 평가(Value)와 같은 값을 쓴다.
    internal decimal TrainSynergyDelta => trainWagons.Sum(_wagon => _wagon.Value.FinalValue - _wagon.Value.BaseValue);
    // 증차 상한. 기본 상한 + 평판(1당 1칸)이며 maxWagonCountCap을 넘지 않는다.
    internal int MaxWagonCount => Math.Min(tables.PuzzleTrade.maxWagonCount + Reputation, tables.MaxWagonCountCeiling);
    public bool CanAddWagon => RunStatus == PuzzleRunStatus.InProgress
        && trainWagons.Count < MaxWagonCount
        && CheapestWagonHere != null && Funds >= NextWagonCost;
    internal long WagonRefrigerationCost => tables.PuzzleTrade.wagonRefrigerationCost;
    internal bool HasWagonRefrigeration => Train?.HasWagonModification(PuzzleWagonRefrigeration.ModificationId) == true;
    internal bool CanInstallWagonRefrigeration => RunStatus == PuzzleRunStatus.InProgress && Train != null &&
        !HasWagonRefrigeration && Funds >= WagonRefrigerationCost;

    public int TotalTrainOccupiedCells
    {
        get
        {
            int total = 0;
            for (int i = 0; i < trainWagons.Count; i++)
            {
                total += FreightCellsOf(trainWagons[i]);
            }
            return total;
        }
    }

    internal bool IsTrainWagon(PuzzleInventory _inventory)
    {
        return _inventory != null && trainWagons.Contains(_inventory);
    }

    internal bool TryInstallWagonModification(PuzzleInventory _wagon, PuzzleWagonModification _modification)
    {
        return RunStatus == PuzzleRunStatus.InProgress && IsTrainWagon(_wagon) && _modification != null &&
            _wagon.TryInstallWagonModification(_modification);
    }

    internal bool TryInstallWagonRefrigeration()
    {
        string modificationId = PuzzleWagonRefrigeration.ModificationId;
        string board = Train != null ? BoardId(Train) : null;
        string failure = RunStatus != PuzzleRunStatus.InProgress ? "run_finished"
            : Train == null ? "unavailable"
            : HasWagonRefrigeration ? "already_installed"
            : Funds < WagonRefrigerationCost ? "insufficient_funds"
            : null;
        if (failure == null && !TryInstallWagonModification(Train,
                PuzzleWagonModificationRegistry.Create(modificationId, tables)))
        {
            failure = "install_failed";
        }
        if (failure != null)
        {
            RecordAction(PuzzleActionKind.InstallWagonModification, failure, _modificationId: modificationId,
                _board: board);
            return false;
        }

        long previousFunds = Funds;
        Funds -= WagonRefrigerationCost;
        GameEvents.RaiseFundsChanged(this, previousFunds);
        RecordAction(PuzzleActionKind.InstallWagonModification, _modificationId: modificationId, _board: board);
        return true;
    }

    // 분석 로그의 작업대 보드 ID 접두사. 작업대 보드는 workbench:<cityId>:<actionId>다.
    internal const string WORKBENCH_BOARD_PREFIX = "workbench:";

    internal string BoardId(PuzzleInventory _inventory)
    {
        if (IsTrainWagon(_inventory))
        {
            return "train:" + (_inventory.WagonNumber - 1);
        }
        if (_inventory == Market)
        {
            return "market:" + CurrentCityId;
        }

        var butchery = ButcheryStateOf(_inventory);
        if (butchery != null)
        {
            return WorkbenchBoardId(butchery.CityId, butchery.Workshop);
        }
        var modification = ModificationStateOf(_inventory);
        if (modification != null)
        {
            return WorkbenchBoardId(modification.CityId, modification.Workshop);
        }
        var refining = RefiningStateOf(_inventory);
        return refining != null ? WorkbenchBoardId(refining.CityId, refining.Workshop) : null;
    }

    static string WorkbenchBoardId(string _cityId, TrainventoryWorkshopData _action)
    {
        return WORKBENCH_BOARD_PREFIX + _cityId + ":" + _action.id;
    }

    // 분석 로그가 관측하는 모든 도시의 작업대 보드. 상태 사전을 읽기만 하므로 완료 판정을 일으키지 않는다.
    internal IEnumerable<PuzzleInventory> WorkbenchBoards =>
        butcheries.Values.Select(_state => _state.Board)
            .Concat(modifications.Values.Select(_state => _state.Board))
            .Concat(refinings.Values.Select(_state => _state.Board));

    void RecordAction(PuzzleActionKind _action, string _failure = null, string _targetCityId = null,
        long _requestedHours = 0, string _actionId = null, string _modeId = null, string _productId = null,
        string _modificationId = null, string _board = null, string[] _wagonOrder = null)
    {
        GameEvents.RaisePuzzleActionCommitted(new GameEvents.PuzzleActionInfo(this, _action, _failure,
            _targetCityId, _requestedHours: _requestedHours, _actionId: _actionId, _modeId: _modeId,
            _productId: _productId, _modificationId: _modificationId, _board: _board, _wagonOrder: _wagonOrder));
    }

    void OnDestroy()
    {
        HandleRunStatusChanged();
        if (Time != null)
        {
            GameEvents.RaisePuzzleRunEnded(this, "scene_unloaded");
        }
    }

    void HandleRunStatusChanged()
    {
        if (RunStatus != PuzzleRunStatus.InProgress)
        {
            if (RoutePlan != null)
            {
                EndRoutePlan(PuzzleRouteEndReason.RunEnded);
            }
            IsPassingThrough = false;
        }
    }

    internal bool SelectWagon(int _index)
    {
        if (_index < 0 || _index >= trainWagons.Count || _index == CurrentWagonIndex)
        {
            return false;
        }
        CurrentWagonIndex = _index;
        return true;
    }

    // 에디터 화차 그리드 테스트 도구가 현재 세션의 화차 보드 모양을 즉시 바꿀 때 호출한다.
    public int ReshapeWagonForTest(PuzzleInventory _wagon, PuzzleBoardData _board)
    {
        if (_wagon == null || _board == null || !IsTrainWagon(_wagon))
        {
            return 0;
        }
        return _wagon.ReshapeBoard(_board, ref lastInstanceId);
    }

    internal bool TryMoveWagon(int _sourceIndex, int _destinationIndex)
    {
        // 제자리 놓기는 상태 변화가 없는 조작이므로 기록하지 않는다.
        if (_sourceIndex == _destinationIndex)
        {
            return false;
        }
        string failure = RunStatus != PuzzleRunStatus.InProgress ? "run_finished"
            : _sourceIndex < 0 || _sourceIndex >= trainWagons.Count ||
                _destinationIndex < 0 || _destinationIndex >= trainWagons.Count ? "invalid_index"
            : null;
        if (failure != null)
        {
            RecordAction(PuzzleActionKind.ReorderWagon, failure);
            return false;
        }

        var selected = Train;
        var wagon = trainWagons[_sourceIndex];
        trainWagons.RemoveAt(_sourceIndex);
        trainWagons.Insert(_destinationIndex, wagon);
        CurrentWagonIndex = trainWagons.IndexOf(selected);
        RecordAction(PuzzleActionKind.ReorderWagon, _wagonOrder: trainWagons.Select(BoardId).ToArray());
        return true;
    }

    // 이 역에서 가장 싼 화차를 산다. 경제 분석이 쓴다.
    internal bool TryAddWagon(out string _failureReason)
    {
        var product = CheapestWagonHere;
        if (product == null)
        {
            _failureReason = BasicData.Text("rules.wagon.notSoldHere");
            RecordAction(PuzzleActionKind.AddWagon, "not_sold_here");
            return false;
        }
        return TryPurchaseWagon(product.price, product, out _failureReason);
    }

    internal string WagonSaleFailure(int _index)
    {
        if (RunStatus != PuzzleRunStatus.InProgress || _index < 0 || _index >= trainWagons.Count)
        {
            return "saleUnavailable";
        }
        if (trainWagons.Count <= 1)
        {
            return "saleLastWagon";
        }
        var wagon = trainWagons[_index];
        if (wagon.OccupiedCells > 0)
        {
            if (!CanTradeInMarket || !tables.CityPrice(CurrentCityId).sellEnabled)
            {
                return "saleUnavailable";
            }
            if (!TryCalculateWagonCargoSalePrice(wagon, out long cargoPrice))
            {
                return "saleUnavailable";
            }
            long totalSale = checked(wagon.WagonSalePrice + cargoPrice);
            if (totalSale < 0 && Funds < -totalSale)
            {
                return "saleUnavailable";
            }
        }
        return null;
    }

    // 화차 자체 판매가 + 그 안에 담긴 모든 화물의 현재 역 시장 판매가(숙련 반영) 합계.
    internal long WagonTotalSalePrice(int _index)
    {
        if (_index < 0 || _index >= trainWagons.Count)
        {
            return 0;
        }
        var wagon = trainWagons[_index];
        long cargoPrice = TryCalculateWagonCargoSalePrice(wagon, out long sum) ? sum : 0;
        return checked(wagon.WagonSalePrice + cargoPrice);
    }

    bool TryCalculateWagonCargoSalePrice(PuzzleInventory _wagon, out long _totalCargoPrice)
    {
        _totalCargoPrice = 0;
        if (_wagon == null)
        {
            return false;
        }
        foreach (var item in _wagon.Placements)
        {
            if (!TryQuoteTrade(item, PuzzleTradeDirection.Sell, out long itemPrice))
            {
                return false;
            }
            _totalCargoPrice = checked(_totalCargoPrice + itemPrice);
        }
        return true;
    }

    internal bool TrySellWagon(int _index, out string _failure)
    {
        _failure = WagonSaleFailure(_index);
        if (_failure != null)
        {
            RecordAction(PuzzleActionKind.SellWagon, _failure);
            return false;
        }

        var wagon = trainWagons[_index];
        string board = BoardId(wagon);
        long previousFunds = Funds;
        var itemsToSell = wagon.Placements.ToArray();
        long saleFunds = Funds;
        foreach (var item in itemsToSell)
        {
            if (TryQuoteTrade(item, PuzzleTradeDirection.Sell, out long itemPrice))
            {
                saleFunds = checked(saleFunds + itemPrice);
                GrantSaleProficiency(item, itemPrice);
                GameEvents.RaiseTradeCompleted(new GameEvents.TradeInfo(CurrentCityId, item.Definition.Id,
                    item.InstanceId, PuzzleTradeDirection.Sell, itemPrice, saleFunds, item.Pose.Origin,
                    item.Pose.ClockwiseTurns));
            }
        }
        saleFunds = checked(saleFunds + wagon.WagonSalePrice);
        trainWagons.RemoveAt(_index);
        if (CurrentWagonIndex >= _index)
        {
            CurrentWagonIndex = CurrentWagonIndex == _index
                ? Math.Min(_index, trainWagons.Count - 1)
                : CurrentWagonIndex - 1;
        }
        Funds = saleFunds;
        if (itemsToSell.Length > 0)
        {
            PruneAnimalStates();
            CheckQuestFailures();
        }
        ReceivePendingQuestWagons();
        GameEvents.RaiseFundsChanged(this, previousFunds);
        RecordAction(PuzzleActionKind.SellWagon, _productId: wagon.WagonProduct?.id, _board: board,
            _wagonOrder: trainWagons.Select(BoardId).ToArray());
        return true;
    }

    internal bool TryPurchaseWagon(string _productId, out string _failureReason)
    {
        var product = tables.PuzzleTrade.wagonProducts.FirstOrDefault(
            _product => string.Equals(_product.id, _productId, StringComparison.Ordinal));
        if (product == null)
        {
            _failureReason = BasicData.Text("rules.wagon.unknownProduct");
            RecordAction(PuzzleActionKind.AddWagon, "unknown_wagon_product", _productId: _productId);
            return false;
        }
        if (!WagonProductsHere.Any(_item => _item != null && string.Equals(_item.id, _productId, StringComparison.Ordinal)))
        {
            _failureReason = BasicData.Text("rules.wagon.notSoldHere");
            RecordAction(PuzzleActionKind.AddWagon, "not_sold_here", _productId: _productId);
            return false;
        }

        return TryPurchaseWagon(product.price, product, out _failureReason);
    }

    bool TryPurchaseWagon(long _cost, PuzzleWagonProductData _product, out string _failureReason)
    {
        string _productId = _product?.id;
        string _modificationId = _product?.modificationId;
        _failureReason = null;
        if (RunStatus != PuzzleRunStatus.InProgress)
        {
            _failureReason = BasicData.Text("rules.wagon.inProgressOnly");
            RecordAction(PuzzleActionKind.AddWagon, "run_finished", _productId: _productId,
                _modificationId: _modificationId);
            return false;
        }
        int maxWagons = MaxWagonCount;
        if (trainWagons.Count >= maxWagons)
        {
            _failureReason = BasicData.Format("rules.wagon.maxReached", maxWagons);
            RecordAction(PuzzleActionKind.AddWagon, "max_wagons", _productId: _productId,
                _modificationId: _modificationId);
            return false;
        }
        if (Funds < _cost)
        {
            _failureReason = BasicData.Format("rules.wagon.insufficientFunds", _cost);
            RecordAction(PuzzleActionKind.AddWagon, "insufficient_funds", _productId: _productId,
                _modificationId: _modificationId);
            return false;
        }

        var trainRules = tables.SynergiesFor(PuzzleSynergyScope.Train);
        int nextInstanceId = lastInstanceId;
        var board = tables.WagonBoardOf(_product);
        var newWagon = new PuzzleInventory(board, Array.Empty<PuzzleStartingPlacementData>(), definitions, trainRules,
            ref nextInstanceId);
        newWagon.SynergyComboBonusPercent = SynergyComboBonusPercent;
        if (!string.IsNullOrEmpty(_modificationId) &&
            (!PuzzleWagonModificationRegistry.Contains(_modificationId) ||
             !newWagon.TryInstallWagonModification(PuzzleWagonModificationRegistry.Create(_modificationId, tables))))
        {
            _failureReason = BasicData.Text("rules.wagon.modificationFailed");
            RecordAction(PuzzleActionKind.AddWagon, "wagon_modification_failed", _productId: _productId,
                _modificationId: _modificationId);
            return false;
        }

        long previousFunds = Funds;
        newWagon.WagonNumber = ++lastWagonNumber;
        newWagon.WagonProduct = _product;
        newWagon.WagonSalePrice = newWagon.WagonProduct == null ? 0 : tables.WagonSalePrice(newWagon.WagonProduct.price);
        trainWagons.Add(newWagon);
        Funds -= _cost;
        lastInstanceId = nextInstanceId;
        CurrentWagonIndex = trainWagons.Count - 1;
        // 3택 1 보상은 공짜 증차이므로 자금 이벤트 없이 증차만 알린다(8단계·계획 9장).
        if (_cost != 0)
        {
            GameEvents.RaiseFundsChanged(this, previousFunds);
        }
        RecordAction(PuzzleActionKind.AddWagon, _productId: _productId, _modificationId: _modificationId);
        return true;
    }
    public PuzzleInventory Market => markets[CurrentCityId];
    public string CurrentCityId => currentCityId;
    // Initialize 전(테이블 미준비)에는 null이다. 씬의 UI가 OnEnable에서 먼저 물어볼 수 있다.
    internal PuzzleCityData CityData => tables == null ? null : tables.CityPrice(CurrentCityId);
    public long Funds { get; private set; }
    // 목표 잔액. 영업 기간(14일)이 끝나 결산할 때의 잔액이 점수다.
    public long TargetFunds => tables.PuzzleTrade.targetFunds;
    /// <summary>이 세션의 게임 시계. Initialize 이후 조회 가능하며 씬 재시작 시 초기화된다.</summary>
    public PuzzleTimeManager Time { get; private set; }
    // 낮밤은 연출 전용이다. 밤에도 시장은 언제든 열린다(계획 6장).
    public bool IsMarketOpen => Time != null && RunStatus == PuzzleRunStatus.InProgress;
    // 아침까지 기다리는 행동. 낮밤은 연출 전용이라 시장을 열기 위한 수단이 아니다(경쟁 분석·옛 UI 호환용).
    // 청구 미납 중에는 대기도 막는다(계획 3장).
    public bool CanWaitForDaylight => Time != null && Time.IsNight && RunStatus == PuzzleRunStatus.InProgress &&
        !IsBillDue && Time.CanArriveBeforeDeadline(Time.HoursUntilDaylight);
    // 마지막으로 들어간 역 시설. 시설 진입은 시간을 쓰지 않는다. 다른 역 행동을 고르거나(LeaveFacility) 역을 떠나면 사라진다.
    internal StationFacility EnteredFacility { get; private set; }
    // 시장 입장은 다른 시설 입장과 따로 기억한다. 마을 창을 여러 개 띄워도(술집·역사를 연 뒤에도) 시장 거래가 이어진다.
    bool marketEntered;
    // 시장 입장이 유효한지. 역을 떠나거나 다른 역 행동을 고르기 전까지 유지된다.
    public bool MarketEntered => marketEntered;
    public bool CanTradeInMarket => MarketEntered && RunStatus == PuzzleRunStatus.InProgress;

    // 시장에 들어간다. 밤에도 열린다. 재입고는 역에 도착할 때만 일어난다.
    internal bool TryEnterMarket()
    {
        if (MarketEntered)
        {
            return RunStatus == PuzzleRunStatus.InProgress;
        }
        if (!IsMarketOpen)
        {
            RecordAction(PuzzleActionKind.EnterMarket, "market_closed");
            return false;
        }
        return TryEnterFacility(StationFacility.Market, PuzzleActionKind.EnterMarket);
    }

    internal bool TryEnterTavern()
    {
        return TryEnterFacility(StationFacility.Tavern, PuzzleActionKind.EnterTavern);
    }

    internal bool TryEnterWagonFacility()
    {
        return TryEnterFacility(StationFacility.WagonFacility, PuzzleActionKind.EnterWagonFacility);
    }

    // 다른 역 행동(휴식·작업장 화면 등)을 골랐다.
    // 시장에서만 나온다(다른 시설 입장은 그대로).
    internal void LeaveMarket()
    {
        marketEntered = false;
        if (EnteredFacility == StationFacility.Market)
        {
            EnteredFacility = StationFacility.None;
        }
    }

    internal void LeaveFacility()
    {
        EnteredFacility = StationFacility.None;
        marketEntered = false;
    }

    bool TryEnterFacility(StationFacility _facility, PuzzleActionKind _action)
    {
        if (RunStatus != PuzzleRunStatus.InProgress)
        {
            return false;
        }
        if (EnteredFacility == _facility)
        {
            return true;
        }
        EnteredFacility = _facility;
        if (_facility == StationFacility.Market)
        {
            marketEntered = true;
        }
        RecordAction(_action);
        return true;
    }

    public string PreviewCityId { get; private set; }
    // 지도에서 고른 목적지까지 가는 동안 흐를 게임 시간(이동 턴). 미래 가치·정산 횟수 미리보기가 쓴다.
    internal long? PreviewHours => !string.IsNullOrEmpty(PreviewCityId) && tables.HasRoute(CurrentCityId, PreviewCityId)
        ? TravelHours : (long?)null;
    // 이동 1회가 쓰는 게임 시간. 모든 노선이 같다(PuzzleTimeTableData.travelTurns).
    internal long TravelHours => PuzzleTimeManager.HoursOf(tables.PuzzleTime.travelTurns);

    long SynergyIntervalHours => (long)tables.PuzzleSynergy.activationIntervalHours;

    internal long SynergyActivationsFor(long _hours)
    {
        return Time.IntervalCountAfter(_hours, SynergyIntervalHours);
    }

    internal void SetPreviewDestination(string _cityId)
    {
        if (_cityId != null && !tables.HasRoute(CurrentCityId, _cityId))
        {
            return;
        }
        if (PreviewCityId == _cityId)
        {
            return;
        }
        PreviewCityId = _cityId;
        GameEvents.RaiseTravelPreviewChanged(this);
    }

    internal bool WaitForDaylight()
    {
        if (!CanWaitForDaylight)
        {
            RecordAction(PuzzleActionKind.WaitForDaylight, "unavailable");
            return false;
        }
        return AdvanceHours(Time.HoursUntilDaylight, PuzzleActionKind.WaitForDaylight);
    }
    // 영업 기간이 끝났는지. 끝나면 시간을 쓰는 행동(이동·휴식·작업)은 막히고 시설 이용·거래만 할 수 있다.
    public bool IsTimeUp => Time != null && Time.HasDeadline && Time.ElapsedHours >= Time.DeadlineHours;
    // 결산은 영업 기간이 끝난 뒤 어느 역에서나 한다.
    public bool CanFinishRun => tables != null && RunStatus == PuzzleRunStatus.InProgress && IsTimeUp;
    public bool ReachedTargetFunds => Funds >= TargetFunds;
    public int CityMoveCount { get; private set; }
    public PuzzleRunStatus RunStatus { get; private set; }
    // 승리 결산 뒤 같은 판을 기한 없이 이어 가는 중인지(무한 모드). 마감이 없어 다시 결산하거나 패배하지 않는다.
    public bool IsEndless { get; private set; }
    public bool CanContinueEndless => RunStatus == PuzzleRunStatus.Won && !IsEndless;
    internal string CurrentCityName => CityData.displayName;
    internal bool CanTravel => tables != null && !string.IsNullOrEmpty(currentCityId) && tables.RoutesFrom(currentCityId).Count > 0;
    internal long ElapsedTime => Time.ElapsedHours;
    internal PuzzleRegionData RegionData => tables.Region(CityData.regionId);
    internal long MarketCapacity { get; private set; }
    internal IReadOnlyCollection<PuzzleItemDefinition> ItemDefinitions { get; private set; }

    // 경제 분석이 같은 시장 재고를 재현할 때 Initialize 전에 호출한다. 지정한 시드는 런 생성에도 쓰인다.
    internal void UseStockSeed(int _seed)
    {
        requestedStockSeed = _seed;
        stockRandom = new System.Random(_seed);
        questRandom = new System.Random(_seed);
        wagonShopRandom = new System.Random(_seed);
        rumorRandom = new System.Random(_seed);
    }

    public void Initialize()
    {
        InitializeRun(null);
    }

    /// <summary>시드를 지정해 새 런을 시작한다. 같은 시드면 같은 지도·역 타입·가격·진열이 나온다(재현·검증용).</summary>
    public void Initialize(int _seed)
    {
        InitializeRun(_seed);
    }

    // 매 런 시드로 육각 지도·지역·역 타입·가격 보정·화차 진열을 만들고(계획 4장 흐름 1),
    // 그 결과를 런 전용 테이블 세트로 만들어 전역 테이블을 갈아끼운다. 옛 UI·표시 계층도 같은 데이터를 읽는다.
    void InitializeRun(int? _requestedSeed)
    {
        if (Train != null)
        {
            return;
        }

        var baseTables = TableManager.BaseInstance.RequireValid();
        // 시드: 지정값 → 분석용 지정값 → 무작위. 모든 런 생성과 이후 재입고 추첨이 이 시드를 따른다(5장).
        int seed = _requestedSeed ?? requestedStockSeed ?? UnityEngine.Random.Range(int.MinValue, int.MaxValue);
        var generation = PuzzleRunGenerator.Generate(baseTables, seed);
        var runTables = TableManager.CreateRunTables(generation.TableSources);
        TableManager.ActivateRunTables(runTables);

        RunSeed = seed;
        RunHexCells = generation.HexCells;
        RunStationTypeOf = generation.StationTypeOf;
        RunDepths = generation.Depths;
        RunTagPriceOffsets = generation.PriceOffsets;

        var validatedTables = runTables;
        definitions = new Dictionary<string, PuzzleItemDefinition>(StringComparer.Ordinal);
        foreach (var item in validatedTables.Pieces)
        {
            definitions.Add(item.id, new PuzzleItemDefinition(item));
        }

        tables = validatedTables;
        InitializeWagonShops(generation);
        // 재입고 추첨은 런 시드에서 이어 받는다(5장).
        stockRandom = new System.Random(seed);
        questRandom = new System.Random(seed);
        wagonShopRandom = new System.Random(seed);
        rumorRandom = new System.Random(seed);
        wagonRewardRandom = new System.Random(seed);
        // 14일 결산을 빚 상환으로 대체했다(로그라이크 피벗 7단계·계획 10장). deadlineHours는 0(마감 없음)이어야 하고,
        // 런 승패는 빚 완납(승리)·파산(패배)이 결정한다.
        Time = new PuzzleTimeManager(validatedTables.PuzzleTrade.deadlineHours, validatedTables.PuzzleTime);
        lastInstanceId = 0;
        var trainRules = validatedTables.SynergiesFor(PuzzleSynergyScope.Train);
        marketRules = validatedTables.SynergiesFor(PuzzleSynergyScope.Market);
        var train = new PuzzleInventory(validatedTables.StartingTrainBoard, validatedTables.TrainStartingPlacements, definitions, trainRules,
            ref lastInstanceId);
        train.SynergyComboBonusPercent = SynergyComboBonusPercent;
        // 시작 지급 화물도 처음부터 소유 중이므로 게임 시작을 보유 시간의 기준으로 삼는다.
        foreach (var item in train.Placements)
        {
            item.SetOwned(true);
        }
        var cityMarkets = new Dictionary<string, PuzzleInventory>(StringComparer.Ordinal);
        long marketCapacity = 0;
        foreach (var city in validatedTables.Cities)
        {
            var market = CreateMarket(city.id, ref lastInstanceId);
            cityMarkets.Add(city.id, market);
            marketCapacity = Math.Max(marketCapacity, (long)market.Width * market.Height);
        }

        markets = cityMarkets;
        ItemDefinitions = definitions.Values;
        MarketCapacity = marketCapacity;
        currentCityId = tables.Puzzle.startCity;
        RunId = Guid.NewGuid().ToString("N");
        visitedCities.Clear();
        visitedCities.Add(currentCityId);
        ResetFog();
        tavernRumors.Clear();
        tavernRumorResults.Clear();
        ResetQuests();
        ResetProficiency();
        RoutePlan = null;
        IsPassingThrough = false;
        Funds = tables.PuzzleTrade.startingFunds;
        // 빚 상환(로그라이크 피벗 7단계): 시작 빚과 청구 일정을 잡는다. 승패는 완납(승리)·파산(패배)이 결정한다.
        ResetDebt();
        CityMoveCount = 0;
        RunStatus = PuzzleRunStatus.InProgress;
        trainWagons.Clear();
        lastWagonNumber = train.WagonNumber = 1;
        train.WagonSalePrice = validatedTables.WagonSalePrice(validatedTables.PuzzleTrade.startingWagonValue);
        trainWagons.Add(train);
        breedingProgress.Clear();
        wasteProgress.Clear();
        combinationProgress.Clear();
        feedingProgress.Clear();
        CurrentWagonIndex = 0;
        butcheries.Clear();
        modifications.Clear();
        refinings.Clear();
        IsButcheryOpen = false;
        IsModificationOpen = false;
        IsRefiningOpen = false;
        // 런 시작 시 가장 가까운 화차고 진열 소문 1건을 확정으로 지급한다.
        DrawInitialWagonShopRumor();
        GameEvents.RaisePuzzleRunStarted(this);
        pendingWagonRewardChoices.Clear();
        OpenWagonRewardChoices(WagonRewardSource.RunStart);
    }

#if UNITY_EDITOR
    // 실제 회차의 추첨 결과를 읽는다.
    public string[] GetWagonSaleCityIdsForDebug(string _productId)
    {
        return wagonShops.Where(_shop => _shop.Value.Any(_product => _product.id == _productId))
            .Select(_shop => _shop.Key).OrderBy(_id => _id, StringComparer.Ordinal).ToArray();
    }
#endif

    // 화차고 진열(6장). 생성기가 런 시작에 시드로 추첨한 진열을 그대로 쓰고, 화차고가 아닌 역은 비워 둔다.
    // 런 동안 고정이므로 재방문에도 다시 추첨하지 않는다.
    void InitializeWagonShops(PuzzleRunGenerator.Generation _generation)
    {
        wagonShops.Clear();
        var productById = (tables.PuzzleTrade.wagonProducts ?? Array.Empty<PuzzleWagonProductData>())
            .Where(_product => _product != null && !string.IsNullOrEmpty(_product.id))
            .ToDictionary(_product => _product.id, StringComparer.Ordinal);
        foreach (var city in tables.Cities)
        {
            var stock = _generation.WagonShopStock.TryGetValue(city.id, out var products)
                ? products
                    .Where(_product => _product != null && productById.ContainsKey(_product.id))
                    .Select(_product => productById[_product.id])
                : Array.Empty<PuzzleWagonProductData>();
            wagonShops.Add(city.id, stock
                .OrderBy(GetWagonCategoryOrder)
                .ThenBy(_product => _product.id == tables.PuzzleTrade.defaultWagonProductId ? 0 : 1)
                .ThenBy(_product => _product.price)
                .ThenBy(_product => _product.id, StringComparer.Ordinal).ToArray());
        }
    }

    static int GetWagonCategoryOrder(PuzzleWagonProductData _product)
    {
        if (!string.IsNullOrEmpty(_product.saleRegionId))
        {
            return 2;
        }
        return _product.randomSale ? 1 : 0;
    }

    // 도시 시장의 유일한 생성 경로. 처음 만들 때와 떠난 도시를 되돌릴 때 같은 경로를 쓴다.
    // 시작 배치로 새 인스턴스를 발급하므로 인스턴스 ID는 세션 동안 계속 증가하고 과거 ID는 재사용하지 않는다.
    PuzzleInventory CreateMarket(string _cityId, ref int _lastInstanceId)
    {
        var city = tables.CityPrice(_cityId);
        var placements = new List<PuzzleStartingPlacementData>(tables.MarketStartingPlacements(_cityId));
        AddStock(_cityId, tables.StockProfile(city.regionalStockId), placements);
        AddStock(_cityId, tables.StockProfile(city.generalStockId), placements);
        var market = new PuzzleInventory(city.market, placements, definitions, marketRules,
            ref _lastInstanceId);
        market.SynergyComboBonusPercent = SynergyComboBonusPercent;
        return market;
    }

    void AddStock(string _cityId, PuzzleMarketStockData _stock, List<PuzzleStartingPlacementData> _placements)
    {
        var candidates = new List<string>(_stock.pieceIds);
        candidates.Sort(StringComparer.Ordinal);
        var slots = new List<PuzzleMarketStockSlotData>(_stock.slots);
        slots.Sort((_left, _right) => StringComparer.Ordinal.Compare(_left.id, _right.id));
        foreach (var slot in slots)
        {
            // 슬롯에 들어가는 후보만 추첨 후보로 쓴다. 후보마다 첫 허용 방향을 고르므로 방향 수가 확률에 개입하지 않는다.
            var fitting = new List<string>();
            var turns = new List<int>();
            foreach (string pieceId in candidates)
            {
                if (definitions.TryGetValue(pieceId, out var definition) &&
                    PuzzleRotation.TryFitIntoSlot(definition.Cells, slot.width, slot.height, out int turn))
                {
                    fitting.Add(pieceId);
                    turns.Add(turn);
                }
            }
            if (fitting.Count == 0)
            {
                throw new InvalidOperationException($"도시 '{_cityId}'의 재고 프로필 '{_stock.id}' 슬롯 '{slot.id}'" +
                    $"({slot.width}×{slot.height})에 들어가는 품목이 없습니다. 테이블 검증을 다시 확인하세요.");
            }
            int pick = stockRandom.Next(fitting.Count);
            string chosenPieceId = fitting[pick];
            int chosenTurn = turns[pick];
            PuzzleItemDefinition runtimeDef = null;
            if (definitions.TryGetValue(chosenPieceId, out var baseDef) &&
                PuzzlePolyominoPool.TryRollMarketVariant(baseDef, slot.width, slot.height, stockRandom, out var variant, out int variantTurn))
            {
                runtimeDef = variant;
                chosenTurn = variantTurn;
            }
            _placements.Add(new PuzzleStartingPlacementData
            {
                id = _cityId + "." + slot.id,
                pieceId = chosenPieceId,
                x = slot.x,
                y = slot.y,
                clockwiseTurns = chosenTurn,
                runtimeDefinition = runtimeDef
            });
        }
    }

    // 기본 요금·거리 요금·출발 직전 전체 기차 적재 요금을 같은 경로에서 평가한다.
    internal PuzzleTravelResult EvaluateTravel(string _cityId)
    {
        if (RunStatus != PuzzleRunStatus.InProgress)
        {
            return new PuzzleTravelResult(PuzzleTravelFailure.Blocked);
        }

        if (!CanTravel)
        {
            return new PuzzleTravelResult(PuzzleTravelFailure.NotAvailable);
        }

        // 청구 미납 중에는 출발할 수 없다(로그라이크 피벗 7단계·계획 3장). 시장 판매로 자금을 마련한 뒤 납부한다.
        if (IsBillDue)
        {
            return new PuzzleTravelResult(PuzzleTravelFailure.Blocked);
        }

        // 화차 3택 1 선택을 남겨 두고 출발하지 않는다(8단계·계획 9장: 선택은 다음 행동 전에 끝낸다).
        if (HasPendingWagonRewardChoice)
        {
            return new PuzzleTravelResult(PuzzleTravelFailure.Blocked);
        }

        string fromCityId = CurrentCityId;
        if (string.IsNullOrEmpty(_cityId) || !tables.HasCity(_cityId))
        {
            return new PuzzleTravelResult(PuzzleTravelFailure.InvalidCity, _fromCityId: fromCityId, _toCityId: _cityId);
        }

        if (string.Equals(_cityId, fromCityId, StringComparison.Ordinal))
        {
            return new PuzzleTravelResult(PuzzleTravelFailure.SameCity, _fromCityId: fromCityId, _toCityId: _cityId);
        }

        if (!tables.TryGetRoute(fromCityId, _cityId, out var route))
        {
            return new PuzzleTravelResult(PuzzleTravelFailure.MissingRoute, _fromCityId: fromCityId, _toCityId: _cityId);
        }

        int cells = TotalTrainOccupiedCells;
        if (!TryTravelCost(route.cost, route.distance, tables.PuzzleRoute.costPerDistance,
            cells, tables.PuzzleRoute.costPerCell, out long cost, out long distanceCost))
        {
            return new PuzzleTravelResult(PuzzleTravelFailure.CostOverflow, _fromCityId: fromCityId, _toCityId: _cityId,
                _baseCost: route.cost, _cells: cells, _distance: route.distance);
        }

        long travelHours = TravelHours;
        long arrival;
        try
        {
            arrival = Time.ArrivalAt(travelHours);
        }
        catch (OverflowException)
        {
            return new PuzzleTravelResult(PuzzleTravelFailure.TimeOverflow);
        }
        // 영업 기간이 끝나면 더 이동하지 않는다. 기간이 끝나는 시각에 도착하는 이동은 허용한다.
        if (!Time.CanArriveBeforeDeadline(travelHours))
        {
            return new PuzzleTravelResult(PuzzleTravelFailure.TimeUp, _fromCityId: fromCityId, _toCityId: _cityId);
        }
        if (CityMoveCount == int.MaxValue)
        {
            return new PuzzleTravelResult(PuzzleTravelFailure.TimeOverflow);
        }
        var failure = Funds < cost ? PuzzleTravelFailure.InsufficientFunds : PuzzleTravelFailure.None;

        return new PuzzleTravelResult(failure,
            cost, fromCityId, _cityId, _baseCost: route.cost, _cells: cells,
            _distance: route.distance, _distanceCost: distanceCost, _travelHours: travelHours,
            _fundsAfter: Funds >= cost ? Funds - cost : Funds,
            _arrivalHourOfDay: Time.HourAt(arrival), _arrivalIsNight: Time.IsNightAt(arrival));
    }

    // 이동 버튼에 표시할 목적지 노선의 비용. 기차 보유 칸이 바뀌면 값도 바뀐다.
    internal long? NextRouteCost(string _cityId)
    {
        var evaluation = EvaluateTravel(_cityId);
        return evaluation.Failure == PuzzleTravelFailure.None || evaluation.Failure == PuzzleTravelFailure.InsufficientFunds
            ? (long?)evaluation.Cost
            : null;
    }

    // 기본 요금 + 거리 × 거리 단가 + 전체 기차 점유 칸 × 칸당 단가.
    internal static bool TryTravelCost(long _baseCost, int _distance, int _costPerDistance,
        int _cells, int _costPerCell, out long _cost, out long _distanceCost)
    {
        _cost = 0;
        _distanceCost = 0;
        try
        {
            _distanceCost = checked((long)_distance * _costPerDistance);
            _cost = checked(_baseCost + _distanceCost + (long)_cells * _costPerCell);
        }
        catch (OverflowException)
        {
            return false;
        }

        return true;
    }

    // 결산. 잔액이 점수이며 목표 잔액 이상이면 승리, 미만이면 패배로 판을 끝낸다. 잔액은 차감하지 않는다.
    internal bool TryFinishRun()
    {
        if (!CanFinishRun)
        {
            RecordAction(PuzzleActionKind.FinishRun, RunStatus != PuzzleRunStatus.InProgress ? "run_finished" : "time_remaining");
            return false;
        }
        Settle();
        return true;
    }

    // 영업 기간을 다 쓴 행동(이동·휴식·작업)은 도착 처리까지 마친 직후 자동으로 결산한다.
    // 목표 잔액에 못 미치면 그 자리에서 패배다. 남은 화물은 점수에 넣지 않는다.
    void SettleIfTimeUp()
    {
        if (CanFinishRun)
        {
            Settle();
        }
    }

    void Settle()
    {
        // R26: 마지막 턴 행동으로 결산될 때 이미 목적지에 와 있는 진행 중 의뢰는 결산 직전에 완료로 처리한다.
        if (!IsPassingThrough)
        {
            CompleteArrivedQuests();
        }
        RunStatus = ReachedTargetFunds ? PuzzleRunStatus.Won : PuzzleRunStatus.Lost;
        HandleRunStatusChanged();
        RecordAction(PuzzleActionKind.FinishRun);
        GameEvents.RaisePuzzleRunSettled(this);
    }

    // 승리 결산 직후 무한 모드로 이어 간다. 결산 기록(승리)은 그대로 두고 마감만 없앤다.
    internal bool TryContinueEndless()
    {
        if (!CanContinueEndless)
        {
            return false;
        }
        IsEndless = true;
        Time.ClearDeadline();
        RunStatus = PuzzleRunStatus.InProgress;
        GameEvents.RaisePuzzleRunContinued(this);
        return true;
    }

    public bool AdvanceHours(long _hours, PuzzleActionKind _action = PuzzleActionKind.AdvanceTime)
    {
        return AdvanceHoursFor(_hours, _action, null);
    }

    // 작업대 작업이 끝날 때까지 남은 시간을 보낸다. 어느 작업을 기다렸는지 actionId로 남긴다.
    internal bool WaitForWorkbench(string _actionId, long _hours)
    {
        return AdvanceHoursFor(_hours, PuzzleActionKind.WaitForWorkbench, _actionId);
    }

    bool AdvanceHoursFor(long _hours, PuzzleActionKind _action, string _actionId)
    {
        if (RunStatus != PuzzleRunStatus.InProgress || Time == null)
        {
            RecordAction(_action, "time_blocked", _requestedHours: _hours, _actionId: _actionId);
            return false;
        }
        if (_hours == 0)
        {
            return true;
        }

        TimeAdvancePlan plan;
        PuzzleTravelFailure failure;
        try
        {
            failure = PrepareTimeAdvance(_hours, out plan, _recordFit: true);
        }
        catch (ArgumentOutOfRangeException)
        {
            RecordAction(_action, "invalid_duration", _requestedHours: _hours, _actionId: _actionId);
            throw;
        }
        if (failure != PuzzleTravelFailure.None)
        {
            RecordAction(_action, "time_overflow", _requestedHours: _hours, _actionId: _actionId);
            return false;
        }

        CommitTimeAdvance(_hours, plan);
        RecordAction(_action, _requestedHours: _hours, _actionId: _actionId);
        SettleIfTimeUp();
        return true;
    }

    internal decimal? PreviewValueAfter(PuzzlePlacement _item, long _hours)
    {
        int wagonIndex = trainWagons.IndexOf(_item.Owner);
        if (wagonIndex < 0 ||
            PrepareTimeAdvance(_hours, out var plan) != PuzzleTravelFailure.None)
        {
            return null;
        }

        // 미리보기 진행에서 곡물 섭취·조합으로 소모된 품목은 미래 가치가 없다. 원본은 건드리지 않는다.
        PuzzleInventory staged = plan.wagons[wagonIndex];
        return staged.HasPlacement(_item.InstanceId) ? staged.FreshnessAdjustedValueOf(_item.InstanceId) : (decimal?)null;
    }

    sealed class TimeAdvancePlan
    {
        internal readonly PuzzleInventory[] wagons;
        internal Dictionary<int, BreedingState> breedingProgress;
        internal Dictionary<int, WasteState> wasteProgress;
        internal Dictionary<(int First, int Second), long> combinationProgress;
        internal Dictionary<int, long> feedingProgress;
        internal int lastInstanceId;
        internal decimal? cargoValueBeforeSettlement;
        internal decimal? cargoValueBeforeFreshnessLoss;
        // 이동 중 완성된 화차 가공 산출물의 인스턴스 ID. 출처 역은 이 진행을 시작한 역이고
        // 확정 때 tradeOrigins에 기록한다(계획 D34: 만든 역에서 팔면 숙련 경험치가 없다).
        internal string departureCityId;
        internal readonly List<int> processOutputInstanceIds = new List<int>();
        // 확정할 진행만 채운다(미리보기는 null). 확정 때 wagon_fit_settled로 기록한다.
        internal Dictionary<int, PuzzleFitSettlement> fitSettlements;

        internal TimeAdvancePlan(PuzzleInventory[] _wagons,
            Dictionary<int, BreedingState> _breedingProgress,
            Dictionary<int, WasteState> _wasteProgress,
            Dictionary<(int First, int Second), long> _combinationProgress,
            Dictionary<int, long> _feedingProgress, int _lastInstanceId)
        {
            wagons = _wagons;
            breedingProgress = _breedingProgress;
            wasteProgress = _wasteProgress;
            combinationProgress = _combinationProgress;
            feedingProgress = _feedingProgress;
            lastInstanceId = _lastInstanceId;
        }
    }

    // _recordFit: 확정할 진행이면 정산마다 화물별 화차 적합 상승을 모은다(분석 기록용, 미리보기는 끈다).
    PuzzleTravelFailure PrepareTimeAdvance(long _hours, out TimeAdvancePlan _plan, bool _recordFit = false)
    {
        _plan = null;
        try
        {
            long arrival = Time.ArrivalAt(_hours);
            // 시간 진행이 거부되거나 미리보기인 경우 원본 객차와 번식·배설·조합 상태를 바꾸지 않는다.
            var wagons = trainWagons.Select(_wagon => _wagon.CopyForTimeAdvance()).ToArray();
            var plan = new TimeAdvancePlan(wagons,
                new Dictionary<int, BreedingState>(breedingProgress),
                new Dictionary<int, WasteState>(wasteProgress),
                new Dictionary<(int First, int Second), long>(combinationProgress),
                new Dictionary<int, long>(feedingProgress), lastInstanceId);
            // 이동 중 완성되는 가공 산출물의 출처 역은 이 진행을 시작한 역이다(계획 D34).
            plan.departureCityId = CurrentCityId;
            if (_recordFit)
            {
                plan.fitSettlements = new Dictionary<int, PuzzleFitSettlement>();
            }
            var animals = tables.PuzzleSynergy.animals;
            var waste = definitions[animals.wastePieceId];
            var expiredFood = definitions[ExpiredFoodPieceId];
            long animalEventsThrough = Time.HasDeadline ? Math.Min(arrival, Time.DeadlineHours) : arrival;
            long breedingHours = (long)animals.breedingHours;
            long wasteHours = (long)animals.wasteIntervalHours;
            long holdHours = (long)animals.completionHoldHours;
            long feedIntervalHours = (long)animals.feedIntervalHours;
            long synergyInterval = SynergyIntervalHours;
            var freshness = tables.PuzzleSynergy.freshness;
            var preservation = CreatePreservation(freshness);
            long cursor = Time.ElapsedHours;
            var growth = new List<PuzzleGrowth>();
            var selectedWagon = wagons[CurrentWagonIndex];
            decimal[] initialWagonValues = wagons
                .Select(_wagon => _wagon.Placements.Sum(_item => _item.FreshnessAdjustedValue))
                .ToArray();
            bool settledSelectedWagon = false;
            decimal freshnessDelta = 0;
            // 이전 행동으로 공간이 확보된 경우 첫 경계를 기다리지 않고 대기를 푼다. 마지막 대기 시간은 이번 진행부터 다시 흐른다.
            ResumeBlockedStates(plan, wagons, animals, waste, growth, breedingHours, wasteHours, holdHours);
            ResumeWagonProcesses(plan, wagons);

            while (cursor < arrival)
            {
                EnsureWasteStates(plan, wagons, animals, wasteHours, cursor);
                EnsureFeedingStates(plan, wagons, animals, feedIntervalHours);
                var pairs = SelectBreedingWagons(wagons, plan.breedingProgress);
                var combinations = SelectCombinationPairs(wagons, plan.combinationProgress);
                EnsureWagonProcesses(wagons);
                long step = Math.Min(arrival - cursor, HoursUntilCargoChange(wagons, preservation));
                step = Math.Min(step, HoursUntilBirth(pairs, breedingHours, animalEventsThrough - cursor));
                step = Math.Min(step, HoursUntilWaste(wagons, plan.wasteProgress, animals.animalTag, wasteHours,
                    animalEventsThrough - cursor));
                step = Math.Min(step, HoursUntilCombination(combinations));
                step = Math.Min(step, HoursUntilWagonProcess(wagons));
                step = Math.Min(step, HoursUntilFeeding(wagons, plan.feedingProgress, animals.animalTag,
                    feedIntervalHours, animalEventsThrough - cursor));
                long boundary = cursor + step;
                // 정산·배설·만료·조합 뒤 섭취하며 각 가속의 완료는 즉시 반영한다. 나머지 성장·출산은 그 뒤 처리한다.
                long activations = boundary / synergyInterval - cursor / synergyInterval;
                foreach (var wagon in wagons)
                {
                    if (wagon.ApplySynergyActivations(activations, plan.fitSettlements) && wagon == selectedWagon)
                    {
                        settledSelectedWagon = true;
                    }
                    foreach (var item in wagon.Placements)
                    {
                        bool trackFreshness = wagon == selectedWagon && item.RemainingShelfLifeHours.HasValue;
                        decimal valueBefore = trackFreshness ? item.FreshnessAdjustedValue : 0;
                        item.ApplyElapsedHours(step, preservation.DecayRate(wagon, item));
                        if (trackFreshness)
                        {
                            freshnessDelta += item.FreshnessAdjustedValue - valueBefore;
                        }
                    }
                }

                // 기한을 지난 경계에서는 동물 사건을 되살리지 않는다. 대기 상태도 그대로 둔다.
                bool animalEvents = boundary <= animalEventsThrough;
                if (animalEvents)
                {
                    AdvanceWaste(plan, wagons, animals, waste, wasteHours, holdHours, step);
                }

                // 만료를 섭취보다 먼저 처리해 부패로 바뀐 곡물을 먹지 않게 한다.
                foreach (var wagon in wagons)
                {
                    decimal valueBeforeExpiry = wagon == selectedWagon
                        ? wagon.Placements.Sum(_item => _item.FreshnessAdjustedValue) : 0;
                    wagon.ReplaceExpiredFood(expiredFood);
                    if (wagon == selectedWagon)
                    {
                        freshnessDelta += wagon.Placements.Sum(_item => _item.FreshnessAdjustedValue) - valueBeforeExpiry;
                    }
                }

                // 만료로 입력이 바뀐 조합은 처리하지 않는다. 같은 시각의 절임 완료를 섭취보다 먼저 반영한다.
                AdvanceCombinations(plan, combinations, step);
                AdvanceWagonProcesses(plan, wagons, step);

                // 곡물 섭취와 가속은 성장·출산보다 먼저 처리한다. 섭취로 빈 칸이 성장 자리로 쓰인다.
                if (animalEvents)
                {
                    // 자연 경과를 먼저 더해 두 부모의 섭취가 같은 경계의 쌍 진행에 누적되게 한다.
                    AdvanceBreedingProgress(plan, pairs, step);
                    AdvanceFeeding(plan, wagons, animals, step, feedIntervalHours, breedingHours,
                        holdHours, growth);
                }

                // 공간이 없는 성장은 전체 진행을 거절하지 않고 그 품목만 대기한다.
                growth.Clear();
                foreach (var wagon in wagons)
                {
                    wagon.PlanGrowth(growth);
                }
                foreach (var change in growth)
                {
                    change.Item.Owner.ApplyGrowth(change);
                }

                if (animalEvents)
                {
                    CompleteBreeding(plan, SelectBreedingWagons(wagons, plan.breedingProgress), breedingHours,
                        holdHours);
                }
                cursor = boundary;
            }

            for (int i = 0; i < wagons.Length; i++)
            {
                if (wagons[i].Placements.Sum(_item => _item.FreshnessAdjustedValue) != initialWagonValues[i])
                {
                    wagons[i].HasUnreadEventNotice = true;
                }
            }
            if (settledSelectedWagon)
            {
                plan.cargoValueBeforeSettlement = Train.Placements.Sum(_item => _item.FreshnessAdjustedValue);
            }
            if (freshnessDelta < 0)
            {
                plan.cargoValueBeforeFreshnessLoss =
                    selectedWagon.Placements.Sum(_item => _item.FreshnessAdjustedValue) - freshnessDelta;
            }
            _plan = plan;
            return PuzzleTravelFailure.None;
        }
        catch (OverflowException)
        {
            return PuzzleTravelFailure.TimeOverflow;
        }
    }

    // 공간 부족으로 대기 중이던 성장·번식·배설을 이번 행동의 시작 시각에서 다시 본다. 자리를 찾으면
    // 완료 시점을 그대로 넘기지 않고 마지막 대기 시간만큼을 이번 진행부터 다시 흘려보낸다.
    void ResumeBlockedStates(TimeAdvancePlan _plan, PuzzleInventory[] _wagons, PuzzleAnimalSynergyData _animals,
        PuzzleItemDefinition _waste, List<PuzzleGrowth> _growth, long _breedingHours, long _wasteHours,
        long _holdHours)
    {
        foreach (var wagon in _wagons)
        {
            wagon.PlanGrowth(_growth);
        }
        foreach (var change in _growth)
        {
            change.Item.Owner.ApplyGrowth(change);
        }
        _growth.Clear();

        foreach (var pair in SelectBreedingWagons(_wagons, _plan.breedingProgress))
        {
            if (pair.state.SpaceBlocked &&
                pair.wagon.CanAutoPlaceAll(pair.offspring, pair.offspringCount, _allowRotation: true))
            {
                _plan.breedingProgress[pair.key] = new BreedingState(_breedingHours - _holdHours, false);
            }
        }

        foreach (var wagon in _wagons)
        {
            foreach (var animal in wagon.Placements)
            {
                if (animal.Definition.Tags.Contains(_animals.animalTag) &&
                    _plan.wasteProgress.TryGetValue(animal.InstanceId, out var state) && state.SpaceBlocked &&
                    wagon.CanAutoPlaceAll(_waste, _animals.wasteCountPerAnimal))
                {
                    _plan.wasteProgress[animal.InstanceId] = new WasteState(_wasteHours - _holdHours, false);
                }
            }
        }
    }

    static long HoursUntilCargoChange(PuzzleInventory[] _wagons, PuzzleShelfLifePreservation _preservation)
    {
        long hours = long.MaxValue;
        foreach (var wagon in _wagons)
        {
            foreach (var item in wagon.Placements)
            {
                // 성장 품목은 다음 완료 시각을, 자리를 대기 중이면 재시도 시각을 경계로 제시한다.
                hours = Math.Min(hours, Math.Max(1, item.HoursUntilGrowthCompletion));
                // 유통기한은 시간마다 정수로 소모하고 냉장 접촉도 시간마다 바뀔 수 있으므로 한 시간씩 진행한다.
                if (item.OwnedHours >= 0 && item.RemainingShelfLifeHours > 0 &&
                    item.HoursUntilShelfLifeExpires(_preservation.DecayRate(wagon, item)) != long.MaxValue)
                {
                    hours = 1;
                }
            }
        }
        return hours;
    }

    internal long? HoursUntilNextFreshnessBand(PuzzlePlacement _item)
    {
        var freshness = tables.PuzzleSynergy.freshness;
        decimal decayRate = IsTrainWagon(_item.Owner) ? CreatePreservation(freshness).DecayRate(_item.Owner, _item) : 1m;
        return _item.HoursUntilNextFreshnessBand(decayRate);
    }

    internal int AppliedPreservationPercent(PuzzlePlacement _item)
    {
        if (!IsTrainWagon(_item.Owner) || _item.RemainingShelfLifeHours is not > 0)
        {
            return 0;
        }

        decimal decayRate = CreatePreservation(tables.PuzzleSynergy.freshness).DecayRate(_item.Owner, _item);
        return (int)((1m - decayRate) * PuzzleInventoryValuation.BASE_PERCENT);
    }

    static PuzzleShelfLifePreservation CreatePreservation(PuzzleFreshnessData _freshness)
    {
        // 물품 간 인접 냉장(소금 자루·냉장 프레임 인접 보존)은 제거하고 오직 냉장 화차(유물)만 보존 효과를 준다.
        return new PuzzleShelfLifePreservation(Array.Empty<IPuzzlePreservationEffect>());
    }

    // 화차 하나의 번식 진행. 번식 효과(enablesBreeding)가 있는 화차 안에서 성체 2마리가 인접 조건 없이
    // 번식 주기마다 새끼를 낳는다. 공간이 없으면 대기가 걸리고 자리가 돌아오면 남은 시간을 흘려보낸다.
    readonly struct BreedingState
    {
        internal readonly long ElapsedHours;
        internal readonly bool SpaceBlocked;

        internal BreedingState(long _elapsedHours, bool _spaceBlocked)
        {
            ElapsedHours = _elapsedHours;
            SpaceBlocked = _spaceBlocked;
        }
    }

    // 동물 한 마리의 배설 진행. 출산과 같은 대기 규칙을 쓰지만 화면에는 표시하지 않는다.
    readonly struct WasteState
    {
        internal readonly long ElapsedHours;
        internal readonly bool SpaceBlocked;

        internal WasteState(long _elapsedHours, bool _spaceBlocked)
        {
            ElapsedHours = _elapsedHours;
            SpaceBlocked = _spaceBlocked;
        }
    }

    // 번식 중인 화차 하나. 진행의 키는 객차 번호(세션 동안 재사용되지 않는다)이고, 표시·알림용 성체 둘을 함께 들고 다닌다.
    readonly struct BreedingWagon
    {
        internal readonly int key;
        internal readonly PuzzleInventory wagon;
        internal readonly PuzzlePlacement first;
        internal readonly PuzzlePlacement second;
        internal readonly string parentPieceId;
        internal readonly PuzzleItemDefinition offspring;
        internal readonly int offspringCount;
        internal readonly BreedingState state;

        internal BreedingWagon(PuzzleInventory _wagon, PuzzlePlacement _first, PuzzlePlacement _second,
            PuzzleItemDefinition _offspring, int _offspringCount, BreedingState _state)
        {
            key = _wagon.WagonNumber;
            wagon = _wagon;
            first = _first;
            second = _second;
            parentPieceId = _first.Definition.Id;
            offspring = _offspring;
            offspringCount = _offspringCount;
            state = _state;
        }

        // 같은 화차의 성체 둘이 진행을 공유하므로 알림도 함께 남긴다.
        internal void RaiseSpaceNotice()
        {
            first.HasUnreadSpaceNotice = true;
            second.HasUnreadSpaceNotice = true;
            first.Owner.HasUnreadEventNotice = true;
        }
    }

    // 번식 대상 화차. 번식 효과가 있는 화차에 번식 규칙이 있는 성체 동물이 2마리 이상이면 번식한다.
    // 자리가 없으면 대기가 걸리고 다음 턴에 다시 확인한다(계획 8장).
    List<BreedingWagon> SelectBreedingWagons(PuzzleInventory[] _wagons,
        Dictionary<int, BreedingState> _previous)
    {
        var wagons = new List<BreedingWagon>();
        string animalTag = tables.PuzzleSynergy.animals.animalTag;
        foreach (var wagon in _wagons)
        {
            if (wagon.WagonProduct?.enablesBreeding != true)
            {
                continue;
            }

            var adults = wagon.Placements
                .Where(_item => !_item.Definition.IsBaby && _item.Definition.Tags.Contains(animalTag))
                .OrderBy(_item => _item.InstanceId).ToArray();
            PuzzlePlacement first = null;
            PuzzlePlacement second = null;
            PuzzleItemDefinition offspring = null;
            int offspringCount = 0;
            foreach (var group in adults.GroupBy(_item => _item.Definition.Id, StringComparer.Ordinal))
            {
                if (group.Count() < 2 || !tables.TryGetAnimalBreeding(group.Key, out var rule))
                {
                    continue;
                }
                var parents = group.ToArray();
                first = parents[0];
                second = parents[1];
                offspring = definitions[rule.offspringPieceId];
                offspringCount = rule.offspringCount;
                break;
            }
            if (first == null)
            {
                continue;
            }

            _previous.TryGetValue(wagon.WagonNumber, out var state);
            wagons.Add(new BreedingWagon(wagon, first, second, offspring, offspringCount, state));
        }
        return wagons;
    }

    // 표시가 읽는 번식 진행. 짝 선택 규칙을 그대로 쓰므로 같은 화차의 성체는 항상 같은 진행을 본다.
    internal bool TryGetBreedingProgress(PuzzlePlacement _placement, out long _elapsedHours, out bool _spaceBlocked)
    {
        _elapsedHours = 0;
        _spaceBlocked = false;
        if (_placement == null || !trainWagons.Contains(_placement.Owner))
        {
            return false;
        }

        foreach (var wagon in SelectBreedingWagons(trainWagons.ToArray(), breedingProgress))
        {
            if (ReferenceEquals(wagon.wagon, _placement.Owner) &&
                string.Equals(wagon.parentPieceId, _placement.Definition.Id, StringComparison.Ordinal))
            {
                _elapsedHours = wagon.state.ElapsedHours;
                _spaceBlocked = wagon.state.SpaceBlocked;
                return true;
            }
        }

        return false;
    }

    // 표시가 읽는 조합 진행. 쌍 선택 규칙을 그대로 쓰므로 같은 쌍의 두 입력은 같은 규칙과 경과 시간을 본다.
    // 규칙을 함께 돌려 여러 규칙에 걸린 품목은 실제로 맺힌 쌍의 설명에만 진행도를 붙인다.
    internal bool TryGetCombinationProgress(PuzzlePlacement _placement, out PuzzleCombinationRuleData _rule,
        out long _elapsedHours)
    {
        _rule = null;
        _elapsedHours = 0;
        if (_placement == null || !trainWagons.Contains(_placement.Owner))
        {
            return false;
        }

        foreach (var pair in SelectCombinationPairs(trainWagons.ToArray(), combinationProgress))
        {
            if (pair.key.First == _placement.InstanceId || pair.key.Second == _placement.InstanceId)
            {
                _rule = pair.rule;
                _elapsedHours = pair.elapsedHours;
                return true;
            }
        }

        return false;
    }

    static long HoursUntilBirth(List<BreedingWagon> _pairs, long _breedingHours, long _minutesUntilDeadline)
    {
        long next = long.MaxValue;
        foreach (var pair in _pairs)
        {
            // 대기 중인 화차도 남은 시간이 같으므로 같은 경계에서 자리를 다시 본다.
            long remaining = _breedingHours - pair.state.ElapsedHours;
            if (remaining < next && remaining <= _minutesUntilDeadline)
            {
                next = remaining;
            }
        }
        return Math.Max(1, next);
    }

    static void AdvanceBreedingProgress(TimeAdvancePlan _plan, List<BreedingWagon> _pairs, long _step)
    {
        var progress = new Dictionary<int, BreedingState>();
        foreach (var pair in _pairs)
        {
            progress.Add(pair.key, pair.state.SpaceBlocked
                ? pair.state
                : new BreedingState(checked(pair.state.ElapsedHours + _step), false));
        }
        _plan.breedingProgress = progress;
    }

    void CompleteBreeding(TimeAdvancePlan _plan, List<BreedingWagon> _pairs, long _breedingHours,
        long _holdHours)
    {
        var progress = new Dictionary<int, BreedingState>();
        foreach (var pair in _pairs)
        {
            progress.Add(pair.key, CompleteBreedingWagon(_plan, pair, pair.state.ElapsedHours,
                _breedingHours, _holdHours));
        }
        _plan.breedingProgress = progress;
    }

    // 번식 주기가 지난 화차는 새끼를 같은 화차 빈칸에 태운다. 자리가 없으면 대기로 두고 자리를 다시 본다.
    static BreedingState CompleteBreedingWagon(TimeAdvancePlan _plan, BreedingWagon _pair, long _elapsed,
        long _breedingHours, long _holdHours)
    {
        if (_pair.state.SpaceBlocked)
        {
            return _pair.wagon.CanAutoPlaceAll(_pair.offspring, _pair.offspringCount, _allowRotation: true)
                ? new BreedingState(_breedingHours - _holdHours, false)
                : _pair.state;
        }

        while (_elapsed >= _breedingHours)
        {
            if (!_pair.wagon.TryAutoPlaceAll(_pair.offspring, _pair.offspringCount, ref _plan.lastInstanceId,
                _allowRotation: true, _markUnread: true))
            {
                _pair.RaiseSpaceNotice();
                return new BreedingState(_breedingHours - _holdHours, true);
            }
            _elapsed -= _breedingHours;
        }
        return new BreedingState(_elapsed, false);
    }

    // 인접 두 품목의 조합 진행. 결과는 자리를 이어받는 입력의 칸에 그대로 들어가므로 공간 대기가 없고
    // 경과 시간만 이어간다. 키는 두 입력의 인스턴스 ID를 정렬해 쌍의 순서와 무관하게 본다.
    readonly struct CombinationPair
    {
        internal readonly (int First, int Second) key;
        internal readonly PuzzleCombinationRuleData rule;
        internal readonly PuzzlePlacement source;
        internal readonly PuzzlePlacement partner;
        internal readonly PuzzleInventory wagon;
        internal readonly PuzzleItemDefinition result;
        internal readonly long requiredHours;
        internal readonly long elapsedHours;

        internal CombinationPair(PuzzlePlacement _source, PuzzlePlacement _partner, PuzzleInventory _wagon,
            PuzzleCombinationRuleData _rule, PuzzleItemDefinition _result, long _elapsedHours)
        {
            key = CombinationKey(_source.InstanceId, _partner.InstanceId);
            rule = _rule;
            source = _source;
            partner = _partner;
            wagon = _wagon;
            result = _result;
            requiredHours = (long)_rule.requiredHours;
            elapsedHours = _elapsedHours;
        }
    }

    static (int First, int Second) CombinationKey(int _left, int _right)
    {
        return _left <= _right ? (First: _left, Second: _right) : (First: _right, Second: _left);
    }

    // 상하좌우 접촉은 냉장 표시와 같은 원본 판정을 쓴다. 인접 조합은 데이터로 꺼 두었지만 조합 선택 코드는 그대로 남긴다.
    static bool Touches(PuzzlePlacement _first, PuzzlePlacement _second)
    {
        return PuzzleRefrigeration.TryGetContact(_first, _second, out _);
    }

    // 규칙과 두 품목 ID로 조합 가능한 쌍을 고른다. 번식과 같이 기존 쌍을 먼저, 나머지는 인스턴스 ID순으로
    // 두고 한 품목이 여러 쌍에 동시에 들어가지 않게 한다. 인접 판정도 냉장과 같은 조건을 쓴다.
    List<CombinationPair> SelectCombinationPairs(PuzzleInventory[] _wagons,
        Dictionary<(int First, int Second), long> _previous)
    {
        var candidates = new List<CombinationPair>();
        foreach (var wagon in _wagons)
        {
            var items = wagon.Placements.OrderBy(_item => _item.InstanceId).ToArray();
            for (int i = 0; i < items.Length; i++)
            {
                var first = items[i];
                for (int j = i + 1; j < items.Length; j++)
                {
                    var second = items[j];
                    if (!tables.TryGetCombinationBetween(first.Definition.Id, second.Definition.Id, out var rule,
                        out bool firstIsSource) || !Touches(first, second))
                    {
                        continue;
                    }

                    var source = firstIsSource ? first : second;
                    var partner = firstIsSource ? second : first;
                    _previous.TryGetValue(CombinationKey(source.InstanceId, partner.InstanceId), out long elapsed);
                    candidates.Add(new CombinationPair(source, partner, wagon, rule, definitions[rule.resultPieceId],
                        elapsed));
                }
            }
        }

        var pairedIds = new HashSet<int>();
        var pairs = new List<CombinationPair>();
        foreach (var candidate in candidates.OrderByDescending(_pair => _previous.ContainsKey(_pair.key))
            .ThenBy(_pair => _pair.key.First).ThenBy(_pair => _pair.key.Second))
        {
            if (pairedIds.Contains(candidate.key.First) || pairedIds.Contains(candidate.key.Second))
            {
                continue;
            }
            pairedIds.Add(candidate.key.First);
            pairedIds.Add(candidate.key.Second);
            pairs.Add(candidate);
        }
        return pairs;
    }

    static long HoursUntilCombination(List<CombinationPair> _pairs)
    {
        long next = long.MaxValue;
        foreach (var pair in _pairs)
        {
            long remaining = pair.requiredHours - pair.elapsedHours;
            if (remaining < next)
            {
                next = remaining;
            }
        }

        return Math.Max(1, next);
    }

    // 조합 완료 시각에 두 입력을 소모한다. 만료·대체로 입력이 바뀌었다면 조합하지 않고 진행을 처음부터 세고,
    // 소모에 성공한 쌍은 진행을 남기지 않는다.
    void AdvanceCombinations(TimeAdvancePlan _plan, List<CombinationPair> _pairs, long _step)
    {
        var progress = new Dictionary<(int First, int Second), long>();
        foreach (var pair in _pairs)
        {
            long elapsed = pair.elapsedHours + _step;
            if (elapsed >= pair.requiredHours)
            {
                if (!pair.wagon.TryCombine(pair.source, pair.partner, pair.result, ref _plan.lastInstanceId))
                {
                    elapsed = 0;
                }
            }

            if (elapsed < pair.requiredHours)
            {
                progress[pair.key] = elapsed;
            }
        }

        _plan.combinationProgress = progress;
    }

    // 배설 진행도가 없는 동물은 이번 시각 이후 처음 맞는 주기 경계(경과 시간이 주기의 배수)에 첫 발생을 맞춘다.
    void EnsureWasteStates(TimeAdvancePlan _plan, PuzzleInventory[] _wagons, PuzzleAnimalSynergyData _animals,
        long _cycleHours, long _atHour)
    {
        long untilBoundary = Time.NextIntervalAt(_atHour, _animals.wasteIntervalHours) - _atHour;
        foreach (var wagon in _wagons)
        {
            foreach (var animal in wagon.Placements)
            {
                if (animal.Definition.Tags.Contains(_animals.animalTag) &&
                    !_plan.wasteProgress.ContainsKey(animal.InstanceId))
                {
                    _plan.wasteProgress.Add(animal.InstanceId, new WasteState(_cycleHours - untilBoundary, false));
                }
            }
        }
    }

    static long HoursUntilWaste(PuzzleInventory[] _wagons, Dictionary<int, WasteState> _progress, string _animalTag,
        long _cycleHours, long _minutesUntilDeadline)
    {
        long next = long.MaxValue;
        foreach (var wagon in _wagons)
        {
            foreach (var animal in wagon.Placements)
            {
                if (!animal.Definition.Tags.Contains(_animalTag) ||
                    !_progress.TryGetValue(animal.InstanceId, out var state))
                {
                    continue;
                }
                long remaining = _cycleHours - state.ElapsedHours;
                if (remaining < next && remaining <= _minutesUntilDeadline)
                {
                    next = remaining;
                }
            }
        }
        return Math.Max(1, next);
    }

    void AdvanceWaste(TimeAdvancePlan _plan, PuzzleInventory[] _wagons, PuzzleAnimalSynergyData _animals,
        PuzzleItemDefinition _waste, long _cycleHours, long _holdHours, long _step)
    {
        var progress = new Dictionary<int, WasteState>();
        foreach (var wagon in _wagons)
        {
            var animals = wagon.Placements
                .Where(_item => _item.Definition.Tags.Contains(_animals.animalTag))
                .ToArray();
            foreach (var animal in animals)
            {
                _plan.wasteProgress.TryGetValue(animal.InstanceId, out var state);
                if (state.SpaceBlocked)
                {
                    // 공간이 없는 동물만 대기한다. 자리를 찾으면 완료 전 대기 시간을 다시 흘려보낸 뒤 배설한다.
                    progress[animal.InstanceId] = wagon.CanAutoPlaceAll(_waste, _animals.wasteCountPerAnimal)
                        ? new WasteState(_cycleHours - _holdHours, false)
                        : state;
                    continue;
                }

                long elapsed = state.ElapsedHours + _step;
                bool blocked = false;
                if (elapsed >= _cycleHours)
                {
                    if (wagon.TryAutoPlaceAll(_waste, _animals.wasteCountPerAnimal, ref _plan.lastInstanceId,
                        _markUnread: true))
                    {
                        elapsed %= _cycleHours;
                    }
                    else
                    {
                        elapsed = _cycleHours - _holdHours;
                        blocked = true;
                    }
                }
                progress[animal.InstanceId] = new WasteState(elapsed, blocked);
            }
        }
        _plan.wasteProgress = progress;
    }

    // 곡물 섭취는 소유 시각에서 3시간 주기로 돌아간다. 진행도가 없는 개체는 현재 보유 시간으로 주기를 맞춘다.
    void EnsureFeedingStates(TimeAdvancePlan _plan, PuzzleInventory[] _wagons, PuzzleAnimalSynergyData _animals,
        long _cycleHours)
    {
        foreach (var wagon in _wagons)
        {
            foreach (var animal in wagon.Placements)
            {
                if (animal.Definition.Tags.Contains(_animals.animalTag) &&
                    !_plan.feedingProgress.ContainsKey(animal.InstanceId))
                {
                    _plan.feedingProgress.Add(animal.InstanceId, Math.Max(0, animal.OwnedHours) % _cycleHours);
                }
            }
        }
    }

    static long HoursUntilFeeding(PuzzleInventory[] _wagons, Dictionary<int, long> _progress, string _animalTag,
        long _cycleHours, long _minutesUntilDeadline)
    {
        long next = long.MaxValue;
        foreach (var wagon in _wagons)
        {
            foreach (var animal in wagon.Placements)
            {
                if (!animal.Definition.Tags.Contains(_animalTag) ||
                    !_progress.TryGetValue(animal.InstanceId, out long elapsed))
                {
                    continue;
                }

                long remaining = _cycleHours - elapsed;
                if (remaining < next && remaining <= _minutesUntilDeadline)
                {
                    next = remaining;
                }
            }
        }
        return Math.Max(1, next);
    }

    // 경계에 선 동물은 객차 순서, 좌측 하단 좌표, 인스턴스 ID 순으로 같은 객차의 첫 곡물을 하나 소비한다.
    void AdvanceFeeding(TimeAdvancePlan _plan, PuzzleInventory[] _wagons, PuzzleAnimalSynergyData _animals,
        long _step, long _cycleHours, long _breedingHours, long _holdHours, List<PuzzleGrowth> _growth)
    {
        long breedingReductionHours = (long)_animals.breedingFeedReductionHours;
        long growthReductionHours = (long)_animals.growthFeedReductionHours;
        var candidates = new List<(int wagonIndex, int instanceId, Vector2Int bottomLeft)>();
        var progress = new Dictionary<int, long>();
        for (int i = 0; i < _wagons.Length; i++)
        {
            foreach (var animal in _wagons[i].Placements)
            {
                if (!animal.Definition.Tags.Contains(_animals.animalTag))
                {
                    continue;
                }

                _plan.feedingProgress.TryGetValue(animal.InstanceId, out long elapsed);
                bool fires = elapsed + _step >= _cycleHours;
                progress[animal.InstanceId] = fires ? 0 : elapsed + _step;
                if (fires)
                {
                    candidates.Add((i, animal.InstanceId, BottomLeft(animal)));
                }
            }
        }

        foreach (var candidate in candidates
            .OrderBy(_candidate => _candidate.wagonIndex)
            .ThenBy(_candidate => _candidate.bottomLeft.y)
            .ThenBy(_candidate => _candidate.bottomLeft.x)
            .ThenBy(_candidate => _candidate.instanceId))
        {
            // 앞선 섭취로 성장·출산한 뒤의 배치와 번식 화차를 다시 읽는다.
            var wagon = _wagons[candidate.wagonIndex];
            var animal = wagon.Placements.FirstOrDefault(_item => _item.InstanceId == candidate.instanceId);
            var currentWagons = SelectBreedingWagons(_wagons, _plan.breedingProgress);
            if (animal == null || !CanConsumeGrain(animal, currentWagons) ||
                !TryConsumeGrain(wagon, _animals.grainTag))
            {
                continue;
            }

            if (animal.Definition.IsBaby)
            {
                animal.GrowthElapsedHours = checked(animal.GrowthElapsedHours + growthReductionHours);
                _growth.Clear();
                wagon.PlanGrowth(_growth);
                foreach (var change in _growth)
                {
                    wagon.ApplyGrowth(change);
                }
                continue;
            }

            foreach (var breeding in currentWagons)
            {
                if (breeding.key == animal.Owner.WagonNumber &&
                    string.Equals(breeding.parentPieceId, animal.Definition.Id, StringComparison.Ordinal))
                {
                    _plan.breedingProgress[breeding.key] = CompleteBreedingWagon(_plan, breeding,
                        checked(breeding.state.ElapsedHours + breedingReductionHours), _breedingHours, _holdHours);
                    break;
                }
            }
        }

        _plan.feedingProgress = progress;
    }

    static bool CanConsumeGrain(PuzzlePlacement _placement, IReadOnlyList<BreedingWagon> _wagons)
    {
        if (_placement.OwnedHours < 0)
        {
            return false;
        }

        if (_placement.Definition.IsBaby)
        {
            return _placement.Definition.GrowthHours > 0 && !_placement.GrowthSpaceBlocked;
        }

        // 번식 화차에 성체가 2마리 없어 번식 중이 아니거나 공간 부족 대기 중이면 먹지 않는다.
        foreach (var breeding in _wagons)
        {
            if (!breeding.state.SpaceBlocked && breeding.key == _placement.Owner.WagonNumber &&
                string.Equals(breeding.parentPieceId, _placement.Definition.Id, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    static bool TryConsumeGrain(PuzzleInventory _wagon, string _grainTag)
    {
        foreach (var grain in _wagon.Placements
            .Where(_item => _item.Definition.Tags.Contains(_grainTag))
            .OrderBy(_item => BottomLeft(_item).y)
            .ThenBy(_item => BottomLeft(_item).x)
            .ThenBy(_item => _item.InstanceId))
        {
            if (_wagon.Remove(grain))
            {
                return true;
            }
        }
        return false;
    }

    static Vector2Int BottomLeft(PuzzlePlacement _placement)
    {
        Vector2Int result = _placement.Pose.Cells[0].Position;
        foreach (var cell in _placement.Pose.Cells)
        {
            if (cell.Position.y < result.y || (cell.Position.y == result.y && cell.Position.x < result.x))
            {
                result = cell.Position;
            }
        }
        return result;
    }

    void CommitTimeAdvance(long _hours, TimeAdvancePlan _plan)
    {
        long previous = Time.ElapsedHours;
        for (int i = 0; i < trainWagons.Count; i++)
        {
            trainWagons[i].CommitTimeAdvance(_plan.wagons[i]);
        }
        breedingProgress = _plan.breedingProgress;
        wasteProgress = _plan.wasteProgress;
        combinationProgress = _plan.combinationProgress;
        feedingProgress = _plan.feedingProgress;
        // 이동 중 완성된 가공 산출물은 그 턴을 시작한 역에서 얻은 화물로 본다(계획 D34).
        // 도착 역에서 팔면 다른 마을 화물이 되어 숙련 경험치가 정상적으로 지급된다.
        foreach (var instanceId in _plan.processOutputInstanceIds)
        {
            RecordLocalOrigin(instanceId, _plan.departureCityId);
        }
        PruneAnimalStates();
        lastInstanceId = _plan.lastInstanceId;
        // 재입고는 시간 경계가 아니라 역 입장(TravelLeg)에서만 일어난다. 대기로는 재입고하지 않는다.
        Time.Advance(_hours);
        // 턴 경계 훅: 5턴 경계에 도달하면 빚 청구 회차를 연다(로그라이크 피벗 7단계·계획 4장).
        DebtOnTimeAdvanced();
        if (_plan.fitSettlements != null && _plan.fitSettlements.Count > 0)
        {
            GameEvents.RaiseWagonFitSettled(this, _plan.fitSettlements.Values.ToArray(), Time.ElapsedHours);
        }
        if (Time.IsOverdue)
        {
            RunStatus = PuzzleRunStatus.Lost;
            HandleRunStatusChanged();
        }
        CheckQuestFailures();
        if (_hours > 0)
        {
            CheckButcheryReady();
            CheckRefiningReady();
            CheckModificationReady();
            GameEvents.RaiseTimeAdvanced(previous, Time.ElapsedHours, this, _plan.cargoValueBeforeSettlement,
                _plan.cargoValueBeforeFreshnessLoss);
        }
    }

    // 기차에 남지 않은 개체의 대기 상태는 다음 진행에 읽히지 않으므로 정리만 한다.
    void PruneAnimalStates()
    {
        var alive = new HashSet<int>(trainWagons.SelectMany(_wagon => _wagon.Placements)
            .Select(_placement => _placement.InstanceId));
        foreach (var id in wasteProgress.Keys.Where(_id => !alive.Contains(_id)).ToArray())
        {
            wasteProgress.Remove(id);
        }
        var aliveWagons = new HashSet<int>(trainWagons.Select(_wagon => _wagon.WagonNumber));
        foreach (var key in breedingProgress.Keys.Where(_key => !aliveWagons.Contains(_key)).ToArray())
        {
            breedingProgress.Remove(key);
        }
        foreach (var id in feedingProgress.Keys.Where(_id => !alive.Contains(_id)).ToArray())
        {
            feedingProgress.Remove(id);
        }
    }

    #region 이동

    // 이동은 확정하는 즉시 처리한다. 운임을 내고 이동 턴만큼 시간을 흘린 뒤 도착한다. 이동 1회가 1턴이다.
    // 흐르는 동안 정산·유통기한·동물 사건은 휴식과 같은 시간 진행 경로로 처리한다.
    internal PuzzleTravelResult TravelLeg(string _cityId, bool _passThrough)
    {
        var evaluation = EvaluateTravel(_cityId);
        if (!evaluation.IsSuccess)
        {
            RecordAction(PuzzleActionKind.Travel, evaluation.Failure.ToString(), _targetCityId: _cityId);
            return evaluation;
        }
        long hours = evaluation.TravelHours;
        if (PrepareTimeAdvance(hours, out var plan, _recordFit: true) != PuzzleTravelFailure.None)
        {
            var overflow = new PuzzleTravelResult(PuzzleTravelFailure.TimeOverflow);
            RecordAction(PuzzleActionKind.Travel, overflow.Failure.ToString(), _targetCityId: _cityId);
            return overflow;
        }

        bool routeLeg = RoutePlan != null && string.Equals(_cityId, RoutePlan.NextCityId, StringComparison.Ordinal);
        long previousFunds = Funds;
        Funds -= evaluation.Cost;
        currentCityId = evaluation.ToCityId;
        ExploreCity(evaluation.FromCityId, currentCityId);
        EnteredFacility = StationFacility.None;
        marketEntered = false;
        // 떠난 도시의 작업장은 조작 대상이 아니다. 도착 후 패널을 다시 열 때 열어 준다.
        IsButcheryOpen = false;
        IsModificationOpen = false;
        IsRefiningOpen = false;
        bool previewChanged = PreviewCityId != null;
        PreviewCityId = null;
        CityMoveCount++;
        IsPassingThrough = _passThrough;
        CommitTimeAdvance(hours, plan);
        // 역 입장 시 재입고: 도착한 역의 시장을 새로 추첨한다. 되돌아와도 새 재고이고,
        // 팔아서 시장에 놓은 화물은 이 방문 동안만 남는다. 이동으로 흐른 시간이 plan으로
        // 확정된 뒤(새로 발급하는 인스턴스 ID가 유지되는 시점)에 다시 만든다.
        markets[evaluation.ToCityId] = CreateMarket(evaluation.ToCityId, ref lastInstanceId);
        if (previewChanged)
        {
            GameEvents.RaiseTravelPreviewChanged(this);
        }
        RecordAction(PuzzleActionKind.Travel, _targetCityId: evaluation.ToCityId, _requestedHours: hours);
        GameEvents.RaiseFundsChanged(this, previousFunds);
        if (!_passThrough)
        {
            visitedCities.Add(CurrentCityId);
            // 도착 자동 소문(계획 6장·10장): 이동을 끝내고 역에 들어올 때마다 소문 하나를 얻는다.
            // 통과역은 방문이 아니라 소문을 치지 않고, 대기는 도착이 아니므로 어디에서도 치지 않는다.
            DrawArrivalRumor();
            GameEvents.RaiseCityArrived(CurrentCityId, CityMoveCount);
        }

        if (RoutePlan != null)
        {
            if (string.Equals(evaluation.ToCityId, RoutePlan.NextCityId, StringComparison.Ordinal))
            {
                RoutePlan.Advance();
                if (!_passThrough &&
                    string.Equals(evaluation.ToCityId, RoutePlan.DestinationCityId, StringComparison.Ordinal))
                {
                    EndRoutePlan(PuzzleRouteEndReason.Completed);
                }
                else
                {
                    GameEvents.RaiseRoutePlanChanged(new GameEvents.RoutePlanInfo(this));
                }
            }
            else if (!routeLeg)
            {
                EndRoutePlan(PuzzleRouteEndReason.Deviated);
            }
        }

        var arrival = new PuzzleTravelResult(PuzzleTravelFailure.None, evaluation.Cost, evaluation.FromCityId,
            evaluation.ToCityId, Funds, evaluation.BaseCost, evaluation.Cells, evaluation.Distance, evaluation.DistanceCost,
            evaluation.TravelHours, evaluation.ArrivalHourOfDay, evaluation.ArrivalIsNight);
        SettleIfTimeUp();
        return arrival;
    }

    internal PuzzleTravelResult Travel(string _cityId)
    {
        return TravelLeg(_cityId, _passThrough: false);
    }

    #endregion

    internal PuzzleDropResult EvaluateDrop(PuzzlePlacement _original, PuzzleInventory _destination,
        Vector2Int _grabbedCell, Vector2Int _targetCell, int _clockwiseTurns)
    {
        if (RunStatus != PuzzleRunStatus.InProgress)
        {
            return new PuzzleDropResult(new PuzzlePlacementResult(PuzzlePlacementFailure.InvalidDestination));
        }

        var source = _original?.Owner;
        var market = Market;
        bool sourceIsTrain = IsTrainWagon(source);
        bool destIsTrain = IsTrainWagon(_destination);
        // 도축대가 관계한 이동은 거래가 아니다. 상태가 허용하는 방향만 받아 배치 결과만 돌려준다.
        if (IsButchery(source) || IsButchery(_destination))
        {
            if (sourceIsTrain && _original.Definition.IsBaby)
            {
                return new PuzzleDropResult(new PuzzlePlacementResult(PuzzlePlacementFailure.BabyCannotButcher));
            }
            var butcheryPlacement = source != null && CanMoveToButchery(source, _destination)
                ? source.EvaluateMove(_original, _destination, _grabbedCell, _targetCell, _clockwiseTurns)
                : new PuzzlePlacementResult(PuzzlePlacementFailure.InvalidDestination);
            return new PuzzleDropResult(butcheryPlacement);
        }
        if (IsModification(source) || IsModification(_destination))
        {
            var modificationPlacement = source != null && CanMoveToModification(source, _destination)
                ? source.EvaluateMove(_original, _destination, _grabbedCell, _targetCell, _clockwiseTurns)
                : new PuzzlePlacementResult(PuzzlePlacementFailure.InvalidDestination);
            return new PuzzleDropResult(modificationPlacement);
        }
        // 정제대도 거래가 아니다. 기차↔정제대·보드 내부 이동만 받고 상태가 허용하는 방향만 통과한다.
        if (IsRefining(source) || IsRefining(_destination))
        {
            var refiningPlacement = source != null && CanMoveToRefining(source, _destination)
                ? source.EvaluateMove(_original, _destination, _grabbedCell, _targetCell, _clockwiseTurns)
                : new PuzzlePlacementResult(PuzzlePlacementFailure.InvalidDestination);
            return new PuzzleDropResult(refiningPlacement);
        }
        if ((source == market || _destination == market) && !CanTradeInMarket)
        {
            return new PuzzleDropResult(new PuzzlePlacementResult(PuzzlePlacementFailure.MarketClosed),
                _tradeFailure: PuzzleTradeFailure.MarketClosed);
        }
        if ((!sourceIsTrain && source != market) || (!destIsTrain && _destination != market))
        {
            return new PuzzleDropResult(new PuzzlePlacementResult(PuzzlePlacementFailure.InvalidDestination));
        }

        var placement = source.EvaluateMove(_original, _destination, _grabbedCell, _targetCell, _clockwiseTurns);
        if (source == _destination || (sourceIsTrain && destIsTrain))
        {
            return new PuzzleDropResult(placement);
        }

        bool buying = source == market;
        var direction = buying ? PuzzleTradeDirection.Buy : PuzzleTradeDirection.Sell;
        if (placement.Failure == PuzzlePlacementFailure.StaleSource)
        {
            return new PuzzleDropResult(placement, direction);
        }

        var city = tables.CityPrice(CurrentCityId);
        bool enabled = buying ? city.buyEnabled : city.sellEnabled;
        var rate = RateFor(city, _original.Definition);
        int percent = rate.PercentFor(direction);
        string tag = rate.Tag;
        long price;
        if (!TryQuoteTrade(_original, direction, out price))
        {
            return new PuzzleDropResult(placement, direction, _tradeFailure: PuzzleTradeFailure.PriceOverflow,
                _percent: percent, _tag: tag);
        }

        var failure = PuzzleTradeFailure.None;
        if (!enabled)
        {
            failure = PuzzleTradeFailure.Disabled;
        }
        else if (buying)
        {
            if (price > Funds)
            {
                failure = PuzzleTradeFailure.InsufficientFunds;
            }
        }
        else if (price < 0)
        {
            // 음수 판매는 처분 비용이다. 지불할 자금이 부족하면 판매할 수 없다.
            if (Funds < -price)
            {
                failure = PuzzleTradeFailure.InsufficientFunds;
            }
        }
        else if (Funds > long.MaxValue - price)
        {
            failure = PuzzleTradeFailure.BalanceOverflow;
        }
        return new PuzzleDropResult(placement, direction, price, failure, percent, tag,
            !buying && IsPurchaseCancel(_original, out _));
    }

    // 현재 도시에서 이 아이템에 적용되는 태그 규칙과 구매·판매 비율.
    internal PuzzleTradeRate RateFor(PuzzleItemDefinition _item)
    {
        return RateFor(tables.CityPrice(CurrentCityId), _item);
    }

    // 경제 분석용. 현재 도시가 아닌 도시의 규칙을 같은 경로로 조회한다.
    internal PuzzleTradeRate RateAt(string _cityId, PuzzleItemDefinition _item)
    {
        return RateFor(tables.CityPrice(_cityId), _item);
    }

    // 아이템 태그와 맞는 규칙을 모두 합산한다. 맞는 규칙이 없으면 도시 기본 배율이다.
    PuzzleTradeRate RateFor(PuzzleCityData _city, PuzzleItemDefinition _item)
    {
        return ApplyRegionPenalty(_city, CityTradeRate(_city, _item));
    }

    // 지역 불이익을 빼고 도시·태그 규칙만 합산한 비율. 표 기준을 비교하는 소문이 같은 경로를 쓴다.
    internal PuzzleTradeRate CityTradeRate(PuzzleCityData _city, PuzzleItemDefinition _item)
    {
        var rules = new List<PuzzleCityTagPriceData>();
        foreach (string tag in _item.Tags)
        {
            if (tables.TryGetCityTagPrice(_city.id, tag, out var rule))
            {
                rules.Add(rule);
            }
        }

        return ApplyTagPriceOffsets(_city.id, rules, PuzzleTradeRate.Combine(_city, rules));
    }

    // 역별 가격 보정(6장). 런 시작에 뎁스 폭만큼 추첨해 고정한 태그별 %p를 구매·판매에 같이 더한다(합연산 유지).
    PuzzleTradeRate ApplyTagPriceOffsets(string _cityId, List<PuzzleCityTagPriceData> _rules, PuzzleTradeRate _rate)
    {
        if (_rules.Count == 0 || !RunTagPriceOffsets.TryGetValue(_cityId, out var offsets))
        {
            return _rate;
        }

        int buy = _rate.BuyPercent;
        int sell = _rate.SellPercent;
        foreach (var rule in _rules)
        {
            if (offsets.TryGetValue(rule.tag, out int offset))
            {
                buy += offset;
                sell += offset;
            }
        }
        return new PuzzleTradeRate(_rate.Tag, buy, sell);
    }

    // 역의 뎁스(시작 역에서의 최단 간선 수). 5단계 지도 UI가 뎁스 표시에 쓴다.
    internal int CityDepthOf(string _cityId)
    {
        return RunDepths.TryGetValue(_cityId, out int depth) ? depth : 0;
    }

    // 역·태그의 런 고정 가격 보정(%p). 없으면 0이다.
    internal int TagPriceOffsetOf(string _cityId, string _tag)
    {
        return RunTagPriceOffsets.TryGetValue(_cityId, out var offsets) &&
            offsets.TryGetValue(_tag, out int offset) ? offset : 0;
    }

    // 역의 역 타입 id(런 동안 고정). 5단계 지도 UI의 표식과 소문(6단계)이 읽는다.
    internal string StationTypeIdOf(string _cityId)
    {
        return RunStationTypeOf.TryGetValue(_cityId, out string typeId) ? typeId : null;
    }

    internal TrainventoryRunStationTypeData StationTypeRowOf(string _cityId)
    {
        string typeId = StationTypeIdOf(_cityId);
        return tables != null && typeId != null && tables.TryGetRunStationType(typeId, out var type) ? type : null;
    }

    // 툴팁과 실제 거래가 공유한다. 배치·자금 검사 없이 현재 도시의 정확한 금액만 산출한다.
    // 구매·판매 모두 신선도를 반영한 실제 가치가 기준이다. 새 재고는 실제 가치가 기본 가치와 같고,
    // 판매되어 시장에 남은 화물은 누적된 실제 가치 그대로 다시 거래된다.
    internal bool TryQuoteTrade(PuzzlePlacement _item, PuzzleTradeDirection _direction, out long _price)
    {
        _price = 0;
        if (_item == null || _direction == PuzzleTradeDirection.None)
        {
            return false;
        }
        return TryQuoteTradeAt(CurrentCityId, _item.Definition, _item.FreshnessAdjustedValue, _direction, out _price) &&
            TryApplyProficiency(_item, _direction, ref _price);
    }

    // 지정 도시에서 주어진 가치의 거래 금액. 경제 분석이 다른 도시를 같은 공식으로 견적한다.
    internal bool TryQuoteTradeAt(string _cityId, PuzzleItemDefinition _definition, decimal _value,
        PuzzleTradeDirection _direction, out long _price)
    {
        _price = 0;
        if (_definition == null || _direction == PuzzleTradeDirection.None)
        {
            return false;
        }
        var city = tables.CityPrice(_cityId);
        var rate = RateFor(city, _definition);
        decimal effectiveValue = _value;
        string wasteTag = tables.PuzzleSynergy?.animals?.wasteTag;
        // 농업 지역에서는 음수 가치의 거름(Waste)을 팔 때만 양수 가격으로 매입한다.
        if (_direction == PuzzleTradeDirection.Sell &&
            effectiveValue < 0 &&
            string.Equals(city.regionId, FARM_REGION_ID, StringComparison.Ordinal) &&
            !string.IsNullOrEmpty(wasteTag) &&
            PuzzlePieceEffects.HasAnyTag(_definition.Tags, wasteTag))
        {
            effectiveValue = -effectiveValue;
        }
        return TryGetTradePrice(effectiveValue, rate.PercentFor(_direction), tables.Region(city.regionId).pricePercent, out _price);
    }

    static bool TryGetTradePrice(decimal _value, int _percent, int _regionPercent, out long _price)
    {
        _price = 0;
        // 음수 가치(처분)와 0 이하 배율(판매 시 돈을 냄)도 허용한다. 지역 물가만 양수여야 한다.
        if (_regionPercent <= 0)
        {
            return false;
        }

        decimal rate = (decimal)_percent / PERCENT_SCALE * _regionPercent / PERCENT_SCALE;
        if (rate != 0 && Math.Abs(_value) > ((decimal)long.MaxValue + 1) / Math.Abs(rate))
        {
            return false;
        }

        decimal rounded = Math.Round(_value * rate, MidpointRounding.AwayFromZero);
        if (rounded > long.MaxValue || rounded < long.MinValue)
        {
            return false;
        }

        _price = (long)rounded;
        return true;
    }

    // 현재 회전을 우선하고, 맞지 않으면 시계 방향으로 나머지 회전을 검사한다.
    // 후보 탐색은 상태를 바꾸지 않으며 확정은 드래그와 같은 거래 경로를 사용한다.
    internal PuzzleDropResult QuickTransfer(PuzzlePlacement _original)
    {
        if (_original == null)
        {
            return QuickTransferTo(null, null, 0);
        }

        var destination = IsTrainWagon(_original.Owner) ? Market : Train;
        return QuickTransferTo(_original, destination, _original.Pose.ClockwiseTurns);
    }

    internal PuzzleDropResult QuickTransferToWagon(PuzzlePlacement _original, int _wagonIndex, int _preferredClockwiseTurns)
    {
        if (_wagonIndex < 0 || _wagonIndex >= trainWagons.Count)
        {
            return QuickTransferTo(_original, null, _preferredClockwiseTurns);
        }

        return QuickTransferTo(_original, trainWagons[_wagonIndex], _preferredClockwiseTurns);
    }

    internal PuzzleDropResult QuickTransferTo(PuzzlePlacement _original, PuzzleInventory _destination, int _preferredClockwiseTurns)
    {
        var result = FindQuickTransfer(_original, _destination, _preferredClockwiseTurns);
        RecordDropAction(PuzzleActionKind.QuickTransfer, result, _original, _destination,
            Vector2Int.zero, Vector2Int.zero, _preferredClockwiseTurns);
        return result;
    }

    internal bool CanQuickTransferToWagon(PuzzlePlacement _original, int _wagonIndex, int _preferredClockwiseTurns)
    {
        return _wagonIndex >= 0 && _wagonIndex < trainWagons.Count &&
            FindQuickTransfer(_original, trainWagons[_wagonIndex], _preferredClockwiseTurns, false).CanDrop;
    }

    PuzzleDropResult FindQuickTransfer(PuzzlePlacement _original, PuzzleInventory _destination, int _preferredClockwiseTurns,
        bool _apply = true)
    {
        if (_original == null)
        {
            return new PuzzleDropResult(new PuzzlePlacementResult(PuzzlePlacementFailure.StaleSource));
        }
        if (_destination == null)
        {
            return new PuzzleDropResult(new PuzzlePlacementResult(PuzzlePlacementFailure.InvalidDestination));
        }

        int startRotation = ((_preferredClockwiseTurns % PuzzleRotation.TURN_COUNT) + PuzzleRotation.TURN_COUNT) % PuzzleRotation.TURN_COUNT;
        var grabbedCell = _original.Definition.Cells[0];
        var evaluation = EvaluateDrop(_original, _destination, grabbedCell, Vector2Int.zero, startRotation);
        if (evaluation.TradeFailure != PuzzleTradeFailure.None ||
            evaluation.Placement.Failure == PuzzlePlacementFailure.StaleSource ||
            evaluation.Placement.Failure == PuzzlePlacementFailure.InvalidDestination ||
            evaluation.Placement.Failure == PuzzlePlacementFailure.BabyCannotButcher)
        {
            return evaluation;
        }

        for (int hour = 0; hour < PuzzleRotation.TURN_COUNT; hour++)
        {
            int rotation = (startRotation + hour) % PuzzleRotation.TURN_COUNT;
            var offset = new PuzzleRotation(_original.Definition.Cells, rotation).GetBoardOffset(grabbedCell);
            for (int y = _destination.Height - 1; y >= 0; y--)
            {
                for (int x = 0; x < _destination.Width; x++)
                {
                    var targetCell = new Vector2Int(x, y) + offset;
                    var candidate = EvaluateDrop(_original, _destination, grabbedCell, targetCell, rotation);
                    if (candidate.CanDrop)
                    {
                        return _apply ? ApplyDrop(_original, _destination, grabbedCell, targetCell, rotation) : candidate;
                    }
                }
            }
        }

        return new PuzzleDropResult(new PuzzlePlacementResult(PuzzlePlacementFailure.NoSpace), evaluation.Direction,
            evaluation.Price, _percent: evaluation.AppliedPercent, _tag: evaluation.AppliedTag);
    }

    internal PuzzleDropResult Drop(PuzzlePlacement _original, PuzzleInventory _destination,
        Vector2Int _grabbedCell, Vector2Int _targetCell, int _clockwiseTurns)
    {
        var result = ApplyDrop(_original, _destination, _grabbedCell, _targetCell, _clockwiseTurns);
        RecordDropAction(PuzzleActionKind.Place, result, _original, _destination, _grabbedCell,
            _targetCell, _clockwiseTurns);
        return result;
    }

    void RecordDropAction(PuzzleActionKind _action, PuzzleDropResult _result, PuzzlePlacement _original,
        PuzzleInventory _destination, Vector2Int _grabbedCell, Vector2Int _targetCell, int _clockwiseTurns)
    {
        string failure = _result.CanDrop ? null
            : _result.TradeFailure != PuzzleTradeFailure.None ? "trade." + _result.TradeFailure
            : "placement." + _result.Placement.Failure;
        GameEvents.RaisePuzzleActionCommitted(new GameEvents.PuzzleActionInfo(this, _action, failure,
            _instanceId: _original?.InstanceId ?? 0, _destination: BoardId(_destination),
            _targetCell: _targetCell, _grabbedCell: _grabbedCell, _clockwiseTurns: _clockwiseTurns));
    }

    PuzzleDropResult ApplyDrop(PuzzlePlacement _original, PuzzleInventory _destination,
        Vector2Int _grabbedCell, Vector2Int _targetCell, int _clockwiseTurns)
    {
        var result = EvaluateDrop(_original, _destination, _grabbedCell, _targetCell, _clockwiseTurns);
        if (!result.CanDrop)
        {
            return result;
        }

        var move = _original.Owner.Move(_original, _destination, _grabbedCell, _targetCell, _clockwiseTurns);
        if (!move.CanPlace)
        {
            return new PuzzleDropResult(move, result.Direction, result.Price, _percent: result.AppliedPercent,
                _tag: result.AppliedTag);
        }

        // 작업대 산출물을 기차로 옮기면 이 마을에서 얻은 화물로 기록한다(판매 숙련 경험치 판정).
        var modification = ModificationStateOf(_original.Owner);
        if ((IsButchery(_original.Owner) || modification != null || IsRefining(_original.Owner)) &&
            IsTrainWagon(_destination))
        {
            RecordLocalOrigin(_original.InstanceId);
            if (modification != null && modification.Phase == PuzzleModificationPhase.Ready &&
                modification.Board.Placements.Count == 0)
            {
                modification.Phase = PuzzleModificationPhase.Idle;
            }
        }

        // 객차에서 사라진 동물의 대기 상태는 다음 진행까지 기다리지 않고 정리한다.
        if (IsTrainWagon(_original.Owner) || IsTrainWagon(_destination))
        {
            PruneAnimalStates();
        }

        if (result.Direction != PuzzleTradeDirection.None)
        {
            // Move는 새 배치 객체를 만들므로 이동 완료된 인스턴스의 구매 시계를 갱신한다.
            _destination.TryGetCell(move.Candidate.Cells[0].Position, out var movedItem, out _);
            movedItem.SetOwned(result.Direction == PuzzleTradeDirection.Buy);
            // 가치가 음수인 화물(처분)은 판매 즉시 사라져 다시 살 수 없다.
            // 등장 풀에서 제외된 품목은 판매해도 시장이 다시 만들어지기(재방문) 전까지 보드에 남아 다시 살 수 있다.
            if (result.Direction == PuzzleTradeDirection.Sell && movedItem.FreshnessAdjustedValue < 0)
            {
                _destination.Remove(movedItem);
            }
            long previousFunds = Funds;
            Funds += result.Direction == PuzzleTradeDirection.Buy ? -result.Price : result.Price;
            GameEvents.RaiseTradeCompleted(new GameEvents.TradeInfo(CurrentCityId, _original.Definition.Id,
                _original.InstanceId, result.Direction, result.Price, Funds, move.Candidate.Origin,
                move.Candidate.ClockwiseTurns));
            GameEvents.RaiseFundsChanged(this, previousFunds);
            if (result.Direction == PuzzleTradeDirection.Buy)
            {
                RecordPurchase(_original, result.Price);
            }
            if (result.Direction == PuzzleTradeDirection.Sell)
            {
                GrantSaleProficiency(_original, result.Price);
                // 판매한 의뢰 화물은 이 역 시장 보드에 남는 동안 되살 수 있고, 처분(음수 가치)으로 사라졌으면 실패한다.
                CheckQuestFailures();
            }
        }
        return result;
    }

    #region 마을별 행동 · 도축

    // 도축 패널이 열려 보드 조작을 받는 여부. 반입·반출 허용 범위는 CanMoveToButchery가 결정한다.
    internal bool IsButcheryOpen { get; private set; }

    // 현재 도시(또는 지정한 도시)의 도축 행동 정의. 없는 도시면 null.
    internal TrainventoryWorkshopData ButcheryAction(string _cityId = null)
    {
        return tables != null &&
            tables.TryGetWorkshop(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId,
                TrainventoryWorkshopType.Butchery, out var action)
            ? action
            : null;
    }

    internal bool HasButchery(string _cityId = null)
    {
        return ButcheryAction(_cityId) != null;
    }


    // 도축대를 처음 다룰 때 만든다. 기차·시장과 같은 인스턴스 발급 경로를 쓰기 위해 지연 생성한다.
    PuzzleButcheryState EnsureButchery(string _cityId)
    {
        if (definitions == null || tables == null || string.IsNullOrEmpty(_cityId) ||
            !tables.TryGetWorkshop(_cityId, TrainventoryWorkshopType.Butchery, out var action))
        {
            return null;
        }
        if (butcheries.TryGetValue(_cityId, out var existing))
        {
            return RefreshButcheryReady(existing);
        }

        var board = new PuzzleInventory(action.board, Array.Empty<PuzzleStartingPlacementData>(), definitions,
            marketRules, ref lastInstanceId);
        board.SynergyComboBonusPercent = SynergyComboBonusPercent;
        var state = new PuzzleButcheryState(_cityId, action, board);
        butcheries.Add(_cityId, state);
        return state;
    }

    internal PuzzleInventory ButcheryBoard(string _cityId = null)
    {
        var state = EnsureButchery(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId);
        return state?.Board;
    }

    internal PuzzleButcheryPhase ButcheryPhase(string _cityId = null)
    {
        var state = EnsureButchery(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId);
        return state == null ? PuzzleButcheryPhase.Idle : state.Phase;
    }

    // 작업 중일 때 remaining, 그 외에는 -1.
    internal long ButcheryRemainingHours(string _cityId = null)
    {
        var state = EnsureButchery(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId);
        if (state == null || state.Phase != PuzzleButcheryPhase.Working || Time == null)
        {
            return -1;
        }
        return Math.Max(0, state.ReadyAtHours - Time.ElapsedHours);
    }

    internal bool IsButchery(PuzzleInventory _inventory)
    {
        return ButcheryStateOf(_inventory) != null;
    }

    // 보드가 어느 도시의 도축대인지 되찾는다. 기차·시장은 null.
    PuzzleButcheryState ButcheryStateOf(PuzzleInventory _board)
    {
        if (_board == null)
        {
            return null;
        }
        foreach (var state in butcheries.Values)
        {
            if (ReferenceEquals(state.Board, _board))
            {
                return state;
            }
        }

        return null;
    }

    internal bool OpenButchery()
    {
        var state = EnsureButchery(CurrentCityId);
        if (state == null || RunStatus != PuzzleRunStatus.InProgress ||
            state.Phase == PuzzleButcheryPhase.Working)
        {
            IsButcheryOpen = false;
            return false;
        }

        IsButcheryOpen = true;
        NotifyButchery(state);
        return true;
    }

    internal void CloseButchery()
    {
        IsButcheryOpen = false;
    }

    // 닫을 수 있는지. Ready는 산출물을 도시에 남긴 채 닫고, Idle은 보드를 비운 뒤에만 닫는다.
    internal bool TryLeaveButchery(out string _reason)
    {
        _reason = null;
        var state = EnsureButchery(CurrentCityId);
        if (state == null || state.Phase == PuzzleButcheryPhase.Ready)
        {
            return true;
        }
        if (state.Board.Placements.Count > 0)
        {
            _reason = BasicData.Text("rules.butchery.returnItems");
            return false;
        }

        return true;
    }

    internal bool ButcheryConfirmable(string _cityId = null)
    {
        return TryEvaluateButchery(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId, out _, out _, out _);
    }

    // 확인 버튼의 조건과 사유를 한 곳에서 정한다. View가 독자적으로 판단하지 않는다.
    // _failure는 분석 로그용 코드이고 _reason은 화면 문구다.
    bool TryEvaluateButchery(string _cityId, out IReadOnlyList<string> _outputs, out string _reason,
        out string _failure)
    {
        _outputs = null;
        _reason = null;
        _failure = null;
        if (RunStatus != PuzzleRunStatus.InProgress || Time == null)
        {
            _failure = "blocked";
            _reason = BasicData.Text("rules.butchery.blocked");
            return false;
        }

        var state = EnsureButchery(_cityId);
        if (state == null)
        {
            _failure = "unavailable";
            _reason = BasicData.Text("rules.butchery.unavailable");
            return false;
        }
        if (state.Phase == PuzzleButcheryPhase.Working)
        {
            _failure = "in_progress";
            _reason = BasicData.Text("rules.butchery.inProgress");
            return false;
        }
        if (state.Phase == PuzzleButcheryPhase.Ready)
        {
            _failure = "awaiting_pickup";
            _reason = BasicData.Text("rules.butchery.awaitingPickup");
            return false;
        }
        if (state.Board.Placements.Count == 0)
        {
            _failure = "empty";
            _reason = BasicData.Text("rules.butchery.empty");
            return false;
        }

        var outputs = new List<string>();
        foreach (var placement in state.Board.Placements)
        {
            if (placement.Definition.IsBaby)
            {
                _failure = "baby";
                _reason = Presentation.PuzzleBabyCannotButcher;
                return false;
            }
            if (!TryCollectOutputs(state.Workshop, placement.Definition.Id, outputs))
            {
                _failure = "no_conversion";
                _reason = BasicData.Format("rules.butchery.noConversion", placement.Definition.DisplayName);
                return false;
            }
        }

        if (!TryFitsOutputs(state.Workshop, outputs))
        {
            _failure = "no_space";
            _reason = BasicData.Text("rules.butchery.noSpace");
            return false;
        }

        long fee = WorkshopFeeOf(state.Workshop, state.Board.Placements);
        if (Funds < fee)
        {
            _failure = "insufficient_funds";
            _reason = Presentation.PuzzleButcheryInsufficientFunds(fee);
            return false;
        }

        _outputs = outputs;
        return true;
    }

    // 작업 확정은 수수료만 차감하고 즉시 완료한다(작업 시간이 0이면 대기 없이 곧바로 회수 가능).
    // 작업 시간이 남아 있으면 그 시간만큼 흘린 뒤 결과를 수령할 수 있다.
    internal bool TryConfirmButchery(out string _reason)
    {
        long hours = TryQuoteButchery(out _, out long quoted) ? quoted : 0;
        string failure = null;
        bool confirmed = WorkshopFitsDeadline(hours, out _reason) && ConfirmButchery(out _reason, out failure);
        RecordAction(PuzzleActionKind.WorkbenchConfirm, confirmed ? null : failure ?? "deadline",
            _actionId: ButcheryAction()?.id);
        if (confirmed && hours > 0)
        {
            WaitForWorkbench(ButcheryAction()?.id, hours);
        }
        return confirmed;
    }

    bool ConfirmButchery(out string _reason, out string _failure)
    {
        if (!TryEvaluateButchery(CurrentCityId, out var outputs, out _reason, out _failure))
        {
            return false;
        }
        if (!IsButcheryOpen)
        {
            _failure = "blocked";
            _reason = BasicData.Text("rules.butchery.blocked");
            return false;
        }

        var state = EnsureButchery(CurrentCityId);
        if (state == null)
        {
            _failure = "unavailable";
            _reason = BasicData.Text("rules.butchery.unavailable");
            return false;
        }

        // 확인 직전에 비용·잔액과 완료 시각을 다시 계산한다. 여기까지 실패하면 보드·상태·자금을 하나도 바꾸지 않는다.
        long cost = WorkshopFeeOf(state.Workshop, state.Board.Placements);
        if (Funds < cost)
        {
            _failure = "insufficient_funds";
            _reason = Presentation.PuzzleButcheryInsufficientFunds(cost);
            return false;
        }

        long readyAtHours;
        try
        {
            readyAtHours = checked(Time.ElapsedHours + WorkshopHoursOf(state.Workshop, state.Board.Placements));
        }
        catch (OverflowException)
        {
            _failure = "time_overflow";
            _reason = BasicData.Text("rules.butchery.timeOverflow");
            return false;
        }

        var inputs = state.Board.Placements.ToArray();
        // 화물 제거·산출물 예약·상태 변경·비용 차감을 한 확정 단위로 처리하고, 그 뒤에만 이벤트를 발행한다.
        foreach (var placement in inputs)
        {
            _ = state.Board.Remove(placement);
        }

        long previousFunds = Funds;
        Funds -= cost;
        state.PendingOutputs.Clear();
        state.PendingOutputs.AddRange(outputs);
        state.OutputCount = outputs.Count;
        state.ReadyAtHours = readyAtHours;
        state.Phase = PuzzleButcheryPhase.Working;
        GameEvents.RaiseFundsChanged(this, previousFunds);
        // 즉시 처리(0시간)면 대기 없이 산출물을 곧바로 배치해 회수 대기 상태로 바꾼다. 시간이 남으면 대기 상태로 남는다.
        RefreshButcheryReady(state);
        if (state.Phase == PuzzleButcheryPhase.Working)
        {
            NotifyButchery(state);
        }
        return true;
    }

    // 입력 화물 하나의 산출물을 목록에 더한다. 작업장에 이 화물의 작업이 없으면 false.
    bool TryCollectOutputs(TrainventoryWorkshopData _workshop, string _pieceId, List<string> _outputs)
    {
        if (!tables.TryGetWorkFor(_workshop, _pieceId, out var work) || work.outputCount <= 0 ||
            string.IsNullOrEmpty(work.outputPieceId))
        {
            return false;
        }
        for (int i = 0; i < work.outputCount; i++)
        {
            _outputs.Add(work.outputPieceId);
        }
        return true;
    }

    // 빈 작업 보드에 산출물을 전부 놓을 수 있는지 미리 본다. 확인 직후 실패가 없도록 검증만 하고 상태는 바꾸지 않는다.
    bool TryFitsOutputs(TrainventoryWorkshopData _workshop, List<string> _outputs)
    {
        int probeId = 0;
        var probe = new PuzzleInventory(_workshop.board, Array.Empty<PuzzleStartingPlacementData>(), definitions,
            marketRules, ref probeId);
        probe.SynergyComboBonusPercent = SynergyComboBonusPercent;
        foreach (string pieceId in _outputs)
        {
            if (!definitions.TryGetValue(pieceId, out var definition) ||
                !probe.TryAutoPlace(definition, checked(--probeId), out _))
            {
                return false;
            }
        }

        return true;
    }

    // 시간이 흐른 뒤 완료된 도축을 처리한다. 조회 시점에도 같은 판정을 하므로 지연 판정이다.
    void CheckButcheryReady()
    {
        // 완료 발행 중 구독자가 도축대를 새로 만들 수 있어 스냅샷을 순회한다.
        foreach (var state in butcheries.Values.ToArray())
        {
            RefreshButcheryReady(state);
        }
    }

    PuzzleButcheryState RefreshButcheryReady(PuzzleButcheryState _state)
    {
        if (_state.Phase != PuzzleButcheryPhase.Working || Time == null ||
            Time.ElapsedHours < _state.ReadyAtHours)
        {
            return _state;
        }

        bool changed = false;
        foreach (string pieceId in _state.PendingOutputs.ToArray())
        {
            if (lastInstanceId == int.MaxValue)
            {
                break;
            }
            if (definitions.TryGetValue(pieceId, out var definition) &&
                _state.Board.TryAutoPlace(definition, ref lastInstanceId))
            {
                _state.PendingOutputs.Remove(pieceId);
                changed = true;
            }
        }

        bool becameReady = false;
        if (_state.PendingOutputs.Count == 0)
        {
            _state.Phase = PuzzleButcheryPhase.Ready;
            _state.ReadyAtHours = -1;
            changed = becameReady = true;
        }
        if (changed)
        {
            NotifyButchery(_state);
        }
        if (becameReady)
        {
            GameEvents.RaiseWorkbenchReady(this, _state.Workshop.id, _state.CityId, _state.OutputCount);
        }
        return _state;
    }

    // 도축 보드가 관계하는 이동의 허용 범위. 거래는 없고 상태별 방향만 검사한다.
    internal bool CanMoveToButchery(PuzzleInventory _source, PuzzleInventory _destination)
    {
        if (!IsButcheryOpen)
        {
            return false;
        }
        var state = ButcheryStateOf(_source) ?? ButcheryStateOf(_destination);
        if (state == null || !ReferenceEquals(state.Workshop, ButcheryAction()))
        {
            return false;
        }

        bool sameBoard = ReferenceEquals(state.Board, _source) && ReferenceEquals(state.Board, _destination);
        switch (state.Phase)
        {
            case PuzzleButcheryPhase.Idle:
                // 맡기러 넣는 이동과 기차로 되 빼내는 이동, 보드 안 재배치를 모두 허용한다.
                return sameBoard || (ReferenceEquals(state.Board, _destination)
                    ? IsTrainWagon(_source)
                    : IsTrainWagon(_destination));
            case PuzzleButcheryPhase.Ready:
                // 산출물 회수와 보드 안 재배치만 허용한다. 새 화물은 넣지 못한다.
                return sameBoard || ReferenceEquals(state.Board, _source) && IsTrainWagon(_destination);
            default:
                return false;
        }
    }

    // 드래그 확정 후 호출한다. Ready에서 산출물을 모두 꺼내면 다시 맡길 수 있는 Idle로 돌아간다.
    internal void RefreshButcheryAfterMove(PuzzleInventory _board)
    {
        var state = ButcheryStateOf(_board);
        if (state == null)
        {
            return;
        }

        RefreshButcheryReady(state);
        if (state.Phase == PuzzleButcheryPhase.Ready && state.Board.Placements.Count == 0)
        {
            state.Phase = PuzzleButcheryPhase.Idle;
        }
        NotifyButchery(state);
    }

    // 도축대는 UI가 상태를 조회해 스스로 그린다. 변화가 있을 때 발행지 한 곳에서만 알린다.
    void NotifyButchery(PuzzleButcheryState _state)
    {
        GameEvents.RaiseButcheryChanged(this, _state.CityId, _state.Phase,
            IsButcheryOpen && string.Equals(_state.CityId, CurrentCityId, StringComparison.Ordinal));
    }

    #endregion

    #region 마을별 행동 · 개조

    internal bool IsModificationOpen { get; private set; }

    internal TrainventoryWorkshopData ModificationAction(string _cityId = null)
    {
        return tables != null &&
            tables.TryGetWorkshop(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId,
                TrainventoryWorkshopType.Modification, out var action)
            ? action
            : null;
    }

    internal bool HasModification(string _cityId = null)
    {
        return ModificationAction(_cityId) != null;
    }

    PuzzleModificationState EnsureModification(string _cityId)
    {
        if (definitions == null || tables == null || string.IsNullOrEmpty(_cityId) ||
            !tables.TryGetWorkshop(_cityId, TrainventoryWorkshopType.Modification, out var action))
        {
            return null;
        }
        if (modifications.TryGetValue(_cityId, out var existing))
        {
            return RefreshModificationReady(existing);
        }

        var board = new PuzzleInventory(action.board, Array.Empty<PuzzleStartingPlacementData>(), definitions,
            Array.Empty<PuzzleSynergyRuleData>(), ref lastInstanceId);
        var state = new PuzzleModificationState(_cityId, action, board);
        modifications.Add(_cityId, state);
        return state;
    }

    internal PuzzleInventory ModificationBoard(string _cityId = null)
    {
        return EnsureModification(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId)?.Board;
    }

    internal PuzzleModificationPhase ModificationPhase(string _cityId = null)
    {
        var state = EnsureModification(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId);
        return state?.Phase ?? PuzzleModificationPhase.Idle;
    }

    // 작업 중에는 남은 시간, 그 외에는 -1을 반환한다.
    internal long ModificationRemainingHours(string _cityId = null)
    {
        var state = EnsureModification(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId);
        if (state == null || state.Phase != PuzzleModificationPhase.Working || Time == null)
        {
            return -1;
        }

        return Math.Max(0, state.ReadyAtHours - Time.ElapsedHours);
    }

    // 개조 작업장이 처리하는 작업(모드). 화면은 이 가운데 하나를 골라 맡긴 화물 전체에 적용한다.
    internal IReadOnlyList<TrainventoryWorkData> ModificationModes(string _cityId = null)
    {
        var workshop = ModificationAction(_cityId);
        return tables == null || workshop == null
            ? Array.Empty<TrainventoryWorkData>()
            : tables.WorksOf(workshop);
    }


    internal bool TryGetSelectedModificationMode(out TrainventoryWorkData _mode, string _cityId = null)
    {
        _mode = null;
        var state = EnsureModification(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId);
        return state != null && TryFindSelectedMode(state, out _mode);
    }

    internal bool TryToggleModificationMode(string _modeId, out bool _selected, string _cityId = null)
    {
        _selected = false;
        var state = EnsureModification(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId);
        if (state == null || RunStatus != PuzzleRunStatus.InProgress || !IsModificationOpen ||
            state.Phase != PuzzleModificationPhase.Idle ||
            !string.Equals(state.CityId, CurrentCityId, StringComparison.Ordinal) ||
            string.IsNullOrEmpty(_modeId) || !TryFindActionMode(state.Workshop, _modeId, out _))
        {
            return false;
        }

        bool enabled = !string.Equals(state.SelectedModeId, _modeId, StringComparison.Ordinal);
        state.SelectedModeId = enabled ? _modeId : null;
        _selected = enabled;
        NotifyModification(state);
        return true;
    }

    internal bool IsModification(PuzzleInventory _inventory)
    {
        return ModificationStateOf(_inventory) != null;
    }

    PuzzleModificationState ModificationStateOf(PuzzleInventory _board)
    {
        if (_board == null)
        {
            return null;
        }
        foreach (var state in modifications.Values)
        {
            if (ReferenceEquals(state.Board, _board))
            {
                return state;
            }
        }

        return null;
    }

    internal bool OpenModification()
    {
        var state = EnsureModification(CurrentCityId);
        if (state == null || RunStatus != PuzzleRunStatus.InProgress ||
            state.Phase == PuzzleModificationPhase.Working)
        {
            IsModificationOpen = false;
            return false;
        }

        state.SelectedModeId = null;
        IsModificationOpen = true;
        NotifyModification(state);
        return true;
    }

    internal void CloseModification()
    {
        IsModificationOpen = false;
    }

    internal bool CanLeaveModification(string _cityId = null)
    {
        var state = EnsureModification(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId);
        return state == null || state.Phase != PuzzleModificationPhase.Idle || state.Board.Placements.Count == 0;
    }

    internal bool ModificationConfirmable(string _cityId = null)
    {
        var state = EnsureModification(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId);
        return TryPlanModificationSwaps(state, out _, out _, out _);
    }

    internal bool TryConfirmModification(out int _convertedCount, out PuzzleModificationFailure _failure,
        string _cityId = null)
    {
        var state = EnsureModification(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId);
        // 확정이 모드 선택을 비우므로 기록할 모드를 먼저 잡는다.
        string modeId = state?.SelectedModeId;
        long hours = TryQuoteModification(out _, out long quoted) ? quoted : 0;
        bool confirmed;
        if (!WorkshopFitsDeadline(hours, out _))
        {
            _convertedCount = 0;
            _failure = PuzzleModificationFailure.Deadline;
            confirmed = false;
        }
        else
        {
            confirmed = ConfirmModification(state, out _convertedCount, out _failure);
        }
        RecordAction(PuzzleActionKind.WorkbenchConfirm, confirmed ? null : ModificationFailureCode(_failure),
            _actionId: state?.Workshop.id, _modeId: modeId);
        if (confirmed && hours > 0)
        {
            WaitForWorkbench(state.Workshop.id, hours);
        }
        return confirmed;
    }

    static string ModificationFailureCode(PuzzleModificationFailure _failure)
    {
        switch (_failure)
        {
            case PuzzleModificationFailure.None:
                return null;
            case PuzzleModificationFailure.Blocked:
                return "blocked";
            case PuzzleModificationFailure.Unavailable:
                return "unavailable";
            case PuzzleModificationFailure.NoMode:
                return "no_mode";
            case PuzzleModificationFailure.Empty:
                return "empty";
            case PuzzleModificationFailure.InvalidItem:
                return "invalid_item";
            case PuzzleModificationFailure.NoConversion:
                return "no_conversion";
            case PuzzleModificationFailure.AlreadyModified:
                return "already_modified";
            case PuzzleModificationFailure.InvalidResult:
                return "invalid_result";
            case PuzzleModificationFailure.InsufficientFunds:
                return "insufficient_funds";
            case PuzzleModificationFailure.Deadline:
                return "deadline";
            default:
                return _failure.ToString();
        }
    }

    bool ConfirmModification(PuzzleModificationState _state, out int _convertedCount,
        out PuzzleModificationFailure _failure)
    {
        _convertedCount = 0;
        var state = _state;
        if (!TryPlanModificationSwaps(state, out var swaps, out long cost, out _failure))
        {
            return false;
        }

        long readyAtHours;
        try
        {
            TryFindSelectedMode(state, out var work);
            readyAtHours = checked(Time.ElapsedHours + work.workHours);
        }
        catch (OverflowException)
        {
            _failure = PuzzleModificationFailure.Blocked;
            return false;
        }

        // 입력은 작업대에 잠그고 확정된 정의 교체를 완료 때 적용한다.
        state.PendingSwaps = swaps;
        state.ReadyAtHours = readyAtHours;
        state.Phase = PuzzleModificationPhase.Working;
        state.SelectedModeId = null;
        long previousFunds = Funds;
        Funds -= cost;
        _convertedCount = swaps.Count;
        GameEvents.RaiseFundsChanged(this, previousFunds);
        // 즉시 처리(0시간)면 대기 없이 정의 교체를 곧바로 적용해 회수 대기 상태로 바꾼다. 시간이 남으면 대기 상태로 남는다.
        RefreshModificationReady(state);
        if (state.Phase == PuzzleModificationPhase.Working)
        {
            NotifyModification(state);
        }
        return true;
    }

    void CheckModificationReady()
    {
        foreach (var state in modifications.Values.ToArray())
        {
            RefreshModificationReady(state);
        }
    }

    PuzzleModificationState RefreshModificationReady(PuzzleModificationState _state)
    {
        if (_state.Phase != PuzzleModificationPhase.Working || Time == null ||
            Time.ElapsedHours < _state.ReadyAtHours ||
            !_state.Board.TrySwapDefinitions(_state.PendingSwaps, out _))
        {
            return _state;
        }

        int outputCount = _state.PendingSwaps.Count;
        _state.PendingSwaps = null;
        _state.ReadyAtHours = -1;
        _state.Phase = PuzzleModificationPhase.Ready;
        NotifyModification(_state);
        GameEvents.RaiseWorkbenchReady(this, _state.Workshop.id, _state.CityId, outputCount);
        return _state;
    }

    internal void RefreshModificationAfterMove(PuzzleInventory _board)
    {
        var state = ModificationStateOf(_board);
        if (state != null)
        {
            NotifyModification(state);
        }
    }

    void NotifyModification(PuzzleModificationState _state)
    {
        GameEvents.RaiseModificationChanged(this, _state.CityId, !string.IsNullOrEmpty(_state.SelectedModeId),
            IsModificationOpen && string.Equals(_state.CityId, CurrentCityId, StringComparison.Ordinal));
    }

    internal bool CanMoveToModification(PuzzleInventory _source, PuzzleInventory _destination)
    {
        if (!IsModificationOpen)
        {
            return false;
        }
        var state = ModificationStateOf(_source) ?? ModificationStateOf(_destination);
        if (state == null || !string.Equals(state.CityId, CurrentCityId, StringComparison.Ordinal))
        {
            return false;
        }

        bool fromBoard = ReferenceEquals(state.Board, _source);
        bool toBoard = ReferenceEquals(state.Board, _destination);
        switch (state.Phase)
        {
            case PuzzleModificationPhase.Idle:
                return fromBoard && toBoard || (toBoard ? IsTrainWagon(_source) : IsTrainWagon(_destination));
            case PuzzleModificationPhase.Ready:
                return fromBoard && (toBoard || IsTrainWagon(_destination));
            default:
                return false;
        }
    }

    bool TryPlanModificationSwaps(PuzzleModificationState _state, out List<PuzzleDefinitionSwap> _swaps, out long _cost,
        out PuzzleModificationFailure _failure)
    {
        _swaps = null;
        _cost = 0;
        _failure = PuzzleModificationFailure.None;
        if (RunStatus != PuzzleRunStatus.InProgress || Time == null)
        {
            _failure = PuzzleModificationFailure.Blocked;
            return false;
        }

        if (_state == null)
        {
            _failure = PuzzleModificationFailure.Unavailable;
            return false;
        }
        if (!IsModificationOpen || _state.Phase != PuzzleModificationPhase.Idle ||
            !string.Equals(_state.CityId, CurrentCityId, StringComparison.Ordinal))
        {
            _failure = PuzzleModificationFailure.Blocked;
            return false;
        }
        if (!TryFindSelectedMode(_state, out var mode))
        {
            _failure = PuzzleModificationFailure.NoMode;
            return false;
        }
        if (_state.Board.Placements.Count == 0)
        {
            _failure = PuzzleModificationFailure.Empty;
            return false;
        }

        var swaps = new List<PuzzleDefinitionSwap>(_state.Board.Placements.Count);
        foreach (var placement in _state.Board.Placements)
        {
            // 이미 개조한 결과 품목은 다시 맡길 수 없다. 고른 작업의 입력 화물만 받는다.
            if (string.Equals(placement.Definition.Id, mode.outputPieceId, StringComparison.Ordinal))
            {
                _failure = PuzzleModificationFailure.AlreadyModified;
                return false;
            }
            if (!string.Equals(placement.Definition.Id, mode.inputPieceId, StringComparison.Ordinal))
            {
                _failure = tables.TryGetWorkFor(_state.Workshop, placement.Definition.Id, out _)
                    ? PuzzleModificationFailure.NoConversion
                    : PuzzleModificationFailure.InvalidItem;
                return false;
            }
            if (!definitions.TryGetValue(mode.outputPieceId, out var result) || result == null)
            {
                _failure = PuzzleModificationFailure.InvalidResult;
                return false;
            }

            swaps.Add(new PuzzleDefinitionSwap(placement, result));
        }

        if (!_state.Board.TryPlanDefinitionSwaps(swaps))
        {
            _failure = PuzzleModificationFailure.InvalidResult;
            return false;
        }

        long fee = checked(TableManager.WorkFee(_state.Workshop, mode) * swaps.Count);
        if (Funds < fee)
        {
            _failure = PuzzleModificationFailure.InsufficientFunds;
            return false;
        }

        _swaps = swaps;
        _cost = fee;
        return true;
    }

    bool TryFindSelectedMode(PuzzleModificationState _state, out TrainventoryWorkData _mode)
    {
        _mode = null;
        return _state != null && !string.IsNullOrEmpty(_state.SelectedModeId) &&
            TryFindActionMode(_state.Workshop, _state.SelectedModeId, out _mode);
    }

    bool TryFindActionMode(TrainventoryWorkshopData _workshop, string _workId, out TrainventoryWorkData _work)
    {
        _work = null;
        if (_workshop == null || string.IsNullOrEmpty(_workId) || tables == null)
        {
            return false;
        }

        foreach (var work in tables.WorksOf(_workshop))
        {
            if (string.Equals(work.id, _workId, StringComparison.Ordinal))
            {
                _work = work;
                return true;
            }
        }

        return false;
    }

    #endregion

    #region 마을별 행동 · 정제

    // 정제 패널이 열려 보드 조작을 받는 여부. 반입·반출 허용 범위는 CanMoveToRefining이 결정한다.
    internal bool IsRefiningOpen { get; private set; }

    // 현재 도시(또는 지정한 도시)의 정제 행동 정의. 없는 도시면 null.
    internal TrainventoryWorkshopData RefiningAction(string _cityId = null)
    {
        return tables != null &&
            tables.TryGetWorkshop(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId,
                TrainventoryWorkshopType.Refining, out var action)
            ? action
            : null;
    }

    internal bool HasRefining(string _cityId = null)
    {
        return RefiningAction(_cityId) != null;
    }


    // 정제대를 처음 다룰 때 만든다. 기차·시장과 같은 인스턴스 발급 경로를 쓰기 위해 지연 생성한다.
    PuzzleRefiningState EnsureRefining(string _cityId)
    {
        if (definitions == null || tables == null || string.IsNullOrEmpty(_cityId) ||
            !tables.TryGetWorkshop(_cityId, TrainventoryWorkshopType.Refining, out var action))
        {
            return null;
        }
        if (refinings.TryGetValue(_cityId, out var existing))
        {
            return RefreshRefiningReady(existing);
        }

        var board = new PuzzleInventory(action.board, Array.Empty<PuzzleStartingPlacementData>(), definitions,
            marketRules, ref lastInstanceId);
        board.SynergyComboBonusPercent = SynergyComboBonusPercent;
        var state = new PuzzleRefiningState(_cityId, action, board);
        refinings.Add(_cityId, state);
        return state;
    }

    internal PuzzleInventory RefiningBoard(string _cityId = null)
    {
        return EnsureRefining(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId)?.Board;
    }

    internal PuzzleRefiningPhase RefiningPhase(string _cityId = null)
    {
        var state = EnsureRefining(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId);
        return state == null ? PuzzleRefiningPhase.Idle : state.Phase;
    }

    // 작업 중일 때 remaining, 그 외에는 -1.
    internal long RefiningRemainingHours(string _cityId = null)
    {
        var state = EnsureRefining(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId);
        if (state == null || state.Phase != PuzzleRefiningPhase.Working || Time == null)
        {
            return -1;
        }
        return Math.Max(0, state.ReadyAtHours - Time.ElapsedHours);
    }

    internal bool IsRefining(PuzzleInventory _inventory)
    {
        return RefiningStateOf(_inventory) != null;
    }

    // 보드가 어느 도시의 정제대인지 되찾는다. 기차·시장은 null.
    PuzzleRefiningState RefiningStateOf(PuzzleInventory _board)
    {
        if (_board == null)
        {
            return null;
        }
        foreach (var state in refinings.Values)
        {
            if (ReferenceEquals(state.Board, _board))
            {
                return state;
            }
        }

        return null;
    }

    internal bool OpenRefining()
    {
        var state = EnsureRefining(CurrentCityId);
        if (state == null || RunStatus != PuzzleRunStatus.InProgress ||
            state.Phase == PuzzleRefiningPhase.Working)
        {
            IsRefiningOpen = false;
            return false;
        }

        IsRefiningOpen = true;
        NotifyRefining(state);
        return true;
    }

    internal void CloseRefining()
    {
        IsRefiningOpen = false;
    }

    // 닫을 수 있는지. Ready는 산출물을 도시에 남긴 채 닫고, Idle은 보드를 비운 뒤에만 닫는다.
    internal bool TryLeaveRefining(out string _reason)
    {
        _reason = null;
        var state = EnsureRefining(CurrentCityId);
        if (state == null || state.Phase == PuzzleRefiningPhase.Ready)
        {
            return true;
        }
        if (state.Board.Placements.Count > 0)
        {
            _reason = BasicData.Text("rules.refining.returnItems");
            return false;
        }

        return true;
    }

    internal bool RefiningConfirmable(string _cityId = null)
    {
        return TryEvaluateRefining(string.IsNullOrEmpty(_cityId) ? CurrentCityId : _cityId, out _, out _);
    }

    // 확인 버튼의 조건과 사유를 한 곳에서 정한다. 반복 조회해도 상태·돈은 바뀌지 않는다.
    // 고정 산출물이 빈 작업 보드에 모두 들어가는지 검사한다. _failure는 분석 로그용 코드이고 _reason은 화면 문구다.
    bool TryEvaluateRefining(string _cityId, out string _reason, out string _failure)
    {
        _reason = null;
        _failure = null;
        if (RunStatus != PuzzleRunStatus.InProgress || Time == null)
        {
            _failure = "blocked";
            _reason = BasicData.Text("rules.refining.blocked");
            return false;
        }

        var state = EnsureRefining(_cityId);
        if (state == null)
        {
            _failure = "unavailable";
            _reason = BasicData.Text("rules.refining.unavailable");
            return false;
        }
        if (state.Phase == PuzzleRefiningPhase.Working)
        {
            _failure = "in_progress";
            _reason = BasicData.Text("rules.refining.inProgress");
            return false;
        }
        if (state.Phase == PuzzleRefiningPhase.Ready)
        {
            _failure = "awaiting_pickup";
            _reason = BasicData.Text("rules.refining.awaitingPickup");
            return false;
        }
        if (state.Board.Placements.Count == 0)
        {
            _failure = "empty";
            _reason = BasicData.Text("rules.refining.empty");
            return false;
        }

        var outputs = new List<string>();
        foreach (var placement in state.Board.Placements)
        {
            // 입력 허용은 작업장 작업(WorksData)에 등록한 품목 ID가 기준이다.
            if (!TryCollectOutputs(state.Workshop, placement.Definition.Id, outputs))
            {
                _failure = "no_conversion";
                _reason = BasicData.Format("rules.refining.noConversion", placement.Definition.DisplayName);
                return false;
            }
        }

        // 모든 입력의 고정 산출 합이 빈 보드에 모두 들어갈 때만 확인을 허용한다.
        if (!TryFitsOutputs(state.Workshop, outputs))
        {
            _failure = "no_space";
            _reason = BasicData.Text("rules.refining.noSpace");
            return false;
        }

        long fee = WorkshopFeeOf(state.Workshop, state.Board.Placements);
        if (Funds < fee)
        {
            _failure = "insufficient_funds";
            _reason = BasicData.Format("rules.refining.insufficientFunds", fee);
            return false;
        }

        return true;
    }

    internal bool TryConfirmRefining(out string _reason)
    {
        long hours = TryQuoteRefining(out _, out long quoted) ? quoted : 0;
        string failure = null;
        bool confirmed = WorkshopFitsDeadline(hours, out _reason) && ConfirmRefining(out _reason, out failure);
        RecordAction(PuzzleActionKind.WorkbenchConfirm, confirmed ? null : failure ?? "deadline",
            _actionId: RefiningAction()?.id);
        if (confirmed && hours > 0)
        {
            WaitForWorkbench(RefiningAction()?.id, hours);
        }
        return confirmed;
    }

    bool ConfirmRefining(out string _reason, out string _failure)
    {
        if (!TryEvaluateRefining(CurrentCityId, out _reason, out _failure))
        {
            return false;
        }
        if (!IsRefiningOpen)
        {
            _failure = "blocked";
            _reason = BasicData.Text("rules.refining.blocked");
            return false;
        }

        var state = EnsureRefining(CurrentCityId);
        if (state == null)
        {
            _failure = "unavailable";
            _reason = BasicData.Text("rules.refining.unavailable");
            return false;
        }

        // 확인 직전에 비용·잔액과 완료 시각을 다시 계산한다. 여기까지 실패하면 보드·상태·자금을 하나도 바꾸지 않는다.
        long cost = WorkshopFeeOf(state.Workshop, state.Board.Placements);
        if (Funds < cost)
        {
            _failure = "insufficient_funds";
            _reason = BasicData.Format("rules.refining.insufficientFunds", cost);
            return false;
        }

        long readyAtHours;
        try
        {
            readyAtHours = checked(Time.ElapsedHours + WorkshopHoursOf(state.Workshop, state.Board.Placements));
        }
        catch (OverflowException)
        {
            _failure = "time_overflow";
            _reason = BasicData.Text("rules.refining.timeOverflow");
            return false;
        }

        // 인스턴스 ID순으로 테이블의 고정 산출물을 예약한다.
        var inputs = state.Board.Placements.OrderBy(_placement => _placement.InstanceId).ToArray();
        var outputs = new List<string>();
        foreach (var placement in inputs)
        {
            if (!TryCollectOutputs(state.Workshop, placement.Definition.Id, outputs))
            {
                _failure = "no_conversion";
                _reason = BasicData.Format("rules.refining.noConversion", placement.Definition.DisplayName);
                return false;
            }
        }

        // 입력 제거·산출물 예약·상태 변경·비용 차감을 한 확정 단위로 처리한다.
        foreach (var placement in inputs)
        {
            _ = state.Board.Remove(placement);
        }

        long previousFunds = Funds;
        Funds -= cost;
        state.PendingOutputs.Clear();
        state.PendingOutputs.AddRange(outputs);
        state.OutputCount = outputs.Count;
        state.ReadyAtHours = readyAtHours;
        state.Phase = PuzzleRefiningPhase.Working;
        GameEvents.RaiseFundsChanged(this, previousFunds);
        // 즉시 처리(0시간)면 대기 없이 산출물을 곧바로 배치해 회수 대기 상태로 바꾼다. 시간이 남으면 대기 상태로 남는다.
        RefreshRefiningReady(state);
        if (state.Phase == PuzzleRefiningPhase.Working)
        {
            NotifyRefining(state);
        }
        return true;
    }

    // 시간이 흐른 뒤 완료된 정제를 처리한다. 조회 시점에도 같은 판정을 하므로 지연 판정이다.
    void CheckRefiningReady()
    {
        // 완료 발행 중 구독자가 정제대를 새로 만들 수 있어 스냅샷을 순회한다.
        foreach (var state in refinings.Values.ToArray())
        {
            RefreshRefiningReady(state);
        }
    }

    PuzzleRefiningState RefreshRefiningReady(PuzzleRefiningState _state)
    {
        if (_state.Phase != PuzzleRefiningPhase.Working || Time == null ||
            Time.ElapsedHours < _state.ReadyAtHours)
        {
            return _state;
        }

        bool changed = false;
        foreach (string pieceId in _state.PendingOutputs.ToArray())
        {
            if (lastInstanceId == int.MaxValue)
            {
                break;
            }
            // 예약한 결과는 재추첨하지 않는다. 배치에 실패하면 예약을 보존해 다음 판정 때 다시 놓는다.
            if (definitions.TryGetValue(pieceId, out var definition) &&
                _state.Board.TryAutoPlace(definition, ref lastInstanceId))
            {
                _state.PendingOutputs.Remove(pieceId);
                changed = true;
            }
        }

        bool becameReady = false;
        if (_state.PendingOutputs.Count == 0)
        {
            _state.Phase = PuzzleRefiningPhase.Ready;
            _state.ReadyAtHours = -1;
            changed = becameReady = true;
        }
        if (changed)
        {
            NotifyRefining(_state);
        }
        if (becameReady)
        {
            GameEvents.RaiseWorkbenchReady(this, _state.Workshop.id, _state.CityId, _state.OutputCount);
        }
        return _state;
    }

    // 정제대가 관계하는 이동의 허용 범위. 거래는 없고 상태별 방향만 검사한다.
    internal bool CanMoveToRefining(PuzzleInventory _source, PuzzleInventory _destination)
    {
        if (!IsRefiningOpen)
        {
            return false;
        }
        var state = RefiningStateOf(_source) ?? RefiningStateOf(_destination);
        if (state == null || !ReferenceEquals(state.Workshop, RefiningAction()))
        {
            return false;
        }

        bool sameBoard = ReferenceEquals(state.Board, _source) && ReferenceEquals(state.Board, _destination);
        switch (state.Phase)
        {
            case PuzzleRefiningPhase.Idle:
                // 맡기러 넣는 이동과 기차로 되 빼내는 이동, 보드 안 재배치를 모두 허용한다.
                return sameBoard || (ReferenceEquals(state.Board, _destination)
                    ? IsTrainWagon(_source)
                    : IsTrainWagon(_destination));
            case PuzzleRefiningPhase.Ready:
                // 산출물 회수와 보드 안 재배치만 허용한다. 새 화물은 넣지 못한다.
                return sameBoard || ReferenceEquals(state.Board, _source) && IsTrainWagon(_destination);
            default:
                return false;
        }
    }

    // 드래그 확정 후 호출한다. Ready에서 산출물을 모두 꺼내면 다시 맡길 수 있는 Idle로 돌아간다.
    internal void RefreshRefiningAfterMove(PuzzleInventory _board)
    {
        var state = RefiningStateOf(_board);
        if (state == null)
        {
            return;
        }

        RefreshRefiningReady(state);
        if (state.Phase == PuzzleRefiningPhase.Ready && state.Board.Placements.Count == 0)
        {
            state.Phase = PuzzleRefiningPhase.Idle;
        }
        NotifyRefining(state);
    }

    // 정제대는 UI가 상태를 조회해 스스로 그린다. 변화가 있을 때 발행지 한 곳에서만 알린다.
    void NotifyRefining(PuzzleRefiningState _state)
    {
        GameEvents.RaiseRefiningChanged(this, _state.CityId, _state.Phase,
            IsRefiningOpen && string.Equals(_state.CityId, CurrentCityId, StringComparison.Ordinal));
    }

    #endregion
}

public enum PuzzleRunStatus
{
    InProgress,
    Won,
    Lost
}

internal enum PuzzleTravelFailure
{
    None,
    Blocked,
    NotAvailable,
    SameCity,
    InvalidCity,
    MissingRoute,
    InsufficientFunds,
    CostOverflow,
    TimeOverflow,
    TimeUp
}

// 이동 미리보기와 확정의 공통 결과. 실패하면 도시·시간·시장·자금 어느 것도 바뀌지 않는다.
internal readonly struct PuzzleTravelResult
{
    internal PuzzleTravelFailure Failure { get; }
    internal long Cost { get; }
    // 미리보기와 확정에서 공유하는 비용 내역.
    internal long BaseCost { get; }
    internal int Distance { get; }
    // 이동에 흐르는 게임 시간(턴 길이의 배수).
    internal long TravelHours { get; }
    internal long TravelTurns => PuzzleTimeManager.TurnsOf(TravelHours);
    // 도착 시각(0~23시, 도착 턴이 시작하는 정시).
    internal int ArrivalHourOfDay { get; }
    internal bool ArrivalIsNight { get; }
    internal long DistanceCost { get; }
    internal int Cells { get; }
    internal long FundsAfter { get; }
    internal string FromCityId { get; }
    internal string ToCityId { get; }
    internal bool IsSuccess => Failure == PuzzleTravelFailure.None;

    internal PuzzleTravelResult(PuzzleTravelFailure _failure, long _cost = 0, string _fromCityId = null,
        string _toCityId = null, long _fundsAfter = 0, long _baseCost = 0, int _cells = 0,
        int _distance = 0, long _distanceCost = 0, long _travelHours = 0, int _arrivalHourOfDay = 0, bool _arrivalIsNight = false)
    {
        Failure = _failure;
        Cost = _cost;
        FromCityId = _fromCityId;
        ToCityId = _toCityId;
        FundsAfter = _fundsAfter;
        BaseCost = _baseCost;
        Distance = _distance;
        TravelHours = _travelHours;
        ArrivalHourOfDay = _arrivalHourOfDay;
        ArrivalIsNight = _arrivalIsNight;
        DistanceCost = _distanceCost;
        Cells = _cells;
    }
}

public enum PuzzleTradeDirection
{
    None,
    Buy,
    Sell
}

internal enum PuzzleTradeFailure
{
    None,
    Disabled,
    InsufficientFunds,
    PriceOverflow,
    BalanceOverflow,
    MarketClosed
}

internal readonly struct PuzzleTradeRate
{
    internal const string TAG_SEPARATOR = "+";
    const int BASE_PERCENT = 100;

    // 적용된 태그를 priority 내림차순으로 이은 표기. 일반(규칙 없음)이면 null.
    internal string Tag { get; }
    internal int BuyPercent { get; }
    internal int SellPercent { get; }
    internal PuzzleTradeRate(string _tag, int _buyPercent, int _sellPercent)
    {
        Tag = _tag;
        BuyPercent = _buyPercent;
        SellPercent = _sellPercent;
    }

    internal int PercentFor(PuzzleTradeDirection _direction)
    {
        return _direction == PuzzleTradeDirection.Buy ? BuyPercent : SellPercent;
    }

    // 합연산: 도시 기본 배율 + Σ(일치한 태그 규칙 배율 − 100). 구매·판매를 따로 더하며 0 이하도 허용한다.
    // 태그 행의 sellPercent는 TableManager가 판매 등급 단일 원본(sellGrades)으로 해결한 실효 값이다.
    // 희귀는 별도 공식을 쓰지 않고 같은 합산 경로로 +50%가 반영된다.
    internal static PuzzleTradeRate Combine(PuzzleCityData _city, IEnumerable<PuzzleCityTagPriceData> _rules)
    {
        var ordered = _rules.OrderByDescending(_rule => _rule.priority).ToList();
        int buy = _city.buyPercentOfBaseValue + ordered.Sum(_rule => _rule.buyPercent - BASE_PERCENT);
        int sell = _city.sellPercentOfFinalValue + ordered.Sum(_rule => _rule.sellPercent - BASE_PERCENT);
        string tag = ordered.Count == 0 ? null : string.Join(TAG_SEPARATOR, ordered.Select(_rule => _rule.tag));
        return new PuzzleTradeRate(tag, buy, sell);
    }
}

internal readonly struct PuzzleDropResult
{
    internal PuzzlePlacementResult Placement { get; }
    internal PuzzleTradeDirection Direction { get; }
    internal long Price { get; }
    internal PuzzleTradeFailure TradeFailure { get; }
    // 적용된 도시·태그 비율. 태그가 없으면 기본 비율이다.
    internal int AppliedPercent { get; }
    internal string AppliedTag { get; }
    // 같은 방문 중 산 마을에 되파는 구매 취소. 판매가는 낸 금액 그대로다.
    internal bool PurchaseCancel { get; }
    internal bool CanDrop => Placement.CanPlace && TradeFailure == PuzzleTradeFailure.None;

    internal PuzzleDropResult(PuzzlePlacementResult _placement, PuzzleTradeDirection _direction = PuzzleTradeDirection.None,
        long _price = 0, PuzzleTradeFailure _tradeFailure = PuzzleTradeFailure.None, int _percent = 0, string _tag = null,
        bool _purchaseCancel = false)
    {
        PurchaseCancel = _purchaseCancel;
        Placement = _placement;
        Direction = _direction;
        Price = _price;
        TradeFailure = _tradeFailure;
        AppliedPercent = _percent;
        AppliedTag = _tag;
    }
}

// 들어가 있는 역 시설. 시설 진입은 시간을 쓰지 않는다.
internal enum StationFacility
{
    None,
    Market,
    Tavern,
    WagonFacility
}
