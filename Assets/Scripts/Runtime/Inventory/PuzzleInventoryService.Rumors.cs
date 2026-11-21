using System;
using System.Collections.Generic;
using System.Linq;

// 도착 자동 소문(로그라이크 피벗 6단계·계획 6장·10장). 술집을 없애 소문은 역에 도착할 때마다 자동으로 하나 늘어난다.
// 소문 종류는 테이블 행(PuzzleRumorTableData.kinds)이 정한다(5장 확장성 원칙). 이 파일은 그 행이 공개하는 정보로
// 후보를 만들고, 후보가 남은 종류 중에서 하나를 균등하게 고른 뒤 그 종류 안에서 대상 하나를 균등하게 고른다.
// 시세 소문만 보정이 큰 쪽을 우선한다. 후보가 없으면 소문을 얻지 않고, 대기는 도착이 아니므로 소문을 치지 않는다.
// 모든 추첨은 런 시드에서 이어 받는 rumorRandom을 쓴다(같은 시드 = 같은 소문 순서).
public sealed partial class PuzzleInventoryService
{
    // 역 도착 한 번의 소문 추첨(계획 6장). 종류 균등 → 종류 안에서 대상 균등(시세는 큰 보정 우선).
    internal void DrawArrivalRumor()
    {
        if (RunStatus != PuzzleRunStatus.InProgress)
        {
            return;
        }
        var candidatesByKind = CollectArrivalRumorCandidates();
        if (candidatesByKind.Count == 0)
        {
            return;
        }

        // Dictionary 순서에 의존하지 않고 종류 순서로 고른다(재현성).
        var kinds = candidatesByKind.Keys.OrderBy(_kind => _kind).ToArray();
        var kind = kinds[rumorRandom.Next(kinds.Length)];
        var candidates = candidatesByKind[kind];
        if (kind == PuzzleRumorKind.Price)
        {
            candidates = HighestPriceOffsets(candidates);
        }
        var selected = candidates[rumorRandom.Next(candidates.Count)];
        RecordRumor(selected, Presentation.TavernRumor(selected));
    }

    // 런 시작 시 화차고 진열 소문 1건을 확정으로 지급한다(초반 화차 엔진 설계 방향 제시).
    internal void DrawInitialWagonShopRumor()
    {
        if (RunStatus != PuzzleRunStatus.InProgress || tables == null)
        {
            return;
        }
        var candidates = new List<PuzzleRumorCandidate>();
        CollectWagonShopCandidates(candidates);
        var sorted = PuzzleRumorCandidate.SortDistinct(candidates)
            .Where(_candidate => !string.Equals(_candidate.CityId, CurrentCityId, StringComparison.Ordinal) &&
                !HeardRumorAbout(_candidate))
            .OrderBy(_candidate => CityDepthOf(_candidate.CityId))
            .ToList();
        if (sorted.Count == 0)
        {
            return;
        }
        int minDepth = CityDepthOf(sorted[0].CityId);
        var nearestGroup = sorted.Where(_candidate => CityDepthOf(_candidate.CityId) == minDepth).ToList();
        var selected = nearestGroup[rumorRandom.Next(nearestGroup.Count)];
        RecordRumor(selected, Presentation.TavernRumor(selected));
    }

    // 켜진 소문 종류 행별로 추첨 가능한 후보를 묶는다. 후보가 남은 종류만 추첨에 참여한다(6장).
    Dictionary<PuzzleRumorKind, List<PuzzleRumorCandidate>> CollectArrivalRumorCandidates()
    {
        var byKind = new Dictionary<PuzzleRumorKind, List<PuzzleRumorCandidate>>();
        foreach (var row in tables.RumorKinds)
        {
            if (!PuzzleRumorKindIds.TryParse(row.reveals, out var kind) || byKind.ContainsKey(kind))
            {
                continue;
            }
            var candidates = CollectRumorFacts(kind, row).Where(_candidate => !IsRumorInformationKnown(_candidate)).ToList();
            if (candidates.Count > 0)
            {
                byKind[kind] = candidates;
            }
        }
        return byKind;
    }

    // 종류별 후보. 여기는 그 종류가 말할 수 있는 정보만 나열하고, 아는지 여부는 IsRumorInformationKnown이 가린다.
    IEnumerable<PuzzleRumorCandidate> CollectRumorFacts(PuzzleRumorKind _kind, PuzzleRumorKindRowData _row)
    {
        var candidates = new List<PuzzleRumorCandidate>();
        switch (_kind)
        {
            case PuzzleRumorKind.StationType: CollectStationTypeCandidates(candidates); break;
            case PuzzleRumorKind.RareDemand: CollectRareCandidates(candidates); break;
            case PuzzleRumorKind.Wagon: CollectWagonShopCandidates(candidates); break;
            case PuzzleRumorKind.Price: CollectPriceCandidates(candidates, _row); break;
            case PuzzleRumorKind.Specialty: CollectSpecialtyCandidates(candidates); break;
            case PuzzleRumorKind.Action: CollectActionCandidates(candidates); break;
            case PuzzleRumorKind.Preference: CollectPreferenceCandidates(candidates); break;
        }
        return PuzzleRumorCandidate.SortDistinct(candidates);
    }

    // 후보 자격(계획 6장). 지금 역과 그 이웃(이미 보이는 역)·방문한 역은 대상이 아니고, 5단계 정보 공개 판정에서
    // 이미 아는 정보도 대상이 아니다. 마지막으로, 같은 소문을 재생 주기 안에 들었으면 다시 말하지 않는다.
    bool IsRumorInformationKnown(PuzzleRumorCandidate _candidate)
    {
        if (string.Equals(_candidate.CityId, CurrentCityId, StringComparison.Ordinal) ||
            HasVisitedCity(_candidate.CityId) || IsCityNeighbor(_candidate.CityId) ||
            HeardRumorAbout(_candidate) || HasFreshRumorForCity(_candidate.CityId))
        {
            return true;
        }

        switch (_candidate.Kind)
        {
            case PuzzleRumorKind.StationType:
            case PuzzleRumorKind.Action: return IsStationTypeKnown(_candidate.CityId);
            case PuzzleRumorKind.RareDemand: return IsRareDemandKnown(_candidate.CityId);
            case PuzzleRumorKind.Wagon: return IsWagonShopKnown(_candidate.CityId);
            // 시세·선호·특산 소문은 모두 한 태그의 거래 값을 짚는다. 그 태그의 시세를 알면 이미 아는 소문이다.
            case PuzzleRumorKind.Price:
            case PuzzleRumorKind.Preference:
            case PuzzleRumorKind.Specialty: return IsPriceKnown(_candidate.CityId, _candidate.Tag);
            default: return false;
        }
    }

    // 이미 같은 소문을 들은 항목은 후보에서 뺀다. 종류·역·태그·품목·화차·역 타입이 모두 같아야 같은 소문이다.
    bool HeardRumorAbout(PuzzleRumorCandidate _candidate)
    {
        return tavernRumors.Any(_rumor => _rumor.Kind == _candidate.Kind &&
            string.Equals(_rumor.TargetCityId, _candidate.CityId, StringComparison.Ordinal) &&
            string.Equals(_rumor.Tag, _candidate.Tag, StringComparison.Ordinal) &&
            string.Equals(_rumor.ItemId, _candidate.ItemId, StringComparison.Ordinal) &&
            string.Equals(_rumor.WagonProductId, _candidate.WagonProductId, StringComparison.Ordinal) &&
            string.Equals(_rumor.StationTypeId, _candidate.StationTypeId, StringComparison.Ordinal));
    }

    // 역 타입 소문(6장): 시설(화차고·도축장·정제소)이 있는 역. 일반역은 말할 것이 없다.
    void CollectStationTypeCandidates(List<PuzzleRumorCandidate> _candidates)
    {
        foreach (var city in tables.Cities)
        {
            var type = StationTypeRowOf(city.id);
            if (type == null || !HasStationFacility(type))
            {
                continue;
            }
            _candidates.Add(new PuzzleRumorCandidate(PuzzleRumorKind.StationType, city.id, _stationTypeId: type.id));
        }
    }

    // 시장만 있는 일반역인지. 역 타입 행의 시설(작업장·화차고 진열)이 그 역 타입의 내용이다.
    static bool HasStationFacility(TrainventoryRunStationTypeData _type)
    {
        return _type != null && (_type.wagonShopStock ||
            (_type.workshopIds ?? Array.Empty<string>()).Any(_id => !string.IsNullOrEmpty(_id)));
    }

    // 희귀 수요 소문: 그 역에서 판매 등급이 희귀(200%)인 태그. 등급 이름이 희귀처럼 보이는 사용자 지정은 포함하지 않는다.
    void CollectRareCandidates(List<PuzzleRumorCandidate> _candidates)
    {
        foreach (var city in tables.Cities)
        {
            if (!city.sellEnabled)
            {
                continue;
            }
            foreach (var rule in city.tagPrices ?? Array.Empty<PuzzleCityTagPriceData>())
            {
                if (rule == null || string.IsNullOrEmpty(rule.tag) ||
                    TableManager.SellGradeKindOf(rule) != PuzzleSellGradeKind.Rare || !HasMarketItem(rule.tag))
                {
                    continue;
                }
                _candidates.Add(new PuzzleRumorCandidate(PuzzleRumorKind.RareDemand, city.id, _tag: rule.tag));
            }
        }
    }

    // 화차 진열 소문(6장): 화차고역의 런 진열 화차. 진열은 런 시작에 고정되므로 소문이 실제와 어긋나지 않는다.
    // 지역을 싣고 오는 특수 화차만 소식거리다. 어디서나 타는 기본 화차는 말하지 않는다.
    void CollectWagonShopCandidates(List<PuzzleRumorCandidate> _candidates)
    {
        foreach (var shop in wagonShops)
        {
            foreach (var product in shop.Value.Where(_product => !string.IsNullOrEmpty(_product.saleRegionId)))
            {
                _candidates.Add(new PuzzleRumorCandidate(PuzzleRumorKind.Wagon, shop.Key, _wagonProductId: product.id));
            }
        }
    }

    // 시세 소문(6장 신규): 역별 가격 보정이 임계(%p, 테이블 행의 minOffsetPercent) 이상 좋은 (역, 태그) 조합.
    // 보정은 런 생성이 고정해 둔 값이고, 같은 역의 다른 태그는 다른 보정을 갖는다(6장 역별 가격).
    void CollectPriceCandidates(List<PuzzleRumorCandidate> _candidates, PuzzleRumorKindRowData _row)
    {
        int threshold = Math.Max(0, _row.minOffsetPercent);
        foreach (var offsetsOfCity in RunTagPriceOffsets)
        {
            if (!tables.HasCity(offsetsOfCity.Key))
            {
                continue;
            }
            foreach (var offset in offsetsOfCity.Value)
            {
                if (offset.Value >= threshold && HasMarketItem(offset.Key))
                {
                    _candidates.Add(new PuzzleRumorCandidate(PuzzleRumorKind.Price, offsetsOfCity.Key, _tag: offset.Key));
                }
            }
        }
    }

    // 시세 소문은 보정이 큰 쪽을 우선한다(계획 6장). 가장 큰 보정과 같은 후보만 남기고 그 안에서 균등 추첨한다.
    List<PuzzleRumorCandidate> HighestPriceOffsets(List<PuzzleRumorCandidate> _candidates)
    {
        int best = _candidates.Max(_candidate => TagPriceOffsetOf(_candidate.CityId, _candidate.Tag));
        return _candidates.Where(_candidate => TagPriceOffsetOf(_candidate.CityId, _candidate.Tag) == best).ToList();
    }

    // 특산 후보는 마을 고정 재고의 품목 중 그 마을의 지역 로테이션에는 없는 품목이다.
    // 구매 배율이 도시 기본 배율보다 낮을 때만 '저렴하게 산다'고 말할 수 있다. (술집 시절 종류·테이블 행이 켜진 경우만 사용)
    void CollectSpecialtyCandidates(List<PuzzleRumorCandidate> _candidates)
    {
        var excluded = new HashSet<string>(
            tables.PuzzleRumor.excludedItemIds ?? Array.Empty<string>(), StringComparer.Ordinal);
        foreach (var city in tables.Cities)
        {
            if (!city.buyEnabled || string.IsNullOrEmpty(city.specialtyTag))
            {
                continue;
            }

            foreach (string itemId in FixedStockItemIds(city.id))
            {
                if (!definitions.TryGetValue(itemId, out var item) || item.ExcludeFromMarket || excluded.Contains(itemId) ||
                    !item.Tags.Contains(city.specialtyTag) || InRegionalStock(city, itemId) ||
                    CityTradeRate(city, item).BuyPercent >= city.buyPercentOfBaseValue)
                {
                    continue;
                }

                _candidates.Add(new PuzzleRumorCandidate(PuzzleRumorKind.Specialty, city.id, itemId, city.specialtyTag));
            }
        }
    }

    // 작업장 소문(술집 시절 종류): 그 역에 있는 작업장 하나. 역 타입 소문이 대신하므로 테이블 행은 꺼 두었다.
    void CollectActionCandidates(List<PuzzleRumorCandidate> _candidates)
    {
        foreach (var city in tables.Cities)
        {
            foreach (var action in tables.WorkshopsOf(city.id))
            {
                _candidates.Add(new PuzzleRumorCandidate(PuzzleRumorKind.Action, city.id, _actionId: action.id));
            }
        }
    }

    // 선호 소문은 고정 지도의 시작 마을 첫 대화용 지정 한 건이었다(술집 시절 종류).
    // 런마다 지도가 달라지므로(4단계) 지정 역이 이번 런에 없으면 만들지 않는다.
    void CollectPreferenceCandidates(List<PuzzleRumorCandidate> _candidates)
    {
        var firstPreference = tables.PuzzleRumor.firstPreference;
        if (firstPreference == null || !tables.HasCity(firstPreference.cityId))
        {
            return;
        }

        var city = tables.CityPrice(firstPreference.cityId);
        if (!city.sellEnabled || !HasMarketItem(firstPreference.tag) ||
            !tables.TryGetCityTagPrice(firstPreference.cityId, firstPreference.tag, out var rule) ||
            TableManager.SellGradeKindOf(rule) != PuzzleSellGradeKind.Expensive)
        {
            return;
        }

        _candidates.Add(new PuzzleRumorCandidate(PuzzleRumorKind.Preference, firstPreference.cityId,
            _tag: firstPreference.tag));
    }

    // 품목이 그 마을의 지역 재고 로테이션에 들어 있으면 지역 공통 물건이라 특산이라 말하지 않는다.
    bool InRegionalStock(PuzzleCityData _city, string _itemId)
    {
        return tables.TryGetStockProfile(_city.regionalStockId, out var profile) &&
            (profile.pieceIds ?? Array.Empty<string>()).Contains(_itemId);
    }

    // 같은 품목이 여러 고정 슬롯에 있어도 후보는 하나다.
    IEnumerable<string> FixedStockItemIds(string _cityId)
    {
        var ids = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var placement in tables.MarketStartingPlacements(_cityId))
        {
            if (seen.Add(placement.pieceId))
            {
                ids.Add(placement.pieceId);
            }
        }

        return ids;
    }

    // 시장에 실릴 수 있는 품목이 하나도 없는 태그는 소문으로 말할 수 없다.
    bool HasMarketItem(string _tag)
    {
        return definitions.Values.Any(_item => !_item.ExcludeFromMarket && _item.Tags.Contains(_tag));
    }

    // 소문은 refreshHours가 지나면 낡아 같은 역의 소문을 다시 들을 수 있다. 그 역의 가장 최근 소문부터 센다.
    // 기록 자체(수첩·지도 표식)는 남고 후보에서만 빠진다.
    bool HasFreshRumorForCity(string _cityId)
    {
        long latest = -1;
        foreach (var rumor in tavernRumors)
        {
            if (string.Equals(rumor.TargetCityId, _cityId, StringComparison.Ordinal) && rumor.RecordedHours > latest)
            {
                latest = rumor.RecordedHours;
            }
        }
        return latest >= 0 && Time.ElapsedHours - latest < tables.PuzzleRumor.refreshHours;
    }

    // 소문 하나를 기록에 남긴다. 정보 공개(Fog)와 지도 표식, 수첩 소문 탭이 모두 이 기록을 읽는다.
    void RecordRumor(PuzzleRumorCandidate _candidate, string _message)
    {
        var rumor = new TavernRumor(_candidate.Kind, _candidate.CityId, CurrentCityId, _message,
            _candidate.ItemId, _candidate.Tag, _candidate.ActionId, Time.ElapsedHours, _candidate.WagonProductId,
            _candidate.StationTypeId);
        tavernRumors.Add(rumor);
        // 이 역에서 들은 가장 최근 소식. 마을 창·지도·수첩이 같은 기록을 읽는다.
        tavernRumorResults[CurrentCityId] = _message;
        GameEvents.RaiseTavernRumorRecorded(this, CurrentCityId, rumor.TargetCityId, _message,
            rumor.RecordedHours, _candidate.Tag, _candidate.Kind, _candidate.ItemId, _candidate.ActionId,
            _candidate.WagonProductId);
    }
}
