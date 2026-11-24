using System;

[Serializable]
public sealed class BasicDataGroupData
{
    public string id;
    public BasicNumberData[] numbers = Array.Empty<BasicNumberData>();
    public BasicTextData[] texts = Array.Empty<BasicTextData>();
    public BasicColorData[] colors = Array.Empty<BasicColorData>();
}

[Serializable]
public sealed class BasicNumberData
{
    public string id;
    public double value = double.NaN;
    public bool whole;
    public bool positive;
}

[Serializable]
public sealed class BasicTextData
{
    public string id, value;
    public int arguments;
}

[Serializable]
public sealed class BasicColorData
{
    public string id;
    public float r = -1f, g = -1f, b = -1f, a = -1f;
}

// 순수 직렬화 항목. 수치는 JSON에 두고 이 파일에는 필드만 둔다.
// 검증 규칙이나 조회 로직을 여기 넣지 않는다(GameTableRules / TableManager).

[Serializable]
public sealed class PlayerData
{
    public float maxHealth;
    public float moveSpeed;
    public int dashCharges;
    public float dashCooldown;
    public float interactRange;
}

// 해금(확장) 효과 한 항목. id로 찾고 nextUpgrade로 다음 해금을 잇는다.
// category는 Presentation이 색·제목의 기준으로 읽는 키이며 EffectCategory 이름과 일치해야 한다.
[Serializable]
public sealed class UpgradeData
{
    public string id, nextUpgrade, displayName, description, category;
}

// 해금 사슬의 시작. 배열 순서에 의존하지 않기 위한 명시적 시작 키.
[Serializable]
public sealed class UpgradeSequenceData
{
    public string firstUpgrade;
}

// 씬 진행 경로 한 행. 씬 이름이 키이며 배열 순서는 의미하지 않는다.
// nextScene이 비어 있으면 최종 씬, restartScene은 사망·재시작 때 로드하는 씬.
[Serializable]
public sealed class SceneLinkData
{
    public string scene, nextScene, restartScene;
}

[Serializable]
public sealed class PuzzlePieceData
{
    public string id, displayName, description, visualKey;
    public int baseValue = -1;
    // 아이콘 표시 크기(칸 단위). 0 이하면 외접 사각형 크기를 쓴다. 삐져나오는 이미지를 조정한다.
    public float iconWidth = -1, iconHeight = -1;
    // 아이콘 중심을 외접 사각형 중심에서 칸 단위로 어긋나게 옮긴다.
    public float iconOffsetX, iconOffsetY;
    public string[] tags = Array.Empty<string>();
    // null은 미이행 데이터 오류, 빈 배열은 가치 시너지 없음이다.
    public PuzzlePieceSynergyData[] synergyEffects;
    public PuzzlePiecePreservationData preservationEffect;
    // 누락된 슬롯 수를 검증에서 거부하기 위한 값이다.
    public int slotCount = -1;
    // 내구도 시작값. 누락이 정상값으로 위장되지 않도록 검증용 값으로 둔다.
    public int durability = -1;
    public bool excludeFromMarket;
    // 개조 커버리지 검사에서 명시적으로 제외하는 기계 품목. 예외는 반드시 이 플래그로 선언한다.
    public bool exemptFromModification;
    public string adultPieceId, growthDescription;
    public int growthHours, growthBlockedHours;
    public int shelfLifeHours;
    public PuzzleCellData[] cells = Array.Empty<PuzzleCellData>();
}

[Serializable]
public sealed class PuzzleCellData
{
    // 필드 누락을 유효한 0과 구분하기 위한 검증용 값이다.
    public int x = -1;
    public int y = -1;
    public string north, east, south, west;
}

[Serializable]
public sealed class PuzzleTagPresentationData
{
    public string id, displayName;
    public float r = -1, g = -1, b = -1, a = -1;
}

[Serializable]
public sealed class PuzzlePieceSynergyData
{
    public string ruleId;
    public bool target, source;
}

[Serializable]
public sealed class PuzzlePiecePreservationData
{
    public bool enabled;
    public int reductionPercent = -1;
}

[Serializable]
public sealed class PuzzleRegionData
{
    public string id, displayName;
    public string[] specialtyTags = Array.Empty<string>();
    public int mapLabelPriority = -1;
    public string[] productionTags = Array.Empty<string>();
    public int pricePercent = -1;
    public bool tradeHub;
}

[Serializable]
public sealed class PuzzleCityData
{
    public string id, displayName, regionId;
    public int mapLabelImportance = -1;
    // 대표 생산품의 태그. 넓은 분류(Food)가 아닌 Grain/Fish처럼 생산지를 구분하는 키다.
    public string specialtyTag;
    public bool buyEnabled, sellEnabled;
    // 태그별 규칙이 없을 때 이 도시의 모든 아이템에 적용하는 명시적 기본 비율이다.
    public int buyPercentOfBaseValue = -1, sellPercentOfFinalValue = -1;
    public PuzzleCityTagPriceData[] tagPrices = Array.Empty<PuzzleCityTagPriceData>();
    public PuzzleBoardData market;
    public string generalStockId, regionalStockId;
    // 이 역에 있는 작업장(TrainventoryWorkshopTableData.workshops[].id). 같은 종류는 하나만 둔다.
    public string[] workshopIds = Array.Empty<string>();
    // 이 역의 화차 시설이 파는 화차 상품(PuzzleTradeTableData.wagonProducts의 id). 역마다 다르다. 비면 화차를 팔지 않는다.
    public string[] wagonProductIds = Array.Empty<string>();
    // 핵심 도시. 전장의 안개 위에서도 처음부터 위치·이름이 보인다(연결 노선은 보이지 않는다).
    public bool landmark;
}

[Serializable]
public sealed class PuzzleMarketStockData
{
    public string id;
    public string[] pieceIds = Array.Empty<string>();
    public PuzzleMarketStockSlotData[] slots = Array.Empty<PuzzleMarketStockSlotData>();
}

[Serializable]
public sealed class PuzzleMarketStockSlotData
{
    public string id;
    public int x = -1, y = -1;
    public int width, height;
}

[Serializable]
public sealed class PuzzleRumorPreferenceData
{
    public string cityId, tag;
}

// 소문 종류 한 행(계획 5장 확장성 원칙·6장). 무엇을 공개하는지(reveals)와 문구 템플릿(textKey)을 이 행이 정한다.
// 새 소문 종류는 행 추가와 PuzzleRumorKindIds 한 줄로 붙인다. enabled를 끄면 후보·문구·표식에서 사라진다.
[Serializable]
public sealed class PuzzleRumorKindRowData
{
    public string id;
    // 이 소문 종류가 공개하는 정보. PuzzleRumorKind의 식별자 문자열과 묶인다(stationType·rare·wagonShop·price 등).
    public string reveals;
    public bool enabled = true;
    // BasicData 문구 키. "{0}"에 대상 역, "{1}"에 공개되는 정보(시설·태그·화차)가 들어간다.
    public string textKey;
    // 시세(price) 소문만 쓰는 보정 임계(%p). 이 값 이상 보정이 좋은 태그만 후보가 된다. 그 외 종류는 쓰지 않는다.
    public int minOffsetPercent;
}

[Serializable]
public sealed class PuzzleBoardData
{
    // 화차의 선택적 표시 이름. 지정한 화차는 번호 대신 이 이름을 제목에 표시한다.
    public string displayName;
    public string description;
    public int width, height;
    // 사용할 수 없는 칸. 빈 목록은 직사각형 전체를 사용한다.
    public PuzzleBoardCellData[] blockedCells = Array.Empty<PuzzleBoardCellData>();
    // 전용 구역. 구역 안 칸에는 그 구역이 받는 화물만 놓인다. 구역 밖 칸은 제한이 없다.
    public PuzzleBoardZoneData[] zones = Array.Empty<PuzzleBoardZoneData>();
    public PuzzleStartingPlacementData[] startingPlacements = Array.Empty<PuzzleStartingPlacementData>();
}

// 보드의 전용 구역(직사각형). allowedTags 중 하나를 가진 화물만 구역 칸에 놓이고, maxPieceCells가 양수면
// 그 칸 수 이하인 화물만 놓인다. 자동 배치(배설·가공 산출물)는 그 화물을 받는 구역을 먼저 채운다.
[Serializable]
public sealed class PuzzleBoardZoneData
{
    public string id, displayName;
    public int x = -1, y = -1, width = -1, height = -1;
    public string[] allowedTags = Array.Empty<string>();
    public int maxPieceCells;
}

// 화차 가공 종류. Convert는 주재료 화물 하나(칸 수 = 단위 수)와 1칸 부재료를 단위마다 정한 수만큼 써서
// 산출물을 단위마다 outputPerUnit개 만든다. Crush는 주재료 태그의 여러 칸 화물 하나를 칸 수만큼의 1칸 산출물로 나눈다.
// Transform은 주재료를 칸 수와 무관하게 한 개로 보고 그 자리에서 산출물로 바꾼다(염장: 물고기 + 소금 → 절인 물고기).
public enum TrainventoryWagonProcessType
{
    Convert,
    Crush,
    Transform
}

// 화차 가공 하나. 재료가 차면 자동으로 시작하고, 시간이 지나면 재료를 없애고 산출물을 같은 객차에 놓는다.
[Serializable]
public sealed class TrainventoryWagonProcessData
{
    public string id, type, displayName, description;
    public string primaryTag;
    public TrainventoryWagonProcessInputData[] inputs = Array.Empty<TrainventoryWagonProcessInputData>();
    public string outputPieceId;
    // Convert: 단위당 산출 개수와 한 묶음 시간.
    public int outputPerUnit = -1;
    public long hours = -1;
    // Crush: 주재료 한 칸당 시간.
    public long hoursPerCell = -1;
    // 재료를 이 전용 구역 안에서만 고른다(텃밭 3×3). 비어 있으면 객차 전체에서 고른다.
    public string materialZoneId;
    // 산출물을 재료였던 칸에 그대로 놓는다(텃밭). 비면 객차 빈칸에 자동으로 놓는다.
    public bool outputAtInputCells;
    // 한 화차에서 동시에 진행하는 묶음 수. 0·1이면 한 묶음만 진행한다(텃밭 3세트).
    public int maxConcurrentSets = 1;
}

// 가공 부재료. tag를 가진 1칸 화물을 단위마다 countPerUnit개 쓴다.
[Serializable]
public sealed class TrainventoryWagonProcessInputData
{
    public string tag;
    public int countPerUnit = -1;
}

[Serializable]
public sealed class PuzzleBoardCellData
{
    public int x = -1, y = -1;
}

[Serializable]
public sealed class PuzzleStartingPlacementData
{
    public string id, pieceId;
    // 누락을 검증에서 거부하기 위한 값이다.
    public int x = -1;
    public int y = -1;
    public int clockwiseTurns = -1;
    // 시장 재입고에서 랜덤 폴리오미노 묶음을 생성할 때 사용하는 런타임 정의(JSON 직렬화 제외).
    [NonSerialized] internal PuzzleItemDefinition runtimeDefinition;
}

internal enum PuzzleSynergyRange
{
    Adjacent,
    Board
}

// 태그 행의 판매 등급 분류. 등급 ID로 해석하며, 판매 등급이 없는 임의 배율은 Custom이다.
// 표시·분석의 흔함/귀함/희귀 판정은 이 분류가 단일 기준이다.
internal enum PuzzleSellGradeKind
{
    Common,
    Normal,
    Expensive,
    Rare,
    Custom
}

[Serializable]
public sealed class PuzzleSynergyRuleData
{
    public string id, targetTag, excludedTargetTag, neighborTag, excludedNeighborTag, scope;
    public string spatialRange;
    public int multiplierPercent;
    // 공통 목록 설명과 역할별 툴팁 설명. 문구 원본은 이 테이블에 둔다.
    public string description;
    public string targetDescription, sourceDescription;
    // 기존 작성 데이터의 표시 태그를 보존한다. 런타임 설명은 품목의 선택 역할을 따른다.
    public string descriptionTag;
}

[Serializable]
public sealed class PuzzleFreshnessData
{
    public string refrigerationTag;
    // 기존 품목의 명시적 이행에만 쓰는 원본 값. 런타임은 품목의 preservationEffect만 읽는다.
    public int refrigerationReductionPercent = -1;
    public int wagonRefrigerationReductionPercent = -1;
    public int saltPreservationReductionPercent = -1;
}

[Serializable]
public sealed class PuzzleAnimalSynergyData
{
    public string animalTag, wasteTag, grainTag, wastePieceId, wasteDescription;
    public int wasteIntervalHours, wasteCountPerAnimal, breedingHours;
    // 출산·배설이 끝나기 직전 산출물을 놓을 자리가 없을 때 대기하는 시간. 동물 규칙 전체가 공유하는 값이다.
    public int completionHoldHours;
    // 소·송아지가 같은 객차의 곡물을 섭취하는 규칙의 공통 원본. 곡물 태그(grainTag)로 대상 품목을 찾고,
    // feedIntervalHours마다 하나를 소비한다. breedingFeedReductionHours는 번식, growthFeedReductionHours는 성장 단축량이다.
    public int feedIntervalHours, breedingFeedReductionHours, growthFeedReductionHours;
    public string breedingFeedDescription, growthFeedDescription;
    public PuzzleAnimalBreedingData[] breeding = Array.Empty<PuzzleAnimalBreedingData>();
}

[Serializable]
public sealed class PuzzleAnimalBreedingData
{
    public string parentPieceId, offspringPieceId, description;
    public int offspringCount;
}

// 인접 조합 한 규칙. 입력 두 품목은 서로 달라야 하고 보드에서 어느 쪽에 있어도 같은 쌍으로 본다.
// sourcePieceId는 결과의 자리·모양·회전을 이어받는 입력, partnerPieceId는 함께 소모되는 입력이다.
// 결과의 기본 유통기한은 resultPieceId 품목의 shelfLifeHours를 쓴다.
[Serializable]
public sealed class PuzzleCombinationRuleData
{
    public string id, sourcePieceId, partnerPieceId, resultPieceId, description;
    // 누락이 0이라는 정상값으로 위장되지 않도록 하는 검증용 값이다.
    public int requiredHours = -1;
}

[Serializable]
public sealed class PuzzleCityTagPriceData
{
    public string tag;
    // 도시 안에서 고유해야 하며, 여러 태그가 맞으면 가장 큰 값의 규칙 하나를 쓴다.
    public int priority = -1;
    public int buyPercent = -1;
    // 판매 등급 참조. 지정하면 판매 배율은 PuzzleTableData.sellGrades의 단일 원본에서 해결하고 sellPercent는 비워 둔다.
    // 판매 등급이 없는 임의 배율만 sellPercent에 직접 쓴다. 등급과 수치를 함께 저장하면 테이블 오류다.
    public string sellGradeId;
    // 사용자 지정 판매 배율. sellGradeId가 비어 있을 때만 유효하다.
    public int sellPercent = -1;
}

// 판매 등급과 그 배율의 단일 원본. 도시 행은 id로 참조하고 수치는 여기에만 둔다.
[Serializable]
public sealed class PuzzleSellGradeData
{
    public string id;
    // 도시 기본 배율에 (sellPercent - 100)을 더한다.
    public int sellPercent = -1;
}

// 작업장의 동작 방식. 테이블의 type 문자열과 이름이 같아야 한다.
// Butchery·Refining: 입력을 없애고 산출물을 새로 만든다. Modification: 같은 모양의 품목으로 정의만 바꾼다(모드 선택).
public enum TrainventoryWorkshopType
{
    Butchery,
    Modification,
    Refining
}

// 작업 하나(WorksData). 입력 화물 하나를 workHours 뒤 산출물 outputCount개로 바꾸고 cost를 받는다.
// 실제 수수료와 시간은 작업장 계수를 거친다(TableManager.WorkFee).
[Serializable]
public sealed class TrainventoryWorkData
{
    public string id, displayName, description;
    public string inputPieceId;
    public long workHours = -1;
    public string outputPieceId;
    public int outputCount = -1;
    public long cost = -1;
}

// 작업장. 역은 PuzzleCityData.workshopIds로 작업장을 가진다. 작업장은 type 동작으로 workIds의 작업을 처리한다.
// 수수료 = 올림(작업 비용 × costPercent / 100) + 작업 시간 × feePerHour + extraCost (입력 화물 하나당).
[Serializable]
public sealed class TrainventoryWorkshopData
{
    public string id, type, title, description;
    public PuzzleBoardData board;
    public string[] workIds = Array.Empty<string>();
    public int costPercent = -1;
    public long feePerHour = -1;
    public long extraCost = -1;
}

// 한 방향 노선. fromCityId에서 toCityId로 떠날 때의 비용이고 반대 방향은 별개 행이다.
[Serializable]
public sealed class PuzzleRouteData
{
    public string fromCityId, toCityId;
    // 노선 거리. 운임의 거리 항(거리 × costPerDistance)과 의뢰 보상·후보 범위, 최단 경로 동률 판정에 쓴다. 이동은 노선과 무관하게 1턴이다.
    public int distance = -1;
    // 고정 지도 좌표의 폴라인. x,y 쌍이며 그리기 전용이다. Map Editor의 노선 거리 자동 계산만 선 길이를 쓴다.
    public float[] points = Array.Empty<float>();
    public bool highSpeed;
    // 누락된 값이 0이라는 정상값으로 위장되지 않도록 하는 검증용 값이다.
    public long cost = -1;
}

// 평판이 reputation 이상이면 동시에 maxActiveQuests개까지 진행한다.
[Serializable]
public sealed class TrainventoryQuestReputationData
{
    public int reputation = -1;
    public int maxActiveQuests = -1;
}

public enum TrainventoryQuestPenaltyType
{
    // 수락할 때 보증금을 받고, 성공하면 돌려주며 실패하면 몰수한다.
    Deposit,
    // 실패하면 의뢰를 준 마을의 지역에서 일정 시간 구매가가 오르고 판매가가 내린다.
    RegionTrade
}

[Serializable]
public sealed class TrainventoryQuestPenaltyData
{
    public string id, type, displayName, description;
    // Deposit: 보상 대비 보증금 비율(%).
    public int depositPercentOfReward = -1;
    // RegionTrade: 구매·판매 배율에 더하는 값(%p)과 지속 시간.
    public int buyPercentDelta, sellPercentDelta;
    public int durationHours = -1;
}

// 로그라이크 런 생성 설정의 행 기록(표 클래스는 GameTables.cs, 검증·조회는 GameTableRules / TableManager).
// 런 콘텐츠 세트·지도 생성 파라미터·지역 템플릿·역 타입의 원본이다.
// 실제 지도·역·가격 보정은 매 런 PuzzleRunGenerator가 이 표의 값으로 만들고, 결과는 런 전용 테이블 세트로 공급된다.

// 한 런이 사용하는 콘텐츠. 세트에서 뺀 품목·화차는 각 원본 테이블에 그대로 남는다(D15).
[Serializable]
public sealed class TrainventoryRunContentSetData
{
    public string id, displayName;
    // 이 런이 쓰는 지역 템플릿·역 타입(TrainventoryRunTableData의 행 id).
    public string[] regionTemplateIds = Array.Empty<string>();
    public string[] stationTypeIds = Array.Empty<string>();
    // 시장 진열 품목(PuzzleTableData.pieces의 id). 재고 추첨 후보는 이 목록으로 한정된다.
    public string[] marketPieceIds = Array.Empty<string>();
    // 일반 잡화 재고 프로필(PuzzleTableData.stockProfiles의 id). 모든 역의 일반 슬롯 후보다.
    public string generalStockProfileId;
    // 화차 상품(PuzzleTradeTableData.wagonProducts의 id). 화차고 진열 후보가 된다.
    public string[] wagonProductIds = Array.Empty<string>();
    // 이 런에 있는 작업장(TrainventoryWorkshopTableData.workshops의 id). 역 배치는 역 타입 행이 정한다.
    public string[] workshopIds = Array.Empty<string>();
    // 빚 일정 id(7단계에서 빚 일정 테이블과 함께 채운다). 지금은 비워 둔다.
    public string debtScheduleId;
}

// 육각 연결 지도 생성 파라미터(6장). 코드 상수가 아니라 이 표가 단일 원본이다.
[Serializable]
public sealed class TrainventoryRunMapGenData
{
    // 육각 반지름. 격자 칸 수는 3r(r+1)+1이다.
    public int radius = -1;
    public int minCities = -1, maxCities = -1;
    // 신장 트리를 만든 뒤 남은 이웃 쌍에 간선을 더할 확률(0~1).
    public float extraEdgeChance = -1f;
    // 시작 역(수도권, 뎁스 0)의 역 타입.
    public string startStationTypeId;
    // 역 타입별 보장 개수. 목록에 없는 타입은 0개이고 나머지 역은 시작 역 타입으로 채운다.
    public TrainventoryRunStationCountData[] stationCounts = Array.Empty<TrainventoryRunStationCountData>();
    // 뎁스별 가격 보정: 폭 = min(뎁스 × depthStepPercent, maxDepthPercent)%p, stepUnitPercent%p 단위 균등 추첨.
    public int depthStepPercent = -1, maxDepthPercent = -1, stepUnitPercent = -1;
    // 운임: 기본요금 + 전체 기차 점유 칸 수 × 적재 단가. 노선 거리 요금은 없다(거리 1 통일).
    public int baseFare = -1, cellFare = -1;
    // 화차고역 하나가 런 시작에 진열하는 화차 상품 수(런 동안 고정).
    public int wagonShopStockCount = -1;
    // 생성 역 시장 보드 크기.
    public int marketWidth = -1, marketHeight = -1;
}

// 지도 생성 파라미터의 역 타입별 보장 개수 한 행.
[Serializable]
public sealed class TrainventoryRunStationCountData
{
    public string stationTypeId;
    public int count = -1;
}

// 지역 템플릿(5장). 무엇을 싸게 팔고 비싸게 사는지를 정한다. 지역 추가는 템플릿 행 추가다.
[Serializable]
public sealed class TrainventoryRunRegionTemplateData
{
    public string id, displayName;
    // 런 테이블에서 이 템플릿이 값을 대신하는 PuzzleTableData.regions 행. 옛 지도 UI가 지역 행 id를 읽으므로 id를 유지한다.
    public string targetRegionId;
    // 지역 색(5단계 육각 지도 표시용 메타데이터).
    public float colorR = -1f, colorG = -1f, colorB = -1f, colorA = 1f;
    // 생산 태그. 숙련 대상 태그의 원본이기도 하다.
    public string[] productionTags = Array.Empty<string>();
    // 흔함(구매·판매 모두 싼) 태그. 대표 특산품은 여기서 추첨한다.
    public string[] commonTags = Array.Empty<string>();
    // 귀함(구매·판매 모두 비싼) 태그.
    public string[] expensiveTags = Array.Empty<string>();
    // 희귀(200%) 수요 후보. 귀함 태그 중에서 rareTagCount개를 런마다 추첨해 지역 전체가 같이 요구한다.
    public string[] rareTags = Array.Empty<string>();
    public int rareTagCount = -1;
    // 지역 재고 프로필(PuzzleTableData.stockProfiles의 id). 후보는 콘텐츠 세트의 시장 진열 품목이어야 한다.
    public string stockProfileId;
    // 이 템플릿이 흡수하는 런 이전 지역 행. 지역 특색 화차의 saleRegionId가 이 행을 가리키면 targetRegionId로 고쳐 쓴다.
    // VS에서는 지역을 3+수도권으로 줄였으므로 옛 지역 행(광산·목축 등)의 지역 특색 화차가 판매처를 잃지 않게 한다.
    public string[] absorbedRegionIds = Array.Empty<string>();
    // 역 기본 배율(%). 수도권은 125다(5장 지역 표).
    public int basePricePercent = -1;
    // 집산 여부. true면 대표 특산품·지역 재고 규칙이 면제된다.
    public bool tradeHub;
}

// 역 타입(6장). 모든 역에 시장이 있고, 역 타입은 시장 외에 붙는 시설 하나다. 지역과 상관없이 무작위로 놓인다.
[Serializable]
public sealed class TrainventoryRunStationTypeData
{
    public string id, displayName;
    // 이 역 타입이 가진 시설(작업장 id). 화차고는 자체 시설이라 비어 있다. 비면 시장만 있는 역이다.
    public string[] workshopIds = Array.Empty<string>();
    // 화차고 시설 여부. true면 런 시작에 세트의 화차 상품에서 진열을 추첨해 런 동안 고정한다.
    public bool wagonShopStock;
    // 소문(6단계)이 밝히는 시설 이름. "{0}에 {1}이(가) 있다던데…"의 {1}이며 없으면 displayName을 쓴다.
    public string facilityName;
    // 지도 표식 메타데이터(5단계 육각 지도 UI가 읽는다). markerText는 표식에 쓰는 짧은 글자다.
    public string markerText;
    public float markerR = -1f, markerG = -1f, markerB = -1f, markerA = 1f;
}

// 운송 의뢰 틀. 화물 하나를 받아 최단 이동 시간이 범위 안인 마을로 전달한다.
// 보상 = baseReward + rewardPerCellDistance × 화물 칸 수 × 최단 이동 시간. 도착 시 화물의 실제 가치와 보증금을 함께 지급한다.
// 기한 = 최단 이동 시간 × deadlinePercent / 100(올림) + deadlineExtraHours.
[Serializable]
public sealed class TrainventoryCourierQuestData
{
    public string id, penaltyId;
    public string rewardWagonProductId;
    public string[] pieceIds = Array.Empty<string>();
    public int weight = -1;
    public int minTravelDistance = -1, maxTravelDistance = -1;
    public int baseReward = -1, rewardPerCellDistance = -1;
    public int deadlinePercent = -1, deadlineExtraHours = -1;
    // 완료 숙련 경험치를 받을 태그 후보. 의뢰마다 이 중 하나를 골라 보여 준다. 비우면 화물의 생산 태그,
    // 그것도 없으면 목적지 지역의 생산 태그, 그것도 없으면 전체 숙련 태그에서 고른다.
    public string[] proficiencyTags = Array.Empty<string>();
}
