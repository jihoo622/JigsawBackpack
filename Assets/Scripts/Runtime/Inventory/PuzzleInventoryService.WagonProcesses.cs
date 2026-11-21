using System;
using System.Collections.Generic;
using System.Linq;

// 화차 가공(텃밭·제련·분쇄·염장). 재료가 차면 자동으로 묶음을 시작하고, 시간이 지나면 재료를 없애고 산출물을 같은 객차에 놓는다.
// 산출물 자리가 없으면 완료 상태로 기다리고, 재료가 빠지거나 바뀌면 그 묶음만 버리고 처음부터 다시 센다.
// 한 객차가 동시에 진행하는 묶음 수(maxConcurrentSets)은 텃밭처럼 3세트까지 늘어날 수 있다.
// 묶음 상태는 객차(PuzzleInventory.ProcessStates)가 들고 시간 진행 사본과 함께 커밋된다.
// 이동 중 완성된 산출물의 출처 역은 그 턴을 시작한 역이다(계획 D34). 출처 기록은 CommitTimeAdvance에서 한다.
public sealed partial class PuzzleInventoryService
{
    internal TrainventoryWagonProcessData WagonProcessOf(PuzzleInventory _wagon)
    {
        return _wagon?.WagonProduct != null && tables.TryGetWagonProcess(_wagon.WagonProduct.processId, out var process)
            ? process
            : null;
    }

    // 표시용 묶음 상태. 재료가 빠진 묶음은 다음 시간 진행에서 버려지므로 지금도 없는 것으로 본다.
    internal PuzzleWagonProcessState CurrentWagonProcess(PuzzleInventory _wagon)
    {
        return LiveWagonProcesses(_wagon).FirstOrDefault();
    }

    // 표시가 읽는 진행 중인 묶음들(텃밭은 최대 3세트).
    internal IReadOnlyList<PuzzleWagonProcessState> LiveWagonProcesses(PuzzleInventory _wagon)
    {
        if (_wagon == null)
        {
            return Array.Empty<PuzzleWagonProcessState>();
        }
        return _wagon.ProcessStates.Where(_state => InputsPresent(_wagon, _state)).ToArray();
    }

    // 운임에 넣는 적재 칸 수. 화차가 면제하는 태그의 화물은 빼고 센다.
    internal static int FreightCellsOf(PuzzleInventory _wagon)
    {
        var exempt = _wagon.WagonProduct?.freightExemptTags;
        if (exempt == null || exempt.Length == 0)
        {
            return _wagon.OccupiedCells;
        }
        return _wagon.Placements
            .Where(_item => !_item.Definition.Tags.Any(exempt.Contains))
            .Sum(_item => _item.Definition.Cells.Count);
    }

    static bool InputsPresent(PuzzleInventory _wagon, PuzzleWagonProcessState _state)
    {
        foreach (var input in _state.Inputs)
        {
            if (!_wagon.TryGetPlacement(input.InstanceId, out var placement) ||
                !string.Equals(placement.Definition.Id, input.PieceId, StringComparison.Ordinal))
            {
                return false;
            }
        }
        return true;
    }

    // 빈 묶음 자리에 재료를 골라 묶음을 늘린다. 재료가 빠진 묶음은 버린다.
    void EnsureWagonProcesses(PuzzleInventory[] _wagons)
    {
        foreach (var wagon in _wagons)
        {
            var process = WagonProcessOf(wagon);
            if (process == null)
            {
                wagon.ProcessStates.Clear();
                continue;
            }
            wagon.ProcessStates.RemoveAll(_state => !InputsPresent(wagon, _state));
            int sets = Math.Max(1, process.maxConcurrentSets);
            while (wagon.ProcessStates.Count < sets)
            {
                var busy = new HashSet<int>(wagon.ProcessStates.SelectMany(_state => _state.Inputs)
                    .Select(_input => _input.InstanceId));
                var next = SelectWagonProcess(wagon, process, busy);
                if (next == null)
                {
                    break;
                }
                wagon.ProcessStates.Add(next);
            }
        }
    }

    // 재료 고르기. 주재료는 인스턴스 ID가 작은 것부터 보고, 처음으로 부재료까지 다 갖춰지는 묶음을 고른다.
    // 이미 다른 묶음에 잡힌 재료(busy)와 materialZoneId 밖의 재료는 쓰지 않는다.
    PuzzleWagonProcessState SelectWagonProcess(PuzzleInventory _wagon, TrainventoryWagonProcessData _process,
        IReadOnlyCollection<int> _busy)
    {
        if (!TableManager.TryGetWagonProcessType(_process, out var type))
        {
            return null;
        }
        var items = MaterialCandidates(_wagon, _process, _busy);
        foreach (var primary in items.Where(_item => _item.Definition.Tags.Contains(_process.primaryTag)))
        {
            // Transform은 주재료를 칸 수와 무관하게 한 개로 본다(염장: 물고기 1칸짜리든 2칸짜리든 한 마리).
            int units = type == TrainventoryWagonProcessType.Transform ? 1 : primary.Definition.Cells.Count;
            if (type == TrainventoryWagonProcessType.Crush)
            {
                if (units > 1)
                {
                    return new PuzzleWagonProcessState(new[] { (primary.InstanceId, primary.Definition.Id) }, units,
                        checked(_process.hoursPerCell * units), 0, false);
                }
                continue;
            }

            var chosen = new List<PuzzlePlacement> { primary };
            bool complete = true;
            foreach (var input in _process.inputs ?? Array.Empty<TrainventoryWagonProcessInputData>())
            {
                int need = checked(input.countPerUnit * units);
                var picks = items
                    .Where(_item => !chosen.Contains(_item) && _item.Definition.Cells.Count == 1 &&
                        _item.Definition.Tags.Contains(input.tag))
                    .Take(need)
                    .ToArray();
                if (picks.Length < need)
                {
                    complete = false;
                    break;
                }
                chosen.AddRange(picks);
            }
            if (complete)
            {
                return new PuzzleWagonProcessState(chosen.Select(_item => (_item.InstanceId, _item.Definition.Id)).ToArray(),
                    units, _process.hours, 0, false);
            }
        }
        return null;
    }

    // 재료가 될 수 있는 화물. materialZoneId가 있으면 그 전용 구역에 완전히 들어간 화물만 후보다(텃밭 3×3).
    static IEnumerable<PuzzlePlacement> MaterialCandidates(PuzzleInventory _wagon,
        TrainventoryWagonProcessData _process, IReadOnlyCollection<int> _busy)
    {
        var zone = string.IsNullOrEmpty(_process.materialZoneId)
            ? null
            : _wagon.Zones.FirstOrDefault(_entry => string.Equals(_entry.Id, _process.materialZoneId, StringComparison.Ordinal));
        return _wagon.Placements
            .Where(_item => !_busy.Contains(_item.InstanceId) &&
                (zone == null || _item.Pose.Cells.All(_cell => zone.Cells.Contains(_cell.Position))))
            .OrderBy(_item => _item.InstanceId)
            .ToArray();
    }

    static long HoursUntilWagonProcess(PuzzleInventory[] _wagons)
    {
        long next = long.MaxValue;
        foreach (var wagon in _wagons)
        {
            foreach (var state in wagon.ProcessStates)
            {
                if (!state.WaitingForSpace)
                {
                    next = Math.Min(next, state.RequiredHours - state.ElapsedHours);
                }
            }
        }
        return Math.Max(1, next);
    }

    // 경과 시간을 더하고 다 된 묶음을 완료한다. 자리를 기다리던 묶음은 경계마다 다시 놓아 본다.
    void AdvanceWagonProcesses(TimeAdvancePlan _plan, PuzzleInventory[] _wagons, long _step)
    {
        foreach (var wagon in _wagons)
        {
            var process = WagonProcessOf(wagon);
            if (process == null)
            {
                continue;
            }
            for (int index = wagon.ProcessStates.Count - 1; index >= 0; index--)
            {
                var state = wagon.ProcessStates[index];
                if (!InputsPresent(wagon, state))
                {
                    wagon.ProcessStates.RemoveAt(index);
                    continue;
                }
                long elapsed = state.WaitingForSpace
                    ? state.RequiredHours
                    : Math.Min(state.RequiredHours, state.ElapsedHours + _step);
                if (elapsed < state.RequiredHours)
                {
                    wagon.ProcessStates[index] = state.With(elapsed, false);
                    continue;
                }
                if (TryCompleteWagonProcess(_plan, wagon, process, state))
                {
                    wagon.ProcessStates.RemoveAt(index);
                }
                else
                {
                    wagon.ProcessStates[index] = state.With(elapsed, true);
                }
            }
        }
    }

    // 시간 진행 시작 시각에 자리를 기다리던 묶음을 다시 놓아 본다(앞선 행동으로 자리가 났을 수 있다).
    void ResumeWagonProcesses(TimeAdvancePlan _plan, PuzzleInventory[] _wagons)
    {
        foreach (var wagon in _wagons)
        {
            var process = WagonProcessOf(wagon);
            if (process == null)
            {
                continue;
            }
            for (int index = wagon.ProcessStates.Count - 1; index >= 0; index--)
            {
                var state = wagon.ProcessStates[index];
                if (state.WaitingForSpace && InputsPresent(wagon, state) &&
                    TryCompleteWagonProcess(_plan, wagon, process, state))
                {
                    wagon.ProcessStates.RemoveAt(index);
                }
            }
        }
    }

    bool TryCompleteWagonProcess(TimeAdvancePlan _plan, PuzzleInventory _wagon, TrainventoryWagonProcessData _process,
        PuzzleWagonProcessState _state)
    {
        if (!TableManager.TryGetWagonProcessType(_process, out var type) ||
            !definitions.TryGetValue(_process.outputPieceId, out var output))
        {
            return false;
        }
        var inputs = new List<PuzzlePlacement>(_state.Inputs.Count);
        foreach (var input in _state.Inputs)
        {
            if (!_wagon.TryGetPlacement(input.InstanceId, out var placement))
            {
                return false;
            }
            inputs.Add(placement);
        }

        if (type == TrainventoryWagonProcessType.Crush)
        {
            // 분쇄 조각은 원래 화물이 있던 칸에 하나씩 그대로 놓인다.
            var cells = inputs[0].Pose.Cells.Select(_cell => _cell.Position).ToArray();
            return TryRecordWagonProcessOutputs(_plan, _wagon, inputs, output, cells.Length, cells, null);
        }

        // 재료가 있던 칸에 그대로 놓는 가공(텃밭)과 주재료 자리에서 바꾸는 가공(염장)은 산출 자리 부족을 무릅쓰지 않는다.
        IReadOnlyList<UnityEngine.Vector2Int> fixedCells = _process.outputAtInputCells
            ? inputs.SelectMany(_input => _input.Pose.Cells).Select(_cell => _cell.Position).ToArray()
            : null;
        // Transform은 주재료(inputs[0])의 자리에 산출물을 놓는다. 재료 칸 수가 산출물 칸 수와 같을 때만 성립한다.
        IReadOnlyList<UnityEngine.Vector2Int> anchorCells = fixedCells == null && type == TrainventoryWagonProcessType.Transform
            ? inputs[0].Pose.Cells.Select(_cell => _cell.Position).ToArray()
            : null;
        int count = checked(_process.outputPerUnit * _state.Units);
        if (fixedCells != null && fixedCells.Count != count)
        {
            return false;
        }
        return TryRecordWagonProcessOutputs(_plan, _wagon, inputs, output, count, fixedCells, anchorCells);
    }

    // 산출물의 인스턴스 ID를 진행에 남겨 출처 역을 확정 때 기록한다. 산출물은 이 호출에서 ID를 순서대로 발급받는다.
    bool TryRecordWagonProcessOutputs(TimeAdvancePlan _plan, PuzzleInventory _wagon,
        IReadOnlyList<PuzzlePlacement> _inputs, PuzzleItemDefinition _output, int _count,
        IReadOnlyList<UnityEngine.Vector2Int> _fixedCells, IReadOnlyList<UnityEngine.Vector2Int> _anchorCells)
    {
        int firstInstanceId = _plan.lastInstanceId + 1;
        if (!_wagon.TryReplaceWithOutputs(_inputs, _output, _count, _fixedCells, _anchorCells, ref _plan.lastInstanceId))
        {
            return false;
        }
        for (int instanceId = firstInstanceId; instanceId <= _plan.lastInstanceId; instanceId++)
        {
            _plan.processOutputInstanceIds.Add(instanceId);
        }
        return true;
    }
}
