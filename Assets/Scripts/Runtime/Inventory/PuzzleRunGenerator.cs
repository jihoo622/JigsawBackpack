using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 시드 기반 런 생성기(계획 4장 흐름 1, 6장 지도와 역, 11장 잠정 수치).
// 같은 시드면 같은 지도·역 타입·뎁스·가격 보정·화차 진열이 나온다(재현·검증용). 재입고 추첨은 세션이 같은 시드에서 이어 받는다(5장).
// 지도 생성 파라미터·콘텐츠 세트·지역 템플릿·역 타입은 TrainventoryRunTableData가 단일 원본이고 여기에 상수를 두지 않는다.
// 결과는 런 전용 테이블 세트(PuzzleTableData·PuzzleRouteTableData의 대체 JSON)와 세션 상태(역 타입·뎁스·보정·진열)로 나뉜다.
// 생성 도시는 옛 지도 UI(PuzzleMapNodeView)가 도시 id를 노드에 묶어 두므로 고정 테이블의 도시 id를 그대로 재사용한다(5단계 지도 교체 전까지).
public static class PuzzleRunGenerator
{
    // 육각 축 좌표(q, r)의 6방향 이웃. 간선은 이 방향의 이웃 쌍에만 생긴다(최대 6연결, U5).
    static readonly (int Q, int R)[] HexDirections =
    {
        (1, 0), (1, -1), (0, -1), (-1, 0), (-1, 1), (0, 1)
    };

    internal sealed class Generation
    {
        public int Seed;
        public string ContentSetId;
        public string StartCityId;
        public PuzzleCityData[] Cities;
        public PuzzleRouteData[] Routes;
        public PuzzleRegionData[] Regions;
        // 역 id → 육각 축 좌표(q, r). 5단계 육각 지도가 역 자리와 간선을 그리는 근거다(6장).
        public IReadOnlyDictionary<string, UnityEngine.Vector2Int> HexCells;
        // 역 id → 역 타입 id. 런 동안 고정이다(6장).
        public IReadOnlyDictionary<string, string> StationTypeOf;
        // 역 id → 시작 역에서의 최단 간선 수. 생성 직후 한 번 계산해 고정한다(D24).
        public IReadOnlyDictionary<string, int> Depths;
        // 역 id → 태그 → 가격 보정(%p). 구매·판매에 같은 값을 더하며 런 동안 고정한다(6장).
        public IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> PriceOffsets;
        // 화차고역 id → 런 시작에 추첨한 진열. 런 동안 고정한다(6장).
        public IReadOnlyDictionary<string, IReadOnlyList<PuzzleWagonProductData>> WagonShopStock;
        // 런 전용 테이블 세트. TableManager.CreateRunTables가 읽는 대체 JSON이다.
        public IReadOnlyDictionary<Type, string> TableSources;
    }

    internal static Generation Generate(TableManager _tables, int _seed)
    {
        var run = _tables.Run;
        var mapGen = run.mapGen;
        var set = _tables.DefaultRunContentSet;
        var rng = new System.Random(_seed);

        // 역 후보는 고정 도시 id(옛 지도 UI 호환). 시작 도시는 항상 포함하고 나머지는 시드로 고른다.
        string startCityId = _tables.Puzzle.startCity;
        var fixedCities = (_tables.Puzzle.cities ?? Array.Empty<PuzzleCityData>())
            .Where(_city => _city != null && !string.IsNullOrEmpty(_city.id))
            .ToArray();
        var displayNameOf = fixedCities
            .GroupBy(_city => _city.id, StringComparer.Ordinal)
            .ToDictionary(_group => _group.Key, _group => _group.First().displayName, StringComparer.Ordinal);
        var pool = fixedCities.Select(_city => _city.id)
            .Where(_id => !string.Equals(_id, startCityId, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(_id => _id, StringComparer.Ordinal)
            .ToList();

        int stationCount = rng.Next(mapGen.minCities, mapGen.maxCities + 1);
        var cells = HexCells(mapGen.radius);
        var chosenCells = DrawConnectedCells(rng, cells, stationCount);
        // 첫 칸은 항상 중앙 (0,0)이고 시작 역이 앉는다. 나머지 역은 추첨 순서대로 남은 칸에 앉는다.
        var cityIds = new List<string>(stationCount) { startCityId };
        cityIds.AddRange(Shuffled(rng, pool).Take(stationCount - 1));
        var cellOf = new Dictionary<string, (int Q, int R)>(StringComparer.Ordinal);
        var cityOf = new Dictionary<(int Q, int R), string>();
        for (int i = 0; i < cityIds.Count; i++)
        {
            cellOf[cityIds[i]] = chosenCells[i];
            cityOf[chosenCells[i]] = cityIds[i];
        }

        var edges = BuildEdges(chosenCells, mapGen.extraEdgeChance, rng);
        var depths = MeasureDepths(chosenCells[0], chosenCells, edges);

        var templates = set.regionTemplateIds
            .Select(_id => _tables.RunRegionTemplates.First(_template => _template.id == _id))
            .ToArray();
        var productionTemplates = templates.Where(_template => !_template.tradeHub).ToArray();
        // 집산 템플릿이 없는 세트는 검증을 통과하지 못하지만, 생성기는 생산 템플릿 하나로라도 계속한다.
        var capitalTemplate = templates.FirstOrDefault(_template => _template.tradeHub) ??
            productionTemplates.FirstOrDefault();
        var regionOfCell = AssignRegions(rng, chosenCells, edges, depths, productionTemplates, capitalTemplate);

        // 희귀 수요는 지역 단위로 런마다 추첨해 그 지역 역이 같이 요구한다(5장 희귀 후보).
        var rareTagsOf = new Dictionary<TrainventoryRunRegionTemplateData, string[]>();
        foreach (var template in productionTemplates)
        {
            rareTagsOf[template] = DrawRareTags(rng, template);
        }

        var stationTypeOf = AssignStationTypes(rng, mapGen, cityIds, startCityId, cellOf, edges);
        var stationTypeRowOf = new Dictionary<string, TrainventoryRunStationTypeData>(StringComparer.Ordinal);
        foreach (string typeId in stationTypeOf.Values.Distinct(StringComparer.Ordinal))
        {
            stationTypeRowOf[typeId] = _tables.RunStationTypes.First(_type => _type.id == typeId);
        }

        var marketPieces = set.marketPieceIds
            .Select(_id => _tables.TryGetPiece(_id, out var piece) ? piece : null)
            .Where(_piece => _piece != null)
            .OrderBy(_piece => _piece.id, StringComparer.Ordinal)
            .ToArray();
        var wagonCandidates = set.wagonProductIds
            .Select(_id => (_tables.PuzzleTrade.wagonProducts ?? Array.Empty<PuzzleWagonProductData>())
                .FirstOrDefault(_product => _product != null && _product.id == _id))
            .Where(_product => _product != null)
            .OrderBy(_product => _product.id, StringComparer.Ordinal)
            .ToArray();

        var cities = new List<PuzzleCityData>(cityIds.Count);
        var priceOffsets = new Dictionary<string, IReadOnlyDictionary<string, int>>(StringComparer.Ordinal);
        var wagonShopStock = new Dictionary<string, IReadOnlyList<PuzzleWagonProductData>>(StringComparer.Ordinal);
        foreach (string cityId in cityIds)
        {
            var cell = cellOf[cityId];
            var template = regionOfCell[cell];
            var stationType = stationTypeRowOf[stationTypeOf[cityId]];
            var city = BuildCity(_tables, rng, mapGen, set, template, rareTagsOf, stationType,
                marketPieces, cityId, displayNameOf[cityId], depths[cell], out var offsets);
            // 역별 가격 보정은 런 동안 고정이다(D20). 폭 0(시작 역)은 추첨 없이 0으로 둔다.
            priceOffsets[cityId] = offsets;
            cities.Add(city);
            if (stationType.wagonShopStock)
            {
                var stock = DrawWagonStock(rng, wagonCandidates, mapGen.wagonShopStockCount);
                wagonShopStock[cityId] = stock;
                city.wagonProductIds = stock.Select(_product => _product.id).ToArray();
            }
        }

        var routes = BuildRoutes(mapGen, cityOf, edges);
        var regions = BuildRegions(_tables, templates);

        return new Generation
        {
            Seed = _seed,
            ContentSetId = set.id,
            StartCityId = startCityId,
            Cities = cities.ToArray(),
            Routes = routes,
            Regions = regions,
            StationTypeOf = stationTypeOf,
            HexCells = cellOf.ToDictionary(
                _pair => _pair.Key,
                _pair => new Vector2Int(_pair.Value.Q, _pair.Value.R),
                StringComparer.Ordinal),
            Depths = depths.ToDictionary(
                _pair => cityOf[_pair.Key],
                _pair => _pair.Value,
                StringComparer.Ordinal),
            PriceOffsets = priceOffsets,
            WagonShopStock = wagonShopStock,
            TableSources = BuildTableSources(_tables, templates, mapGen, startCityId, cities.ToArray(), routes, regions)
        };
    }

    // 반지름 r 육각(칸 3r(r+1)+1)의 모든 축 좌표. 중앙부터 거리·q·r 순의 결정적 순서다.
    internal static List<(int Q, int R)> HexCells(int _radius)
    {
        var cells = new List<(int Q, int R)>(3 * _radius * (_radius + 1) + 1);
        for (int q = -_radius; q <= _radius; q++)
        {
            int rMin = Math.Max(-_radius, -q - _radius);
            int rMax = Math.Min(_radius, -q + _radius);
            for (int r = rMin; r <= rMax; r++)
            {
                cells.Add((q, r));
            }
        }
        cells.Sort((_left, _right) =>
        {
            int byDistance = HexDistance(_left, (0, 0)).CompareTo(HexDistance(_right, (0, 0)));
            if (byDistance != 0)
            {
                return byDistance;
            }
            int byQ = _left.Q.CompareTo(_right.Q);
            return byQ != 0 ? byQ : _left.R.CompareTo(_right.R);
        });
        return cells;
    }

    // 육각 거리(축 좌표).
    internal static int HexDistance((int Q, int R) _a, (int Q, int R) _b)
    {
        (int dq, int dr) = (_a.Q - _b.Q, _a.R - _b.R);
        return (Math.Abs(dq) + Math.Abs(dr) + Math.Abs(dq + dr)) / 2;
    }

    // 중앙 (0,0)을 포함해 이웃 간선으로 모두 이어지는 역 칸을 고른다(6장 연결성). 구멍은 허용한다.
    static List<(int Q, int R)> DrawConnectedCells(System.Random _rng, List<(int Q, int R)> _cells, int _count)
    {
        var candidates = _cells.Skip(1).ToList();
        while (true)
        {
            Shuffle(_rng, candidates);
            var chosen = new List<(int Q, int R)>(_count) { _cells[0] };
            chosen.AddRange(candidates.Take(_count - 1));
            if (IsConnected(chosen))
            {
                return chosen;
            }
            // 뽑힘만으로 끊긴 조합은 다시 섞는다(재추첨도 같은 시드를 따른다).
        }
    }

    static bool IsConnected(List<(int Q, int R)> _chosen)
    {
        var set = new HashSet<(int Q, int R)>(_chosen);
        var seen = new HashSet<(int Q, int R)> { _chosen[0] };
        var pending = new Queue<(int Q, int R)>();
        pending.Enqueue(_chosen[0]);
        while (pending.Count > 0)
        {
            var cell = pending.Dequeue();
            foreach (var (_, neighbor) in NeighborsOf(cell, set))
            {
                if (seen.Add(neighbor))
                {
                    pending.Enqueue(neighbor);
                }
            }
        }
        return seen.Count == set.Count;
    }

    // 칸의 육각 이웃 중 선택된 칸만 돌려준다.
    static IEnumerable<((int Q, int R) Cell, (int Q, int R) Neighbor)> NeighborsOf(
        (int Q, int R) _cell, HashSet<(int Q, int R)> _chosen)
    {
        foreach (var (dq, dr) in HexDirections)
        {
            var neighbor = (_cell.Q + dq, _cell.R + dr);
            if (_chosen.Contains(neighbor))
            {
                yield return (_cell, neighbor);
            }
        }
    }

    // 신장 트리를 먼저 만들고 남은 이웃 쌍에 extraEdgeChance로 간선을 더한다(6장). 칸 하나의 이웃은 최대 6이다.
    static HashSet<((int Q, int R), (int Q, int R))> BuildEdges(
        List<(int Q, int R)> _cells, float _extraEdgeChance, System.Random _rng)
    {
        var chosen = new HashSet<(int Q, int R)>(_cells);
        // 후보 쌍을 결정적 순서로 모은 뒤 한 번 섞는다. 트리 구성과 추가 간선이 같은 순서를 쓴다.
        var pairs = new List<((int Q, int R), (int Q, int R))>();
        foreach (var cell in _cells)
        {
            foreach (var (_, neighbor) in NeighborsOf(cell, chosen))
            {
                if (CellLess(cell, neighbor))
                {
                    pairs.Add((cell, neighbor));
                }
            }
        }
        Shuffle(_rng, pairs);

        var index = new Dictionary<(int Q, int R), int>();
        for (int i = 0; i < _cells.Count; i++)
        {
            index[_cells[i]] = i;
        }
        var parent = Enumerable.Range(0, _cells.Count).ToArray();
        var edges = new HashSet<((int Q, int R), (int Q, int R))>();
        foreach (var (a, b) in pairs)
        {
            if (Union(parent, index[a], index[b]))
            {
                edges.Add(NormalizeEdge(a, b));
            }
        }
        foreach (var (a, b) in pairs)
        {
            if (!edges.Contains(NormalizeEdge(a, b)) && _rng.NextDouble() < _extraEdgeChance)
            {
                edges.Add(NormalizeEdge(a, b));
            }
        }
        return edges;
    }

    // 칸의 결정적 순서 비교(q, r).
    static bool CellLess((int Q, int R) _a, (int Q, int R) _b)
    {
        return _a.Q != _b.Q ? _a.Q < _b.Q : _a.R < _b.R;
    }

    static ((int Q, int R), (int Q, int R)) NormalizeEdge((int Q, int R) _a, (int Q, int R) _b)
    {
        return CellLess(_a, _b) ? (_a, _b) : (_b, _a);
    }

    static bool Union(int[] _parent, int _a, int _b)
    {
        while (_parent[_a] != _a)
        {
            _a = _parent[_a];
        }
        while (_parent[_b] != _b)
        {
            _b = _parent[_b];
        }
        if (_a == _b)
        {
            return false;
        }
        _parent[Math.Max(_a, _b)] = Math.Min(_a, _b);
        return true;
    }

    // 시작 역 (0,0)에서 BFS 최단 간선 수로 뎁스를 계산해 고정한다(6장).
    static Dictionary<(int Q, int R), int> MeasureDepths(
        (int Q, int R) _start, List<(int Q, int R)> _cells, HashSet<((int Q, int R), (int Q, int R))> _edges)
    {
        var adjacency = new Dictionary<(int Q, int R), List<(int Q, int R)>>();
        foreach (var (a, b) in _edges)
        {
            AddNeighbor(adjacency, a, b);
            AddNeighbor(adjacency, b, a);
        }
        var depths = new Dictionary<(int Q, int R), int> { [_start] = 0 };
        var pending = new Queue<(int Q, int R)>();
        pending.Enqueue(_start);
        while (pending.Count > 0)
        {
            var cell = pending.Dequeue();
            if (!adjacency.TryGetValue(cell, out var neighbors))
            {
                continue;
            }
            foreach (var neighbor in neighbors)
            {
                if (depths.TryAdd(neighbor, depths[cell] + 1))
                {
                    pending.Enqueue(neighbor);
                }
            }
        }
        return depths;
    }

    static void AddNeighbor(Dictionary<(int Q, int R), List<(int Q, int R)>> _adjacency,
        (int Q, int R) _from, (int Q, int R) _to)
    {
        if (!_adjacency.TryGetValue(_from, out var list))
        {
            list = new List<(int Q, int R)>();
            _adjacency.Add(_from, list);
        }
        list.Add(_to);
    }

    // 지역 배치(6장). 중앙 역과 그 이웃 일부는 수도권, 나머지는 바깥 고리 씨앗에서 간선 거리로 나눈다.
    static Dictionary<(int Q, int R), TrainventoryRunRegionTemplateData> AssignRegions(
        System.Random _rng, List<(int Q, int R)> _cells, HashSet<((int Q, int R), (int Q, int R))> _edges,
        Dictionary<(int Q, int R), int> _depths, TrainventoryRunRegionTemplateData[] _production,
        TrainventoryRunRegionTemplateData _capital)
    {
        var chosen = new HashSet<(int Q, int R)>(_cells);
        var capital = new HashSet<(int Q, int R)> { _cells[0] };
        foreach (var (_, neighbor) in NeighborsOf(_cells[0], chosen))
        {
            if (_rng.NextDouble() < 0.5)
            {
                capital.Add(neighbor);
            }
        }

        var regionOf = new Dictionary<(int Q, int R), TrainventoryRunRegionTemplateData>();
        foreach (var cell in _cells)
        {
            if (capital.Contains(cell))
            {
                regionOf[cell] = _capital;
            }
        }

        // 생산 지역 씨앗을 바깥 고리 방향에 놓는다. 여럿이면 방향을 균등하게 나누고 시작 방향은 시드로 정한다.
        int rotation = _rng.Next(HexDirections.Length);
        int step = Math.Max(1, HexDirections.Length / Math.Max(1, _production.Length));
        var seeds = new List<((int Q, int R) Cell, TrainventoryRunRegionTemplateData Template)>();
        for (int k = 0; k < _production.Length; k++)
        {
            var direction = HexDirections[(rotation + k * step) % HexDirections.Length];
            var seed = FindSeedCell(direction, chosen, capital, seeds);
            seeds.Add((seed, _production[k]));
        }

        // 멀티소스 BFS: 간선 거리가 가장 가까운 씨앗이 가져가고, 동률이면 씨앗 순서가 앞선 쪽이 가져간다.
        // 수도권 역은 가져가지 않지만 길 목적으로는 지나갈 수 있으므로 탐색은 수도권을 통과한다.
        var best = new Dictionary<(int Q, int R), (int Distance, int Seed)>();
        var pending = new Queue<((int Q, int R) Cell, int Distance, int Seed)>();
        for (int k = 0; k < seeds.Count; k++)
        {
            best[seeds[k].Cell] = (0, k);
            pending.Enqueue((seeds[k].Cell, 0, k));
        }
        while (pending.Count > 0)
        {
            var (cell, distance, seed) = pending.Dequeue();
            if (best.TryGetValue(cell, out var current) && (current.Distance < distance ||
                (current.Distance == distance && current.Seed < seed)))
            {
                continue;
            }
            foreach (var (_, neighbor) in NeighborsOf(cell, chosen))
            {
                var candidate = (distance + 1, seed);
                if (!best.TryGetValue(neighbor, out var known) || candidate.Item1 < known.Distance ||
                    (candidate.Item1 == known.Distance && candidate.Item2 < known.Seed))
                {
                    best[neighbor] = candidate;
                    pending.Enqueue((neighbor, candidate.Item1, candidate.Item2));
                }
            }
        }
        foreach (var pair in best)
        {
            if (!capital.Contains(pair.Key))
            {
                regionOf[pair.Key] = _production[pair.Value.Seed];
            }
        }
        return regionOf;
    }

    // 방향 바깥에서 안쪽으로 걸어 첫 선택 칸을 씨앗으로 쓴다. 수도권과 앞 씨앗은 피한다.
    static (int Q, int R) FindSeedCell((int Q, int R) _direction, HashSet<(int Q, int R)> _chosen,
        HashSet<(int Q, int R)> _capital, List<((int Q, int R), TrainventoryRunRegionTemplateData)> _seeds)
    {
        var taken = _seeds.Select(_seed => _seed.Item1).ToHashSet();
        for (int distance = _chosen.Max(_cell => HexDistance(_cell, (0, 0))); distance >= 1; distance--)
        {
            var cell = (_direction.Q * distance, _direction.R * distance);
            if (_chosen.Contains(cell) && !_capital.Contains(cell) && !taken.Contains(cell))
            {
                return cell;
            }
        }
        // 그 방향에 자리가 없으면 가장 먼 남은 칸을 쓴다(결정적 순서).
        return _chosen
            .Where(_cell => !_capital.Contains(_cell) && !taken.Contains(_cell))
            .OrderByDescending(_cell => HexDistance(_cell, (0, 0)))
            .ThenBy(_cell => _cell.Q)
            .ThenBy(_cell => _cell.R)
            .First();
    }

    // 희귀 수요 후보 중 rareTagCount개를 추첨한다. 결과는 id 오름차순으로 고정한다.
    static string[] DrawRareTags(System.Random _rng, TrainventoryRunRegionTemplateData _template)
    {
        var candidates = (_template.rareTags ?? Array.Empty<string>())
            .OrderBy(_tag => _tag, StringComparer.Ordinal)
            .ToList();
        int count = Math.Min(Math.Max(0, _template.rareTagCount), candidates.Count);
        Shuffle(_rng, candidates);
        return candidates.Take(count).OrderBy(_tag => _tag, StringComparer.Ordinal).ToArray();
    }

    // 역 타입 무작위 배치(6장). 시작 역은 고정이고 보장 개수는 같은 타입끼리 이웃하지 않게 놓는다(불가능할 때만 폴백).
    static Dictionary<string, string> AssignStationTypes(System.Random _rng, TrainventoryRunMapGenData _mapGen,
        List<string> _cityIds, string _startCityId, Dictionary<string, (int Q, int R)> _cellOf,
        HashSet<((int Q, int R), (int Q, int R))> _edges)
    {
        var cellOfByCell = new Dictionary<(int Q, int R), string>();
        foreach (var pair in _cellOf)
        {
            cellOfByCell[pair.Value] = pair.Key;
        }
        var adjacency = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var (a, b) in _edges)
        {
            Link(adjacency, cellOfByCell[a], cellOfByCell[b]);
            Link(adjacency, cellOfByCell[b], cellOfByCell[a]);
        }

        var result = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [_startCityId] = _mapGen.startStationTypeId
        };
        foreach (var row in _mapGen.stationCounts ?? Array.Empty<TrainventoryRunStationCountData>())
        {
            if (row == null || row.count <= 0)
            {
                continue;
            }
            var candidates = _cityIds.Where(_id => !result.ContainsKey(_id)).ToList();
            Shuffle(_rng, candidates);
            var placed = new List<string>(row.count);
            foreach (string candidate in candidates)
            {
                if (placed.Count >= row.count)
                {
                    break;
                }
                bool neighborPlaced = adjacency.TryGetValue(candidate, out var neighbors) &&
                    neighbors.Any(_neighbor => placed.Contains(_neighbor));
                if (!neighborPlaced)
                {
                    placed.Add(candidate);
                }
            }
            // 폴백: 이웃 제약으로 개수를 채우지 못하면 제약을 무시하고 남은 후보로 채운다(6장).
            foreach (string candidate in candidates)
            {
                if (placed.Count >= row.count)
                {
                    break;
                }
                if (!placed.Contains(candidate))
                {
                    placed.Add(candidate);
                }
            }
            foreach (string placedCity in placed)
            {
                result[placedCity] = row.stationTypeId;
            }
        }
        // 보장 개수에 못 든 역은 시작 역 타입(일반역)으로 채운다.
        foreach (string cityId in _cityIds)
        {
            if (!result.ContainsKey(cityId))
            {
                result[cityId] = _mapGen.startStationTypeId;
            }
        }
        return result;
    }

    static void Link(Dictionary<string, HashSet<string>> _adjacency, string _a, string _b)
    {
        if (!_adjacency.TryGetValue(_a, out var set))
        {
            set = new HashSet<string>(StringComparer.Ordinal);
            _adjacency.Add(_a, set);
        }
        set.Add(_b);
    }

    // 도시 행(런타임 모델). 태그 규칙은 지역 템플릿 등급에서, 기본 배율은 템플릿의 역 기본 배율에서 온다.
    static PuzzleCityData BuildCity(TableManager _tables, System.Random _rng, TrainventoryRunMapGenData _mapGen,
        TrainventoryRunContentSetData _set, TrainventoryRunRegionTemplateData _template,
        Dictionary<TrainventoryRunRegionTemplateData, string[]> _rareTagsOf,
        TrainventoryRunStationTypeData _stationType, PuzzlePieceData[] _marketPieces,
        string _cityId, string _displayName, int _depth, out IReadOnlyDictionary<string, int> _offsets)
    {
        var rareTags = _template.tradeHub ? Array.Empty<string>()
            : _rareTagsOf.TryGetValue(_template, out var tags) ? tags : Array.Empty<string>();
        var (tagPrices, offsetOrder) = BuildTagPrices(_tables, _template, rareTags);

        // 역별 가격 보정(6장): 폭 = min(뎁스 × depthStepPercent, maxDepthPercent)%p, 5%p 단위 균등 추첨.
        var offsets = new Dictionary<string, int>(StringComparer.Ordinal);
        int width = Math.Min(_depth * _mapGen.depthStepPercent, _mapGen.maxDepthPercent);
        if (width > 0 && _mapGen.stepUnitPercent > 0)
        {
            int steps = width / _mapGen.stepUnitPercent;
            foreach (string tag in offsetOrder)
            {
                offsets[tag] = _mapGen.stepUnitPercent * _rng.Next(-steps, steps + 1);
            }
        }
        _offsets = offsets;

        string specialtyTag = null;
        var placements = new List<PuzzleStartingPlacementData>();
        if (!_template.tradeHub && (_template.commonTags ?? Array.Empty<string>()).Length > 0)
        {
            // 대표 특산품은 흔함 태그에서 추첨하고, 그 태그를 가진 세트 품목을 고정 재고로 하나 놓는다.
            var commonTags = _template.commonTags.OrderBy(_tag => _tag, StringComparer.Ordinal).ToList();
            specialtyTag = commonTags[_rng.Next(commonTags.Count)];
            var piece = _marketPieces.FirstOrDefault(_item => (_item.tags ?? Array.Empty<string>()).Contains(specialtyTag));
            if (piece != null)
            {
                placements.Add(new PuzzleStartingPlacementData
                {
                    id = _cityId + ".specialty",
                    pieceId = piece.id,
                    x = 1,
                    y = 2,
                    clockwiseTurns = 0
                });
            }
        }

        return new PuzzleCityData
        {
            id = _cityId,
            displayName = _displayName,
            regionId = _template.targetRegionId,
            buyEnabled = true,
            sellEnabled = true,
            buyPercentOfBaseValue = _template.basePricePercent,
            sellPercentOfFinalValue = _template.basePricePercent,
            tagPrices = tagPrices.ToArray(),
            market = new PuzzleBoardData
            {
                width = _mapGen.marketWidth,
                height = _mapGen.marketHeight,
                startingPlacements = placements.ToArray()
            },
            generalStockId = _set.generalStockProfileId,
            regionalStockId = _template.stockProfileId,
            workshopIds = _stationType.workshopIds ?? Array.Empty<string>(),
            wagonProductIds = Array.Empty<string>(),
            landmark = _template.tradeHub,
            mapLabelImportance = _template.tradeHub ? 300 : 60,
            specialtyTag = specialtyTag
        };
    }

    // 지역 등급을 도시 태그 규칙으로 바꾼다. 흔함·귀함은 판매 등급 표의 배율을 그대로 쓰고, 희귀는 귀함 자리를 대신한다.
    // 보정을 더할 태그 순서(흔함 → 귀함 → 희귀, 각각 id 오름차순)도 함께 돌려준다.
    static (List<PuzzleCityTagPriceData> Prices, List<string> OffsetOrder) BuildTagPrices(
        TableManager _tables, TrainventoryRunRegionTemplateData _template, string[] _rareTags)
    {
        var prices = new List<PuzzleCityTagPriceData>();
        var order = new List<string>();
        int commonBuy = SellGradePercent(_tables, TableManager.SELL_GRADE_COMMON, 70);
        int expensiveBuy = SellGradePercent(_tables, TableManager.SELL_GRADE_EXPENSIVE, 130);
        int rareBuy = SellGradePercent(_tables, TableManager.SELL_GRADE_RARE, 200);
        foreach (string tag in Sorted(_template.commonTags))
        {
            prices.Add(new PuzzleCityTagPriceData
            {
                tag = tag,
                priority = 1000 + prices.Count,
                buyPercent = commonBuy,
                sellGradeId = TableManager.SELL_GRADE_COMMON
            });
            order.Add(tag);
        }
        var rare = new HashSet<string>(_rareTags, StringComparer.Ordinal);
        foreach (string tag in Sorted(_template.expensiveTags).Where(_tag => !rare.Contains(_tag)))
        {
            prices.Add(new PuzzleCityTagPriceData
            {
                tag = tag,
                priority = 2000 + prices.Count,
                buyPercent = expensiveBuy,
                sellGradeId = TableManager.SELL_GRADE_EXPENSIVE
            });
            order.Add(tag);
        }
        foreach (string tag in Sorted(_rareTags))
        {
            prices.Add(new PuzzleCityTagPriceData
            {
                tag = tag,
                priority = 3000 + prices.Count,
                buyPercent = rareBuy,
                sellGradeId = TableManager.SELL_GRADE_RARE
            });
            order.Add(tag);
        }
        return (prices, order);
    }

    // 판매 등급 배율을 구매 배율로도 쓴다(기존 고정 데이터와 같은 모양). 등급이 없으면 임시 기본값을 쓴다.
    static int SellGradePercent(TableManager _tables, string _gradeId, int _fallback)
    {
        return _tables.TryGetSellGrade(_gradeId, out var grade) ? grade.sellPercent : _fallback;
    }

    static IEnumerable<string> Sorted(string[] _tags)
    {
        return (_tags ?? Array.Empty<string>()).OrderBy(_tag => _tag, StringComparer.Ordinal);
    }

    // 화차고 진열(6장): 세트 화차 상품에서 중복 없이 추첨해 런 동안 고정한다.
    static IReadOnlyList<PuzzleWagonProductData> DrawWagonStock(System.Random _rng,
        PuzzleWagonProductData[] _candidates, int _count)
    {
        var pool = _candidates.ToList();
        Shuffle(_rng, pool);
        return pool.Take(Math.Min(Math.Max(1, _count), pool.Count))
            .OrderBy(_product => _product.price)
            .ThenBy(_product => _product.id, StringComparer.Ordinal)
            .ToList();
    }

    // 양방향 노선(6장): 거리 1 통일, 운임은 기본요금이며 거리 요금은 없다. 폴라인은 그리기 전용 자리 표시다.
    static PuzzleRouteData[] BuildRoutes(TrainventoryRunMapGenData _mapGen,
        Dictionary<(int Q, int R), string> _cityOf, HashSet<((int Q, int R), (int Q, int R))> _edges)
    {
        var routes = new List<PuzzleRouteData>();
        foreach (var (a, b) in _edges)
        {
            var (ax, ay) = HexPixel(a);
            var (bx, by) = HexPixel(b);
            routes.Add(new PuzzleRouteData
            {
                fromCityId = _cityOf[a],
                toCityId = _cityOf[b],
                distance = 1,
                highSpeed = false,
                cost = _mapGen.baseFare,
                points = new[] { (float)ax, (float)ay, (float)bx, (float)by }
            });
            routes.Add(new PuzzleRouteData
            {
                fromCityId = _cityOf[b],
                toCityId = _cityOf[a],
                distance = 1,
                highSpeed = false,
                cost = _mapGen.baseFare,
                points = new[] { (float)bx, (float)by, (float)ax, (float)ay }
            });
        }
        return routes
            .OrderBy(_route => _route.fromCityId, StringComparer.Ordinal)
            .ThenBy(_route => _route.toCityId, StringComparer.Ordinal)
            .ToArray();
    }

    // 육각 축 좌표를 픽셀 좌표로 바꾼다. 노선 표의 points(선분 끝점) 자리 표시값으로, 쓰임은 없지만 옛 지도 도구와 같은 자리를 가리킨다.
    // 뾰족위(pointy-top) 규칙은 지도 UI(PuzzleMapView.HexPixel)와 같은 방향이다.
    static (int X, int Y) HexPixel((int Q, int R) _cell)
    {
        return (100 * _cell.Q + 50 * _cell.R, 87 * _cell.R);
    }

    // 런 테이블의 지역 행. 템플릿이 대상 지역 행의 이름·생산 태그·집산 여부를 대신한다(옛 지도 UI 호환).
    static PuzzleRegionData[] BuildRegions(TableManager _tables, TrainventoryRunRegionTemplateData[] _templates)
    {
        var templateByTarget = _templates
            .GroupBy(_template => _template.targetRegionId, StringComparer.Ordinal)
            .ToDictionary(_group => _group.Key, _group => _group.First(), StringComparer.Ordinal);
        return (_tables.Puzzle.regions ?? Array.Empty<PuzzleRegionData>())
            .Where(_region => _region != null && !string.IsNullOrEmpty(_region.id))
            .Select(_region =>
            {
                var row = new PuzzleRegionData
                {
                    id = _region.id,
                    displayName = _region.displayName,
                    specialtyTags = _region.specialtyTags ?? Array.Empty<string>(),
                    productionTags = _region.productionTags ?? Array.Empty<string>(),
                    pricePercent = _region.pricePercent,
                    tradeHub = _region.tradeHub,
                    mapLabelPriority = _region.mapLabelPriority
                };
                if (templateByTarget.TryGetValue(_region.id, out var template))
                {
                    row.displayName = template.displayName;
                    row.productionTags = template.productionTags ?? Array.Empty<string>();
                    // 생산 지역의 지역 특산품은 생산 태그 전체다(지역 재고 검증이 특산 태그를 요구한다).
                    row.specialtyTags = template.tradeHub ? Array.Empty<string>() : row.productionTags;
                    row.tradeHub = template.tradeHub;
                }
                return row;
            })
            .ToArray();
    }

    // 런 전용 테이블 JSON. 원본을 JSON 왕복으로 복제한 뒤 생성 결과로 바꾼다(TableManager.Load의 대체 원본 경로).
    static IReadOnlyDictionary<Type, string> BuildTableSources(TableManager _tables,
        TrainventoryRunRegionTemplateData[] _templates, TrainventoryRunMapGenData _mapGen,
        string _startCityId, PuzzleCityData[] _cities, PuzzleRouteData[] _routes, PuzzleRegionData[] _regions)
    {
        var puzzle = JsonUtility.FromJson<PuzzleTableData>(JsonUtility.ToJson(_tables.Puzzle));
        puzzle.startCity = _startCityId;
        // 예정 목적지(★)는 런마다 다른 지도에서 의미가 없으므로 끈다.
        puzzle.planningTargetCityId = string.Empty;
        puzzle.cities = _cities;
        puzzle.regions = _regions;

        var routeTable = JsonUtility.FromJson<PuzzleRouteTableData>(JsonUtility.ToJson(_tables.PuzzleRoute));
        routeTable.defaultBaseCost = _mapGen.baseFare;
        routeTable.costPerCell = _mapGen.cellFare;
        // 거리 1 통일이라 거리 요금 항은 없다(6장). 운임 = 기본요금 + 점유 칸 × 적재 단가.
        routeTable.costPerDistance = 0;
        routeTable.routes = _routes;

        // 지역 특색 화차의 판매 지역이 런에서 사라진 옛 지역 행이면 흡수한 템플릿의 지역으로 고쳐 쓴다.
        var absorbedBy = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var template in _templates)
        {
            foreach (string regionId in template.absorbedRegionIds ?? Array.Empty<string>())
            {
                absorbedBy[regionId] = template.targetRegionId;
            }
        }
        var trade = JsonUtility.FromJson<PuzzleTradeTableData>(JsonUtility.ToJson(_tables.PuzzleTrade));
        foreach (var product in trade.wagonProducts ?? Array.Empty<PuzzleWagonProductData>())
        {
            if (!string.IsNullOrEmpty(product?.saleRegionId) &&
                absorbedBy.TryGetValue(product.saleRegionId, out string targetRegionId))
            {
                product.saleRegionId = targetRegionId;
            }
        }

        return new Dictionary<Type, string>
        {
            [typeof(PuzzleTableData)] = JsonUtility.ToJson(puzzle),
            [typeof(PuzzleRouteTableData)] = JsonUtility.ToJson(routeTable),
            [typeof(PuzzleTradeTableData)] = JsonUtility.ToJson(trade),
            // 첫 선호 소문은 고정 지도의 마을·등급을 전제한다. 런에서는 끈다(JsonUtility는 null을 JSON에 못 쓰므로 최소 원본을 만든다).
            [typeof(PuzzleRumorTableData)] = BuildRumorSource(_tables)
        };
    }

    // firstPreference를 뺀 소문 테이블 원본. 나머지 값(소문 종류 행·재생 주기·제외 품목)은 원본을 따른다.
    // 종류 행(6단계)은 행마다 JsonUtility로 직렬화한다. 필드를 손으로 나열하면 나중에 새 필드가 조용히 빠진다.
    static string BuildRumorSource(TableManager _tables)
    {
        var rumor = JsonUtility.FromJson<PuzzleRumorTableData>(JsonUtility.ToJson(_tables.PuzzleRumor));
        var excludedIds = (rumor.excludedItemIds ?? Array.Empty<string>())
            .Select(_id => "\"" + _id.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"");
        var kinds = (rumor.kinds ?? Array.Empty<PuzzleRumorKindRowData>()).Select(JsonUtility.ToJson);
        return "{\"status\":\"run\",\"note\":\"런마다 지도가 달라 고정 시작 마을의 선호 소문(firstPreference)은 쓰지 않는다(피벗 4단계).\"" +
            ",\"excludedItemIds\":[" + string.Join(",", excludedIds) + "]" +
            ",\"refreshHours\":" + rumor.refreshHours.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            ",\"kinds\":[" + string.Join(",", kinds) + "]}";
    }

    static IEnumerable<T> Shuffled<T>(System.Random _rng, IEnumerable<T> _source)
    {
        var list = _source.ToList();
        Shuffle(_rng, list);
        return list;
    }

    // Fisher-Yates. 모든 추첨은 이 헬퍼와 System.Random만 쓴다(시드 재현 보장).
    static void Shuffle<T>(System.Random _rng, List<T> _list)
    {
        for (int i = _list.Count - 1; i > 0; i--)
        {
            int j = _rng.Next(i + 1);
            (_list[i], _list[j]) = (_list[j], _list[i]);
        }
    }
}
