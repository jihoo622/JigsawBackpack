using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// v5.3 벨 에포크 기계식 QA 검증 러너.
// 1) 프리팹/배선/시안 일치성 검사 + RelayoutLayoutAudit 실행
// 2) 결손 글리프(▸)·Missing Script·채무 주기(4턴)·3회 재시작(BaseInstance) 스트레스 검사
// 3) 핵심 게임플레이 서비스(1턴 대기, 4턴 채무 청구, 시세 렌즈 TOP 3, 다중 재시작) 자동 검증
public static class BelleEpoqueQARunner
{
    const string MENU = "Tools/MyJG/UI/Relayout/Run v5.3 QA Verification";
    const string REPORT_PATH = ".orca/analysis/relayout/v5_3_qa_report.md";
    const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    [MenuItem(MENU)]
    public static void RunFromMenu()
    {
        string report = RunAllChecks();
        Debug.Log("[BelleEpoqueQARunner]\n" + report);
    }

    public static void RunBatch()
    {
        int code = 0;
        try
        {
            BelleEpoqueLayoutBuilder.BuildAll();
            string report = RunAllChecks();
            Debug.Log("[BelleEpoqueQARunner]\n" + report);
            if (report.Contains("| FAIL |")) code = 1;
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            code = 1;
        }
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }

    public static string RunAllChecks()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# v5.3 Belle Époque Automated QA Report");
        sb.AppendLine($"- Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine();
        sb.AppendLine("| TC | Check | Result | Detail |");
        sb.AppendLine("|---|---|---|---|");

        int pass = 0, fail = 0;
        void Record(string tc, string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            sb.AppendLine($"| {tc} | {name} | {(ok ? "PASS" : "FAIL")} | {detail.Replace("|", "/").Replace("\n", " ")} |");
        }

        // 1. BOOT-01: Base Tables Validation
        try
        {
            var tables = TableManager.BaseInstance;
            tables.RequireValid();
            int baseCities = tables.Cities != null ? tables.Cities.Count : 0;
            Record("BOOT-01", "Base Tables Validation", baseCities >= 20, $"Valid ({baseCities} base cities intact)");
        }
        catch (Exception ex)
        {
            Record("BOOT-01", "Base Tables Validation", false, ex.Message);
        }

        // 2. BOOT-01b & BOOT-03: Missing Scripts & Missing Glyph (▸) scan across all Relayout prefabs
        var glyphHits = new List<string>();
        int missingScripts = 0;
        foreach (string path in Directory.GetFiles("Assets/Art/UI/Relayout", "*.prefab"))
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (var go in root.GetComponentsInChildren<Transform>(true))
                {
                    missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go.gameObject);
                }
                foreach (var tmp in root.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (!string.IsNullOrEmpty(tmp.text) && tmp.text.Contains("\u25B8"))
                    {
                        glyphHits.Add($"{Path.GetFileName(path)}:{tmp.name}");
                    }
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        Record("BOOT-01b", "Relayout Prefabs Missing Scripts", missingScripts == 0, $"Missing scripts: {missingScripts}");
        Record("BOOT-03", "Zero Missing Glyph (U+25B8)", glyphHits.Count == 0,
            glyphHits.Count == 0 ? "0 hits across all prefabs" : string.Join(", ", glyphHits));

        // 3. BOOT-04 / Wireframe Geometry Audit on GameCanvas & Relayout Prefabs
        {
            var gc = PrefabUtility.LoadPrefabContents("Assets/Art/UI/Scene/GameCanvas.prefab");
            try
            {
                bool hasBackdrop = gc.transform.Find("WorldSceneCanvas/BelleBackdrop") != null;
                bool hasTopHud = gc.transform.Find("FixedFrameCanvas/TopHUD") != null;
                bool hasSignpost = gc.transform.Find("FixedFrameCanvas/BelleSignpost") != null;
                bool hasRail = gc.transform.Find("FixedFrameCanvas/RailStrip") != null;
                bool hasNotebook = gc.transform.Find("OverlayCanvas/BelleNotebookOverlay") != null;
                var lensWin = gc.transform.Find("FloatingWindowCanvas/LensWindow");
                bool lensHidden = lensWin == null || !lensWin.gameObject.activeSelf;
                var quickBar = gc.transform.Find("FixedFrameCanvas/QuickToolbar");
                bool quickHidden = quickBar == null || !quickBar.gameObject.activeSelf;

                var ws = gc.GetComponentInChildren<BelleWorkspaceController>(true);
                bool allOk = hasBackdrop && hasTopHud && hasSignpost && hasRail && hasNotebook && lensHidden && quickHidden && ws != null;
                Record("BOOT-04", "v5.3 GameCanvas Composition", allOk,
                    $"Backdrop={hasBackdrop}, TopHUD={hasTopHud}, Signpost={hasSignpost}, Rail={hasRail}, Notebook={hasNotebook}, LensHidden={lensHidden}, QuickHidden={quickHidden}");
            }
            finally { PrefabUtility.UnloadPrefabContents(gc); }
        }

        // 4. Sprites & DOSIyagi Pixel Font applied (100% 2D Pixel Art UI)
        {
            var sprites = BelleEpoqueSpriteGen.EnsureAllSprites();
            var allSprites = new Sprite[]
            {
                sprites.RoundRect9, sprites.RoundRectSm9, sprites.Circle, sprites.SpokedWheel,
                sprites.PocketWatch, sprites.AwningStripe, sprites.SignBoard, sprites.CoinBadge,
                sprites.WaxSeal, sprites.BrickWall, sprites.WoodPlank, sprites.ParchmentTile,
                sprites.RailTrack, sprites.SkylightTile, sprites.SlotCell, sprites.GaugeFill
            };
            bool allPresent = allSprites.All(_s => _s != null);
            bool allPoint = allPresent && allSprites.All(_s => _s.texture && _s.texture.filterMode == FilterMode.Point);
            var cursorTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/Cursors/Cursor_BrassCompass.png");
            bool cursorPoint = cursorTex && cursorTex.filterMode == FilterMode.Point;
            var dosFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BelleEpoqueFontBuilder.DOS_FONT_ASSET_PATH);
            bool fontOk = dosFont != null && TMP_Settings.defaultFontAsset == dosFont;
            bool ok = allPresent && allPoint && cursorPoint && fontOk;
            Record("VIS-01", "2D Pixel Art UI (16 Sprites + Cursor) & DOSIyagi Font", ok,
                $"Sprites={allPresent}, PointFilter={allPoint}, CursorPoint={cursorPoint}, DOSIyagiDefault={fontOk}");
        }

        // 5. RelayoutLayoutAudit
        {
            string audit = RelayoutLayoutAudit.Run(6);
            int outCnt = CountOcc(audit, "\n| OUT_OF_PARENT |");
            int txtCnt = CountOcc(audit, "\n| TEXT_OVERFLOW |");
            int ovlCnt = CountOcc(audit, "\n| SIBLING_OVERLAP |");
            Record("VIS-02", "RelayoutLayoutAudit (OUT/TXT/OVL)", outCnt == 0 && txtCnt == 0 && ovlCnt == 0,
                $"OUT_OF_PARENT={outCnt}, TEXT_OVERFLOW={txtCnt}, SIBLING_OVERLAP={ovlCnt} (see .orca/analysis/relayout/layout_audit.md)");
        }

        // 6. BOOT-05 + RESTART-01 + DEBT-01 + LENS-01: Service Simulation via Reflection
        GameObject host = null;
        try
        {
            string hint = BasicData.Format("presentation.inventory.objectiveHint", 1000);
            bool hint4 = !string.IsNullOrEmpty(hint) && hint.Contains("4턴") && !hint.Contains("5턴");
            Record("BOOT-05", "Debt Hint 4-Turn Parity", hint4, $"objectiveHint='{hint}'");

            bool restartOk = true;
            string restartDetail = "";
            for (int r = 0; r < 3; r++)
            {
                var runHost = new GameObject($"QARun_{r}") { hideFlags = HideFlags.HideAndDontSave };
                try
                {
                    var svc = runHost.AddComponent<PuzzleInventoryService>();
                    Invoke(svc, "UseStockSeed", 1000 + r);
                    Invoke(svc, "Initialize");
                    var city = GetProp(svc, "CityData") as PuzzleCityData;
                    if (city == null || svc.RemainingPrincipal != 1000 || svc.TurnsUntilNextBill != 4)
                    {
                        restartOk = false;
                        restartDetail = $"Run {r}: city={city?.id}, principal={svc.RemainingPrincipal}, turns={svc.TurnsUntilNextBill}";
                        break;
                    }
                    restartDetail = $"3 consecutive runs OK (start={city.displayName}, debt=1000$, nextBill=4t)";
                }
                finally { UnityEngine.Object.DestroyImmediate(runHost); }
            }
            Record("RESTART-01", "3x Restart Stability (No KeyNotFound)", restartOk, restartDetail);

            host = new GameObject("QASimService") { hideFlags = HideFlags.HideAndDontSave };
            var sim = host.AddComponent<PuzzleInventoryService>();
            Invoke(sim, "UseStockSeed", 2026);
            Invoke(sim, "Initialize");

            long startTurn = sim.Time.ElapsedTurns;
            for (int t = 0; t < 4; t++) Invoke(sim, "Wait");
            bool billDue = sim.IsBillDue && sim.CurrentDueTotal > 0;
            bool canWait = (bool)GetProp(sim, "CanWait");
            Record("DEBT-01", "4-Turn Wait Triggers Debt Bill & Blocks Wait", billDue && !canWait,
                $"Elapsed={sim.Time.ElapsedTurns - startTurn}t, BillDue={billDue}, DueTotal={sim.CurrentDueTotal}$, CanWait={canWait}");

            var marketPlacement = sim.Market?.Placements?.FirstOrDefault();
            bool lensOk = false;
            string lensDetail = "No market item";
            if (marketPlacement != null)
            {
                var def = marketPlacement.Definition;
                var dests = Invoke(sim, "LensDestinations", def, (decimal)def.BaseValue, false) as IList;
                lensOk = dests != null && dests.Count > 0;
                lensDetail = $"Item={def.DisplayName}, Destinations={dests?.Count ?? 0}";
            }
            Record("LENS-01", "Integrated Tooltip Destination Lens Query", lensOk, lensDetail);
        }
        catch (Exception ex)
        {
            Record("SIM-ERR", "Gameplay Service Simulation", false, ex.InnerException != null ? ex.InnerException.Message : ex.Message);
        }
        finally
        {
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            TableManager.BaseInstance.RequireValid();
        }

        sb.AppendLine();
        sb.AppendLine($"**Summary:** {pass} PASS / {fail} FAIL");

        string dir = Path.GetDirectoryName(REPORT_PATH);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(REPORT_PATH, sb.ToString(), new UTF8Encoding(false));
        return sb.ToString();
    }

    static object Invoke(object _target, string _method, params object[] _args)
    {
        var t = _target.GetType();
        var m = t.GetMethods(BF).FirstOrDefault(_x => _x.Name == _method && _x.GetParameters().Length == _args.Length)
            ?? throw new MissingMethodException(t.Name, _method);
        return m.Invoke(_target, _args);
    }

    static object GetProp(object _target, string _prop)
    {
        var t = _target.GetType();
        var p = t.GetProperty(_prop, BF) ?? throw new MissingMemberException(t.Name, _prop);
        return p.GetValue(_target);
    }

    static int CountOcc(string _src, string _needle)
    {
        if (string.IsNullOrEmpty(_src) || string.IsNullOrEmpty(_needle)) return 0;
        int c = 0, idx = 0;
        while ((idx = _src.IndexOf(_needle, idx, StringComparison.Ordinal)) >= 0) { c++; idx += _needle.Length; }
        return c;
    }
}
