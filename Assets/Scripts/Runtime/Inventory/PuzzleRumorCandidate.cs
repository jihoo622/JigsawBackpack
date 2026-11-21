using System;
using System.Collections.Generic;
using System.Linq;

// 소문의 종류. 문장이나 태그 유무로 사후 추론하지 않고 후보를 만들 때 확정한다.
// 어느 종류가 쓰이는지는 테이블 행(PuzzleRumorKindRowData.reveals)이 정한다(계획 5장·6장).
public enum PuzzleRumorKind
{
    Specialty,
    RareDemand,
    Action,
    Preference,
    Wagon,
    // 6단계(도착 소문) 신규: 역 타입 시설, 역별 가격 보정(시세).
    StationType,
    Price
}

// 테이블 행이 적히는 소문 종류 식별자와 위 열거형을 한곳에서 묶는다.
// 계획 5장: 소문 종류는 테이블 행이다. 새 종류는 행 추가와 이 목록 한 줄로 붙인다.
internal static class PuzzleRumorKindIds
{
    static readonly (string Id, PuzzleRumorKind Kind)[] Map =
    {
        ("specialty", PuzzleRumorKind.Specialty),
        ("rare", PuzzleRumorKind.RareDemand),
        ("action", PuzzleRumorKind.Action),
        ("preference", PuzzleRumorKind.Preference),
        ("wagonShop", PuzzleRumorKind.Wagon),
        ("stationType", PuzzleRumorKind.StationType),
        ("price", PuzzleRumorKind.Price)
    };

    internal static bool TryParse(string _id, out PuzzleRumorKind _kind)
    {
        foreach (var (id, kind) in Map)
        {
            if (string.Equals(id, _id, StringComparison.Ordinal))
            {
                _kind = kind;
                return true;
            }
        }
        _kind = default;
        return false;
    }
}

// 소문 후보에는 대상 마을과 종류별 ID를 보관한다.
internal readonly struct PuzzleRumorCandidate
{
    internal PuzzleRumorKind Kind { get; }
    internal string CityId { get; }
    internal string ItemId { get; }
    internal string Tag { get; }
    internal string ActionId { get; }
    internal string WagonProductId { get; }
    // 역 타입 소문이 밝히는 역 타입 id(TrainventoryRunTableData.stationTypes). 문구는 런 생성 결과 없이도 만든다.
    internal string StationTypeId { get; }

    internal PuzzleRumorCandidate(PuzzleRumorKind _kind, string _cityId, string _itemId = null, string _tag = null,
        string _actionId = null, string _wagonProductId = null, string _stationTypeId = null)
    {
        Kind = _kind;
        CityId = _cityId;
        ItemId = _itemId ?? string.Empty;
        Tag = _tag ?? string.Empty;
        ActionId = _actionId ?? string.Empty;
        WagonProductId = _wagonProductId ?? string.Empty;
        StationTypeId = _stationTypeId ?? string.Empty;
    }

    internal static IReadOnlyList<PuzzleRumorCandidate> SortDistinct(IEnumerable<PuzzleRumorCandidate> _candidates)
    {
        return _candidates
            .Distinct()
            .OrderBy(_candidate => _candidate.Kind)
            .ThenBy(_candidate => _candidate.CityId, StringComparer.Ordinal)
            .ThenBy(_candidate => _candidate.ItemId, StringComparer.Ordinal)
            .ThenBy(_candidate => _candidate.Tag, StringComparer.Ordinal)
            .ThenBy(_candidate => _candidate.ActionId, StringComparer.Ordinal)
            .ThenBy(_candidate => _candidate.WagonProductId, StringComparer.Ordinal)
            .ThenBy(_candidate => _candidate.StationTypeId, StringComparer.Ordinal)
            .ToList();
    }
}
