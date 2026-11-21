using System;
using System.Collections.Generic;
using System.Linq;

// 지도의 정보 공개(로그라이크 피벗 5단계·계획 6장·10장).
// 전장의 안개는 정보 공개 규칙으로 대체됐다. 고지도 덮개·마스킹은 끄고(FogOfWarEnabled),
// 지도 구조(역 위치·간선)·지역 색·뎁스는 처음부터 모두 공개한다. 숨기는 것은 역 타입·시세·희귀 수요·화차고 진열뿐이다.
// 공개 기준은 4곳: 지금 역 / 지금 역의 이웃(간선 1) / 방문한 역 / 소문으로 들은 역.
// 6단계(도착 소문)는 아래 Is*Known 조회에 소문 종류만 잇으면 그대로 공개가 확장된다.
public sealed partial class PuzzleInventoryService
{
    // 전장의 안개: 들른 역(정차·통과)과 그 이웃 역만 보이고, 소문으로 들은 역은 위치만 드러난다.
    internal static bool FogOfWarEnabled => true;

    // 기차로 들른 역. 정차하지 않고 통과한 역도 포함한다(교역 정보 공개 기준인 visitedCities와 별개).
    readonly HashSet<string> exploredCities = new HashSet<string>(StringComparer.Ordinal);
    // 위치를 알게 된 역. 소문으로 알게 된 역은 소문 기록에서 바로 판정한다.
    readonly HashSet<string> locatedCities = new HashSet<string>(StringComparer.Ordinal);
    // 드러난 노선(양방향, 역 ID 오름차순 쌍).
    readonly HashSet<(string First, string Second)> revealedRoutes = new HashSet<(string First, string Second)>();
    // 기차로 실제로 달린 노선(양방향). 지도에서 이 노선만 제 색으로 그리고 주변 안개를 걷는다.
    readonly HashSet<(string First, string Second)> traveledRoutes = new HashSet<(string First, string Second)>();

    void ResetFog()
    {
        exploredCities.Clear();
        locatedCities.Clear();
        revealedRoutes.Clear();
        traveledRoutes.Clear();
        if (!string.IsNullOrEmpty(CurrentCityId))
        {
            exploredCities.Add(CurrentCityId);
        }
    }

    // 노선을 달려 _cityId에 왔다.
    void ExploreCity(string _fromCityId, string _cityId)
    {
        if (!string.IsNullOrEmpty(_cityId))
        {
            exploredCities.Add(_cityId);
        }
        traveledRoutes.Add(RoutePair(_fromCityId, _cityId));
    }

    internal bool IsRouteTraveled(string _fromCityId, string _toCityId)
    {
        return traveledRoutes.Contains(RoutePair(_fromCityId, _toCityId));
    }

    static (string First, string Second) RoutePair(string _a, string _b)
    {
        return string.CompareOrdinal(_a, _b) <= 0 ? (_a, _b) : (_b, _a);
    }

    void RevealRouteTo(string _targetCityId)
    {
        if (!string.IsNullOrEmpty(_targetCityId))
        {
            locatedCities.Add(_targetCityId);
        }
    }

    internal bool IsCityExplored(string _cityId)
    {
        return !string.IsNullOrEmpty(_cityId) && exploredCities.Contains(_cityId);
    }

    // 한쪽 끝을 들른 노선과 드러난 노선만 보인다.
    internal bool IsRouteKnown(string _fromCityId, string _toCityId)
    {
        return tables != null && tables.HasRoute(_fromCityId, _toCityId) &&
            (exploredCities.Contains(_fromCityId) || exploredCities.Contains(_toCityId) ||
             revealedRoutes.Contains(RoutePair(_fromCityId, _toCityId)));
    }

    internal PuzzleMapVisibility CityVisibility(string _cityId)
    {
        if (tables == null || string.IsNullOrEmpty(_cityId) || !tables.HasCity(_cityId))
        {
            return PuzzleMapVisibility.Hidden;
        }
        if (exploredCities.Contains(_cityId) ||
            tables.RoutesFrom(_cityId).Any(_route => exploredCities.Contains(_route.toCityId)))
        {
            return PuzzleMapVisibility.Known;
        }
        return locatedCities.Contains(_cityId) || HasRumorForCity(_cityId)
            ? PuzzleMapVisibility.Located
            : PuzzleMapVisibility.Hidden;
    }

    // 지금 역과 간선 하나로 이어진 역(6장 공개 규칙의 "지금 역의 이웃").
    internal bool IsCityNeighbor(string _cityId)
    {
        return tables != null && !string.IsNullOrEmpty(_cityId) &&
            !string.Equals(_cityId, CurrentCityId, StringComparison.Ordinal) &&
            tables.RoutesFrom(CurrentCityId).Any(_route => string.Equals(_route.toCityId, _cityId, StringComparison.Ordinal));
    }

    // 6장 표: 역 타입은 방문한 역, 지금 역의 이웃, 소문으로 들은 역에서만 안다.
    // 시설을 밝혀 주는 소문은 역 타입(6단계)·작업장·화차고 소문이고, 시세와 희귀 수요는 각각 다른 조회로 공개된다.
    internal bool IsStationTypeKnown(string _cityId)
    {
        return IsCityVisitedOrCurrent(_cityId) || IsCityNeighbor(_cityId) ||
            HasRumorOfKinds(_cityId, PuzzleRumorKind.StationType, PuzzleRumorKind.Action, PuzzleRumorKind.Wagon);
    }

    // 6장 표: 시세(태그별 배율)는 방문한 역, 지금 역의 이웃, 소문으로 들은 태그 하나에서만 안다.
    // 시세 소문(6단계)과 희귀 수요·선호·특산 소문은 태그를 이름으로 꼽으므로 그 태그의 시세를 드러낸다.
    internal bool IsPriceKnown(string _cityId, string _tag)
    {
        return IsCityVisitedOrCurrent(_cityId) || IsCityNeighbor(_cityId) ||
            tavernRumors.Any(_rumor => string.Equals(_rumor.TargetCityId, _cityId, StringComparison.Ordinal) &&
                _rumor.Tag.Length > 0 && string.Equals(_rumor.Tag, _tag, StringComparison.Ordinal));
    }

    // 역의 시세가 하나라도 공개됐는지. 툴팁·렌즈의 역 단위 공개 판정(태그별 상세 판정은 IsPriceKnown).
    internal bool AreCityPricesKnown(string _cityId)
    {
        if (IsCityVisitedOrCurrent(_cityId) || IsCityNeighbor(_cityId))
        {
            return true;
        }
        return CityTagIdsOf(_cityId).Any(_tag => IsPriceKnown(_cityId, _tag));
    }

    // 6장 표: 희귀 수요는 방문한 역, 소문으로 들은 역에서만 안다(이웃만으로는 알 수 없다).
    internal bool IsRareDemandKnown(string _cityId)
    {
        return IsCityVisitedOrCurrent(_cityId) || HasRumorOfKinds(_cityId, PuzzleRumorKind.RareDemand);
    }

    // 6장 표: 화차고 진열은 방문한 화차고, 소문으로 들은 화차고에서만 안다.
    internal bool IsWagonShopKnown(string _cityId)
    {
        return IsCityVisitedOrCurrent(_cityId) || HasRumorOfKinds(_cityId, PuzzleRumorKind.Wagon);
    }

    // 지금 역 또는 방문한 역인지. 공개 판정의 "방문한 역" 조건(현재 역은 항상 포함).
    bool IsCityVisitedOrCurrent(string _cityId)
    {
        return !string.IsNullOrEmpty(_cityId) &&
            (string.Equals(_cityId, CurrentCityId, StringComparison.Ordinal) || HasVisitedCity(_cityId));
    }

    bool HasRumorOfKinds(string _cityId, params PuzzleRumorKind[] _kinds)
    {
        return tavernRumors.Any(_rumor => string.Equals(_rumor.TargetCityId, _cityId, StringComparison.Ordinal) &&
            _kinds.Contains(_rumor.Kind));
    }

    // 그 역 태그 규칙에 등장하는 태그 목록. 시세 공개 판정을 태그별로 묻기 위한 원본 목록이다.
    IEnumerable<string> CityTagIdsOf(string _cityId)
    {
        if (tables == null || !tables.HasCity(_cityId))
        {
            return Array.Empty<string>();
        }
        return (tables.CityPrice(_cityId).tagPrices ?? Array.Empty<PuzzleCityTagPriceData>())
            .Where(_rule => _rule != null && !string.IsNullOrEmpty(_rule.tag))
            .Select(_rule => _rule.tag);
    }
}

internal enum PuzzleMapVisibility
{
    // 지도에 보이지 않는다. 안개 제거(5단계) 이후에는 런에 없는 역.id만 해당한다.
    Hidden,
    // 위치(표식·이름)만 안다. 연결 노선은 보이지 않는다. 안개 제거 이후에는 쓰지 않는다.
    Located,
    // 지도 구조가 공개돼 위치와 연결을 모두 안다(5단계부터 모든 역이 해당).
    Known
}
