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
// 물품 간 인접 시너지는 모두 제거되었고, 오직 화차(유물)의 적합 상승률과 화차 적재율 배율(50%/75%/100%)만으로 정산한다.
internal readonly struct PuzzleValue
{
    readonly IReadOnlyList<PuzzleSynergyBonus> synergyBonuses;

    public long BaseValue { get; }
    public decimal FinalValue { get; }
    // 이 화차에서 정산 1회에 더하는 비율(기본 가치 대비 %, 화차 적재율 배율 반영).
    internal decimal FitPercent { get; }
    // 화차 적합 가치 상승이 멈추는 실제 가치.
    internal decimal FitCapValue { get; }
    internal bool FullLoad { get; }
    // 현재 화물이 받고 있는 화차 유물·적재율 효과 내역(툴팁 '현재 화차 효과' 표시용, Contact는 항상 null이라 물품 간 화살표를 그리지 않는다).
    internal IReadOnlyList<PuzzleSynergyBonus> SynergyBonuses => synergyBonuses ?? Array.Empty<PuzzleSynergyBonus>();

    internal PuzzleValue(long _baseValue, decimal _finalValue, decimal _fitPercent = 0m, decimal _fitCapValue = 0m,
        bool _fullLoad = false, IReadOnlyList<PuzzleSynergyBonus> _synergyBonuses = null)
    {
        BaseValue = _baseValue;
        FinalValue = _finalValue;
        FitPercent = _fitPercent;
        FitCapValue = _fitCapValue;
        FullLoad = _fullLoad;
        synergyBonuses = _synergyBonuses;
    }
}

internal readonly struct PuzzleSynergyBonus
{
    internal string NeighborName { get; }
    internal int NeighborId { get; }
    internal (Vector2Int Target, Vector2Int Neighbor)? Contact { get; }
    internal decimal Percent { get; }
    internal decimal Amount { get; }
    internal int Faces { get; }

    internal PuzzleSynergyBonus(string _neighborName, int _neighborId, (Vector2Int Target, Vector2Int Neighbor)? _contact,
        decimal _percent, decimal _amount, int _faces = 1)
    {
        NeighborName = _neighborName;
        NeighborId = _neighborId;
        Contact = _contact;
        Percent = _percent;
        Amount = _amount;
        Faces = _faces;
    }

    internal static IReadOnlyList<PuzzleSynergyBonus> GroupByNeighbor(IEnumerable<PuzzleSynergyBonus> _bonuses)
    {
        return _bonuses.GroupBy(_bonus => _bonus.NeighborId)
            .Select(_group => new PuzzleSynergyBonus(_group.First().NeighborName, _group.Key, null,
                _group.Sum(_bonus => _bonus.Percent), _group.Sum(_bonus => _bonus.Amount), _group.Sum(_bonus => _bonus.Faces)))
            .ToList();
    }
}

// 분석 기록(wagon_fit_settled)용. 시간 진행 한 번에서 화물 하나가 화차 적합 정산으로 받은 가치.
public sealed class PuzzleFitSettlement
{
    public readonly int InstanceId;
    public string ItemId { get; internal set; }
    public string Board { get; internal set; }
    public string WagonProductId { get; internal set; }
    public long BaseValue { get; internal set; }
    public decimal Delta { get; internal set; }
    public long Activations { get; internal set; }
    // 정산 1회 상승률(기본 가치 대비 %, 적재율 배율 반영).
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
        int loadBonusPercent = _board.WagonNumber > 0 ? _board.LoadBonusPercent : BASE_PERCENT;
        bool fullLoad = hasValueFit && loadBonusPercent > BASE_PERCENT;
        decimal baseFitPercent = hasValueFit ? fit.valuePercentPerTurn : 0m;
        decimal fitPercent = hasValueFit
            ? baseFitPercent * loadBonusPercent / BASE_PERCENT
            : 0m;

        items.Clear();
        long baseTotal = 0;
        decimal finalTotal = 0;
        foreach (var placement in _board.Placements)
        {
            int baseValue = placement.Definition.BaseValue;
            var value = hasValueFit && Fits(fit, placement.Definition)
                ? FitValue(_board, placement, baseValue, fit.valuePercentPerTurn, loadBonusPercent, fitPercent, fit.valueCapPercent, fullLoad)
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
    // 툴팁 '현재 화차 효과'에 화차 유물 적합 상승분과 화차 적재율 보너스 상승분을 항목별로 넣어 보여 준다(Contact는 null이라 화물 간 화살표는 그리지 않는다).
    static PuzzleValue FitValue(PuzzleInventory _board, PuzzlePlacement _placement, int _baseValue,
        int _baseFitPercent, int _loadBonusPercent, decimal _percent, int _capPercent, bool _fullLoad)
    {
        decimal capValue = _baseValue * (BASE_PERCENT + _capPercent) / (decimal)BASE_PERCENT;
        decimal gain = NextGain(_placement.ActualValue, _baseValue, _percent, capValue);
        string wagonName = !string.IsNullOrEmpty(_board.WagonProduct?.displayName)
            ? _board.WagonProduct.displayName
            : (!string.IsNullOrEmpty(_board.DisplayName) ? _board.DisplayName : "일반 화차");

        var bonuses = new List<PuzzleSynergyBonus>(2);
        if (_loadBonusPercent > BASE_PERCENT)
        {
            decimal baseStep = Math.Min(gain, _baseValue * _baseFitPercent / (decimal)BASE_PERCENT);
            decimal loadStep = Math.Max(0m, gain - baseStep);
            bonuses.Add(new PuzzleSynergyBonus($"{wagonName} 적합 (+{_baseFitPercent}%/턴)", -1, null, _baseFitPercent, baseStep));
            string tierLabel = _loadBonusPercent >= 200
                ? "화차 만재 100% (×2)"
                : (_loadBonusPercent >= 150 ? "화차 적재 75% (×1.5)" : "화차 적재 50% (×1.25)");
            bonuses.Add(new PuzzleSynergyBonus(tierLabel, -2, null, _percent - _baseFitPercent, loadStep));
        }
        else
        {
            bonuses.Add(new PuzzleSynergyBonus($"{wagonName} 적합 (+{_baseFitPercent}%/턴)", -1, null, _baseFitPercent, gain));
        }

        return new PuzzleValue(_baseValue, _baseValue + gain, _percent, capValue, _fullLoad, bonuses);
    }

    internal static decimal NextGain(decimal _actualValue, int _baseValue, decimal _percent, decimal _capValue)
    {
        decimal step = _baseValue * _percent / BASE_PERCENT;
        return Math.Max(0m, Math.Min(step, _capValue - _actualValue));
    }
}
