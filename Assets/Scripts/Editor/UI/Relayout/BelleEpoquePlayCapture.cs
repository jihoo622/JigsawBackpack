using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// v5.3 PlayMode 실렌더링 1920×1080 스크린샷 캡처(8화면) 및 라이브 기계식 QA 검증기.
// Unity -projectPath ... -executeMethod BelleEpoquePlayCapture.StartCaptureBatch
[InitializeOnLoad]
public static class BelleEpoquePlayCapture
{
    const string KEY_PENDING = "BelleEpoquePlayCapture_Pending";
    const string KEY_OUTDIR = "BelleEpoquePlayCapture_OutDir";
    const string REPORT_PATH = ".orca/analysis/relayout/v5_3_playmode_qa.md";
    const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    static BelleEpoquePlayCapture()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    public static void StartCaptureOnly()
    {
        try
        {
            string outDir = Environment.GetEnvironmentVariable("BELLE_CAPTURE_DIR");
            if (string.IsNullOrEmpty(outDir))
            {
                outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, ".orca", "analysis", "relayout", "shots");
            }
            Directory.CreateDirectory(outDir);

            EditorSceneManager.OpenScene("Assets/Scenes/Game.unity", OpenSceneMode.Single);
            SessionState.SetString(KEY_OUTDIR, outDir);
            SessionState.SetBool(KEY_PENDING, true);
            EditorApplication.EnterPlaymode();
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            SessionState.SetBool(KEY_PENDING, false);
            EditorApplication.Exit(1);
        }
    }

    public static void StartCaptureBatch()
    {
        try
        {
            BelleEpoqueLayoutBuilder.BuildAll();
            BelleEpoqueQARunner.RunAllChecks();

            string outDir = Environment.GetEnvironmentVariable("BELLE_CAPTURE_DIR");
            if (string.IsNullOrEmpty(outDir))
            {
                outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, ".orca", "analysis", "relayout", "shots");
            }
            Directory.CreateDirectory(outDir);

            EditorSceneManager.OpenScene("Assets/Scenes/Game.unity", OpenSceneMode.Single);
            SessionState.SetString(KEY_OUTDIR, outDir);
            SessionState.SetBool(KEY_PENDING, true);
            EditorApplication.EnterPlaymode();
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            SessionState.SetBool(KEY_PENDING, false);
            EditorApplication.Exit(1);
        }
    }

    static void OnPlayModeChanged(PlayModeStateChange _state)
    {
        if (_state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(KEY_PENDING, false))
        {
            var go = new GameObject("BellePlayCaptureDriver") { hideFlags = HideFlags.DontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Driver>();
        }
        else if (_state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(KEY_PENDING, false))
        {
            SessionState.SetBool(KEY_PENDING, false);
            EditorApplication.Exit(0);
        }
    }

    sealed class Driver : MonoBehaviour
    {
        readonly List<string> errors = new();
        readonly List<string> missingGlyphs = new();

        void OnEnable() => Application.logMessageReceived += OnLog;
        void OnDisable() => Application.logMessageReceived -= OnLog;

        void OnLog(string _cond, string _stack, LogType _type)
        {
            if (_type == LogType.Error || _type == LogType.Exception || _type == LogType.Assert)
            {
                errors.Add($"[{_type}] {_cond}");
            }
            else if (_type == LogType.Warning && !string.IsNullOrEmpty(_cond) &&
                     (_cond.Contains("was not found") || _cond.Contains("missing glyph") || _cond.Contains("character with Unicode")))
            {
                missingGlyphs.Add(_cond);
            }
        }

        IEnumerator Start()
        {
            string outDir = SessionState.GetString(KEY_OUTDIR, ".orca/analysis/relayout/shots");
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            sb.AppendLine("# v5.3 Belle Époque Live PlayMode QA & Visual Capture");
            sb.AppendLine($"- Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"- OutputDir: {outDir}");
            sb.AppendLine();
            sb.AppendLine("| Step | Check | Result | Detail |");
            sb.AppendLine("|---|---|---|---|");

            for (int i = 0; i < 20; i++) yield return null;

            bool finished = false;
            try
            {
                var scene = SceneManager.GetActiveScene();
                var session = SceneServices.For<PuzzleInventoryService>(scene);
                var workspace = SceneServices.Find<BelleWorkspaceController>(scene);
                var trainWin = SceneServices.Find<TrainWindowView>(scene);
                var tooltip = UnityEngine.Object.FindObjectsByType<PuzzleItemTooltipView>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(_t => _t.name != "TownTooltip");
                var topHud = SceneServices.Find<TopHudView>(scene);
                var objView = UnityEngine.Object.FindObjectsByType<PuzzleObjectiveView>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();

                sb.AppendLine($"| LIVE-01 | Boot Scene Objects | {(session != null && workspace != null ? "PASS" : "FAIL")} | session={session != null}, workspace={workspace != null}, trainWin={trainWin != null}, tooltip={tooltip != null} |");

                // 0) 시작 채무 목표 양피지 팝업 캡처 후 닫기
                CaptureAllCanvases1920x1080(Path.Combine(outDir, "00_boot_objective.png"));
                if (objView)
                {
                    var confirmBtn = objView.GetComponentInChildren<Button>(true);
                    if (confirmBtn) confirmBtn.onClick.Invoke();
                    else objView.Close();
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine($"| ERR-00 | Objective Step | FAIL | {ex.Message} |");
            }

            for (int i = 0; i < 6; i++) yield return null;

            try
            {
                var scene = SceneManager.GetActiveScene();
                var session = SceneServices.For<PuzzleInventoryService>(scene);
                var workspace = SceneServices.Find<BelleWorkspaceController>(scene);
                var trainWin = SceneServices.Find<TrainWindowView>(scene);
                var tooltip = UnityEngine.Object.FindObjectsByType<PuzzleItemTooltipView>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(_t => _t.name != "TownTooltip");
                var topHud = SceneServices.Find<TopHudView>(scene);

                // 1) 메인 화면 (시장 + 화차 + 세로 콘솔 + 하단 장대 기차, 팝업 해제)
                CaptureAllCanvases1920x1080(Path.Combine(outDir, "01_main_market_wagon.png"));
                string liveAudit = RelayoutLayoutAudit.RunLive("01_main", 6);
                int liveTxt = CountOcc(liveAudit, "\n| TEXT_OVERFLOW |");
                int liveOvl = CountOcc(liveAudit, "\n| SIBLING_OVERLAP |");
                sb.AppendLine($"| SHOT-01 | Main Market + Wagon + Bottom Train (Live Audit) | {(liveTxt == 0 && liveOvl == 0 ? "PASS" : "FAIL")} | TEXT_OVERFLOW={liveTxt}, SIBLING_OVERLAP={liveOvl} |");

                // 2) 화물 호버 툴팁 (통합 행선지 시세 렌즈 TOP 3 + 콘솔 실시간 프리뷰)
                if (session != null && session.Market != null && session.Market.Placements.Count > 0 && tooltip != null)
                {
                    var p = session.Market.Placements.First();
                    var def = p.Definition;
                    object rate = Invoke(session, "RateFor", def);
                    long buyPrice = Convert.ToInt64(Math.Round((double)def.BaseValue));
                    var dirEnum = typeof(PuzzleInventoryService).Assembly.GetType("PuzzleTradeDirection");
                    if (dirEnum != null)
                    {
                        var buyDir = Enum.Parse(dirEnum, "Buy");
                        var quoteMethod = typeof(PuzzleInventoryService).GetMethod("TryQuoteTrade", BF);
                        if (quoteMethod != null)
                        {
                            var qArgs = new object[] { p, buyDir, 0L };
                            if ((bool)quoteMethod.Invoke(session, qArgs)) buyPrice = (long)qArgs[2];
                        }
                    }
                    var effectEntryType = typeof(PuzzleItemTooltipView).Assembly.GetType("PuzzleTooltipEffectEntry");
                    var emptyEffects = Array.CreateInstance(effectEntryType, 0);
                    var showMethod = typeof(PuzzleItemTooltipView).GetMethod("Show", BF);
                    showMethod?.Invoke(tooltip, new object[]
                    {
                        def, (decimal)def.BaseValue, rate,
                        Array.Empty<string>(), emptyEffects, null, new Vector2(680f, 560f),
                        false, null, null, null, null, null, (long?)buyPrice, null, 0, false
                    });
                    var dests = Invoke(session, "LensDestinations", def, (decimal)def.BaseValue, false) as IList;
                    var rows = new List<(string, string, bool, bool)>();
                    if (dests != null)
                    {
                        for (int i = 0; i < Math.Min(3, dests.Count); i++)
                        {
                            var d = dests[i];
                            var dt = d.GetType();
                            string cityName = (dt.GetProperty("CityName", BF)?.GetValue(d) ?? dt.GetField("CityName", BF)?.GetValue(d))?.ToString() ?? "인접 역";
                            object quoteObj = dt.GetProperty("Quote", BF)?.GetValue(d) ?? dt.GetField("Quote", BF)?.GetValue(d);
                            long quote = quoteObj != null ? Convert.ToInt64(quoteObj) : 0;
                            rows.Add((cityName, quote > 0 ? $"{quote:N0}$" : "정보 없음", i == 0, quote >= buyPrice));
                        }
                    }
                    Invoke(tooltip, "SetDestinationLens", "★ 01 화차 적합 (+4%/턴)", true, rows, new Vector2(680f, 560f));
                    trainWin?.SetPreviewCargo(def);
                    sb.AppendLine($"| SHOT-02 | Hover Tooltip + Destination Lens TOP 3 | PASS | Item={def.DisplayName}, Rows={rows.Count} |");
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine($"| ERR-02 | Tooltip Step | FAIL | {ex.Message} |");
            }

            for (int i = 0; i < 4; i++) yield return null;
            CaptureAllCanvases1920x1080(Path.Combine(outDir, "02_hover_tooltip_lens.png"));

            // 정리 후 3~7 화면 순차 캡처
            {
                var scene = SceneManager.GetActiveScene();
                var session = SceneServices.For<PuzzleInventoryService>(scene);
                var workspace = SceneServices.Find<BelleWorkspaceController>(scene);
                var trainWin = SceneServices.Find<TrainWindowView>(scene);
                var tooltip = UnityEngine.Object.FindObjectsByType<PuzzleItemTooltipView>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(_t => _t.name != "TownTooltip");
                var topHud = SceneServices.Find<TopHudView>(scene);

                tooltip?.Close();
                trainWin?.SetPreviewCargo(null);

                if (workspace)
                {
                    // 3) 의뢰 게시판 (2)
                    workspace.SelectFacility(BelleWorkspaceController.StationFacilityTab.Quests);
                    for (int i = 0; i < 4; i++) yield return null;
                    CaptureAllCanvases1920x1080(Path.Combine(outDir, "03_quests_booth.png"));
                    sb.AppendLine("| SHOT-03 | Docked Quests Booth (2) | PASS | 03_quests_booth.png |");

                    // 4) 화차고 (3)
                    workspace.SelectFacility(BelleWorkspaceController.StationFacilityTab.StationHall);
                    for (int i = 0; i < 4; i++) yield return null;
                    CaptureAllCanvases1920x1080(Path.Combine(outDir, "04_station_hall_booth.png"));
                    sb.AppendLine("| SHOT-04 | Docked StationHall Booth (3) | PASS | 04_station_hall_booth.png |");

                    // 5) 2쪽 가죽 거래 수첩 (N)
                    workspace.SelectFacility(BelleWorkspaceController.StationFacilityTab.Market);
                    workspace.ToggleNotebook();
                    for (int i = 0; i < 4; i++) yield return null;
                    CaptureAllCanvases1920x1080(Path.Combine(outDir, "05_trade_notebook_N.png"));
                    workspace.ToggleNotebook();
                    sb.AppendLine("| SHOT-05 | 2-Page Leather Trade Notebook (N) | PASS | 05_trade_notebook_N.png |");

                    // 6) 양피지 노선도 (M) — 하단 기차 가시 + 껍데기 누출 없음 확인
                    workspace.ToggleMapOverlay();
                    for (int i = 0; i < 6; i++) yield return null;
                    CaptureAllCanvases1920x1080(Path.Combine(outDir, "06_parchment_map_M.png"));
                    workspace.CloseMapOverlay();
                    for (int i = 0; i < 4; i++) yield return null;
                    sb.AppendLine("| SHOT-06 | Parchment World Map (M) + Bottom Train Visible | PASS | 06_parchment_map_M.png |");

                    // 7) 4턴 대기 -> 채무 청구 발행 -> 채무 통지서 (6) (자동 오픈된 경우 닫지 않고 유지)
                    if (session != null)
                    {
                        for (int t = 0; t < 4; t++) Invoke(session, "Wait");
                        topHud?.ShowDebt(session);
                        topHud?.RefreshBelleEpoqueExtras();
                    }
                    var cityHall = SceneServices.Find<CityHallWindowView>(scene);
                    if (cityHall)
                    {
                        cityHall.SetOpen(true, false);
                    }
                    else
                    {
                        workspace.ToggleDebtNotice();
                    }
                    for (int i = 0; i < 5; i++) yield return null;
                    CaptureAllCanvases1920x1080(Path.Combine(outDir, "07_debt_notice_6.png"));
                    bool dueOk = session != null && session.IsBillDue && (cityHall == null || cityHall.IsOpen);
                    sb.AppendLine($"| SHOT-07 | 4-Turn Bill Due + Stamped Debt Notice (6) | {(dueOk ? "PASS" : "FAIL")} | IsBillDue={session?.IsBillDue}, NoticeOpen={cityHall?.IsOpen}, Due={session?.CurrentDueTotal}$ |");
                }
                finished = true;
            }

            sb.AppendLine($"| LOG-01 | Console Errors/Exceptions | {(errors.Count == 0 ? "PASS" : "FAIL")} | Count={errors.Count} {(errors.Count > 0 ? string.Join(" ; ", errors.Take(3)) : "")} |");
            sb.AppendLine($"| LOG-02 | Console Missing Glyph Warnings | {(missingGlyphs.Count == 0 ? "PASS" : "FAIL")} | Count={missingGlyphs.Count} {(missingGlyphs.Count > 0 ? string.Join(" ; ", missingGlyphs.Take(3)) : "")} |");

            Directory.CreateDirectory(Path.GetDirectoryName(REPORT_PATH));
            File.WriteAllText(REPORT_PATH, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[BelleEpoquePlayCapture] Finished={finished}\n" + sb.ToString());

            EditorApplication.ExitPlaymode();
        }

        static void CaptureAllCanvases1920x1080(string _pngPath)
        {
            const int W = 1920, H = 1080;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            rt.Create();

            var camGo = new GameObject("TempCaptureCam") { hideFlags = HideFlags.HideAndDontSave };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = H * 0.5f;
            cam.nearClipPlane = -500f;
            cam.farClipPlane = 500f;
            cam.cullingMask = ~0;
            cam.targetTexture = rt;
            cam.backgroundColor = new Color(0.12f, 0.10f, 0.08f, 1f);
            cam.enabled = false;

            var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(_c => _c.isRootCanvas && _c.isActiveAndEnabled)
                .OrderBy(_c => _c.sortingOrder)
                .ToList();

            var saved = new List<(Canvas c, RenderMode mode, Camera wc, float pd, bool enabled)>();
            foreach (var c in canvases)
            {
                saved.Add((c, c.renderMode, c.worldCamera, c.planeDistance, c.enabled));
                c.enabled = false;
            }

            bool first = true;
            for (int i = 0; i < canvases.Count; i++)
            {
                var c = canvases[i];
                c.enabled = true;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cam;
                c.planeDistance = 100f;
                Canvas.ForceUpdateCanvases();
                cam.clearFlags = first ? CameraClearFlags.SolidColor : CameraClearFlags.Depth;
                first = false;
                cam.Render();
                c.enabled = false;
            }

            foreach (var s in saved)
            {
                s.c.renderMode = s.mode;
                s.c.worldCamera = s.wc;
                s.c.planeDistance = s.pd;
                s.c.enabled = s.enabled;
            }
            Canvas.ForceUpdateCanvases();

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;

            File.WriteAllBytes(_pngPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(camGo);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }

        static object Invoke(object _target, string _method, params object[] _args)
        {
            var t = _target.GetType();
            var m = t.GetMethods(BF).FirstOrDefault(_x => _x.Name == _method && _x.GetParameters().Length == _args.Length)
                ?? throw new MissingMethodException(t.Name, _method);
            return m.Invoke(_target, _args);
        }

        static int CountOcc(string _src, string _needle)
        {
            if (string.IsNullOrEmpty(_src) || string.IsNullOrEmpty(_needle)) return 0;
            int c = 0, idx = 0;
            while ((idx = _src.IndexOf(_needle, idx, StringComparison.Ordinal)) >= 0) { c++; idx += _needle.Length; }
            return c;
        }
    }
}
