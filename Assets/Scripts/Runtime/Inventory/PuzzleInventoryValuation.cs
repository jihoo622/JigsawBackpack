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
// 화차 기본 적합 상승률 + 동종 계열(같은 종류·다른 모양) 맞물림 면 보너스에 구간별 적재 배율을 곱해 정산한다.
internal readonly struct PuzzleValue
{
    readonly IReadOnlyList<PuzzleSynergyBonus> synergyBonuses;

    public long BaseValue { get; }
    public decimal FinalValue { get; }
    // 이 화차에서 정산 1회에 더하는 비율(기본 가치 대비 %, 맞물림 면 보너스·적재 배율 반영).
    internal decimal FitPercent { get; }
    // 적합·맞물림 가치 상승이 멈추는 실제 가치.
    internal decimal FitCapValue { get; }
    internal bool FullLoad { get; }
    // 동종 계열 맞물림 면 출처(보드 화살표·툴팁 목록 표시용).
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
    // 같은 이웃과 닿은 면 수. 면 하나의 효과는 1이고 이웃별로 묶으면 합친 면 수다.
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

    // 면마다 나뉜 효과를 이웃 화물별로 합친다. 화살표는 면 단위, 목록 표기는 이웃 단위로 쓴다.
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
    // 동종 계열·이형 화물과 맞닿은 면 1개당 추가되는 턴당 기본 상승률(%p).
    internal const int INTERLOCK_PERCENT_PER_FACE = 2;
    // 비가치형 화차(냉장·평판·가축 등)에서 맞물림만으로 오를 수 있는 기본 상한(%).
    internal const int DEFAULT_INTERLOCK_CAP_PERCENT = 30;

    static readonly Vector2Int[] AdjacentOffsets =
    {
        Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left
    };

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
        bool isTrainWagon = _board.WagonNumber > 0;
        var fit = _board.Fit;
        bool hasValueFit = fit != null && fit.valuePercentPerTurn > 0;
        int loadBonusPercent = isTrainWagon ? _board.LoadBonusPercent : BASE_PERCENT;
        bool fullLoad = isTrainWagon && loadBonusPercent > BASE_PERCENT;
        decimal loadMultiplier = loadBonusPercent / (decimal)BASE_PERCENT;

        items.Clear();
        long baseTotal = 0;
        decimal finalTotal = 0;
        foreach (var placement in _board.Placements)
        {
            int baseValue = placement.Definition.BaseValue;
            bool fitsValueWagon = hasValueFit && Fits(fit, placement.Definition);
            decimal baseFitPercent = fitsValueWagon ? fit.valuePercentPerTurn * loadMultiplier : 0m;
            decimal faceStepPercent = isTrainWagon ? INTERLOCK_PERCENT_PER_FACE * loadMultiplier : 0m;

            var bonuses = isTrainWagon
                ? CollectInterlockBonuses(_board, placement, fit, faceStepPercent)
                : null;
            decimal interlockPercent = bonuses != null && bonuses.Count > 0
                ? bonuses.Count * faceStepPercent
                : 0m;
            decimal totalPercent = baseFitPercent + interlockPercent;

            int capPercent = fitsValueWagon
                ? fit.valueCapPercent
                : (interlockPercent > 0m ? DEFAULT_INTERLOCK_CAP_PERCENT : 0);

            var value = totalPercent > 0m && capPercent > 0
                ? FitValue(placement, baseValue, totalPercent, capPercent, fullLoad, bonuses)
                : new PuzzleValue(baseValue, baseValue);
            items.Add(placement.InstanceId, value);
            baseTotal += baseValue;
            finalTotal += value.FinalValue;
        }
        Total = new PuzzleValue(baseTotal, finalTotal);
    }

    // A-정리형 맞물림: 같은 계열(태그 공유)이고 서로 다른 품목(모양)인 이웃 화물과 맞닿은 면마다 보너스를 모은다.
    static IReadOnlyList<PuzzleSynergyBonus> CollectInterlockBonuses(PuzzleInventory _board, PuzzlePlacement _placement,
        PuzzleWagonFitData _fit, decimal _facePercent)
    {
        if (_facePercent <= 0m || !CanInterlock(_placement.Definition))
        {
            return null;
        }
        List<PuzzleSynergyBonus> list = null;
        decimal faceAmount = _placement.Definition.BaseValue * _facePercent / BASE_PERCENT;
        foreach (var cell in _placement.Pose.Cells)
        {
            var pos = cell.Position;
            for (int i = 0; i < AdjacentOffsets.Length; i++)
            {
                var neighborPos = pos + AdjacentOffsets[i];
                if (!_board.TryGetCell(neighborPos, out var neighbor, out _) ||
                    neighbor.InstanceId == _placement.InstanceId)
                {
                    continue;
                }
                if (!CanInterlockWith(_placement.Definition, neighbor.Definition, _fit))
                {
                    continue;
                }
                list ??= new List<PuzzleSynergyBonus>();
                list.Add(new PuzzleSynergyBonus(neighbor.Definition.DisplayName, neighbor.InstanceId,
                    (pos, neighborPos), _facePercent, faceAmount));
            }
        }
        return list;
    }

    internal static bool CanInterlock(PuzzleItemDefinition _definition)
    {
        return _definition != null && _definition.BaseValue > 0 && !_definition.Tags.Contains(WasteTag);
    }

    // 두 화물이 동종 계열·서로 다른 품목(모양)이라 맞물림 정리가 성립하는지 판정한다.
    // 중구난방 혼합을 막기 위해 같은 계열끼리만 인정하고, 단일 1x1 도배를 막기 위해 서로 다른 품목끼리만 인정한다.
    internal static bool CanInterlockWith(PuzzleItemDefinition _a, PuzzleItemDefinition _b, PuzzleWagonFitData _wagonFit = null)
    {
        if (!CanInterlock(_a) || !CanInterlock(_b) ||
            string.Equals(_a.Id, _b.Id, StringComparison.Ordinal))
        {
            return false;
        }
        return SharesCategoryGroup(_a, _b, _wagonFit);
    }

    // 정리 계열 판정:
    // 1) 광물·야금 계열 (Ore, Metal)
    // 2) 공산·자재 계열 (Wood, Machinery, Cargo - 단 Food가 아닌 공산 화물)
    // 3) 식량·보급 계열 (Food, Supply, Fish, Fruit, Grain, Meat, Water, Salt)
    // 4) 축산 계열 (Animal)
    // 5) 또는 현재 특화 화차의 적합 태그(fit.tags)에 두 화물이 모두 해당할 때
    static bool SharesCategoryGroup(PuzzleItemDefinition _a, PuzzleItemDefinition _b, PuzzleWagonFitData _wagonFit)
    {
        if (_wagonFit != null && !_wagonFit.allCargo && (_wagonFit.tags?.Length ?? 0) > 0)
        {
            bool aFits = _wagonFit.tags.Any(_tag => _a.Tags.Contains(_tag));
            bool bFits = _wagonFit.tags.Any(_tag => _b.Tags.Contains(_tag));
            if (aFits && bFits)
            {
                return true;
            }
        }
        return (IsMineral(_a) && IsMineral(_b)) ||
               (IsIndustrial(_a) && IsIndustrial(_b)) ||
               (IsFoodOrSupply(_a) && IsFoodOrSupply(_b)) ||
               (IsAnimal(_a) && IsAnimal(_b));
    }

    static bool IsMineral(PuzzleItemDefinition _d) =>
        _d.Tags.Contains("Ore") || _d.Tags.Contains("Metal");

    static bool IsIndustrial(PuzzleItemDefinition _d) =>
        !_d.Tags.Contains("Food") &&
        (_d.Tags.Contains("Machinery") || _d.Tags.Contains("Wood") || _d.Tags.Contains("Cargo"));

    static bool IsFoodOrSupply(PuzzleItemDefinition _d) =>
        _d.Tags.Contains("Food") || _d.Tags.Contains("Supply");

    static bool IsAnimal(PuzzleItemDefinition _d) =>
        _d.Tags.Contains("Animal");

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
    static PuzzleValue FitValue(PuzzlePlacement _placement, int _baseValue, decimal _percent, int _capPercent,
        bool _fullLoad, IReadOnlyList<PuzzleSynergyBonus> _bonuses)
    {
        decimal capValue = _baseValue * (BASE_PERCENT + _capPercent) / (decimal)BASE_PERCENT;
        decimal gain = NextGain(_placement.ActualValue, _baseValue, _percent, capValue);
        return new PuzzleValue(_baseValue, _baseValue + gain, _percent, capValue, _fullLoad, _bonuses);
    }

    internal static decimal NextGain(decimal _actualValue, int _baseValue, decimal _percent, decimal _capValue)
    {
        decimal step = _baseValue * _percent / BASE_PERCENT;
        return Math.Max(0m, Math.Min(step, _capValue - _actualValue));
    }
}
