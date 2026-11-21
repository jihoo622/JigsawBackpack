using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// 현재 테이블로 경제를 플레이 없이 확인한다. 계산은 모두 EconomyProbe·EconomySimulation(실제 게임 코드)을 거친다.
// 품목: 최저 구매처·최고 판매처 / 노선: 칸당 차익·1량 시간당 이익 / 시뮬레이션: 봇 N판의 일자별 자금과 지출 항목.
public sealed class EconomyAnalyzerWindow : EditorWindow
{
    const string MENU = "Tools/MyJG/Economy Analyzer";
    const string EXPORT_FOLDER = "Logs/Economy";
    const float CHART_HEIGHT = 220f;
    static readonly string[] TABS = { "품목", "노선", "태그 판정", "시뮬레이션" };
    static readonly string[] ROUTE_SORTS = { "1량 시간당 이익", "칸당 차익", "출발 도시" };

    int tab;
    int routeSort;
    bool chartAssets;
    Vector2 scroll;
    string error;
    List<EconomyItemRow> itemRows;
    List<EconomyRouteRow> routeRows;
    List<EconomyTagRow> tagRows;
    string[] tagCityOptions = Array.Empty<string>(), tagItemOptions = Array.Empty<string>();
    int tagCity, tagItem;
    bool tagConflictsOnly, tagStockedOnly;
    EconomySimulationReport report;
    readonly EconomySimulationSettings settings = new EconomySimulationSettings();
    bool simShowRounds = true;

    [MenuItem(MENU)]
    static void Open()
    {
        GetWindow<EconomyAnalyzerWindow>("경제 분석");
    }

    void OnGUI()
    {
        tab = GUILayout.Toolbar(tab, TABS);
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorGUILayout.HelpBox("플레이 중에는 실행하지 않는다. 편집 모드에서 현재 테이블로 계산한다.", MessageType.Info);
            return;
        }
        if (!string.IsNullOrEmpty(error))
        {
            EditorGUILayout.HelpBox(error, MessageType.Error);
        }

        scroll = EditorGUILayout.BeginScrollView(scroll);
        switch (tab)
        {
            case 0:
                DrawItems();
                break;
            case 1:
                DrawRoutes();
                break;
            case 2:
                DrawTags();
                break;
            default:
                DrawSimulation();
                break;
        }
        EditorGUILayout.EndScrollView();
    }

    bool Guard(Action _action)
    {
        error = null;
        try
        {
            _action();
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            Debug.LogException(exception);
            return false;
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    #region 품목

    void DrawItems()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("계산", GUILayout.Width(80)))
            {
                Guard(() => itemRows = EconomyProbe.BuildItemRows());
            }
            using (new EditorGUI.DisabledScope(itemRows == null))
            {
                if (GUILayout.Button("CSV 내보내기", GUILayout.Width(100)))
                {
                    Guard(ExportItems);
                }
            }
        }
        EditorGUILayout.HelpBox("기본 가치 기준이다. 시너지·신선도·동물 효과로 바뀌는 실제 가치는 시뮬레이션 탭에서 본다. 구매처는 시장 후보(고정·추첨)에 오르는 도시만 센다.", MessageType.None);
        if (itemRows == null)
        {
            return;
        }

        Row(true, ("품목", 140), ("기본", 40), ("칸", 30), ("입고", 40), ("최저 구매처", 160), ("최고 판매처", 160), ("차익", 50), ("칸당", 50));
        foreach (var row in itemRows.OrderByDescending(_row => _row.MarginPerCell).ThenBy(_row => _row.ItemId, StringComparer.Ordinal))
        {
            Row(false,
                (row.DisplayName + (row.ExcludeFromMarket ? " *" : ""), 140),
                (row.BaseValue.ToString(), 40),
                (row.Cells.ToString(), 30),
                (row.StockedCityCount.ToString(), 40),
                (row.CheapestBuyCityId == null ? "-" : $"{EconomyProbe.CityName(row.CheapestBuyCityId)} {row.CheapestBuyPrice}", 160),
                (row.BestSellCityId == null ? "-" : $"{EconomyProbe.CityName(row.BestSellCityId)} {row.BestSellPrice}", 160),
                (row.HasMargin ? row.Margin.ToString() : "-", 50),
                (row.HasMargin ? row.MarginPerCell.ToString("0.0") : "-", 50));
        }
        EditorGUILayout.LabelField("* 시장 제외 품목", EditorStyles.miniLabel);
    }

    void ExportItems()
    {
        var csv = new StringBuilder("itemId,name,baseValue,cells,stockedCities,excludeFromMarket,cheapestBuyCity,cheapestBuyPrice,bestSellCity,bestSellPrice,margin,marginPerCell\n");
        foreach (var row in itemRows)
        {
            csv.AppendLine(string.Join(",", row.ItemId, Csv(row.DisplayName), row.BaseValue, row.Cells, row.StockedCityCount, row.ExcludeFromMarket,
                row.CheapestBuyCityId, row.CheapestBuyCityId == null ? "" : row.CheapestBuyPrice.ToString(),
                row.BestSellCityId, row.BestSellCityId == null ? "" : row.BestSellPrice.ToString(),
                row.Margin, row.MarginPerCell.ToString("0.###")));
        }
        Reveal(WriteExport("items", ("items.csv", csv.ToString())));
    }

    #endregion

    #region 노선

    void DrawRoutes()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("계산", GUILayout.Width(80)))
            {
                Guard(() => routeRows = EconomyProbe.BuildRouteRows());
            }
            using (new EditorGUI.DisabledScope(routeRows == null))
            {
                if (GUILayout.Button("CSV 내보내기", GUILayout.Width(100)))
                {
                    Guard(ExportRoutes);
                }
            }
            GUILayout.Label("정렬", GUILayout.Width(30));
            routeSort = EditorGUILayout.Popup(routeSort, ROUTE_SORTS, GUILayout.Width(120));
        }
        EditorGUILayout.HelpBox("출발 시장 후보 중 칸당 차익이 가장 큰 품목 하나로 객차 1량을 채운다고 가정한다(* 고정 입고). 1량 시간당 이익 = (칸당 차익 × 객차 칸 수 − 만차 운임) ÷ 노선 거리.", MessageType.None);
        if (routeRows == null)
        {
            return;
        }

        IEnumerable<EconomyRouteRow> rows = routeSort == 0 ? routeRows.OrderByDescending(_row => _row.WagonProfitPerHour)
            : routeSort == 1 ? routeRows.OrderByDescending(_row => _row.BestProfitPerCell)
            : routeRows.OrderBy(_row => _row.FromCityId, StringComparer.Ordinal).ThenBy(_row => _row.ToCityId, StringComparer.Ordinal);
        Row(true, ("노선", 220), ("시간", 50), ("운임 빈/만", 70), ("최적 품목", 130), ("매입→매도", 80), ("칸당", 50), ("1량/시간", 60));
        foreach (var row in rows)
        {
            Row(false,
                ($"{EconomyProbe.CityName(row.FromCityId)} → {EconomyProbe.CityName(row.ToCityId)}", 220),
                (Hours(row.TravelHours), 50),
                ($"{row.EmptyCost}/{row.FullWagonCost}", 70),
                (row.BestItemId == null ? "-" : EconomyProbe.ItemName(row.BestItemId) + (row.BestItemFixed ? " *" : ""), 130),
                (row.BestItemId == null ? "-" : $"{row.BestBuy}→{row.BestSell}", 80),
                (row.BestProfitPerCell.ToString("0.0"), 50),
                (row.WagonProfitPerHour.ToString("0.0"), 60));
        }
    }

    void ExportRoutes()
    {
        var csv = new StringBuilder("fromCity,toCity,travelHours,emptyCost,fullWagonCost,bestItem,bestItemFixed,buy,sell,profitPerCell,wagonProfitPerHour\n");
        foreach (var row in routeRows)
        {
            csv.AppendLine(string.Join(",", row.FromCityId, row.ToCityId, row.TravelHours, row.EmptyCost, row.FullWagonCost,
                row.BestItemId, row.BestItemFixed, row.BestBuy, row.BestSell,
                row.BestProfitPerCell.ToString("0.###"), row.WagonProfitPerHour.ToString("0.###")));
        }
        Reveal(WriteExport("routes", ("routes.csv", csv.ToString())));
    }

    #endregion

    #region 태그 판정

    void DrawTags()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("계산", GUILayout.Width(80)))
            {
                Guard(() =>
                {
                    tagRows = EconomyProbe.BuildTagRows();
                    tagCityOptions = new[] { "전체 도시" }.Concat(tagRows.Select(_row => _row.CityId).Distinct()).ToArray();
                    tagItemOptions = new[] { "전체 품목" }.Concat(tagRows.Select(_row => _row.ItemId).Distinct()).ToArray();
                    tagCity = Mathf.Min(tagCity, tagCityOptions.Length - 1);
                    tagItem = Mathf.Min(tagItem, tagItemOptions.Length - 1);
                });
            }
            using (new EditorGUI.DisabledScope(tagRows == null))
            {
                if (GUILayout.Button("CSV 내보내기", GUILayout.Width(100)))
                {
                    Guard(ExportTags);
                }
            }
        }
        EditorGUILayout.HelpBox("품목×도시마다 실제 거래가 고르는 규칙이다. 일치하는 태그 규칙 중 priority가 가장 높은 하나를 쓰고, 없으면 도시 기본 배율(일반)을 쓴다. 최종 배율은 지역 물가를 곱한 값이다.", MessageType.None);
        if (tagRows == null)
        {
            return;
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            tagCity = EditorGUILayout.Popup(tagCity, tagCityOptions.Select(CityLabel).ToArray(), GUILayout.Width(180));
            tagItem = EditorGUILayout.Popup(tagItem, tagItemOptions.Select(ItemLabel).ToArray(), GUILayout.Width(160));
            tagConflictsOnly = EditorGUILayout.ToggleLeft("복수 일치만", tagConflictsOnly, GUILayout.Width(90));
            tagStockedOnly = EditorGUILayout.ToggleLeft("그 도시 입고 품목만", tagStockedOnly, GUILayout.Width(130));
        }

        Row(true, ("도시", 110), ("품목", 100), ("태그", 150), ("적용", 90), ("구매/판매", 70), ("최종", 90), ("일치 규칙(우선순위 순)", 260));
        foreach (var row in tagRows.Where(TagRowVisible))
        {
            Row(false,
                (EconomyProbe.CityName(row.CityId), 110),
                (EconomyProbe.ItemName(row.ItemId) + (row.Stocked ? "" : " ·"), 100),
                (row.ItemTags, 150),
                (row.Category + (row.AppliedTag == null ? "" : " " + row.AppliedTag), 90),
                ($"{row.BuyPercent}/{row.SellPercent}", 70),
                ($"{row.EffectiveBuyPercent:0.#}/{row.EffectiveSellPercent:0.#}", 90),
                (row.MatchCount == 0 ? "-" : row.Matches, 260));
        }
        EditorGUILayout.LabelField("· 그 도시 시장 후보에 없는 품목(다른 곳에서 사 와서 파는 경우만 해당)", EditorStyles.miniLabel);
    }

    bool TagRowVisible(EconomyTagRow _row)
    {
        return (tagCity == 0 || _row.CityId == tagCityOptions[tagCity]) &&
            (tagItem == 0 || _row.ItemId == tagItemOptions[tagItem]) &&
            (!tagConflictsOnly || _row.MatchCount > 1) &&
            (!tagStockedOnly || _row.Stocked);
    }

    static string CityLabel(string _cityId)
    {
        return _cityId.StartsWith("city.") ? EconomyProbe.CityName(_cityId) : _cityId;
    }

    static string ItemLabel(string _itemId)
    {
        return _itemId.StartsWith("piece.") ? EconomyProbe.ItemName(_itemId) : _itemId;
    }

    void ExportTags()
    {
        var csv = new StringBuilder("cityId,cityName,regionId,itemId,itemName,itemTags,category,appliedTag,buyPercent,sellPercent,regionPercent,effectiveBuy,effectiveSell,matchCount,matches,stocked,excludeFromMarket\n");
        foreach (var row in tagRows)
        {
            csv.AppendLine(string.Join(",", row.CityId, Csv(EconomyProbe.CityName(row.CityId)), row.RegionId, row.ItemId, Csv(EconomyProbe.ItemName(row.ItemId)),
                row.ItemTags, row.Category, row.AppliedTag, row.BuyPercent, row.SellPercent, row.RegionPercent,
                row.EffectiveBuyPercent.ToString("0.##"), row.EffectiveSellPercent.ToString("0.##"), row.MatchCount, Csv(row.Matches), row.Stocked, row.ExcludeFromMarket));
        }
        Reveal(WriteExport("tags", ("tags.csv", csv.ToString())));
    }

    #endregion

    #region 시뮬레이션

    void DrawSimulation()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            settings.runs = Mathf.Clamp(EditorGUILayout.IntField("판 수", settings.runs), 1, 10000);
            settings.seed = EditorGUILayout.IntField("시드", settings.seed);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            settings.policy = (EconomyBotPolicy)EditorGUILayout.EnumPopup("봇", settings.policy);
            settings.repayEarly = EditorGUILayout.ToggleLeft("상환 가능하면 바로 귀환", settings.repayEarly);
        }
        settings.freezeFreshness = EditorGUILayout.ToggleLeft("실험: 신선도 고정(이번 실행만 유통기한 없음, 테이블 파일은 그대로)", settings.freezeFreshness);
        settings.disableFit = EditorGUILayout.ToggleLeft("실험: 화차 적합 가치 상승 끄기(이번 실행만 valuePercentPerTurn 0)", settings.disableFit);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("실행", GUILayout.Width(80)))
            {
                RunSimulation();
            }
            using (new EditorGUI.DisabledScope(report == null))
            {
                if (GUILayout.Button("CSV 내보내기", GUILayout.Width(100)))
                {
                    Guard(ExportSimulation);
                }
            }
        }
        EditorGUILayout.HelpBox("Greedy(기본): 이웃 역만 보며, 팔 화물은 지금 역이 최고가일 때만 팔고 그렇지 않으면 이동으로 판다. 목적지는 차익 기대−운임이 큰 곳. Random: 무작위 이동(하한). 둘 다 빚 일정(5턴×6회)을 실제 서비스 규칙으로 소화하고, 시작·청구 3택 1을 고르며, 도축·정제·배치는 쓰지 않는다.", MessageType.None);
        if (report == null)
        {
            return;
        }

        DrawSummary();
        DrawChart();
        DrawTurns();
        DrawFlows();
    }

    void RunSimulation()
    {
        EconomySimulationReport result = null;
        var snapshot = JsonUtility.FromJson<EconomySimulationSettings>(JsonUtility.ToJson(settings));
        bool done = Guard(() => result = EconomySimulation.Run(snapshot, _finished =>
            !EditorUtility.DisplayCancelableProgressBar("경제 시뮬레이션", $"{_finished}/{snapshot.runs}판", _finished / (float)snapshot.runs)));
        if (done)
        {
            report = result;
        }
    }

    void DrawSummary()
    {
        int total = report.Runs.Count;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField($"결과 ({report.Settings.policy}, {total}판, 시드 {report.Settings.seed}{(report.Settings.freezeFreshness ? ", 신선도 고정" : "")}{(report.Settings.disableFit ? ", 적합 상승 끔" : "")})", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("완납 승리", Rate(report.Count(EconomyRunOutcome.Won), total));
        EditorGUILayout.LabelField("파산", Rate(report.Count(EconomyRunOutcome.Bankrupt), total));
        EditorGUILayout.LabelField("막다른/행동 상한", Rate(report.Count(EconomyRunOutcome.Stuck) + report.Count(EconomyRunOutcome.StepLimit), total));
        bool roundsExpanded = EditorGUILayout.ToggleLeft("회차별 통과율펼치기", simShowRounds, GUILayout.Width(120));
        if (simShowRounds != roundsExpanded)
        {
            simShowRounds = roundsExpanded;
        }
        if (simShowRounds)
        {
            for (int round = 1; round <= report.RoundPassed.Length; round++)
            {
                EditorGUILayout.LabelField($"  {round}회차 통과", Rate(report.Passed(round), total));
            }
        }
        EditorGUILayout.LabelField("평균 생존 턴 / 완납 턴", $"{report.AverageSurvivalTurns:0.0} / {(double.IsNaN(report.AverageWinTurns) ? "-" : report.AverageWinTurns.ToString("0.0"))}");
        EditorGUILayout.LabelField("예상 플레이 시간(턴 45초+청구 30초+60초)",
            $"{report.AveragePlayTimeSeconds / 60:0.0}분" + (double.IsNaN(report.AverageWinPlayTimeSeconds) ? "" : $" (완납판 {report.AverageWinPlayTimeSeconds / 60:0.0}분)"));
        EditorGUILayout.LabelField("뎁스 4 이상 방문", $"방문 기준 {(double.IsNaN(report.Depth4VisitShare) ? "-" : report.Depth4VisitShare.ToString("P1"))} / 런 기준 {(double.IsNaN(report.RunsWithDepth4Share) ? "-" : report.RunsWithDepth4Share.ToString("P1"))}");
        EditorGUILayout.LabelField("판당 적합 정산 누적 가치 평균", $"{report.AverageFitSettledValue:0}");
        EditorGUILayout.LabelField("판당 평균 매입 / 매출 / 처분", $"{report.Average(_run => _run.Bought):0} / {report.Average(_run => _run.Sold):0} / {report.Average(_run => _run.Disposed):0}");
        EditorGUILayout.LabelField("판당 평균 청구납부 / 조기상환 / 운임", $"{report.Average(_run => _run.BillPaidTotal):0} / {report.Average(_run => _run.RepaidEarly):0} / {report.Average(_run => _run.TravelCost):0}");
        EditorGUILayout.LabelField("판당 평균 증차 / 화차판매", $"{report.Average(_run => _run.WagonCost):0} / {report.Average(_run => _run.WagonSaleFunds):0}");
        EditorGUILayout.LabelField("판당 평균 이동 / 평균 납부 회차 / 최종 객차", $"{report.Average(_run => _run.Travels):0.0} / {report.Average(_run => _run.BillsPaid):0.0} / {report.Average(_run => _run.Wagons):0.0}");
    }

    void DrawChart()
    {
        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField("턴별 " + (chartAssets ? "자산(자금+화물 가치)" : "자금") + " p10 / p50 / p90", EditorStyles.boldLabel);
            chartAssets = EditorGUILayout.ToggleLeft("자산으로 보기", chartAssets, GUILayout.Width(110));
        }
        var rect = GUILayoutUtility.GetRect(10, CHART_HEIGHT, GUILayout.ExpandWidth(true));
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }
        var turns = report.Turns.Where(_turn => _turn.Active > 0).ToArray();
        EditorGUI.DrawRect(rect, new Color(0.13f, 0.13f, 0.13f));
        if (turns.Length < 2)
        {
            return;
        }

        long max = Math.Max(1, turns.Max(_turn => chartAssets ? _turn.AssetsP90 : _turn.FundsP90));
        long min = Math.Min(0, turns.Min(_turn => chartAssets ? _turn.AssetsP10 : _turn.FundsP10));
        var plot = new Rect(rect.x + 44, rect.y + 8, rect.width - 52, rect.height - 26);
        int lastTurn = report.Turns.Length - 1;
        Vector3 Point(int _turn, long _value)
        {
            float x = plot.x + plot.width * _turn / Mathf.Max(1, lastTurn);
            float y = plot.yMax - plot.height * (_value - min) / Mathf.Max(1f, max - min);
            return new Vector3(x, y);
        }

        GUI.Label(new Rect(rect.x + 2, plot.y - 4, 44, 16), max.ToString(), EditorStyles.miniLabel);
        GUI.Label(new Rect(rect.x + 2, plot.yMax - 10, 44, 16), min.ToString(), EditorStyles.miniLabel);
        for (int turn = 0; turn <= lastTurn; turn += 5)
        {
            GUI.Label(new Rect(Point(turn, min).x - 8, plot.yMax + 2, 24, 16), turn.ToString(), EditorStyles.miniLabel);
        }

        DrawSeries(turns.Select(_turn => Point(_turn.Turn, chartAssets ? _turn.AssetsP10 : _turn.FundsP10)), new Color(0.5f, 0.6f, 0.9f, 0.6f), 1.5f);
        DrawSeries(turns.Select(_turn => Point(_turn.Turn, chartAssets ? _turn.AssetsP90 : _turn.FundsP90)), new Color(0.5f, 0.6f, 0.9f, 0.6f), 1.5f);
        DrawSeries(turns.Select(_turn => Point(_turn.Turn, chartAssets ? _turn.AssetsP50 : _turn.FundsP50)), new Color(0.4f, 0.8f, 1f), 3f);
    }

    static void DrawSeries(IEnumerable<Vector3> _points, Color _color, float _width)
    {
        Handles.color = _color;
        Handles.DrawAAPolyLine(_width, _points.ToArray());
    }

    void DrawTurns()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("턴별 (그 턴를 끝낸 시점, 완납한 판은 완납 후 제외)", EditorStyles.boldLabel);
        Row(true, ("턴", 30), ("진행 판", 50), ("자금 p10", 70), ("자금 p50", 70), ("자금 p90", 70), ("자산 p50", 70));
        foreach (var turn in report.Turns)
        {
            Row(false, (turn.Turn.ToString(), 30), (turn.Active.ToString(), 50), (turn.FundsP10.ToString(), 70), (turn.FundsP50.ToString(), 70),
                (turn.FundsP90.ToString(), 70), (turn.AssetsP50.ToString(), 70));
        }
    }

    void DrawFlows()
    {
        int total = Math.Max(1, report.Runs.Count);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("품목별 판당 평균 (순이익 순)", EditorStyles.boldLabel);
        Row(true, ("품목", 140), ("구매 수", 60), ("매입", 70), ("판매 수", 60), ("매출", 70), ("순이익", 70));
        foreach (var pair in report.ItemFlows.OrderByDescending(_pair => _pair.Value.Earned - _pair.Value.Spent))
        {
            var flow = pair.Value;
            Row(false, (EconomyProbe.ItemName(pair.Key), 140), ((flow.Purchases / (float)total).ToString("0.0"), 60),
                ((flow.Spent / (float)total).ToString("0"), 70), ((flow.Sales / (float)total).ToString("0.0"), 60),
                ((flow.Earned / (float)total).ToString("0"), 70), (((flow.Earned - flow.Spent) / (float)total).ToString("0"), 70));
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("역 방문 (판당 평균)", EditorStyles.boldLabel);
        foreach (var pair in report.CityVisits.OrderByDescending(_pair => _pair.Value).ThenBy(_pair => _pair.Key, StringComparer.Ordinal))
        {
            EditorGUILayout.LabelField(EconomyProbe.CityName(pair.Key), (pair.Value / (float)total).ToString("0.0"));
        }
    }

    void ExportSimulation()
    {
        var runs = new StringBuilder("run,runSeed,outcome,turnsEnded,wonAtTurn,billsPaid,bankruptRound,endFunds,remainingPrincipal,bought,sold,disposed,travelCost,wagonCost,wagonSaleFunds,billPaidTotal,repaidEarly,fitSettledValue,playSeconds,path\n");
        var turnsCsv = new StringBuilder("run,turn,funds,assets\n");
        var eventsCsv = new StringBuilder("run,turn,city,itemId,amount,fundsAfter\n");
        foreach (var run in report.Runs)
        {
            foreach (var entry in run.Events)
            {
                eventsCsv.AppendLine(string.Join(",", run.Index, entry.Turn, entry.CityId, entry.ItemId, entry.Amount, entry.FundsAfter));
            }
            var series = run.SnapshotSeries();
            foreach (var snapshot in series)
            {
                turnsCsv.AppendLine(string.Join(",", run.Index, snapshot.Turn, snapshot.Funds, snapshot.Assets));
            }
            runs.AppendLine(string.Join(",", run.Index, run.RunSeed, run.Outcome, run.TurnsEnded, run.WonAtTurn, run.BillsPaid,
                run.BankruptRound, run.EndFunds, run.RemainingPrincipalAtEnd, run.Bought, run.Sold, run.Disposed,
                run.TravelCost, run.WagonCost, run.WagonSaleFunds, run.BillPaidTotal, run.RepaidEarly,
                run.FitSettledValue.ToString("0.#"), run.ExpectedPlayTimeSeconds.ToString("0.#"),
                string.Join(">", run.Path)));
        }
        var summary = new StringBuilder("turn,active,fundsP10,fundsP50,fundsP90,assetsP10,assetsP50,assetsP90\n");
        foreach (var turn in report.Turns)
        {
            summary.AppendLine(string.Join(",", turn.Turn, turn.Active, turn.FundsP10, turn.FundsP50, turn.FundsP90, turn.AssetsP10, turn.AssetsP50, turn.AssetsP90));
        }
        var items = new StringBuilder("itemId,purchases,spent,sales,earned\n");
        foreach (var pair in report.ItemFlows)
        {
            items.AppendLine(string.Join(",", pair.Key, pair.Value.Purchases, pair.Value.Spent, pair.Value.Sales, pair.Value.Earned));
        }
        var settingsJson = JsonUtility.ToJson(report.Settings, true);
        Reveal(WriteExport("simulation", ("runs.csv", runs.ToString()), ("turns.csv", turnsCsv.ToString()), ("events.csv", eventsCsv.ToString()),
            ("turns_summary.csv", summary.ToString()), ("items.csv", items.ToString()), ("settings.json", settingsJson)));
    }

    #endregion

    static void Row(bool _header, params (string Text, float Width)[] _cells)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            var style = _header ? EditorStyles.boldLabel : EditorStyles.label;
            foreach (var cell in _cells)
            {
                GUILayout.Label(cell.Text, style, GUILayout.Width(cell.Width));
            }
        }
    }

    static string Hours(long _hours)
    {
        return $"{_hours / PuzzleTimeManager.HOURS_PER_DAY + 1}일 {_hours % PuzzleTimeManager.HOURS_PER_DAY}시간";
    }

    static string Rate(int _count, int _total)
    {
        return _total == 0 ? "-" : $"{_count} ({_count * 100f / _total:0.#}%)";
    }

    static string Csv(string _text)
    {
        return _text != null && (_text.Contains(",") || _text.Contains("\"")) ? "\"" + _text.Replace("\"", "\"\"") + "\"" : _text;
    }

    // 프로젝트 Logs 폴더(버전 관리 제외)에 실행 시각별로 쓴다. 엑셀이 한글을 읽도록 BOM을 붙인다.
    static string WriteExport(string _kind, params (string Name, string Content)[] _files)
    {
        string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), EXPORT_FOLDER, DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + _kind);
        Directory.CreateDirectory(folder);
        foreach (var file in _files)
        {
            File.WriteAllText(Path.Combine(folder, file.Name), file.Content, new UTF8Encoding(true));
        }
        return folder;
    }

    static void Reveal(string _folder)
    {
        EditorUtility.RevealInFinder(_folder + Path.DirectorySeparatorChar);
    }
}
