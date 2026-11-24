using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed class PuzzleInventory
{
    readonly IReadOnlyDictionary<string, PuzzleItemDefinition> definitions;
    // 옛 숙련 콤보 보강 훅. 가치 평가가 화차 적합으로 바뀌어 읽지 않는다(VS 정리 단계에서 제거).
    internal Func<PuzzleSynergyRuleData, decimal> SynergyComboBonusPercent { get; set; }
    PuzzleWagonProductData wagonProduct;
    PuzzleInventoryValuation valuation = new();
    readonly SortedDictionary<int, PuzzlePlacement> placements = new();
    readonly Dictionary<Vector2Int, (int InstanceId, PuzzleCell Cell)> occupancy = new();
    readonly HashSet<Vector2Int> blockedCells = new();
    readonly List<PuzzleBoardZone> zones = new();
    readonly Dictionary<Vector2Int, PuzzleBoardZone> zoneByCell = new();
    readonly Dictionary<string, PuzzleWagonModification> wagonModifications = new(StringComparer.Ordinal);

    public int Width { get; private set; }
    public int Height { get; private set; }
    internal string DisplayName { get; }
    internal int UsableCellCount => checked(Width * Height - blockedCells.Count);
    internal IReadOnlyCollection<Vector2Int> BlockedCells => blockedCells;
    internal IReadOnlyList<PuzzleBoardZone> Zones => zones;
    // 진행 중인 화차 가공 묶음들. 텃밭처럼 한 화차에서 여러 세트를 동시에 진행하면 항목이 여러 개다.
    // 시간 진행 사본과 함께 옮긴다.
    internal readonly List<PuzzleWagonProcessState> ProcessStates = new();
    // 기차 객차 번호(1부터). 시장·작업대 보드는 0이다. 시작 화차 적합 판정에 쓰므로 바뀌면 다시 평가한다.
    internal int WagonNumber
    {
        get => wagonNumber;
        set
        {
            wagonNumber = value;
            RecalculateValue();
        }
    }
    int wagonNumber;
    // 이 보드의 화차 적합. 상품 화차는 상품의 fit, 상품이 없는 기차 화차(시작 화차)는 startingWagonFit, 시장·작업대는 null이다.
    internal PuzzleWagonFitData Fit => wagonProduct != null
        ? wagonProduct.fit
        : (wagonNumber > 0 ? TableManager.Instance.PuzzleTrade.startingWagonFit : null);
    // 화차 상품. 적합 가치 상승이 이 상품의 fit을 읽으므로 바뀌면 다시 평가한다. 시작 화차·시장·작업대는 null이다.
    public PuzzleWagonProductData WagonProduct
    {
        get => wagonProduct;
        internal set
        {
            wagonProduct = value;
            RecalculateValue();
        }
    }
    // 사용 가능한 칸이 모두 찼는지(100% 완전 만재).
    internal bool IsFullyLoaded => UsableCellCount > 0 && occupancy.Count >= UsableCellCount;
    // 구간별 적재율 보너스 배율(%). 50% 이상 125%, 75% 이상 150%, 100%(빈칸 0) wagonFullLoadValuePercent(200%).
    internal int LoadBonusPercent
    {
        get
        {
            int usable = UsableCellCount;
            int occupied = occupancy.Count;
            if (usable <= 0 || occupied <= 0)
            {
                return PuzzleInventoryValuation.BASE_PERCENT;
            }
            if (occupied >= usable)
            {
                return Math.Max(PuzzleInventoryValuation.BASE_PERCENT, TableManager.Instance.PuzzleTrade.wagonFullLoadValuePercent);
            }
            if (occupied * 4 >= usable * 3)
            {
                return 150;
            }
            if (occupied * 2 >= usable)
            {
                return 125;
            }
            return PuzzleInventoryValuation.BASE_PERCENT;
        }
    }
    internal long WagonSalePrice { get; set; }
    public IReadOnlyCollection<PuzzlePlacement> Placements => placements.Values;
    internal IReadOnlyCollection<PuzzleWagonModification> WagonModifications => wagonModifications.Values;
    internal PuzzleValue Value => valuation.Total;
    // Σ(FinalValue − BaseValue): 정산 1회로 이 보드에 더해지는 적합 가치. HUD 정산 예상(TrainSynergyDelta)과 같은 기준이다.
    internal decimal SettlementGain => valuation.Total.FinalValue - valuation.Total.BaseValue;
    internal bool HasUnreadEventNotice { get; set; }

    internal PuzzleInventory(PuzzleBoardData _board, IReadOnlyList<PuzzleStartingPlacementData> _startingPlacements,
        IReadOnlyDictionary<string, PuzzleItemDefinition> _definitions, IReadOnlyList<PuzzleSynergyRuleData> _synergyRules,
        ref int _lastInstanceId)
    {
        Width = _board.width;
        Height = _board.height;
        DisplayName = _board.displayName;
        foreach (var cell in _board.blockedCells ?? Array.Empty<PuzzleBoardCellData>())
        {
            blockedCells.Add(new Vector2Int(cell.x, cell.y));
        }
        foreach (var zone in _board.zones ?? Array.Empty<PuzzleBoardZoneData>())
        {
            AddZone(new PuzzleBoardZone(zone));
        }
        // _synergyRules: 옛 인접 시너지 규칙. 가치 평가가 화차 적합으로 바뀌어 읽지 않는다(VS 정리 단계에서 매개변수 제거).
        definitions = _definitions;
        foreach (var placement in _startingPlacements)
        {
            var definition = placement.runtimeDefinition ?? definitions[placement.pieceId];
            var rotation = new PuzzleRotation(definition.Cells, placement.clockwiseTurns);
            var origin = new Vector2Int(placement.x, placement.y);
            if (!TryCreatePose(definition.Cells, origin, rotation, out var pose) ||
                CheckPlacement(pose.Cells, null, definition) != PuzzlePlacementFailure.None)
            {
                throw new InvalidOperationException($"'{placement.id}' 시작 배치의 좌표를 만들 수 없습니다.");
            }

            StorePlacement(new PuzzlePlacement(checked(++_lastInstanceId), definition, this, pose, definition.BaseValue));
        }
        RecalculateValue();
    }

    void AddZone(PuzzleBoardZone _zone)
    {
        zones.Add(_zone);
        foreach (var cell in _zone.Cells)
        {
            zoneByCell[cell] = _zone;
        }
    }

    // 칸이 속한 전용 구역. 구역 밖이면 null이다.
    internal PuzzleBoardZone ZoneAt(Vector2Int _position)
    {
        return zoneByCell.TryGetValue(_position, out var zone) ? zone : null;
    }

    // 포즈의 모든 칸이 그 화물을 받는지. 구역 밖 칸은 제한이 없다.
    bool ZonesAccept(IReadOnlyList<PuzzleCell> _cells, PuzzleItemDefinition _definition)
    {
        foreach (var cell in _cells)
        {
            if (zoneByCell.TryGetValue(cell.Position, out var zone) && !zone.Accepts(_definition))
            {
                return false;
            }
        }
        return true;
    }

    internal bool TryGetPlacement(int _instanceId, out PuzzlePlacement _placement)
    {
        return placements.TryGetValue(_instanceId, out _placement);
    }

    internal PuzzleValue ValueOf(int _instanceId)
    {
        return valuation.ValueOf(_instanceId);
    }

    internal decimal FreshnessAdjustedValueOf(int _instanceId)
    {
        return placements[_instanceId].FreshnessAdjustedValue;
    }

    // 이 보드에 해당 인스턴스가 아직 있는지. 미리보기 진행에서 소모된 품목의 값을 안전하게 처리할 때 쓴다.
    internal bool HasPlacement(int _instanceId)
    {
        return placements.ContainsKey(_instanceId);
    }

    internal bool TryInstallWagonModification(PuzzleWagonModification _modification)
    {
        return !wagonModifications.ContainsKey(_modification.Id) && _modification.CanInstallOn(this) &&
            wagonModifications.TryAdd(_modification.Id, _modification);
    }

    internal bool HasWagonModification(string _id)
    {
        return wagonModifications.ContainsKey(_id);
    }

    // 테스트 도구에서 실행 중인 화차 보드의 격자 크기·막힌 칸·전용 구역을 즉시 바꾼다.
    // 바뀐 모양에 그대로 놓일 수 있는 기존 화물은 유지하고, 막힌 칸·범위 밖과 겹치는 화물은 빈 자리에 재배치하거나 제거한다.
    internal int ReshapeBoard(PuzzleBoardData _board, ref int _lastInstanceId)
    {
        Width = _board.width;
        Height = _board.height;
        blockedCells.Clear();
        foreach (var cell in _board.blockedCells ?? Array.Empty<PuzzleBoardCellData>())
        {
            blockedCells.Add(new Vector2Int(cell.x, cell.y));
        }
        zones.Clear();
        zoneByCell.Clear();
        foreach (var zone in _board.zones ?? Array.Empty<PuzzleBoardZoneData>())
        {
            AddZone(new PuzzleBoardZone(zone));
        }

        var existing = placements.Values.OrderBy(_item => _item.InstanceId).ToArray();
        placements.Clear();
        occupancy.Clear();
        ProcessStates.Clear();

        var displaced = new List<PuzzlePlacement>();
        foreach (var item in existing)
        {
            if (CheckPlacement(item.Pose.Cells, null, item.Definition) == PuzzlePlacementFailure.None)
            {
                StorePlacement(item);
            }
            else
            {
                displaced.Add(item);
            }
        }

        int removed = 0;
        foreach (var item in displaced)
        {
            if (TryFindAutoPlacement(item.Definition, out var pose, _allowRotation: true))
            {
                StorePlacement(CopyPlacement(item, item.Definition, this, pose, item.ActualValue));
            }
            else
            {
                removed++;
            }
        }

        RecalculateValue();
        return removed;
    }

    internal PuzzleInventory CopyForTimeAdvance()
    {
        var copy = new PuzzleInventory(this);
        foreach (var placement in placements.Values)
        {
            copy.StorePlacement(copy.CopyPlacement(placement));
        }
        copy.RecalculateValue();
        return copy;
    }

    PuzzleInventory(PuzzleInventory _source)
    {
        Width = _source.Width;
        Height = _source.Height;
        DisplayName = _source.DisplayName;
        blockedCells.UnionWith(_source.blockedCells);
        foreach (var zone in _source.zones)
        {
            AddZone(zone);
        }
        wagonNumber = _source.wagonNumber;
        wagonProduct = _source.wagonProduct;
        WagonSalePrice = _source.WagonSalePrice;
        ProcessStates.AddRange(_source.ProcessStates);
        definitions = _source.definitions;
        SynergyComboBonusPercent = _source.SynergyComboBonusPercent;
        wagonModifications = new Dictionary<string, PuzzleWagonModification>(_source.wagonModifications, StringComparer.Ordinal);
    }

    internal void CommitTimeAdvance(PuzzleInventory _staged)
    {
        // 계획에서 사라진 입력(조합 소모)은 원본에도 남기지 않는다. 점유는 아래에서 사본대로 다시 채운다.
        foreach (int instanceId in placements.Keys.Where(_id => !_staged.placements.ContainsKey(_id)).ToArray())
        {
            placements.Remove(instanceId);
        }
        occupancy.Clear();
        foreach (var staged in _staged.placements.Values)
        {
            if (placements.TryGetValue(staged.InstanceId, out var existing) && existing.Pose == staged.Pose &&
                existing.Definition == staged.Definition)
            {
                existing.CopyTimeState(staged);
                StorePlacement(existing);
            }
            else
            {
                StorePlacement(CopyPlacement(staged));
            }
        }
        valuation = _staged.valuation;
        ProcessStates.Clear();
        ProcessStates.AddRange(_staged.ProcessStates);
        HasUnreadEventNotice |= _staged.HasUnreadEventNotice;
    }

    PuzzlePlacement CopyPlacement(PuzzlePlacement _placement)
    {
        return CopyPlacement(_placement, _placement.Definition, this, _placement.Pose, _placement.ActualValue);
    }

    // 정의·소속·좌표만 바꾸고 시간 상태는 옮긴다. 성장 품목이 아닌 정의로는 성장 시계를 넘기지 않는다.
    PuzzlePlacement CopyPlacement(PuzzlePlacement _source, PuzzleItemDefinition _definition, PuzzleInventory _owner,
        PuzzlePose _pose, decimal _actualValue)
    {
        bool keepsGrowth = _definition.GrowthHours > 0 && _source.Definition.GrowthHours > 0;
        // 성장 품목이 성체로 바뀌면 대기가 끝나므로 공간 부족 알림도 넘기지 않는다. 번식 대기는 그대로 옮긴다.
        bool keepsSpaceNotice = _source.Definition.GrowthHours <= 0 || keepsGrowth;
        return new PuzzlePlacement(_source.InstanceId, _definition, _owner, _pose, _actualValue,
            _source.OwnedHours, _source.Durability, _source.ShelfLifeAge)
        {
            HasUnreadSynergySettlement = _source.HasUnreadSynergySettlement,
            HasUnreadSpaceNotice = keepsSpaceNotice && _source.HasUnreadSpaceNotice,
            HasUnreadSpawnNotice = _source.HasUnreadSpawnNotice,
            GrowthElapsedHours = keepsGrowth ? _source.GrowthElapsedHours : (_source.OwnedHours < 0 ? -1 : 0),
            GrowthSpaceBlocked = keepsGrowth && _source.GrowthSpaceBlocked
        };
    }

    internal void RecalculateValue()
    {
        valuation.Recalculate(this);
    }

    // 정산 계획의 작업 사본에 화차 적합 가치 상승을 _count회 적용한다. 정산마다 상한까지 남은 몫을 다시 따진다.
    // _record가 있으면 화물마다 실제로 더한 몫을 모은다(분석 기록 wagon_fit_settled). 보드 ID는 telemetry와 같은 train:N이다.
    internal bool ApplySynergyActivations(long _count, Dictionary<int, PuzzleFitSettlement> _record = null)
    {
        if (_count == 0)
        {
            return false;
        }
        bool changed = false;
        foreach (var placement in placements.Values)
        {
            var value = valuation.ValueOf(placement.InstanceId);
            if (value.FitPercent <= 0m)
            {
                continue;
            }
            decimal before = placement.ActualValue;
            for (long i = 0; i < _count; i++)
            {
                decimal gain = PuzzleInventoryValuation.NextGain(placement.ActualValue, placement.Definition.BaseValue,
                    value.FitPercent, value.FitCapValue);
                if (gain <= 0m)
                {
                    break;
                }
                placement.ApplySynergySettlement(gain);
            }
            decimal delta = placement.ActualValue - before;
            changed |= delta != 0m;
            if (_record != null && delta != 0m)
            {
                if (!_record.TryGetValue(placement.InstanceId, out var entry))
                {
                    entry = new PuzzleFitSettlement(placement.InstanceId);
                    _record.Add(placement.InstanceId, entry);
                }
                entry.ItemId = placement.Definition.Id;
                entry.Board = "train:" + (WagonNumber - 1);
                entry.WagonProductId = WagonProduct?.id ?? string.Empty;
                entry.BaseValue = value.BaseValue;
                entry.Delta += delta;
                entry.Activations += _count;
                entry.Percent = value.FitPercent;
                entry.FullLoad = value.FullLoad;
                entry.Capped = placement.ActualValue >= value.FitCapValue;
                entry.ActualValue = placement.ActualValue;
            }
        }
        if (changed)
        {
            HasUnreadEventNotice = true;
            // 상한에 가까워지면 다음 정산 몫이 줄어든다. 정산 예상이 바로 맞도록 다시 평가한다.
            RecalculateValue();
        }
        return changed;
    }

    public bool TryGetCell(Vector2Int _position, out PuzzlePlacement _placement, out PuzzleCell _cell)
    {
        if (occupancy.TryGetValue(_position, out var occupant))
        {
            _placement = placements[occupant.InstanceId];
            _cell = occupant.Cell;
            return true;
        }

        _placement = null;
        _cell = default;
        return false;
    }

    // 이 보드가 지금 점유한 칸 수. 노선 이동 비용의 보유량 계산에 쓴다.
    internal int OccupiedCells => occupancy.Count;

    // 성장 대상을 결정적 순서로 처리한다. 성체 자리가 있으면 시계를 흘려보내고 완성이면 교체하고,
    // 없으면 그 품목의 성장만 대기 지점에서 멈춘다. 다른 화물의 성장·신선도와 게임 진행은 막지 않는다.
    internal void PlanGrowth(List<PuzzleGrowth> _growth)
    {
        var approachingGrowth = placements.Values
            .Where(_item => _item.GrowthElapsedHours >= 0 && _item.Definition.GrowthHours > 0 &&
                (_item.GrowthSpaceBlocked ||
                    _item.GrowthElapsedHours >= _item.Definition.GrowthFreezeHours))
            .OrderBy(_item => _item.Definition.GrowthHours - _item.GrowthElapsedHours)
            .ThenBy(_item => _item.InstanceId);
        HashSet<Vector2Int> occupied = null;
        foreach (var item in approachingGrowth)
        {
            occupied ??= new HashSet<Vector2Int>(occupancy.Keys);
            occupied.ExceptWith(item.Pose.Cells.Select(_cell => _cell.Position));
            var adult = definitions[item.Definition.AdultPieceId];
            if (!TryFindGrowthPose(item.Pose, adult, occupied, out var pose))
            {
                item.WaitForGrowthSpace();
                continue;
            }

            // 미리 확보한 자리는 같은 계획의 다른 송아지가 차지하지 못한다.
            occupied.UnionWith(pose.Cells.Select(_cell => _cell.Position));
            item.ResumeGrowth();
            if (item.GrowthElapsedHours >= item.Definition.GrowthHours)
            {
                _growth.Add(new PuzzleGrowth(item, adult, pose));
            }
        }
    }

    bool TryFindGrowthPose(PuzzlePose _current, PuzzleItemDefinition _adult, HashSet<Vector2Int> _occupied,
        out PuzzlePose _pose)
    {
        var currentRotation = new PuzzleRotation(_adult.Cells, _current.ClockwiseTurns);
        if (TryCreateGrowthPose(_adult.Cells, _current.Origin, currentRotation, _occupied, _adult, out _pose))
        {
            return true;
        }

        for (int turn = 0; turn < PuzzleRotation.TURN_COUNT; turn++)
        {
            var rotation = new PuzzleRotation(_adult.Cells, (_current.ClockwiseTurns + turn) % PuzzleRotation.TURN_COUNT);
            for (int y = Height - 1; y >= 0; y--)
            {
                for (int x = 0; x < Width; x++)
                {
                    if (TryCreateGrowthPose(_adult.Cells, new Vector2Int(x, y), rotation, _occupied, _adult, out _pose))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    bool TryCreateGrowthPose(IReadOnlyList<Vector2Int> _cells, Vector2Int _origin, PuzzleRotation _rotation,
        HashSet<Vector2Int> _occupied, PuzzleItemDefinition _adult, out PuzzlePose _pose)
    {
        return TryCreatePose(_cells, _origin, _rotation, out _pose) &&
            _pose.Cells.All(_cell => InBounds(_cell.Position) && !_occupied.Contains(_cell.Position)) &&
            ZonesAccept(_pose.Cells, _adult);
    }

    internal void ApplyGrowth(PuzzleGrowth _growth)
    {
        var item = _growth.Item;
        var adult = _growth.Adult;
        var grown = new PuzzlePlacement(item.InstanceId, adult, this, _growth.Pose,
            item.ActualValue + (adult.BaseValue - (decimal)item.Definition.BaseValue), item.OwnedHours)
        {
            HasUnreadSynergySettlement = item.HasUnreadSynergySettlement,
            HasUnreadSpawnNotice = item.HasUnreadSpawnNotice
        };
        ClearOccupancy(item);
        StorePlacement(grown);
        RecalculateValue();
    }

    internal PuzzlePlacementResult EvaluateMove(PuzzlePlacement _original, PuzzleInventory _destination,
        Vector2Int _grabbedCell, Vector2Int _targetCell, int _clockwiseTurns)
    {
        if (_original == null || !placements.TryGetValue(_original.InstanceId, out var current) ||
            !ReferenceEquals(current, _original))
        {
            return new PuzzlePlacementResult(PuzzlePlacementFailure.StaleSource);
        }

        bool sameBoard = ReferenceEquals(this, _destination);
        if (_destination == null || !ReferenceEquals(definitions, _destination.definitions) ||
            (!sameBoard && _destination.placements.ContainsKey(_original.InstanceId)))
        {
            return new PuzzlePlacementResult(PuzzlePlacementFailure.InvalidDestination);
        }

        var failure = _destination.CreatePoseAtSlot(_original.Definition.Cells, _grabbedCell, _targetCell, _clockwiseTurns,
            out var candidate);
        if (failure != PuzzlePlacementFailure.None)
        {
            return new PuzzlePlacementResult(failure);
        }

        int? ignoredInstanceId = sameBoard ? _original.InstanceId : null;
        return new PuzzlePlacementResult(_destination.CheckPlacement(candidate.Cells, ignoredInstanceId, _original.Definition),
            candidate);
    }

    internal PuzzlePlacementResult Move(PuzzlePlacement _original, PuzzleInventory _destination, Vector2Int _grabbedCell,
        Vector2Int _targetCell, int _clockwiseTurns)
    {
        var result = EvaluateMove(_original, _destination, _grabbedCell, _targetCell, _clockwiseTurns);
        if (result.CanPlace)
        {
            // 원본과 대상의 현재 점유를 확인한 뒤 같은 호출에서 소속과 점유를 함께 바꾼다.
            var placement = _destination.CopyPlacement(_original, _original.Definition, _destination, result.Candidate,
                _original.ActualValue);
            ClearOccupancy(_original);
            placements.Remove(_original.InstanceId);
            _destination.StorePlacement(placement);
            RecalculateValue();
            if (!ReferenceEquals(this, _destination))
            {
                _destination.RecalculateValue();
            }
        }

        return result;
    }

    internal void ReplaceExpiredFood(PuzzleItemDefinition _waste)
    {
        bool replaced = false;
        foreach (var expired in placements.Values.Where(item => item.RemainingShelfLifeHours == 0).ToArray())
        {
            // 기존 식품이 실제로 점유하던 칸에서 교체한다. 회전된 모양의 원점은 빈 칸일 수 있다.
            // 썩는 일은 그 자리에서 일어나므로 전용 구역 제한은 보지 않는다.
            var target = expired.Pose.Cells[0].Position;
            if (CreatePoseAtSlot(_waste.Cells, _waste.Cells[0], target, 0, out var pose) != PuzzlePlacementFailure.None ||
                CheckPlacement(pose.Cells, expired.InstanceId, _waste) is not (PuzzlePlacementFailure.None or
                    PuzzlePlacementFailure.ZoneRestricted))
            {
                continue;
            }

            ClearOccupancy(expired);
            StorePlacement(new PuzzlePlacement(expired.InstanceId, _waste, this, pose, _waste.BaseValue, 0)
            {
                HasUnreadSpawnNotice = true
            });
            replaced = true;
        }

        if (replaced)
        {
            RecalculateValue();
        }
    }

    internal bool TryPlanDefinitionSwaps(IReadOnlyList<PuzzleDefinitionSwap> _swaps)
    {
        if (_swaps == null || _swaps.Count == 0)
        {
            return false;
        }

        var claimed = new HashSet<int>();
        foreach (var swap in _swaps)
        {
            PuzzlePlacement original = swap.Placement;
            PuzzleItemDefinition result = swap.Result;
            if (original == null || result == null || original.Owner != this ||
                !placements.TryGetValue(original.InstanceId, out var current) ||
                !ReferenceEquals(current, original) || !claimed.Add(original.InstanceId) ||
                ReferenceEquals(current.Definition, result) || !ZonesAccept(current.Pose.Cells, result) ||
                current.Definition.BaseValue != result.BaseValue ||
                !SameLocalCells(current.Definition.Cells, result.Cells))
            {
                return false;
            }
        }

        return true;
    }

    internal bool TrySwapDefinitions(IReadOnlyList<PuzzleDefinitionSwap> _swaps,
        out IReadOnlyList<PuzzlePlacement> _replacements)
    {
        _replacements = null;
        if (!TryPlanDefinitionSwaps(_swaps))
        {
            return false;
        }

        var replacements = new List<PuzzlePlacement>(_swaps.Count);
        foreach (var swap in _swaps)
        {
            var original = swap.Placement;
            var replacement = CopyPlacement(original, swap.Result, this, original.Pose, original.ActualValue);
            ClearOccupancy(original);
            StorePlacement(replacement);
            replacements.Add(replacement);
        }

        RecalculateValue();
        _replacements = replacements;
        return true;
    }

    static bool SameLocalCells(IReadOnlyList<Vector2Int> _left, IReadOnlyList<Vector2Int> _right)
    {
        if (_left == null || _right == null || _left.Count != _right.Count)
        {
            return false;
        }

        var cells = new HashSet<Vector2Int>(_left);
        foreach (var cell in _right)
        {
            if (!cells.Remove(cell))
            {
                return false;
            }
        }

        return cells.Count == 0;
    }

    // 비어 있는 첫 칸에 조각을 새로 올려 배치한다. 마땅한 빈 칸이 없으면 false.
    internal bool CanPlaceAt(PuzzleItemDefinition _definition, Vector2Int _grabbedCell, Vector2Int _targetCell,
        int _clockwiseTurns)
    {
        if (_definition == null || CreatePoseAtSlot(_definition.Cells, _grabbedCell, _targetCell, _clockwiseTurns, out var pose) !=
            PuzzlePlacementFailure.None)
        {
            return false;
        }
        return CheckPlacement(pose.Cells, null, _definition) == PuzzlePlacementFailure.None;
    }

    internal bool TryPlaceAt(PuzzleItemDefinition _definition, Vector2Int _grabbedCell, Vector2Int _targetCell,
        int _clockwiseTurns, int _instanceId, out PuzzlePlacement _placement)
    {
        _placement = null;
        if (_definition == null || CreatePoseAtSlot(_definition.Cells, _grabbedCell, _targetCell, _clockwiseTurns, out var pose) !=
            PuzzlePlacementFailure.None)
        {
            return false;
        }
        if (CheckPlacement(pose.Cells, null, _definition) != PuzzlePlacementFailure.None)
        {
            return false;
        }
        _placement = PlaceSpawnedItem(_definition, _instanceId, pose);
        return true;
    }

    internal bool TryAutoPlace(PuzzleItemDefinition _definition, int _instanceId, out PuzzlePlacement _placement)
    {
        if (!TryFindAutoPlacement(_definition, out var pose))
        {
            _placement = null;
            return false;
        }

        _placement = PlaceSpawnedItem(_definition, _instanceId, pose);
        return true;
    }

    internal bool TryAutoPlace(PuzzleItemDefinition _definition, ref int _lastInstanceId, bool _allowRotation = false)
    {
        if (!TryFindAutoPlacement(_definition, out var pose, _allowRotation))
        {
            return false;
        }

        PlaceSpawnedItem(_definition, checked(++_lastInstanceId), pose);
        return true;
    }

    // 산출물 _count개를 전부 놓을 수 있을 때만 배치한다. 실패하면 보드는 하나도 바뀌지 않는다.
    internal bool TryAutoPlaceAll(PuzzleItemDefinition _definition, int _count, ref int _lastInstanceId,
        bool _allowRotation = false, bool _markUnread = false)
    {
        if (!TryPlanAutoPlacements(_definition, _count, _allowRotation, out var poses))
        {
            return false;
        }

        foreach (var pose in poses)
        {
            var placed = PlaceSpawnedItem(_definition, checked(++_lastInstanceId), pose);
            placed.HasUnreadSpawnNotice = _markUnread;
        }

        if (_markUnread)
        {
            HasUnreadEventNotice = true;
        }
        return true;
    }

    // 산출물을 여러 개 놓아야 할 때 전부 들어가는지 상태 없이 확인한다. 부분 생성을 막는다.
    internal bool CanAutoPlaceAll(PuzzleItemDefinition _definition, int _count, bool _allowRotation = false)
    {
        return TryPlanAutoPlacements(_definition, _count, _allowRotation, out _);
    }

    PuzzlePlacement PlaceSpawnedItem(PuzzleItemDefinition _definition, int _instanceId, PuzzlePose _pose)
    {
        var placement = new PuzzlePlacement(_instanceId, _definition, this, _pose, _definition.BaseValue, 0);
        StorePlacement(placement);
        RecalculateValue();
        return placement;
    }

    // 그 화물을 받는 전용 구역 안 자리를 먼저 찾고, 없으면 나머지 자리에서 찾는다(배설물은 똥 전용칸부터).
    bool TryFindAutoPlacement(PuzzleItemDefinition _definition, out PuzzlePose _pose, bool _allowRotation = false,
        ICollection<Vector2Int> _claimed = null)
    {
        for (int pass = zones.Count > 0 ? 0 : 1; pass < 2; pass++)
        {
            bool zoneOnly = pass == 0;
            int turns = _allowRotation ? PuzzleRotation.TURN_COUNT : 1;
            for (int turn = 0; turn < turns; turn++)
            {
                var rotation = new PuzzleRotation(_definition.Cells, turn);
                for (int y = 0; y < Height; y++)
                {
                    for (int x = 0; x < Width; x++)
                    {
                        if (TryCreatePose(_definition.Cells, new Vector2Int(x, y), rotation, out var pose) &&
                            CheckPlacement(pose.Cells, null, _definition) == PuzzlePlacementFailure.None &&
                            (!zoneOnly || pose.Cells.All(_cell => zoneByCell.ContainsKey(_cell.Position))) &&
                            (_claimed == null || pose.Cells.All(_cell => !_claimed.Contains(_cell.Position))))
                        {
                            _pose = pose;
                            return true;
                        }
                    }
                }
            }
        }

        _pose = null;
        return false;
    }

    // 기준 칸(_anchorCells)을 먼저 써서 산출물 _count개의 포즈를 정한다. 자리 하나에 여러 회전까지 시도한다.
    bool TryPlanAnchorPlacements(PuzzleItemDefinition _definition, int _count, IReadOnlyList<Vector2Int> _anchorCells,
        out List<PuzzlePose> _poses)
    {
        _poses = _count > 0 ? new List<PuzzlePose>(_count) : null;
        if (_count <= 0 || _anchorCells == null || _anchorCells.Count == 0)
        {
            return false;
        }

        var claimed = new HashSet<Vector2Int>();
        for (int i = 0; i < _count; i++)
        {
            bool placed = false;
            foreach (var anchor in _anchorCells)
            {
                if (claimed.Contains(anchor))
                {
                    continue;
                }
                for (int turn = 0; turn < PuzzleRotation.TURN_COUNT && !placed; turn++)
                {
                    if (!TryCreatePose(_definition.Cells, anchor, new PuzzleRotation(_definition.Cells, turn), out var pose) ||
                        CheckPlacement(pose.Cells, null, _definition) != PuzzlePlacementFailure.None ||
                        pose.Cells.Any(_cell => claimed.Contains(_cell.Position)))
                    {
                        continue;
                    }
                    _poses.Add(pose);
                    foreach (var cell in pose.Cells)
                    {
                        claimed.Add(cell.Position);
                    }
                    placed = true;
                }
                if (placed)
                {
                    break;
                }
            }
            if (!placed)
            {
                _poses = null;
                return false;
            }
        }

        return true;
    }

    // 같은 조각을 _count개 놓을 포즈를 상태 변경 없이 정한다. 하나라도 못 들어가면 false.
    bool TryPlanAutoPlacements(PuzzleItemDefinition _definition, int _count, bool _allowRotation,
        out List<PuzzlePose> _poses)
    {
        _poses = _count > 0 ? new List<PuzzlePose>(_count) : null;
        if (_count <= 0)
        {
            return false;
        }

        var claimed = new HashSet<Vector2Int>();
        for (int i = 0; i < _count; i++)
        {
            if (!TryFindAutoPlacement(_definition, out var pose, _allowRotation, claimed))
            {
                _poses = null;
                return false;
            }
            _poses.Add(pose);
            foreach (var cell in pose.Cells)
            {
                claimed.Add(cell.Position);
            }
        }

        return true;
    }

    // 화차 가공 완료. 입력을 모두 없애고 산출물 _count개를 놓는다. _fixedCells가 있으면 그 칸에 하나씩(1칸 산출물),
    // _anchorCells가 있으면 그 칸을 기준으로(염장: 물고기가 있던 자리), 둘 다 없으면 자동 배치(전용 구역 우선)로 놓는다.
    // 전부 놓을 수 없으면 보드는 하나도 바뀌지 않는다.
    internal bool TryReplaceWithOutputs(IReadOnlyList<PuzzlePlacement> _inputs, PuzzleItemDefinition _output, int _count,
        IReadOnlyList<Vector2Int> _fixedCells, ref int _lastInstanceId)
    {
        return TryReplaceWithOutputs(_inputs, _output, _count, _fixedCells, null, ref _lastInstanceId);
    }

    internal bool TryReplaceWithOutputs(IReadOnlyList<PuzzlePlacement> _inputs, PuzzleItemDefinition _output, int _count,
        IReadOnlyList<Vector2Int> _fixedCells, IReadOnlyList<Vector2Int> _anchorCells, ref int _lastInstanceId)
    {
        if (_inputs == null || _inputs.Count == 0 || _output == null || _count <= 0 ||
            _inputs.Any(_input => _input == null || !IsCurrentPlacement(_input)))
        {
            return false;
        }

        foreach (var input in _inputs)
        {
            ClearOccupancy(input);
        }
        List<PuzzlePose> poses;
        bool planned;
        if (_fixedCells != null)
        {
            planned = _fixedCells.Count == _count && _output.Cells.Count == 1;
            poses = new List<PuzzlePose>(_count);
            for (int i = 0; planned && i < _fixedCells.Count; i++)
            {
                planned = CreatePoseAtSlot(_output.Cells, _output.Cells[0], _fixedCells[i], 0, out var pose) ==
                    PuzzlePlacementFailure.None && CheckPlacement(pose.Cells, null, _output) == PuzzlePlacementFailure.None;
                poses.Add(pose);
            }
        }
        else
        {
            // 기준 칸으로 재료가 있던 자리를 넘겼으면 그 자리에서 시작해 보고, 안 들어가면 자동 배치로 넘어간다.
            planned = (_anchorCells != null && TryPlanAnchorPlacements(_output, _count, _anchorCells, out poses)) ||
                TryPlanAutoPlacements(_output, _count, false, out poses);
        }

        if (!planned)
        {
            foreach (var input in _inputs)
            {
                StorePlacement(input);
            }
            return false;
        }

        foreach (var input in _inputs)
        {
            placements.Remove(input.InstanceId);
        }
        foreach (var pose in poses)
        {
            var placed = PlaceSpawnedItem(_output, checked(++_lastInstanceId), pose);
            placed.HasUnreadSpawnNotice = true;
        }
        HasUnreadEventNotice = true;
        return true;
    }

    // 이 보드에서 배치 하나를 완전히 제거한다. 도축처럼 소멸시키는 행동만 사용하고, 반환값은 소속이 맞는 경우에만 true다.
    internal bool Remove(PuzzlePlacement _placement)
    {
        if (_placement == null || !placements.TryGetValue(_placement.InstanceId, out var current) ||
            !ReferenceEquals(current, _placement))
        {
            return false;
        }

        ClearOccupancy(_placement);
        placements.Remove(_placement.InstanceId);
        RecalculateValue();
        return true;
    }

    // _original을 _candidate 자리에 놓았을 때 이 보드(목적)의 정산 Δ와 값이 바뀌는 이웃을 구한다.
    // 사본에서만 계산하며 이 보드의 배치·점유·가치·알림은 바뀌지 않는다. _candidate는 EvaluateMove가 허용한 자리여야 한다.
    internal PuzzlePlacementDelta PreviewPlacementDelta(PuzzlePlacement _original, PuzzlePose _candidate, Vector2Int _targetCell)
    {
        if (_original == null || _candidate == null)
        {
            return null;
        }

        var copy = CopyForTimeAdvance();
        if (IsCurrentPlacement(_original))
        {
            copy.DropForPreview(_original.InstanceId);
        }
        if (copy.CheckPlacement(_candidate.Cells, null, _original.Definition) != PuzzlePlacementFailure.None)
        {
            return null;
        }
        copy.StorePlacement(copy.CopyPlacement(_original, _original.Definition, copy, _candidate, _original.ActualValue));
        copy.RecalculateValue();

        var affected = new List<PuzzleSettlementChange>();
        foreach (var placement in copy.placements.Values)
        {
            // 옮겨지는 화물 자신은 Affected에 넣지 않는다.
            if (placement.InstanceId == _original.InstanceId || !placements.ContainsKey(placement.InstanceId))
            {
                continue;
            }
            decimal before = SettlementGainOf(placement.InstanceId);
            decimal after = copy.SettlementGainOf(placement.InstanceId);
            if (before != after)
            {
                affected.Add(new PuzzleSettlementChange(placement.InstanceId, placement.Definition.DisplayName, before, after));
            }
        }

        return new PuzzlePlacementDelta(_candidate, _targetCell, copy.SettlementGain - SettlementGain, affected);
    }

    // _original이 이 보드에서 빠질 때 이 보드의 정산 Δ. 기차 안에서 다른 화차로 옮길 때 출발 화차 쪽 변화다.
    internal decimal PreviewRemovalDelta(PuzzlePlacement _original)
    {
        if (_original == null || !IsCurrentPlacement(_original))
        {
            return 0m;
        }

        var copy = CopyForTimeAdvance();
        copy.DropForPreview(_original.InstanceId);
        copy.RecalculateValue();
        return copy.SettlementGain - SettlementGain;
    }

    // 사본 전용. 미리보기 Δ를 만들려고 배치 하나를 치운다. 호출자가 RecalculateValue를 다시 불러야 한다.
    void DropForPreview(int _instanceId)
    {
        if (placements.TryGetValue(_instanceId, out var placement))
        {
            ClearOccupancy(placement);
            placements.Remove(_instanceId);
        }
    }

    decimal SettlementGainOf(int _instanceId)
    {
        var value = valuation.ValueOf(_instanceId);
        return value.FinalValue - value.BaseValue;
    }

    // 조합 완료 판정. 두 입력이 이 보드의 현재 인스턴스이고 상하좌우로 붙어 있으며, 결과를 자리를
    // 이어받는 입력의 칸에 그대로 놓을 수 있을 때만 참이다. 상태는 바꾸지 않는다.
    internal bool CanCombine(PuzzlePlacement _source, PuzzlePlacement _partner, PuzzleItemDefinition _result)
    {
        if (_source == null || _partner == null || _result == null || ReferenceEquals(_source, _partner) ||
            !ReferenceEquals(_source.Owner, this) || !ReferenceEquals(_partner.Owner, this) ||
            !IsCurrentPlacement(_source) || !IsCurrentPlacement(_partner) ||
            !SameLocalCells(_source.Definition.Cells, _result.Cells) || !ZonesAccept(_source.Pose.Cells, _result) ||
            !PuzzleRefrigeration.TryGetContact(_source, _partner, out _))
        {
            return false;
        }

        // 결과가 앉을 칸은 이번 조합으로 비는 두 입력의 칸이어야 한다. 다른 물건이 끼어 있으면 성립하지 않는다.
        foreach (var cell in _source.Pose.Cells)
        {
            if (!occupancy.TryGetValue(cell.Position, out var occupant) ||
                (occupant.InstanceId != _source.InstanceId && occupant.InstanceId != _partner.InstanceId))
            {
                return false;
            }
        }

        return true;
    }

    // 두 입력을 소모해 결과 하나를 만든다. 결과는 자리를 이어받는 입력의 자리·회전을 이어받고 새 인스턴스로
    // 태어나므로 보유 시간과 신선도 나이는 0부터 시작한다. 실패하면 입력도 보드도 그대로다.
    internal bool TryCombine(PuzzlePlacement _source, PuzzlePlacement _partner, PuzzleItemDefinition _result,
        ref int _lastInstanceId)
    {
        if (!CanCombine(_source, _partner, _result))
        {
            return false;
        }

        PuzzlePose pose = _source.Pose;
        ClearOccupancy(_source);
        ClearOccupancy(_partner);
        placements.Remove(_source.InstanceId);
        placements.Remove(_partner.InstanceId);
        PlaceSpawnedItem(_result, checked(++_lastInstanceId), pose);
        return true;
    }

    bool IsCurrentPlacement(PuzzlePlacement _placement)
    {
        return placements.TryGetValue(_placement.InstanceId, out var current) && ReferenceEquals(current, _placement);
    }

    internal PuzzlePose GetDragPose(PuzzleItemDefinition _definition, Vector2Int _grabbedCell, int _clockwiseTurns)
    {
        // 보드 밖의 고스트는 잡은 슬롯을 (0, 0)에 둔 포즈에서 상대 위치를 읽는다.
        CreatePoseAtSlot(_definition.Cells, _grabbedCell, Vector2Int.zero, _clockwiseTurns, out var pose);
        return pose;
    }

    internal PuzzlePlacementFailure CreatePoseAtSlot(IReadOnlyList<Vector2Int> _shape, Vector2Int _grabbedCell, Vector2Int _targetCell,
        int _clockwiseTurns, out PuzzlePose _pose)
    {
        _pose = null;
        if (_clockwiseTurns < 0 || _clockwiseTurns >= PuzzleRotation.TURN_COUNT)
        {
            return PuzzlePlacementFailure.InvalidRotation;
        }
        if (!_shape.Contains(_grabbedCell))
        {
            return PuzzlePlacementFailure.InvalidGrabbedCell;
        }

        var rotation = new PuzzleRotation(_shape, _clockwiseTurns);
        var grabbedOffset = rotation.GetBoardOffset(_grabbedCell);
        if (!InBounds(_targetCell) || !TryTranslate(_targetCell, -grabbedOffset, out var origin) ||
            !TryCreatePose(_shape, origin, rotation, out _pose))
        {
            return PuzzlePlacementFailure.CellOutsideBoard;
        }

        return PuzzlePlacementFailure.None;
    }

    static bool TryCreatePose(IReadOnlyList<Vector2Int> _shape, Vector2Int _origin,
        PuzzleRotation _rotation, out PuzzlePose _pose)
    {
        _pose = null;
        var cells = new PuzzleCell[_shape.Count];
        for (int i = 0; i < _shape.Count; i++)
        {
            var original = _shape[i];
            if (!TryTranslate(_origin, _rotation.GetBoardOffset(original), out var position))
            {
                return false;
            }

            cells[i] = new PuzzleCell(original, position);
        }

        _pose = new PuzzlePose(_origin, _rotation.ClockwiseTurns, cells);
        return true;
    }

    PuzzlePlacementFailure CheckPlacement(IReadOnlyList<PuzzleCell> _cells, int? _ignoredInstanceId,
        PuzzleItemDefinition _definition)
    {
        foreach (var cell in _cells)
        {
            if (!InBounds(cell.Position))
            {
                return PuzzlePlacementFailure.CellOutsideBoard;
            }
        }

        foreach (var cell in _cells)
        {
            if (occupancy.TryGetValue(cell.Position, out var occupant) && occupant.InstanceId != _ignoredInstanceId)
            {
                return PuzzlePlacementFailure.CellOccupied;
            }
        }

        return ZonesAccept(_cells, _definition) ? PuzzlePlacementFailure.None : PuzzlePlacementFailure.ZoneRestricted;
    }

    void StorePlacement(PuzzlePlacement _placement)
    {
        placements[_placement.InstanceId] = _placement;
        foreach (var cell in _placement.Pose.Cells)
        {
            occupancy.Add(cell.Position, (_placement.InstanceId, cell));
        }
    }

    void ClearOccupancy(PuzzlePlacement _placement)
    {
        foreach (var cell in _placement.Pose.Cells)
        {
            occupancy.Remove(cell.Position);
        }
    }

    bool InBounds(Vector2Int _position)
    {
        return _position.x >= 0 && _position.x < Width && _position.y >= 0 && _position.y < Height &&
            !blockedCells.Contains(_position);
    }

    static bool TryTranslate(Vector2Int _origin, Vector2Int _offset, out Vector2Int _position)
    {
        long x = (long)_origin.x + _offset.x;
        long y = (long)_origin.y + _offset.y;
        if (x < int.MinValue || x > int.MaxValue || y < int.MinValue || y > int.MaxValue)
        {
            _position = default;
            return false;
        }

        _position = new Vector2Int((int)x, (int)y);
        return true;
    }
}

internal readonly struct PuzzleDefinitionSwap
{
    internal PuzzlePlacement Placement { get; }
    internal PuzzleItemDefinition Result { get; }

    internal PuzzleDefinitionSwap(PuzzlePlacement _placement, PuzzleItemDefinition _result)
    {
        Placement = _placement;
        Result = _result;
    }
}

internal readonly struct PuzzleGrowth
{
    internal PuzzlePlacement Item { get; }
    internal PuzzleItemDefinition Adult { get; }
    internal PuzzlePose Pose { get; }

    internal PuzzleGrowth(PuzzlePlacement _item, PuzzleItemDefinition _adult, PuzzlePose _pose)
    {
        Item = _item;
        Adult = _adult;
        Pose = _pose;
    }
}

// 보드 전용 구역의 실행 형태. 테이블 행에서 한 번 만들고 바뀌지 않으므로 시간 진행 사본이 같은 인스턴스를 공유한다.
internal sealed class PuzzleBoardZone
{
    readonly HashSet<string> allowedTags;
    internal string Id { get; }
    internal string DisplayName { get; }
    internal IReadOnlyList<string> AllowedTags { get; }
    internal int MaxPieceCells { get; }
    internal IReadOnlyList<Vector2Int> Cells { get; }

    internal PuzzleBoardZone(PuzzleBoardZoneData _data)
    {
        Id = _data.id;
        DisplayName = _data.displayName;
        AllowedTags = Array.AsReadOnly((_data.allowedTags ?? Array.Empty<string>()).ToArray());
        allowedTags = new HashSet<string>(AllowedTags, StringComparer.Ordinal);
        MaxPieceCells = _data.maxPieceCells;
        var cells = new List<Vector2Int>();
        for (int y = _data.y; y < _data.y + _data.height; y++)
        {
            for (int x = _data.x; x < _data.x + _data.width; x++)
            {
                cells.Add(new Vector2Int(x, y));
            }
        }
        Cells = cells.AsReadOnly();
    }

    internal bool Accepts(PuzzleItemDefinition _definition)
    {
        return _definition != null && _definition.Tags.Any(allowedTags.Contains) &&
            (MaxPieceCells <= 0 || _definition.Cells.Count <= MaxPieceCells);
    }
}

// 진행 중인 화차 가공 묶음. 재료는 인스턴스 ID와 품목 ID로 기억해 빠지거나 바뀌면 묶음을 버린다.
internal sealed class PuzzleWagonProcessState
{
    internal IReadOnlyList<(int InstanceId, string PieceId)> Inputs { get; }
    internal int Units { get; }
    internal long RequiredHours { get; }
    internal long ElapsedHours { get; }
    // 시간이 다 됐지만 산출물 자리가 없어 기다리는 중.
    internal bool WaitingForSpace { get; }

    internal PuzzleWagonProcessState(IReadOnlyList<(int InstanceId, string PieceId)> _inputs, int _units,
        long _requiredHours, long _elapsedHours, bool _waitingForSpace)
    {
        Inputs = _inputs;
        Units = _units;
        RequiredHours = _requiredHours;
        ElapsedHours = _elapsedHours;
        WaitingForSpace = _waitingForSpace;
    }

    internal PuzzleWagonProcessState With(long _elapsedHours, bool _waitingForSpace)
    {
        return new PuzzleWagonProcessState(Inputs, Units, RequiredHours, _elapsedHours, _waitingForSpace);
    }
}
