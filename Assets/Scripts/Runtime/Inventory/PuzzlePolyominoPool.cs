using System;
using System.Collections.Generic;
using UnityEngine;

// 방법 1(단위 타일 반복 + 묶음 외곽선)용 랜덤 폴리오미노 모양 풀.
// 시장 재입고 시 1×1 벌크 화물(사과·곡물·소금·물통)에 다양한 폴리오미노 모양을 부여해
// 새 아트 없이도 모든 지역에서 공간 맞춤(테트리스) 재미를 살린다.
// 가공 부재료(물통·소금·곡물)는 1×1도 풀에 포함해 텃밭·염장 화차 운용에 지장이 없도록 한다.
internal static class PuzzlePolyominoPool
{
    static readonly Vector2Int[] SHAPE_1 = { new(0, 0) };
    static readonly Vector2Int[] DOMINO = { new(0, 0), new(0, 1) };
    static readonly Vector2Int[] TROMINO_I = { new(0, 0), new(0, 1), new(0, 2) };
    static readonly Vector2Int[] TROMINO_L = { new(0, 0), new(0, 1), new(1, 1) };
    static readonly Vector2Int[] TETROMINO_O = { new(0, 0), new(1, 0), new(0, 1), new(1, 1) };
    static readonly Vector2Int[] TETROMINO_T = { new(0, 0), new(1, 0), new(2, 0), new(1, 1) };
    static readonly Vector2Int[] TETROMINO_L = { new(0, 0), new(0, 1), new(0, 2), new(1, 2) };
    static readonly Vector2Int[] TETROMINO_J = { new(1, 0), new(1, 1), new(1, 2), new(0, 2) };
    static readonly Vector2Int[] TETROMINO_S = { new(1, 0), new(2, 0), new(0, 1), new(1, 1) };

    readonly struct PoolSpec
    {
        internal readonly string BundleDisplayName;
        internal readonly Vector2Int[][] Shapes;

        internal PoolSpec(string _bundleDisplayName, params Vector2Int[][] _shapes)
        {
            BundleDisplayName = _bundleDisplayName;
            Shapes = _shapes;
        }
    }

    static readonly Dictionary<string, PoolSpec> POOLS = new(StringComparer.Ordinal)
    {
        // 사과(순수 신선 무역품): 2~4칸 폴리오미노로 등장해 1×1 도배를 없앤다.
        ["piece.apple"] = new PoolSpec("사과 묶음",
            DOMINO, TROMINO_I, TROMINO_L, TETROMINO_O, TETROMINO_T, TETROMINO_L, TETROMINO_J, TETROMINO_S),
        // 곡물 포대: 텃밭(3×3) 1칸 재료와 일반 거래용 2~4칸 묶음을 함께 제공한다.
        ["piece.topNotch"] = new PoolSpec("곡물 묶음",
            SHAPE_1, DOMINO, TROMINO_I, TROMINO_L, TETROMINO_O, TETROMINO_T),
        // 소금 자루: 염장 화차 1칸 부재료 수급을 위해 1×1 가중치를 2배로 두고, 2~4칸 묶음도 섞는다.
        ["piece.saltSack"] = new PoolSpec("소금 묶음",
            SHAPE_1, SHAPE_1, DOMINO, TROMINO_L, TROMINO_I, TETROMINO_O),
        // 물통: 텃밭 화차 1칸 부재료 수급을 위해 1×1 가중치를 2배로 두고, 2~4칸 묶음도 섞는다.
        ["piece.verticalTabs"] = new PoolSpec("물통 묶음",
            SHAPE_1, SHAPE_1, DOMINO, TROMINO_L, TROMINO_I, TETROMINO_O)
    };

    internal static bool TryRollMarketVariant(PuzzleItemDefinition _base, int _slotWidth, int _slotHeight,
        System.Random _rng, out PuzzleItemDefinition _variant, out int _clockwiseTurns)
    {
        _variant = _base;
        _clockwiseTurns = 0;
        if (_base == null || _rng == null || !POOLS.TryGetValue(_base.Id, out var spec))
        {
            return false;
        }

        var fitting = new List<(Vector2Int[] Shape, List<int> Turns)>(spec.Shapes.Length);
        foreach (var shape in spec.Shapes)
        {
            var validTurns = CollectFittingTurns(shape, _slotWidth, _slotHeight);
            if (validTurns.Count > 0)
            {
                fitting.Add((shape, validTurns));
            }
        }
        if (fitting.Count == 0)
        {
            return false;
        }

        var chosen = fitting[_rng.Next(fitting.Count)];
        _clockwiseTurns = chosen.Turns[_rng.Next(chosen.Turns.Count)];
        if (chosen.Shape.Length <= 1)
        {
            _variant = _base;
            return true;
        }

        int scaledValue = checked(_base.BaseValue * chosen.Shape.Length);
        _variant = _base.WithPolyominoVariant(spec.BundleDisplayName, chosen.Shape, scaledValue);
        return true;
    }

    static List<int> CollectFittingTurns(IReadOnlyList<Vector2Int> _cells, int _width, int _height)
    {
        var turns = new List<int>(PuzzleRotation.TURN_COUNT);
        if (_cells == null || _cells.Count == 0 || _width <= 0 || _height <= 0)
        {
            return turns;
        }
        for (int turn = 0; turn < PuzzleRotation.TURN_COUNT; turn++)
        {
            var rotation = new PuzzleRotation(_cells, turn);
            bool fits = true;
            for (int i = 0; i < _cells.Count; i++)
            {
                Vector2Int offset = rotation.GetBoardOffset(_cells[i]);
                if (offset.x < 0 || offset.x >= _width || -offset.y < 0 || -offset.y >= _height)
                {
                    fits = false;
                    break;
                }
            }
            if (fits)
            {
                turns.Add(turn);
            }
        }
        return turns;
    }
}
