using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

internal enum PuzzleSynergyScope
{
    Train,
    Market,
    Both
}

// 화물 하나의 평가. FinalValue − BaseValue는 다음 정산 1회에 실제 가치에 더해질 몫이다(HUD 정산 예상·렌즈가 같은 값을 쓴다).
// 로그라이크 피벗(Docs/로그라이크 덱빌딩 피벗 계획.md 8장): 이웃 화물 시너지 대신 화차 적합 가치 상승으로 계산한다.
internal readonly struct PuzzleValue
{
    readonly IReadOnlyList<PuzzleSynergyBonus> synergyBonuses;

    public long BaseValue { get; }
    public decimal FinalValue { get; }
    // 이 화차에서 정산 1회에 더하는 비율(기본 가치 대비 %, 만재 배율 반영). 적합하지 않으면 0이다.
    internal decimal FitPercent { get; }
    // 적합 가치 상승이 멈추는 실제 가치. 적합하지 않으면 0이다.
    internal decimal FitCapValue { get; }
    internal bool FullLoad { get; }
    // 옛 인접 시너지 출처. 화물끼리의 시너지를 없애 항상 비어 있다(화살표·목록 UI 호환용, VS 정리 단계에서 제거).
    internal IReadOnlyList<PuzzleSynergyBonus> SynergyBonuses => synergyBonuses ?? Array.Empty<PuzzleSynergyBonus>();

    internal PuzzleValue(long _baseValue, decimal _finalValue, decimal _fitPercent = 0m, decimal _fitCapValue = 0m,
        bool _fullLoad = false)
    {
        BaseValue = _baseValue;
        FinalValue = _finalValue;
        FitPercent = _fitPercent;
        FitCapValue = _fitCapValue;
        FullLoad = _fullLoad;
        synergyBonuses = null;
    }
}

internal readonly struct PuzzleSynergyBonus
{
    internal string NeighborName { get; }
    internal int NeighborId { get; }
    internal (Vector2Int Target, Vector2Int Neighbor)? Contact { get; }
    internal decimal Percent { get; }
    internal decimal Amount { get; }
    // 같은 이웃과 닿은 면 수. 면 하나의 효과는 1이고 이웃별로 묶으면 합친 면 수다.
    internal int Faces { get; }

    PuzzleSynergyBonus(string _neighborName, int _neighborId, decimal _percent, decimal _amount, int _faces)
    {
        NeighborName = _neighborName;
        NeighborId = _neighborId;
        Contact = null;
        Percent = _percent;
        Amount = _amount;
        Faces = _faces;
    }

    // 면마다 나뉜 효과를 이웃 화물별로 합친다. 화살표는 면 단위, 목록 표기는 이웃 단위로 쓴다.
    internal static IReadOnlyList<PuzzleSynergyBonus> GroupByNeighbor(IEnumerable<PuzzleSynergyBonus> _bonuses)
    {
        return _bonuses.GroupBy(_bonus => _bonus.NeighborId)
            .Select(_group => new PuzzleSynergyBonus(_group.First().NeighborName, _group.Key,
                _group.Sum(_bonus => _bonus.Percent), _group.Sum(_bonus => _bonus.Amount), _group.Sum(_bonus => _bonus.Faces)))
            .ToList();
    }
}

// 분석 기록(wagon_fit_settled)용. 시간 진행 한 번에서 화물 하나가 화차 적합 정산으로 받은 가치.
// 한 진행에서 정산 경계를 여러 번 지나면 Delta·Activations를 더한다. 비율·만재·상한 도달은 마지막 정산 기준이다.
public sealed class PuzzleFitSettlement
{
    public readonly int InstanceId;
    public string ItemId { get; internal set; }
    public string Board { get; internal set; }
    public string WagonProductId { get; internal set; }
    public long BaseValue { get; internal set; }
    public decimal Delta { get; internal set; }
    public long Activations { get; internal set; }
    // 정산 1회 상승률(기본 가치 대비 %, 만재 배율 반영).
    public decimal Percent { get; internal set; }
    public bool FullLoad { get; internal set; }
    // 이번 진행 끝에 실제 가치가 상한에 닿았는지.
    public bool Capped { get; internal set; }
    public decimal ActualValue { get; internal set; }

    internal PuzzleFitSettlement(int _instanceId)
    {
        InstanceId = _instanceId;
    }
}

internal sealed class PuzzleInventoryValuation
{
    internal const int BASE_PERCENT = 100;
    // 적합 가치 상승에서 항상 빼는 폐기물 태그.
    static string WasteTag => TableManager.Instance.PuzzleSynergy.animals.wasteTag;
    static int FullLoadPercent => TableManager.Instance.PuzzleTrade.wagonFullLoadValuePercent;

    readonly Dictionary<int, PuzzleValue> items = new();

    internal PuzzleValue Total { get; private set; }

    internal PuzzleValue ValueOf(int _instanceId)
    {
        return items[_instanceId];
    }

    internal void Recalculate(PuzzleInventory _board)
    {
        var fit = _board.Fit;
        bool hasValueFit = fit != null && fit.valuePercentPerTurn > 0;
        int loadBonusPercent = hasValueFit ? _board.LoadBonusPercent : BASE_PERCENT;
        bool fullLoad = hasValueFit && loadBonusPercent > BASE_PERCENT;
        decimal percent = hasValueFit
            ? fit.valuePercentPerTurn * loadBonusPercent / (decimal)BASE_PERCENT
            : 0m;

        items.Clear();
        long baseTotal = 0;
        decimal finalTotal = 0;
        foreach (var placement in _board.Placements)
        {
            int baseValue = placement.Definition.BaseValue;
            var value = hasValueFit && Fits(fit, placement.Definition)
                ? FitValue(placement, baseValue, percent, fit.valueCapPercent, fullLoad)
                : new PuzzleValue(baseValue, baseValue);
            items.Add(placement.InstanceId, value);
            baseTotal += baseValue;
            finalTotal += value.FinalValue;
        }
        Total = new PuzzleValue(baseTotal, finalTotal);
    }

    // 화물이 이 화차에 적합한지. 폐기물과 기본 가치 0 이하 화물은 가치형 상승을 받지 않는다.
    internal static bool Fits(PuzzleWagonFitData _fit, PuzzleItemDefinition _definition)
    {
        if (_fit == null || _definition.BaseValue <= 0 || _definition.Tags.Contains(WasteTag))
        {
            return false;
        }
        return _fit.allCargo || (_fit.tags ?? Array.Empty<string>()).Any(_tag => _definition.Tags.Contains(_tag));
    }

    // 정산 1회 상승분 = 기본 가치 × 비율. 실제 가치가 상한 이상이면 0, 상한까지 남은 몫보다 크면 남은 몫만큼이다.
    static PuzzleValue FitValue(PuzzlePlacement _placement, int _baseValue, decimal _percent, int _capPercent, bool _fullLoad)
    {
        decimal capValue = _baseValue * (BASE_PERCENT + _capPercent) / (decimal)BASE_PERCENT;
        decimal gain = NextGain(_placement.ActualValue, _baseValue, _percent, capValue);
        return new PuzzleValue(_baseValue, _baseValue + gain, _percent, capValue, _fullLoad);
    }

    internal static decimal NextGain(decimal _actualValue, int _baseValue, decimal _percent, decimal _capValue)
    {
        decimal step = _baseValue * _percent / BASE_PERCENT;
        return Math.Max(0m, Math.Min(step, _capValue - _actualValue));
    }
}
