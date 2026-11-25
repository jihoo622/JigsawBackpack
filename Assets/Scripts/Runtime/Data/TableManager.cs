using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 전역 테이블의 유일한 보관소. 씬 오브젝트나 실행 중 상태(GameObject·풀·씬 진행 상태)는 여기에 두지 않는다.
// 사용 규칙:
//   초기화    TableManager.Initialize()                       // 기동 중 한 번, 없어도 지연 로드된다
//   조회      TableManager.Instance.Upgrade(id)               // 모르는 키면 예외
//   안전하게  TableManager.Instance.TryGetScene(name, out ..)  // 없으면 false
//   차단      TableManager.Instance.RequireValid()            // 잘못된 테이블로 동작하지 않게 초기화 거부
public sealed class TableManager
{
    static TableManager instance;
    static TableManager baseInstance;
    public static TableManager Instance
    {
        get
        {
            if (instance == null)
            {
                baseInstance ??= new TableManager();
                instance = baseInstance;
            }
            return instance;
        }
    }
    // 런 생성기 전용 원본 테이블(Resources/Tables). 이전 런의 축소된 도시 풀(18~22역)로 재생성해 크래시나는 것을 막는다.
    public static TableManager BaseInstance
    {
        get
        {
            return baseInstance ??= new TableManager();
        }
    }
    const string RESOURCE_FOLDER = "Tables/";

    // 판매 등급 id 계약. PuzzleTableData.sellGrades의 id와 일치하며 표시·분석의 흔함/귀함/희귀 판정 기준이다.
    internal const string SELL_GRADE_COMMON = "Common";
    internal const string SELL_GRADE_NORMAL = "Normal";
    internal const string SELL_GRADE_EXPENSIVE = "Expensive";
    internal const string SELL_GRADE_RARE = "Rare";

    public GameplayTableData Gameplay { get; }
    public BasicDataTableData Basic { get; }
    public FlowTableData Flow { get; }
    public PuzzleTableData Puzzle { get; }
    public PuzzleSynergyTableData PuzzleSynergy { get; }
    public PuzzleCombinationTableData PuzzleCombination { get; }
    public TrainventoryWorkTableData Work { get; }
    public TrainventoryWorkshopTableData Workshop { get; }
    public TrainventoryWagonProcessTableData WagonProcess { get; }
    public PuzzleTradeTableData PuzzleTrade { get; }
    public PuzzleRumorTableData PuzzleRumor { get; }
    public PuzzleRouteTableData PuzzleRoute { get; }
    public PuzzleTimeTableData PuzzleTime { get; }
    public TrainventoryQuestTableData Quest { get; }
    public TrainventoryProficiencyTableData Proficiency { get; }
    public TrainventoryDebtTableData Debt { get; }
    public TrainventoryRunTableData Run { get; }
    // 런 콘텐츠 세트·지역 템플릿·역 타입. id 오름차순이라 배열 순서에 의존하지 않는다.
    public IReadOnlyList<TrainventoryRunContentSetData> RunContentSets { get; }
    public TrainventoryRunContentSetData DefaultRunContentSet => Find(runContentSets, defaultRunContentSetId, "런 콘텐츠 세트");
    public IReadOnlyList<TrainventoryRunRegionTemplateData> RunRegionTemplates { get; }
    public IReadOnlyList<TrainventoryRunStationTypeData> RunStationTypes { get; }
    // 소문 종류 행(계획 5장·6장). 켜진 행만 종류별로 하나씩 가지며 문구 키와 공개 대상을 여기서 조회한다.
    public IReadOnlyList<PuzzleRumorKindRowData> RumorKinds { get; }
    // 숙련 대상 태그. 지역 생산 태그의 합집합이며 id 오름차순이다.
    public IReadOnlyList<string> ProficiencyTags { get; }
    public IReadOnlyList<TrainventoryCourierQuestData> CourierQuests { get; }
    public IReadOnlyList<PuzzleSynergyRuleData> SynergyRules { get; }
    // 인접 조합 규칙. id 오름차순이라 배열 순서에 의존하지 않는다.
    public IReadOnlyList<PuzzleCombinationRuleData> Combinations { get; }
    // 작업·작업장. id 오름차순이라 배열 순서에 의존하지 않는다.
    public IReadOnlyList<TrainventoryWorkData> Works { get; }
    public IReadOnlyList<TrainventoryWorkshopData> Workshops { get; }
    public IReadOnlyList<PuzzlePieceData> Pieces { get; }
    public IReadOnlyList<PuzzleCityData> Cities { get; }
    public IReadOnlyList<PuzzleStartingPlacementData> TrainStartingPlacements { get; }
    public PuzzleBoardData StartingTrainBoard => Puzzle.startingTrain ?? Puzzle.train;
    public PuzzleWagonProductData DefaultWagonProduct => PuzzleTrade.wagonProducts.First(
        _product => _product.id == PuzzleTrade.defaultWagonProductId);

    // 역이 파는 화차 상품. 가격 오름차순, 같으면 id 오름차순이다.
    public IReadOnlyList<PuzzleWagonProductData> WagonProductsOf(string _cityId)
    {
        var ids = HasCity(_cityId) ? CityPrice(_cityId).wagonProductIds ?? Array.Empty<string>() : Array.Empty<string>();
        return (PuzzleTrade.wagonProducts ?? Array.Empty<PuzzleWagonProductData>())
            .Where(_product => _product != null && ids.Contains(_product.id))
            .OrderBy(_product => _product.price)
            .ThenBy(_product => _product.id, StringComparer.Ordinal)
            .ToArray();
    }

    // 화차 상품의 보드. 보드를 정하지 않은 상품은 기본 화차 보드(Puzzle.train)를 쓴다.
    // 화차 판매가. 가치(상품 가격·시작 화차 가치) × wagonSalePercent / 100, 내림.
    public long WagonSalePrice(long _value) => checked(_value * PuzzleTrade.wagonSalePercent / 100);

    // 평판이 아무리 높아도 넘지 않는 증차 상한. 객차 바 슬롯 수는 이 값 이상이어야 한다.
    public int MaxWagonCountCeiling => PuzzleTrade.maxWagonCountCap;

    public PuzzleBoardData WagonBoardOf(PuzzleWagonProductData _product)
    {
        return _product?.board != null && _product.board.width > 0 && _product.board.height > 0 ? _product.board : Puzzle.train;
    }
    public bool IsValid { get; }

    readonly Dictionary<string, UpgradeData> upgrades;
    readonly Dictionary<string, BasicNumberData> basicNumbers;
    readonly Dictionary<string, BasicTextData> basicTexts;
    readonly Dictionary<string, BasicColorData> basicColors;
    internal IReadOnlyDictionary<string, BasicNumberData> BasicNumbers => basicNumbers;
    internal IReadOnlyDictionary<string, BasicTextData> BasicTexts => basicTexts;
    internal IReadOnlyDictionary<string, BasicColorData> BasicColors => basicColors;
    readonly Dictionary<string, SceneLinkData> scenes;
    readonly Dictionary<string, PuzzlePieceData> pieces;
    readonly Dictionary<string, PuzzleAnimalBreedingData> animalBreeding;
    readonly Dictionary<string, PuzzleCombinationRuleData> combinations;
    readonly Dictionary<string, List<PuzzleCombinationRuleData>> combinationsByPiece;
    readonly HashSet<string> combinationResults;
    readonly Dictionary<string, PuzzleCityData> cities;
    readonly Dictionary<string, PuzzleRegionData> regions;
    readonly Dictionary<string, PuzzleMarketStockData> stockProfiles;
    readonly Dictionary<string, PuzzleSellGradeData> sellGrades;
    readonly Dictionary<string, Dictionary<string, PuzzleCityTagPriceData>> cityTagPrices;
    readonly Dictionary<string, TrainventoryWorkData> works;
    readonly Dictionary<string, TrainventoryWorkshopData> workshops;
    readonly Dictionary<string, TrainventoryWagonProcessData> wagonProcesses;
    readonly Dictionary<string, Dictionary<string, PuzzleRouteData>> routes;
    readonly Dictionary<string, IReadOnlyList<PuzzleRouteData>> routesFrom;
    readonly Dictionary<string, TrainventoryQuestPenaltyData> questPenalties;
    readonly Dictionary<string, TrainventoryDebtScheduleData> debtSchedules;
    readonly Dictionary<string, TrainventoryRunContentSetData> runContentSets;
    readonly Dictionary<string, TrainventoryRunRegionTemplateData> runRegionTemplates;
    readonly Dictionary<string, TrainventoryRunStationTypeData> runStationTypes;
    readonly Dictionary<PuzzleRumorKind, PuzzleRumorKindRowData> rumorKinds;
    readonly string defaultRunContentSetId;

    TableManager() : this(null, null)
    {
    }

    // _sources: 테이블 클래스별 대체 JSON(편집 초안 검증용). _errors: 검증 오류를 콘솔 대신 모을 목록.
    TableManager(IReadOnlyDictionary<Type, string> _sources, List<string> _errors, List<GameTableIssue> _issues = null)
    {
        bool loaded = true;
        Basic = Load<BasicDataTableData>(ref loaded, _sources);
        Gameplay = Load<GameplayTableData>(ref loaded, _sources);
        Flow = Load<FlowTableData>(ref loaded, _sources);
        Puzzle = Load<PuzzleTableData>(ref loaded, _sources);
        PuzzleSynergy = Load<PuzzleSynergyTableData>(ref loaded, _sources);
        PuzzleCombination = Load<PuzzleCombinationTableData>(ref loaded, _sources);
        Work = Load<TrainventoryWorkTableData>(ref loaded, _sources);
        Workshop = Load<TrainventoryWorkshopTableData>(ref loaded, _sources);
        WagonProcess = Load<TrainventoryWagonProcessTableData>(ref loaded, _sources);
        PuzzleTrade = Load<PuzzleTradeTableData>(ref loaded, _sources);
        PuzzleRumor = Load<PuzzleRumorTableData>(ref loaded, _sources);
        PuzzleRoute = Load<PuzzleRouteTableData>(ref loaded, _sources);
        PuzzleTime = Load<PuzzleTimeTableData>(ref loaded, _sources);
        Quest = Load<TrainventoryQuestTableData>(ref loaded, _sources);
        Proficiency = Load<TrainventoryProficiencyTableData>(ref loaded, _sources);
        Debt = Load<TrainventoryDebtTableData>(ref loaded, _sources);
        Run = Load<TrainventoryRunTableData>(ref loaded, _sources);

        var rules = _errors == null ? new GameTableRules() : new GameTableRules(_errors, _issues);
        var basicGroups = rules.Index(Basic.groups, _group => _group.id, "BasicDataTableData.groups");
        basicNumbers = IndexBasic(basicGroups.Values, _group => _group.numbers, _row => _row.id, "numbers", rules);
        basicTexts = IndexBasic(basicGroups.Values, _group => _group.texts, _row => _row.id, "texts", rules);
        basicColors = IndexBasic(basicGroups.Values, _group => _group.colors, _row => _row.id, "colors", rules);
        upgrades = rules.Index(Gameplay.upgrades, e => e.id, "GameplayTableData.upgrades");
        scenes = rules.Index(Flow.scenes, e => e.scene, "FlowTableData.scenes");
        pieces = rules.Index(Puzzle.pieces, e => e.id, "PuzzleTableData.pieces");
        cities = rules.Index(Puzzle.cities, e => e.id, "PuzzleTableData.cities");
        regions = rules.Index(Puzzle.regions, entry => entry.id, "PuzzleTableData.regions");
        stockProfiles = rules.Index(Puzzle.stockProfiles, _entry => _entry.id, "PuzzleTableData.stockProfiles");
        sellGrades = rules.Index(Puzzle.sellGrades, _entry => _entry.id, "PuzzleTableData.sellGrades");
        cityTagPrices = IndexCityTagPrices(Puzzle.cities);
        routes = IndexRoutes(PuzzleRoute.routes);
        routesFrom = IndexRoutesFrom(routes);
        questPenalties = rules.Index(Quest.penalties, _row => _row.id, "TrainventoryQuestTableData.penalties");
        runContentSets = rules.Index(Run.contentSets, _row => _row.id, "TrainventoryRunTableData.contentSets");
        runRegionTemplates = rules.Index(Run.regionTemplates, _row => _row.id, "TrainventoryRunTableData.regionTemplates");
        runStationTypes = rules.Index(Run.stationTypes, _row => _row.id, "TrainventoryRunTableData.stationTypes");
        // 소문 종류 행은 켜진 것만, id 오름차순으로 첫 행을 쓴다(검증이 같은 종류의 중복 행을 막는다).
        rumorKinds = new Dictionary<PuzzleRumorKind, PuzzleRumorKindRowData>();
        RumorKinds = Array.AsReadOnly((PuzzleRumor.kinds ?? Array.Empty<PuzzleRumorKindRowData>())
            .Where(_row => _row != null && _row.enabled && PuzzleRumorKindIds.TryParse(_row.reveals, out var kind))
            .OrderBy(_row => _row.id, StringComparer.Ordinal)
            .ToArray());
        foreach (var row in RumorKinds)
        {
            if (PuzzleRumorKindIds.TryParse(row.reveals, out var kind))
            {
                rumorKinds.TryAdd(kind, row);
            }
        }
        defaultRunContentSetId = Run.defaultContentSetId ?? string.Empty;
        RunContentSets = Array.AsReadOnly(runContentSets.Values.OrderBy(_row => _row.id, StringComparer.Ordinal).ToArray());
        RunRegionTemplates = Array.AsReadOnly(runRegionTemplates.Values.OrderBy(_row => _row.id, StringComparer.Ordinal).ToArray());
        RunStationTypes = Array.AsReadOnly(runStationTypes.Values.OrderBy(_row => _row.id, StringComparer.Ordinal).ToArray());
        var courierQuests = rules.Index(Quest.courierQuests, _row => _row.id, "TrainventoryQuestTableData.courierQuests");
        CourierQuests = Array.AsReadOnly(courierQuests.Values.OrderBy(_row => _row.id, StringComparer.Ordinal).ToArray());
        debtSchedules = rules.Index(Debt.schedules, _row => _row.id, "TrainventoryDebtTableData.schedules");
        ProficiencyTags = Array.AsReadOnly((Puzzle.regions ?? Array.Empty<PuzzleRegionData>())
            .Where(_region => _region != null)
            .SelectMany(_region => _region.productionTags ?? Array.Empty<string>())
            .Where(_tag => !string.IsNullOrWhiteSpace(_tag))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(_tag => _tag, StringComparer.Ordinal)
            .ToArray());
        var synergyRules = rules.Index(PuzzleSynergy.rules, e => e.id, "PuzzleSynergyTableData.rules");
        animalBreeding = rules.Index(PuzzleSynergy.animals?.breeding, _row => _row.parentPieceId,
            "PuzzleSynergyTableData.animals.breeding");
        combinations = rules.Index(PuzzleCombination.enabled ? PuzzleCombination.rules : Array.Empty<PuzzleCombinationRuleData>(),
            _row => _row.id, "PuzzleCombinationTableData.rules");
        combinationsByPiece = IndexCombinationsByPiece(combinations);
        combinationResults = new HashSet<string>(combinations.Values.Select(_rule => _rule.resultPieceId)
            .Where(_id => !string.IsNullOrEmpty(_id)), StringComparer.Ordinal);
        Combinations = Array.AsReadOnly(combinations.Values.OrderBy(_rule => _rule.id, StringComparer.Ordinal).ToArray());
        SynergyRules = Array.AsReadOnly(synergyRules.Values.OrderBy(entry => entry.id, StringComparer.Ordinal).ToArray());
        works = rules.Index(Work.works, _row => _row.id, "TrainventoryWorkTableData.works");
        workshops = rules.Index(Workshop.workshops, _row => _row.id, "TrainventoryWorkshopTableData.workshops");
        wagonProcesses = rules.Index(WagonProcess.processes, _row => _row.id, "TrainventoryWagonProcessTableData.processes");
        Works = Array.AsReadOnly(works.Values.OrderBy(_row => _row.id, StringComparer.Ordinal).ToArray());
        Workshops = Array.AsReadOnly(workshops.Values.OrderBy(_row => _row.id, StringComparer.Ordinal).ToArray());
        Pieces = Array.AsReadOnly(pieces.Values.OrderBy(entry => entry.id, StringComparer.Ordinal).ToArray());
        TrainStartingPlacements = SortStartingPlacements(StartingTrainBoard);
        Cities = Array.AsReadOnly(cities.Values.OrderBy(entry => entry.id == Puzzle.startCity ? 0 : 1)
            .ThenBy(entry => entry.id, StringComparer.Ordinal).ToArray());
        // 노출용 목록은 배열 순서에 의존하지 않는다. 사슬의 첫 항목 우선, 이후 id 오름차순의 결정적 순서.
        string first = Gameplay.sequence == null ? null : Gameplay.sequence.firstUpgrade;
        Upgrades = (Gameplay.upgrades ?? Array.Empty<UpgradeData>())
            .Where(entry => entry != null && !string.IsNullOrEmpty(entry.id))
            .OrderBy(entry => entry.id == first ? 0 : 1)
            .ThenBy(entry => entry.id, StringComparer.Ordinal)
            .ToArray();

        rules.Validate(this);
        ResolveCityTagSellPercents();
        IsValid = loaded && rules.IsValid;
    }

    // 판매 등급을 참조하는 태그 행의 실효 판매 배율을 등급 테이블의 단일 원본으로 채운다.
    // 거래 계산·표시·분석이 같은 수치를 읽도록 로드 시 한 번 해결한다. 사용자 지정 배율은 그대로 둔다.
    void ResolveCityTagSellPercents()
    {
        foreach (var city in Puzzle.cities ?? Array.Empty<PuzzleCityData>())
        {
            foreach (var tagPrice in city?.tagPrices ?? Array.Empty<PuzzleCityTagPriceData>())
            {
                if (tagPrice != null && !string.IsNullOrEmpty(tagPrice.sellGradeId) &&
                    sellGrades.TryGetValue(tagPrice.sellGradeId, out var grade))
                {
                    tagPrice.sellPercent = grade.sellPercent;
                }
            }
        }
    }

    internal bool TryGetSellGrade(string _id, out PuzzleSellGradeData _grade)
    {
        _grade = null;
        return !string.IsNullOrEmpty(_id) && sellGrades.TryGetValue(_id, out _grade);
    }

    // 태그 행의 판매 등급 분류. 등급 id로 해석하고 판매 등급이 없는 행은 Custom으로 본다.
    internal static PuzzleSellGradeKind SellGradeKindOf(PuzzleCityTagPriceData _rule)
    {
        return _rule?.sellGradeId switch
        {
            SELL_GRADE_COMMON => PuzzleSellGradeKind.Common,
            SELL_GRADE_NORMAL => PuzzleSellGradeKind.Normal,
            SELL_GRADE_EXPENSIVE => PuzzleSellGradeKind.Expensive,
            SELL_GRADE_RARE => PuzzleSellGradeKind.Rare,
            _ => PuzzleSellGradeKind.Custom
        };
    }

    internal bool TryGetRegion(string _id, out PuzzleRegionData _region)
    {
        if (string.IsNullOrEmpty(_id))
        {
            _region = null;
            return false;
        }
        return regions.TryGetValue(_id, out _region);
    }

    sealed class ScopedBasicData<T> where T : class
    {
        public string id;
        public T value;
    }

    static Dictionary<string, T> IndexBasic<T>(IEnumerable<BasicDataGroupData> _groups,
        Func<BasicDataGroupData, T[]> _entries, Func<T, string> _id, string _kind, GameTableRules _rules) where T : class
    {
        var scoped = new List<ScopedBasicData<T>>();
        foreach (var group in _groups)
        {
            var entries = _rules.Index(_entries(group), _id, "BasicDataTableData.groups." + group.id + "." + _kind);
            foreach (var pair in entries)
            {
                scoped.Add(new ScopedBasicData<T>
                {
                    id = group.id + "." + pair.Key,
                    value = pair.Value
                });
            }
        }
        return _rules.Index(scoped.ToArray(), _row => _row.id, "BasicDataTableData." + _kind)
            .ToDictionary(_pair => _pair.Key, _pair => _pair.Value.value, StringComparer.Ordinal);
    }

    internal PuzzleRegionData Region(string _id)
    {
        return regions[_id];
    }

    static IReadOnlyList<PuzzleStartingPlacementData> SortStartingPlacements(PuzzleBoardData _board)
    {
        if (_board?.startingPlacements == null)
        {
            return Array.Empty<PuzzleStartingPlacementData>();
        }

        return Array.AsReadOnly(_board.startingPlacements.Where(entry => entry != null)
            .OrderBy(entry => entry.id, StringComparer.Ordinal).ToArray());
    }

    // 도시 안에서 태그로 바로 찾을 수 있게 색인한다. 중복 태그·우선순위는 GameTableRules가 오류로 보고한다.
    static Dictionary<string, Dictionary<string, PuzzleCityTagPriceData>> IndexCityTagPrices(
        PuzzleCityData[] _cities)
    {
        var result = new Dictionary<string, Dictionary<string, PuzzleCityTagPriceData>>(StringComparer.Ordinal);
        foreach (var city in _cities ?? Array.Empty<PuzzleCityData>())
        {
            if (city == null || string.IsNullOrEmpty(city.id))
            {
                continue;
            }
            if (!result.TryGetValue(city.id, out var tags))
            {
                tags = new Dictionary<string, PuzzleCityTagPriceData>(StringComparer.Ordinal);
                result.Add(city.id, tags);
            }
            foreach (var tagPrice in city.tagPrices ?? Array.Empty<PuzzleCityTagPriceData>())
            {
                if (tagPrice == null || string.IsNullOrEmpty(tagPrice.tag))
                {
                    continue;
                }
                tags.TryAdd(tagPrice.tag, tagPrice);
            }
        }
        return result;
    }

    internal bool TryGetCityTagPrice(string _cityId, string _tag, out PuzzleCityTagPriceData _price)
    {
        if (!string.IsNullOrEmpty(_cityId) && !string.IsNullOrEmpty(_tag) &&
            cityTagPrices.TryGetValue(_cityId, out var tags) && tags.TryGetValue(_tag, out _price))
        {
            return true;
        }

        _price = null;
        return false;
    }

    // 역이 가진 작업장. 역 행의 workshopIds 순서와 무관하게 id 오름차순이다. 모르는 id는 검증이 보고하고 여기서는 건너뛴다.
    internal IReadOnlyList<TrainventoryWorkshopData> WorkshopsOf(string _cityId)
    {
        if (string.IsNullOrEmpty(_cityId) || !cities.TryGetValue(_cityId, out var city))
        {
            return Array.Empty<TrainventoryWorkshopData>();
        }
        return Array.AsReadOnly((city.workshopIds ?? Array.Empty<string>())
            .Where(_id => !string.IsNullOrEmpty(_id) && workshops.ContainsKey(_id))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(_id => _id, StringComparer.Ordinal)
            .Select(_id => workshops[_id])
            .ToArray());
    }

    internal bool TryGetWorkshop(string _cityId, TrainventoryWorkshopType _type, out TrainventoryWorkshopData _workshop)
    {
        foreach (var workshop in WorkshopsOf(_cityId))
        {
            if (TryGetWorkshopType(workshop, out var type) && type == _type)
            {
                _workshop = workshop;
                return true;
            }
        }

        _workshop = null;
        return false;
    }

    internal bool HasWorkshop(string _cityId, TrainventoryWorkshopType _type)
    {
        return TryGetWorkshop(_cityId, _type, out _);
    }

    internal TrainventoryWorkshopData WorkshopById(string _id)
    {
        return Find(workshops, _id, "작업장");
    }

    internal bool TryGetWork(string _id, out TrainventoryWorkData _work)
    {
        _work = null;
        return !string.IsNullOrEmpty(_id) && works.TryGetValue(_id, out _work);
    }

    // 작업장이 처리하는 작업. id 오름차순이라 배열 순서에 의존하지 않는다.
    internal IReadOnlyList<TrainventoryWorkData> WorksOf(TrainventoryWorkshopData _workshop)
    {
        if (_workshop == null)
        {
            return Array.Empty<TrainventoryWorkData>();
        }
        return Array.AsReadOnly((_workshop.workIds ?? Array.Empty<string>())
            .Where(_id => !string.IsNullOrEmpty(_id) && works.ContainsKey(_id))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(_id => _id, StringComparer.Ordinal)
            .Select(_id => works[_id])
            .ToArray());
    }

    // 작업장에서 이 입력 화물을 처리하는 작업. 한 작업장 안에서 입력 화물은 작업 하나에만 대응한다(검증).
    internal bool TryGetWorkFor(TrainventoryWorkshopData _workshop, string _inputPieceId, out TrainventoryWorkData _work)
    {
        foreach (var work in WorksOf(_workshop))
        {
            if (string.Equals(work.inputPieceId, _inputPieceId, StringComparison.Ordinal))
            {
                _work = work;
                return true;
            }
        }

        _work = null;
        return false;
    }

    // 입력 화물 하나의 작업장 수수료 = 올림(작업 비용 × costPercent / 100) + 작업 시간 × feePerHour + extraCost.
    internal bool TryGetWagonProcess(string _id, out TrainventoryWagonProcessData _process)
    {
        _process = null;
        return !string.IsNullOrEmpty(_id) && wagonProcesses.TryGetValue(_id, out _process);
    }

    // type 문자열과 enum 이름을 대조한다. 숫자 문자열·알 수 없는 값은 false이고 검증에서 오류로 보고된다.
    internal static bool TryGetWagonProcessType(TrainventoryWagonProcessData _process, out TrainventoryWagonProcessType _type)
    {
        _type = default;
        return _process != null && !string.IsNullOrEmpty(_process.type) && !char.IsDigit(_process.type[0]) &&
            Enum.TryParse(_process.type, false, out _type) && Enum.IsDefined(typeof(TrainventoryWagonProcessType), _type);
    }

    internal static long WorkFee(TrainventoryWorkshopData _workshop, TrainventoryWorkData _work)
    {
        long scaled = checked((_work.cost * _workshop.costPercent + 99) / 100);
        return checked(scaled + _work.workHours * _workshop.feePerHour + _workshop.extraCost);
    }

    // type 문자열과 enum 이름을 대조한다. 숫자 문자열·알 수 없는 값은 false이고 검증에서 오류로 보고된다.
    internal static bool TryGetWorkshopType(TrainventoryWorkshopData _workshop, out TrainventoryWorkshopType _type)
    {
        _type = default;
        if (_workshop == null || string.IsNullOrEmpty(_workshop.type) || char.IsDigit(_workshop.type[0]))
        {
            return false;
        }

        return Enum.TryParse(_workshop.type, out _type) && Enum.IsDefined(typeof(TrainventoryWorkshopType), _type);
    }

    internal IReadOnlyList<PuzzleSynergyRuleData> SynergiesFor(PuzzleSynergyScope _scope)
    {
        string scope = _scope.ToString();
        return Array.AsReadOnly(SynergyRules.Where(rule => rule.scope == scope ||
            rule.scope == nameof(PuzzleSynergyScope.Both)).ToArray());
    }

    // 사슬의 첫 해금 id. 없으면 빈 문자열.
    public string FirstUpgradeId
    {
        get
        {
            return Gameplay.sequence == null ? string.Empty : Gameplay.sequence.firstUpgrade ?? string.Empty;
        }
    }
    // UI 등에 노출하는 해금 목록.
    public IReadOnlyList<UpgradeData> Upgrades { get; }
    public IReadOnlyList<SceneLinkData> Scenes
    {
        get
        {
            return Flow.scenes ?? Array.Empty<SceneLinkData>();
        }
    }

    public static TableManager Initialize()
    {
        return Instance;
    }

    // 오류를 모두 보고한 뒤, 필수 데이터를 사용하는 기능만 명시적으로 초기화를 거부한다.
    public TableManager RequireValid()
    {
        if (!IsValid)
        {
            throw new InvalidOperationException("게임 테이블이 올바르지 않습니다. 먼저 출력된 테이블 오류를 수정하세요.");
        }
        return this;
    }

    public BasicNumberData BasicNumber(string _id) => Find(basicNumbers, _id, "BasicDataTableData.numbers");
    public BasicTextData BasicText(string _id) => Find(basicTexts, _id, "BasicDataTableData.texts");
    public BasicColorData BasicColor(string _id) => Find(basicColors, _id, "BasicDataTableData.colors");
    public bool HasBasicNumber(string _id) => basicNumbers.ContainsKey(_id);
    public bool HasBasicText(string _id) => basicTexts.ContainsKey(_id);
    public bool HasBasicColor(string _id) => basicColors.ContainsKey(_id);

    // 빚 일정 행. 런은 DefaultDebtSchedule 하나를 쓰고, 난이도 변형은 다른 행으로 만든다.
    public TrainventoryDebtScheduleData DebtSchedule(string _id)
    {
        return Find(debtSchedules, _id, "빚 일정");
    }
    public TrainventoryDebtScheduleData DefaultDebtSchedule => DebtSchedule(Debt.defaultScheduleId);

    public UpgradeData Upgrade(string _id)
    {
        return Find(upgrades, _id, "해금");
    }
    public SceneLinkData Scene(string _scene)
    {
        return Find(scenes, _scene, "씬 진행");
    }
    public PuzzlePieceData Piece(string _id)
    {
        return Find(pieces, _id, "퍼즐 조각");
    }
    public bool TryGetPiece(string _id, out PuzzlePieceData _piece)
    {
        if (!string.IsNullOrEmpty(_id) && pieces.TryGetValue(_id, out _piece))
        {
            return true;
        }
        _piece = null;
        return false;
    }

    internal bool TryGetAnimalBreeding(string _pieceId, out PuzzleAnimalBreedingData _rule)
    {
        return animalBreeding.TryGetValue(_pieceId, out _rule);
    }

    internal bool TryGetCombination(string _id, out PuzzleCombinationRuleData _rule)
    {
        if (!string.IsNullOrEmpty(_id) && combinations.TryGetValue(_id, out _rule))
        {
            return true;
        }

        _rule = null;
        return false;
    }

    // 품목이 입력으로 참여하는 조합 규칙. id 오름차순이라 배열 순서에 의존하지 않는다.
    internal IReadOnlyList<PuzzleCombinationRuleData> CombinationsWith(string _pieceId)
    {
        if (!string.IsNullOrEmpty(_pieceId) && combinationsByPiece.TryGetValue(_pieceId, out var list))
        {
            return list;
        }

        return Array.Empty<PuzzleCombinationRuleData>();
    }

    // 조합 결과로만 나오는 품목. 입력 목록에 없으므로 재조합되지 않는다.
    internal bool IsCombinationResult(string _pieceId)
    {
        return !string.IsNullOrEmpty(_pieceId) && combinationResults.Contains(_pieceId);
    }

    // 두 품목 사이에 적용되는 조합 규칙. 첫 품목을 자리를 이어받는 입력으로 보는 방향과
    // 반대 방향을 모두 검사하므로 호출자의 품목 순서와 무관하게 같은 규칙을 찾는다.
    internal bool TryGetCombinationBetween(string _firstPieceId, string _secondPieceId,
        out PuzzleCombinationRuleData _rule, out bool _firstIsSource)
    {
        _rule = null;
        _firstIsSource = false;
        if (string.IsNullOrEmpty(_firstPieceId) || string.IsNullOrEmpty(_secondPieceId) ||
            string.Equals(_firstPieceId, _secondPieceId, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var candidate in CombinationsWith(_firstPieceId))
        {
            bool forward = string.Equals(candidate.sourcePieceId, _firstPieceId, StringComparison.Ordinal) &&
                string.Equals(candidate.partnerPieceId, _secondPieceId, StringComparison.Ordinal);
            bool backward = string.Equals(candidate.partnerPieceId, _firstPieceId, StringComparison.Ordinal) &&
                string.Equals(candidate.sourcePieceId, _secondPieceId, StringComparison.Ordinal);
            if (!forward && !backward)
            {
                continue;
            }

            _rule = candidate;
            _firstIsSource = forward;
            return true;
        }

        return false;
    }

    // 입력 품목별 역방향 색인. 한 규칙의 두 입력은 서로 다른 품목이므로 같은 규칙이 두 번 들어가지 않는다.
    static Dictionary<string, List<PuzzleCombinationRuleData>> IndexCombinationsByPiece(
        Dictionary<string, PuzzleCombinationRuleData> _rules)
    {
        var result = new Dictionary<string, List<PuzzleCombinationRuleData>>(StringComparer.Ordinal);
        foreach (var rule in _rules.Values.OrderBy(_entry => _entry.id, StringComparer.Ordinal))
        {
            foreach (string pieceId in new[] { rule.sourcePieceId, rule.partnerPieceId })
            {
                if (string.IsNullOrEmpty(pieceId))
                {
                    continue;
                }
                if (!result.TryGetValue(pieceId, out var list))
                {
                    list = new List<PuzzleCombinationRuleData>();
                    result.Add(pieceId, list);
                }
                if (!list.Contains(rule))
                {
                    list.Add(rule);
                }
            }
        }
        return result;
    }

    internal bool TryGetStockProfile(string _id, out PuzzleMarketStockData _profile)
    {
        _profile = null;
        return !string.IsNullOrWhiteSpace(_id) && stockProfiles.TryGetValue(_id, out _profile);
    }

    internal PuzzleMarketStockData StockProfile(string _id)
    {
        return Find(stockProfiles, _id, "시장 재고 프로필");
    }

    internal bool TryGetQuestPenalty(string _id, out TrainventoryQuestPenaltyData _penalty)
    {
        _penalty = null;
        return !string.IsNullOrEmpty(_id) && questPenalties.TryGetValue(_id, out _penalty);
    }
    internal TrainventoryQuestPenaltyData QuestPenalty(string _id)
    {
        return Find(questPenalties, _id, "의뢰 패널티");
    }

    internal bool TryGetRunContentSet(string _id, out TrainventoryRunContentSetData _set)
    {
        _set = null;
        return !string.IsNullOrEmpty(_id) && runContentSets.TryGetValue(_id, out _set);
    }
    internal bool TryGetRunRegionTemplate(string _id, out TrainventoryRunRegionTemplateData _template)
    {
        _template = null;
        return !string.IsNullOrEmpty(_id) && runRegionTemplates.TryGetValue(_id, out _template);
    }
    internal bool TryGetRunStationType(string _id, out TrainventoryRunStationTypeData _type)
    {
        _type = null;
        return !string.IsNullOrEmpty(_id) && runStationTypes.TryGetValue(_id, out _type);
    }

    // 소문 종류 행(문구 키·공개 대상의 단일 원본). 꺼진 종류는 null이다.
    internal PuzzleRumorKindRowData RumorKindRow(PuzzleRumorKind _kind)
    {
        return rumorKinds.TryGetValue(_kind, out var row) ? row : null;
    }

    // 런 생성기가 만든 지도·역 데이터로 전역 테이블 세트를 갈아끼운다(피벗 4단계).
    // _sources는 Load의 대체 JSON 경로(편집 도구 검증과 같은 패턴)이고, 나머지 테이블은 Resources 원본을 그대로 쓴다.
    // 생성 결과가 검증을 통과하지 못하면 예외로 막는다(RequireValid와 같은 원칙).
    public static TableManager CreateRunTables(IReadOnlyDictionary<Type, string> _sources)
    {
        var errors = new List<string>();
        var tables = new TableManager(_sources, errors);
        if (!tables.IsValid)
        {
            throw new InvalidOperationException("런 생성 결과 테이블이 올바르지 않습니다.\n" + string.Join("\n", errors));
        }
        return tables;
    }

    // 만들어 둔 런 테이블 세트를 전역 인스턴스로 켠다. 런이 끝나면 Reload()로 원본 로딩으로 돌아간다.
    public static void ActivateRunTables(TableManager _tables)
    {
        instance = _tables ?? throw new ArgumentNullException(nameof(_tables));
    }

    public bool HasCity(string _id)
    {
        return !string.IsNullOrWhiteSpace(_id) && cities.ContainsKey(_id);
    }
    internal PuzzleCityData CityPrice(string _cityId)
    {
        return Find(cities, _cityId, "도시");
    }
    public IReadOnlyList<PuzzleStartingPlacementData> MarketStartingPlacements(string _cityId)
    {
        return SortStartingPlacements(Find(cities, _cityId, "도시").market);
    }
    // 출발 도시→도착 도시의 2중 색인. 방향이 다른 노선은 따로 보관하고, 중복 행은 GameTableRules가 오류로 보고한다.
    static Dictionary<string, Dictionary<string, PuzzleRouteData>> IndexRoutes(PuzzleRouteData[] _routes)
    {
        var result = new Dictionary<string, Dictionary<string, PuzzleRouteData>>(StringComparer.Ordinal);
        foreach (var route in _routes ?? Array.Empty<PuzzleRouteData>())
        {
            if (route == null || string.IsNullOrEmpty(route.fromCityId) || string.IsNullOrEmpty(route.toCityId))
            {
                continue;
            }
            if (!result.TryGetValue(route.fromCityId, out var targets))
            {
                targets = new Dictionary<string, PuzzleRouteData>(StringComparer.Ordinal);
                result.Add(route.fromCityId, targets);
            }
            targets.TryAdd(route.toCityId, route);
        }
        return result;
    }

    static Dictionary<string, IReadOnlyList<PuzzleRouteData>> IndexRoutesFrom(
        Dictionary<string, Dictionary<string, PuzzleRouteData>> _routes)
    {
        var result = new Dictionary<string, IReadOnlyList<PuzzleRouteData>>(StringComparer.Ordinal);
        foreach (var pair in _routes)
        {
            var sorted = pair.Value.Values
                .OrderBy(route => route.toCityId, StringComparer.Ordinal)
                .ToArray();
            result.Add(pair.Key, Array.AsReadOnly(sorted));
        }
        return result;
    }

    internal bool TryGetRoute(string _fromCityId, string _toCityId, out PuzzleRouteData _route)
    {
        if (!string.IsNullOrEmpty(_fromCityId) && !string.IsNullOrEmpty(_toCityId) &&
            routes.TryGetValue(_fromCityId, out var targets) && targets.TryGetValue(_toCityId, out _route))
        {
            return true;
        }

        _route = null;
        return false;
    }

    internal bool HasRoute(string _fromCityId, string _toCityId)
    {
        return TryGetRoute(_fromCityId, _toCityId, out _);
    }

    internal IReadOnlyList<PuzzleRouteData> RoutesFrom(string _cityId)
    {
        if (!string.IsNullOrEmpty(_cityId) && routesFrom.TryGetValue(_cityId, out var list))
        {
            return list;
        }

        return Array.Empty<PuzzleRouteData>();
    }

    public bool TryGetScene(string _scene, out SceneLinkData _link)
    {
        if (!string.IsNullOrEmpty(_scene) && scenes.TryGetValue(_scene, out _link))
        {
            return true;
        }
        _link = null;
        return false;
    }
    public bool TryGetUpgrade(string _id, out UpgradeData _upgrade)
    {
        if (!string.IsNullOrEmpty(_id) && upgrades.TryGetValue(_id, out _upgrade))
        {
            return true;
        }
        _upgrade = null;
        return false;
    }

    // nextScene 미참조 등 진행 경로를 따라갈 때 쓰는 빈 값 안전 조회.
    public string NextSceneOf(string _scene)
    {
        return TryGetScene(_scene, out var link) ? link.nextScene ?? string.Empty : string.Empty;
    }
    public string RestartSceneOf(string _scene)
    {
        return TryGetScene(_scene, out var link) ? string.IsNullOrEmpty(link.restartScene) ? link.scene : link.restartScene : _scene;
    }

    // 모르는 키면 기본값으로 조용히 동작하지 않고 예외로 막는다.
    static T Find<T>(Dictionary<string, T> _index, string _id, string _table) where T : class
    {
        if (!string.IsNullOrEmpty(_id) && _index.TryGetValue(_id, out var value))
        {
            return value;
        }
        throw new KeyNotFoundException($"{_table} 테이블에 '{_id}' 키가 없습니다.");
    }

    static T Load<T>(ref bool _valid, IReadOnlyDictionary<Type, string> _sources = null) where T : class, new()
    {
        string path = RESOURCE_FOLDER + typeof(T).Name;
        var asset = Resources.Load<TextAsset>(path);
        if (!asset)
        {
            Debug.LogError($"테이블 누락: Resources/{path}.json");
            _valid = false;
            return new T();
        }
        try
        {
            string json = asset.text;
#if UNITY_EDITOR
            // 편집 도구의 연속 실행도 에셋 자동 새로고침 전 최신 원본을 읽는다.
            string diskPath = EditorAssetPath<T>();
            if (System.IO.File.Exists(diskPath))
            {
                json = System.IO.File.ReadAllText(diskPath);
            }
#endif
            if (_sources != null && _sources.TryGetValue(typeof(T), out var source))
            {
                json = source;
            }
            var table = JsonUtility.FromJson<T>(json);
            if (table != null)
            {
                return table;
            }
            Debug.LogError($"테이블 내용이 null입니다: {path}");
        }
        catch (Exception error) when (error is ArgumentException || error is System.IO.IOException || error is UnauthorizedAccessException)
        {
            Debug.LogError($"테이블 읽기 실패: {path}: {error.Message}");
        }
        _valid = false;
        return new T();
    }

    // 기존 데이터를 수정하는 테스트는 전후에 호출해 다음 테스트로 변경을 전파하지 않는다.
    public static void Reload()
    {
        instance = null;
        baseInstance = null;
    }

#if UNITY_EDITOR
    public static T ReadSourceForAuthoring<T>() where T : class, new()
    {
        bool loaded = true;
        var data = Load<T>(ref loaded);
        if (!loaded)
        {
            throw new InvalidOperationException("테이블 원본을 읽을 수 없습니다: " + typeof(T).Name);
        }
        return data;
    }

    // 저장 전 초안 검증. 지정한 테이블은 주어진 JSON으로 읽고, 오류는 콘솔 대신 목록으로 돌려준다.
    public static List<string> ValidateSources(IReadOnlyDictionary<Type, string> _sources)
    {
        return ValidateSourceIssues(_sources).Select(_issue => _issue.Path == "Tables" ? _issue.Message : _issue.ToString()).ToList();
    }

    public static List<GameTableIssue> ValidateSourceIssues(IReadOnlyDictionary<Type, string> _sources)
    {
        var errors = new List<string>();
        var issues = new List<GameTableIssue>();
        try
        {
            var tables = new TableManager(_sources, errors, issues);
            if (!tables.IsValid && errors.Count == 0)
            {
                issues.Add(new GameTableIssue("Tables", "테이블 원본을 읽지 못했습니다. 콘솔을 확인하세요."));
            }
        }
        catch (Exception exception)
        {
            issues.Add(new GameTableIssue("Tables", "검증 중 예외: " + exception.Message));
        }
        return issues;
    }

    public static string EditorAssetPath<T>()
    {
        return "Assets/Resources/" + RESOURCE_FOLDER + typeof(T).Name + ".json";
    }
    public static void ReloadAfterTableEdit()
    {
        Reload();
        Initialize();
    }
#endif

    // Enter Play Mode Options로 도메인 리로드를 꺼도 정적 상태는 매 실행 초기화된다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStaticState()
    {
        instance = null;
        baseInstance = null;
    }
}
