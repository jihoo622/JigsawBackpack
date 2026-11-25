using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// v5.3 벨 에포크 하이브리드 UI 레이아웃 일괄 빌더 (1920×1080, 100% 2D).
// - 9종 순수 2D 절차적 스프라이트 생성 및 9-슬라이스 적용 (둥근 카드, 8살 기차 바퀴, 회중시계, 밀랍 인장, 금화, 어닝, 이정표)
// - UIPalette 벨 에포크 딥틸·황동·양피지 테마 갱신
// - [0] 역사 2D 배경 + 어닝 + 주철 기둥
// - [1] 상단 다이제틱 HUD (역 명판 · 도착 소문 쪽지 · 회중시계 1턴 대기 · 밀랍 채무 표찰 · 자금 주머니 · 일시정지)
// - [2] 좌측 목재 이정표 (1 시장 / 2 의뢰 / 3 화차고 / 4 작업장 + N 수첩 / M 노선도)
// - [3] 좌측 역 시설 부스 4종 전면 벨 에포크 도킹 리스타일 (148, 118, 786×668)
// - [4] 우중단 화차 인벤토리 + 깔끔한 세로 딥틸 화차 콘솔 (948, 118, 958×668)
// - [5] 하단 전폭 긴 2D 기차 무대 (0, 794, 1920×286) + 원형 8살 바퀴 + 가로 주행 모션
// - [A/B/C/D] 양피지 노선도(M), 2쪽 가죽 상인 수첩(N), 양피지 채무 통지서(6), 벨 에포크 호버 툴팁
public static class BelleEpoqueLayoutBuilder
{
    const string MENU = "Tools/MyJG/UI/Relayout/Build v5.3 Belle Epoque Layout";
    const string PALETTE_PATH = "Assets/Resources/UI/UIPalette.asset";
    const string RELAYOUT_DIR = "Assets/Art/UI/Relayout";
    const string GAME_CANVAS_PREFAB = "Assets/Art/UI/Scene/GameCanvas.prefab";
    const string CITY_NAV_PREFAB = "Assets/Art/UI/City Navigation.prefab";
    const string GAMEPLAY_LAYOUT_PREFAB = "Assets/Art/UI/GameplayLayout.prefab";
    const string TOOLTIP_PREFAB = "Assets/Art/PuzzleItemTooltip.prefab";

    const string TOP_HUD_PREFAB = RELAYOUT_DIR + "/TopHUD.prefab";
    const string RAIL_STRIP_PREFAB = RELAYOUT_DIR + "/RailStrip.prefab";
    const string TRAIN_WINDOW_PREFAB = RELAYOUT_DIR + "/TrainWindow.prefab";
    const string MARKET_WINDOW_PREFAB = RELAYOUT_DIR + "/MarketWindow.prefab";
    const string TAVERN_WINDOW_PREFAB = RELAYOUT_DIR + "/TavernWindow.prefab";
    const string STATION_HALL_PREFAB = RELAYOUT_DIR + "/StationHallWindow.prefab";
    const string WORKSHOP_WINDOW_PREFAB = RELAYOUT_DIR + "/WorkshopWindow.prefab";
    const string CITY_HALL_PREFAB = RELAYOUT_DIR + "/CityHallWindow.prefab";
    const string NOTEBOOK_WINDOW_PREFAB = RELAYOUT_DIR + "/NotebookWindow.prefab";
    const string BELLE_BACKDROP_PREFAB = RELAYOUT_DIR + "/BelleBackdrop.prefab";
    const string BELLE_SIGNPOST_PREFAB = RELAYOUT_DIR + "/BelleSignpost.prefab";
    const string BELLE_NOTEBOOK_PREFAB = RELAYOUT_DIR + "/BelleNotebookOverlay.prefab";

    // v5.4 Belle Époque 2D Pixel Art High-Contrast Palette (tuned for DOSIyagiBoldface)
    static readonly Color ColDeepTeal = Hex("#183535");
    static readonly Color ColTealHeader = Hex("#254E4B");
    static readonly Color ColCream = Hex("#FFF6DC");
    static readonly Color ColParchment = Hex("#F6E4BA");
    static readonly Color ColParchment2 = Hex("#E2C382");
    static readonly Color ColBrass = Hex("#CE9B42");
    static readonly Color ColBrassBright = Hex("#F5D56A");
    static readonly Color ColBrick = Hex("#A44A32");
    static readonly Color ColBoothWood = Hex("#6D3826");
    static readonly Color ColWood = Hex("#73422B");
    static readonly Color ColWoodDark = Hex("#42261C");
    static readonly Color ColInk = Hex("#1D120B");
    static readonly Color ColInkWarm = Hex("#2A160B");
    static readonly Color ColEmerald = Hex("#2E7D50");
    static readonly Color ColEmeraldBright = Hex("#8BF0B2");
    static readonly Color ColCrimson = Hex("#A62C24");
    static readonly Color ColLeather = Hex("#54301E");

    static BelleEpoqueSpriteGen.SpriteSet s_sprites;

    [MenuItem(MENU)]
    static void BuildFromMenu()
    {
        Debug.Log(BuildAll());
    }

    // Unity -batchmode -executeMethod BelleEpoqueLayoutBuilder.BuildBatch
    public static void BuildBatch()
    {
        try
        {
            string report = BuildAll();
            Debug.Log("[BelleEpoqueLayoutBuilder]\n" + report);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            EditorApplication.Exit(1);
            return;
        }
        if (Application.isBatchMode)
        {
            EditorApplication.Exit(0);
        }
    }

    public static string BuildAll()
    {
        var log = new StringBuilder();
        if (!Directory.Exists(RELAYOUT_DIR))
        {
            Directory.CreateDirectory(RELAYOUT_DIR);
        }

        s_sprites = BelleEpoqueSpriteGen.EnsureAllSprites();
        log.AppendLine("BelleEpoqueSpriteGen → 16종 2D 픽셀아트 UI 스프라이트 + 픽셀 커서 생성·임포트 완료 (FilterMode.Point, PPU=50)");

        var font = BelleEpoqueFontBuilder.EnsureDosIyagiFontAsset(log);
        var palette = ApplyBelleEpoquePalette(log);
        RelayoutWindowKit.EnsureFramePrefab(null);

        var backdropPrefab = BuildBackdropPrefab(log);
        var topHudPrefab = BuildTopHudPrefab(log, palette, font);
        var signpostPrefab = BuildSignpostPrefab(log, font);
        var notebookPrefab = BuildNotebookOverlayPrefab(log, font);
        var railPrefab = BuildHorizontalRailStripPrefab(log, palette, font);
        var trainWindowPrefab = BuildTrainWindowPrefab(log, palette, font);

        StyleFacilityBooth(log, MARKET_WINDOW_PREFAB, "market", ColBoothWood, ColBrass, font);
        StyleFacilityBooth(log, TAVERN_WINDOW_PREFAB, "tavern", Hex("#523425"), ColBrass, font);
        StyleFacilityBooth(log, STATION_HALL_PREFAB, "station_hall", Hex("#4E3224"), ColBrass, font);
        StyleFacilityBooth(log, WORKSHOP_WINDOW_PREFAB, "workshop", ColDeepTeal, ColBrass, font);
        StyleDebtNoticeWindow(log, CITY_HALL_PREFAB, font);
        StyleNotebookMapWindow(log, NOTEBOOK_WINDOW_PREFAB, font);
        StyleTooltipPrefab(log);
        StyleGlobalPixelPrefabs(log);

        WireGameCanvas(log, backdropPrefab, topHudPrefab, signpostPrefab, notebookPrefab, railPrefab, trainWindowPrefab);
        log.AppendLine(RelayoutInputBuilder.BuildAll());
        BelleEpoqueFontBuilder.ApplyFontToAllUI(font, log);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return log.ToString();
    }

    static UIPalette ApplyBelleEpoquePalette(StringBuilder _log)
    {
        var palette = AssetDatabase.LoadAssetAtPath<UIPalette>(PALETTE_PATH);
        if (!palette)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PALETTE_PATH));
            palette = ScriptableObject.CreateInstance<UIPalette>();
            AssetDatabase.CreateAsset(palette, PALETTE_PATH);
        }
        var so = new SerializedObject(palette);
        so.FindProperty("panel").colorValue = new Color(ColDeepTeal.r, ColDeepTeal.g, ColDeepTeal.b, 0.98f);
        so.FindProperty("panel2").colorValue = ColTealHeader;
        so.FindProperty("border").colorValue = ColBrass;
        so.FindProperty("borderBright").colorValue = ColBrassBright;
        so.FindProperty("titleText").colorValue = Hex("#FFE6A7");
        so.FindProperty("text").colorValue = Hex("#FAF0D3");
        so.FindProperty("textSub").colorValue = Hex("#C6D9CF");
        so.FindProperty("goldAccent").colorValue = ColBrassBright;
        so.FindProperty("positive").colorValue = Hex("#6CE8A3");
        so.FindProperty("negative").colorValue = Hex("#E8746B");
        so.FindProperty("miniGridEmpty").colorValue = Hex("#BDAA7E");
        so.FindProperty("miniGridCargoA").colorValue = ColBrass;
        so.FindProperty("miniGridCargoB").colorValue = ColBrick;
        so.FindProperty("miniGridBlocked").colorValue = Hex("#4B392B");
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(palette);
        _log.AppendLine("UIPalette → Belle Époque 딥틸·황동·양피지 팔레트 적용");
        return palette;
    }

    // -----------------------------------------------------------------------
    // [0] Belle Époque 2D Station World Backdrop (WorldSceneCanvas)
    // -----------------------------------------------------------------------
    static GameObject BuildBackdropPrefab(StringBuilder _log)
    {
        var rootGo = new GameObject("BelleBackdrop", typeof(RectTransform));
        try
        {
            rootGo.layer = 5;
            var root = (RectTransform)rootGo.transform;
            SetTopLeft(root, 0f, 0f, 1920f, 1080f);

            // 상단 2D 픽셀아트 유리 천장 스카이라이트
            AddTiledRect(root, "Decor_SkylightBand", 0f, 0f, 1920f, 144f, s_sprites.SkylightTile, Color.white);
            AddRect(root, "Decor_SkylightGlow", 0f, 0f, 1920f, 52f, new Color(0.99f, 0.97f, 0.86f, 0.35f));
            AddRect(root, "Decor_RoofBeam", 0f, 138f, 1920f, 10f, Hex("#244445"));
            for (int i = 0; i < 8; i++)
            {
                AddRect(root, $"Decor_Truss_{i}", 110f + i * 240f, 0f, 8f, 140f, new Color(0.12f, 0.24f, 0.24f, 0.36f));
            }
            // 중앙 역 2D 픽셀아트 테라코타 벽돌 벽
            AddTiledRect(root, "Decor_StationWall", 0f, 148f, 1920f, 540f, s_sprites.BrickWall, Color.white);
            // 아치형 역사 창 장식
            for (int i = 0; i < 6; i++)
            {
                var arch = AddRoundedRect(root, $"Decor_ArchWindow_{i}", 90f + i * 310f, 188f, 170f, 380f, new Color(0.58f, 0.74f, 0.72f, 0.22f), s_sprites.RoundRect9);
                arch.GetComponent<Image>().raycastTarget = false;
            }
            // 주철 역사 기둥 2개 (시안 .station-pillar)
            AddRect(root, "Decor_PillarLeft", 136f, 108f, 18f, 686f, new Color(0.12f, 0.25f, 0.26f, 0.82f));
            AddRect(root, "Decor_PillarRight", 934f, 108f, 18f, 686f, new Color(0.12f, 0.25f, 0.26f, 0.82f));

            // 승강장 목재 판자 바닥 + 경계석
            AddTiledRect(root, "Decor_PlatformFloor", 0f, 688f, 1920f, 106f, s_sprites.WoodPlank, Hex("#E8D3AD"));
            AddRect(root, "Decor_PlatformCurb", 0f, 782f, 1920f, 12f, Hex("#6B4E34"));
            // 하단 선로 자갈 바닥
            AddTiledRect(root, "Decor_RailBallast", 0f, 794f, 1920f, 286f, s_sprites.RailTrack, Hex("#7B6858"));

            var saved = PrefabUtility.SaveAsPrefabAsset(rootGo, BELLE_BACKDROP_PREFAB);
            _log.AppendLine($"BelleBackdrop 프리팹 → {BELLE_BACKDROP_PREFAB}");
            return saved;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rootGo);
        }
    }

    // -----------------------------------------------------------------------
    // [1] Top Belle Époque Diegetic HUD (1920 × 108)
    // -----------------------------------------------------------------------
    static GameObject BuildTopHudPrefab(StringBuilder _log, UIPalette _palette, TMP_FontAsset _font)
    {
        var cityNavRoot = PrefabUtility.LoadPrefabContents(CITY_NAV_PREFAB);
        var rootGo = new GameObject("TopHUD", typeof(RectTransform));
        try
        {
            rootGo.layer = 5;
            var root = (RectTransform)rootGo.transform;
            SetTopLeft(root, 0f, 0f, 1920f, 108f);

            var rootBg = rootGo.AddComponent<Image>();
            rootBg.color = new Color(0.10f, 0.19f, 0.19f, 0.18f);
            rootBg.raycastTarget = false;

            // 1) 역 명판 (Station Plaque: 14, 10, 294, 86)
            var plaque = AddRoundedCard(root, "StationPlaque", 14f, 10f, 294f, 86f, ColDeepTeal, ColBrass, 3f);
            var emblem = AddSpriteRect(plaque, "StationEmblem", 12f, 21f, 44f, 44f, s_sprites.Circle, Hex("#173335"));
            var emblemOl = emblem.gameObject.AddComponent<Outline>();
            emblemOl.effectColor = ColBrassBright;
            emblemOl.effectDistance = new Vector2(2f, -2f);
            var emblemTxt = AddLabel(emblem, "Sym", "역", 20f, TextAlignmentOptions.Center, ColBrassBright, _font, FontStyles.Bold);
            Stretch(emblemTxt.rectTransform);

            var kicker = AddLabel(plaque, "Kicker", "CURRENT STATION", 10f, TextAlignmentOptions.Left, Hex("#C4DCD4"), _font, FontStyles.Bold);
            SetTopLeft(kicker.rectTransform, 66f, 6f, 216f, 16f);
            var cityName = AddLabel(plaque, "CityName", "브라스웰 중앙역", 18f, TextAlignmentOptions.Left, ColCream, _font, FontStyles.Bold);
            cityName.overflowMode = TextOverflowModes.Ellipsis;
            cityName.textWrappingMode = TextWrappingModes.NoWrap;
            SetTopLeft(cityName.rectTransform, 66f, 22f, 216f, 34f);
            var stationMeta = AddLabel(plaque, "StationMeta", "광공업 권역 · 교역 거점", 11.5f, TextAlignmentOptions.Left, Hex("#F8DF95"), _font, FontStyles.Bold);
            stationMeta.overflowMode = TextOverflowModes.Ellipsis;
            stationMeta.textWrappingMode = TextWrappingModes.NoWrap;
            SetTopLeft(stationMeta.rectTransform, 66f, 57f, 216f, 22f);

            // 2) 도착 소문 쪽지 (Rumor Ticket: 318, 12, 444, 82) — 클릭 시 수첩(N) 열기
            var rumorCard = AddRoundedCard(root, "RumorTicket", 318f, 12f, 444f, 82f, Hex("#FAF0D2"), Hex("#9A6B2F"), 2.5f);
            AddTiledOverlay(rumorCard, "Decor_ParchmentGrain", s_sprites.ParchmentTile, new Color(1f, 1f, 1f, 0.28f), 6f);
            var rumorBtn = rumorCard.gameObject.AddComponent<Button>();
            rumorBtn.targetGraphic = rumorCard.GetComponent<Image>();
            var rumorAccent = AddSpriteRect(rumorCard, "RumorBadge", 12f, 21f, 40f, 40f, s_sprites.Circle, ColBrick);
            var rumorBang = AddLabel(rumorAccent, "Bang", "!", 22f, TextAlignmentOptions.Center, ColCream, _font, FontStyles.Bold);
            Stretch(rumorBang.rectTransform);
            var rumorHead = AddLabel(rumorCard, "RumorHead", "도착 소문 · 역무원의 귀띔 [수첩 N >]", 11.5f, TextAlignmentOptions.Left, Hex("#6B2B18"), _font, FontStyles.Bold);
            rumorHead.overflowMode = TextOverflowModes.Ellipsis;
            SetTopLeft(rumorHead.rectTransform, 62f, 7f, 370f, 20f);
            var rumorBody = AddLabel(rumorCard, "RumorText", "역에 도착하면 역무원의 귀띔이 자동으로 기록됩니다.", 12f, TextAlignmentOptions.TopLeft, ColInkWarm, _font, FontStyles.Normal);
            rumorBody.textWrappingMode = TextWrappingModes.Normal;
            rumorBody.overflowMode = TextOverflowModes.Ellipsis;
            SetTopLeft(rumorBody.rectTransform, 62f, 28f, 370f, 48f);

            // 3) 회중시계 & 1턴 대기 (Pocket Watch: 774, 10, 326, 86)
            var watchCard = AddRoundedCard(root, "PocketWatchCard", 774f, 10f, 326f, 86f, ColDeepTeal, ColBrassBright, 3f);
            var watchBtn = watchCard.gameObject.AddComponent<Button>();
            watchBtn.targetGraphic = watchCard.GetComponent<Image>();

            // 진짜 원형 2D 벨 에포크 회중시계 문자판
            AddSpriteRect(watchCard, "PocketWatchDial", 10f, 8f, 70f, 70f, s_sprites.PocketWatch, Color.white);

            // 기존 Game Time 복제해 낮/밤 막대·시각 기능 유지 (회중시계 오른쪽 영역 88..314)
            TextMeshProUGUI timeLabel = null;
            Image dnBar = null, nightA = null, nightB = null;
            RectTransform marker = null;
            var oldGameTime = cityNavRoot.transform.Find("Game Time");
            if (oldGameTime)
            {
                var cloned = UnityEngine.Object.Instantiate(oldGameTime.gameObject, watchCard);
                cloned.name = "Game Time";
                SetTopLeft((RectTransform)cloned.transform, 88f, 5f, 226f, 48f);
                var gtText = cloned.GetComponent<TextMeshProUGUI>();
                if (gtText)
                {
                    gtText.enableAutoSizing = false;
                    gtText.fontSize = 15.5f;
                    gtText.color = ColCream;
                    gtText.margin = new Vector4(0f, 0f, 0f, 20f);
                    gtText.textWrappingMode = TextWrappingModes.NoWrap;
                    gtText.overflowMode = TextOverflowModes.Ellipsis;
                    gtText.raycastTarget = false;
                }
                foreach (var g in cloned.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
                var settlement = FindDeep(cloned.transform, "Settlement") as RectTransform;
                if (settlement)
                {
                    settlement.sizeDelta = new Vector2(172f, 18f);
                    var stText = settlement.GetComponent<TextMeshProUGUI>();
                    if (stText) { stText.enableAutoSizing = false; stText.fontSize = 11f; stText.color = ColEmeraldBright; }
                }
                timeLabel = FindDeep(cloned.transform, "Time")?.GetComponent<TextMeshProUGUI>()
                    ?? cloned.GetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault();
                dnBar = FindDeep(cloned.transform, "DayNightBar")?.GetComponent<Image>();
                nightA = FindDeep(cloned.transform, "NightA")?.GetComponent<Image>();
                nightB = FindDeep(cloned.transform, "NightB")?.GetComponent<Image>();
                marker = FindDeep(cloned.transform, "Marker") as RectTransform;
            }
            var watchPill = AddRoundedRect(watchCard, "WaitPill", 88f, 56f, 226f, 22f, ColTealHeader, s_sprites.RoundRectSm9);
            var watchSub = AddLabel(watchPill, "WaitSub", "시계 클릭 · 1턴 대기", 11.5f, TextAlignmentOptions.Center, ColBrassBright, _font, FontStyles.Bold);
            Stretch(watchSub.rectTransform);

            // 4) 밀랍 채무 표찰 (Debt Notice Tag: 1112, 12, 314, 84) — 클릭 시 채무 통지서 열기
            var debtCard = AddRoundedCard(root, "DebtNoticeTag", 1112f, 12f, 314f, 84f, Hex("#FAF0D2"), ColCrimson, 2.5f);
            AddTiledOverlay(debtCard, "Decor_ParchmentGrain", s_sprites.ParchmentTile, new Color(1f, 1f, 1f, 0.25f), 6f);
            var clearBtn = debtCard.gameObject.AddComponent<Button>();
            clearBtn.targetGraphic = debtCard.GetComponent<Image>();
            AddRect(debtCard, "RedStripe", 0f, 4f, 8f, 76f, ColCrimson);
            var deadlineTitle = AddLabel(debtCard, "DeadlineTitle", "다음 빚 청구", 11.5f, TextAlignmentOptions.Left, Hex("#7A1D19"), _font, FontStyles.Bold);
            SetTopLeft(deadlineTitle.rectTransform, 18f, 6f, 148f, 19f);
            var waxPips = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                var pip = AddSpriteRect(debtCard, $"WaxPip_{i}", 176f + i * 16f, 9f, 12f, 12f, s_sprites.Circle, ColCrimson);
                waxPips[i] = pip.GetComponent<Image>();
            }
            var deadlineLabel = AddLabel(debtCard, "DeadlineValue", "177$", 18.5f, TextAlignmentOptions.Left, Hex("#481410"), _font, FontStyles.Bold);
            deadlineLabel.overflowMode = TextOverflowModes.Ellipsis;
            deadlineLabel.textWrappingMode = TextWrappingModes.NoWrap;
            SetTopLeft(deadlineLabel.rectTransform, 18f, 23f, 226f, 34f);
            var debtPrincipal = AddLabel(debtCard, "DebtPrincipal", "남은 원금 1,000$ · 4턴 후", 11.5f, TextAlignmentOptions.Left, Hex("#7A1D19"), _font, FontStyles.Bold);
            debtPrincipal.overflowMode = TextOverflowModes.Ellipsis;
            debtPrincipal.textWrappingMode = TextWrappingModes.NoWrap;
            SetTopLeft(debtPrincipal.rectTransform, 18f, 57f, 232f, 20f);
            var waxSeal = AddSpriteRect(debtCard, "WaxSeal", 256f, 22f, 48f, 48f, s_sprites.WaxSeal, Color.white);
            var clearLbl = AddLabel(waxSeal, "SealText", "RMC", 11f, TextAlignmentOptions.Center, ColCream, _font, FontStyles.Bold);
            Stretch(clearLbl.rectTransform);

            // 5) 가죽 자금 주머니 (Coin Purse: 1438, 10, 366, 86)
            var purse = AddRoundedCard(root, "CoinPurse", 1438f, 10f, 366f, 86f, ColWoodDark, ColBrassBright, 3f);
            var coinBadge = AddSpriteRect(purse, "CoinBadge", 14f, 18f, 50f, 50f, s_sprites.CoinBadge, Color.white);
            var coinSym = AddLabel(coinBadge, "Sym", "$", 24f, TextAlignmentOptions.Center, ColWoodDark, _font, FontStyles.Bold);
            Stretch(coinSym.rectTransform);
            var fundsTitle = AddLabel(purse, "FundsTitle", "보유 자금", 11f, TextAlignmentOptions.Left, Hex("#F2D9A5"), _font, FontStyles.Bold);
            SetTopLeft(fundsTitle.rectTransform, 76f, 6f, 140f, 18f);
            var fundsLabel = AddLabel(purse, "FundsValue", "465$", 24f, TextAlignmentOptions.Left, ColCream, _font, FontStyles.Bold);
            SetTopLeft(fundsLabel.rectTransform, 76f, 22f, 276f, 38f);

            var repBtnRt = AddRect(purse, "ReputationBtn", 76f, 60f, 278f, 21f, new Color(0f, 0f, 0f, 0f));
            var repBtn = repBtnRt.gameObject.AddComponent<Button>();
            repBtn.targetGraphic = repBtnRt.GetComponent<Image>();
            var repSummary = AddLabel(repBtnRt, "RepText", "평판 0 · 편성 1/4량 (수첩 N)", 11.5f, TextAlignmentOptions.Left, ColEmeraldBright, _font, FontStyles.Bold);
            repSummary.overflowMode = TextOverflowModes.Ellipsis;
            repSummary.textWrappingMode = TextWrappingModes.NoWrap;
            Stretch(repSummary.rectTransform);

            // 6) 일시정지 버튼 (1814, 20, 92, 66)
            var pauseCard = AddRoundedCard(root, "PauseButton", 1814f, 20f, 92f, 66f, ColDeepTeal, ColBrass, 2.5f);
            var pauseBtn = pauseCard.gameObject.AddComponent<Button>();
            pauseBtn.targetGraphic = pauseCard.GetComponent<Image>();
            var pauseLbl = AddLabel(pauseCard, "Label", "일시정지\n(Esc)", 12f, TextAlignmentOptions.Center, ColCream, _font, FontStyles.Bold);
            pauseLbl.textWrappingMode = TextWrappingModes.Normal;
            Stretch(pauseLbl.rectTransform);

            var view = rootGo.AddComponent<TopHudView>();
            var so = new SerializedObject(view);
            so.FindProperty("cityName").objectReferenceValue = cityName;
            so.FindProperty("timeLabel").objectReferenceValue = timeLabel;
            so.FindProperty("dayNightBar").objectReferenceValue = dnBar;
            so.FindProperty("nightSegmentA").objectReferenceValue = nightA;
            so.FindProperty("nightSegmentB").objectReferenceValue = nightB;
            so.FindProperty("clockMarker").objectReferenceValue = marker;
            so.FindProperty("deadlineTitle").objectReferenceValue = deadlineTitle;
            so.FindProperty("deadlineLabel").objectReferenceValue = deadlineLabel;
            so.FindProperty("funds").objectReferenceValue = fundsLabel;
            so.FindProperty("clearButton").objectReferenceValue = clearBtn;
            so.FindProperty("clearLabel").objectReferenceValue = clearLbl;
            so.FindProperty("pauseButton").objectReferenceValue = pauseBtn;
            so.FindProperty("pauseLabel").objectReferenceValue = pauseLbl;
            so.FindProperty("stationMetaText").objectReferenceValue = stationMeta;
            so.FindProperty("rumorTicketButton").objectReferenceValue = rumorBtn;
            so.FindProperty("rumorTicketText").objectReferenceValue = rumorBody;
            so.FindProperty("pocketWatchWaitButton").objectReferenceValue = watchBtn;
            so.FindProperty("pocketWatchSubText").objectReferenceValue = watchSub;
            so.FindProperty("debtTagBackground").objectReferenceValue = debtCard.GetComponent<Image>();
            so.FindProperty("debtPrincipalText").objectReferenceValue = debtPrincipal;
            so.FindProperty("reputationNotebookButton").objectReferenceValue = repBtn;
            so.FindProperty("reputationSummaryText").objectReferenceValue = repSummary;
            var pipsProp = so.FindProperty("debtWaxPips");
            pipsProp.arraySize = waxPips.Length;
            for (int i = 0; i < waxPips.Length; i++) pipsProp.GetArrayElementAtIndex(i).objectReferenceValue = waxPips[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            var saved = PrefabUtility.SaveAsPrefabAsset(rootGo, TOP_HUD_PREFAB);
            _log.AppendLine($"TopHUD (Belle Époque v5.3 + 원형 회중시계·밀랍·금화) → {TOP_HUD_PREFAB}");
            return saved;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rootGo);
            PrefabUtility.UnloadPrefabContents(cityNavRoot);
        }
    }

    // -----------------------------------------------------------------------
    // [2] Left Wooden Signpost (14, 118, 122, 668)
    // -----------------------------------------------------------------------
    static GameObject BuildSignpostPrefab(StringBuilder _log, TMP_FontAsset _font)
    {
        var rootGo = new GameObject("BelleSignpost", typeof(RectTransform));
        try
        {
            rootGo.layer = 5;
            var root = (RectTransform)rootGo.transform;
            SetTopLeft(root, 14f, 118f, 122f, 668f);

            // 중앙 픽셀 목재 기둥
            AddTiledRect(root, "WoodPost", 48f, 0f, 24f, 668f, s_sprites.WoodPlank, Hex("#8C583A"));
            AddRect(root, "WoodPostHighlight", 53f, 6f, 4f, 656f, Hex("#B47A52"));

            var facBgs = new Image[4];
            var btnMarket = CreateSignBoard(root, "Sign_Market", 18f, "1", "시장", false, _font, out facBgs[0], out _, out _);
            var btnQuests = CreateSignBoard(root, "Sign_Quests", 108f, "2", "의뢰", false, _font, out facBgs[1], out var qBadgeObj, out var qBadgeTxt);
            var btnShop = CreateSignBoard(root, "Sign_Shop", 198f, "3", "화차고", false, _font, out facBgs[2], out var sBadgeObj, out var sBadgeTxt);
            var btnWorkshop = CreateSignBoard(root, "Sign_Workshop", 288f, "4", "작업장", false, _font, out facBgs[3], out _, out _);

            // 개인 소지품 구분 띠
            AddRect(root, "PropDivider", 16f, 396f, 90f, 3f, ColBrass);

            var btnNotebook = CreateSignBoard(root, "Sign_Notebook", 422f, "N", "수첩", true, _font, out _, out var nBadgeObj, out var nBadgeTxt);
            var btnMap = CreateSignBoard(root, "Sign_Map", 514f, "M", "노선도", true, _font, out _, out _, out _);

            var ctrl = rootGo.AddComponent<BelleWorkspaceController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("marketSignButton").objectReferenceValue = btnMarket;
            so.FindProperty("questsSignButton").objectReferenceValue = btnQuests;
            so.FindProperty("stationHallSignButton").objectReferenceValue = btnShop;
            so.FindProperty("workshopSignButton").objectReferenceValue = btnWorkshop;
            so.FindProperty("notebookSignButton").objectReferenceValue = btnNotebook;
            so.FindProperty("mapSignButton").objectReferenceValue = btnMap;
            var bgsProp = so.FindProperty("facilitySignBgs");
            bgsProp.arraySize = 4;
            for (int i = 0; i < 4; i++) bgsProp.GetArrayElementAtIndex(i).objectReferenceValue = facBgs[i];
            so.FindProperty("questsBadgeObj").objectReferenceValue = qBadgeObj;
            so.FindProperty("questsBadgeText").objectReferenceValue = qBadgeTxt;
            so.FindProperty("shopBadgeObj").objectReferenceValue = sBadgeObj;
            so.FindProperty("shopBadgeText").objectReferenceValue = sBadgeTxt;
            so.FindProperty("notebookBadgeObj").objectReferenceValue = nBadgeObj;
            so.FindProperty("notebookBadgeText").objectReferenceValue = nBadgeTxt;
            so.ApplyModifiedPropertiesWithoutUndo();

            var saved = PrefabUtility.SaveAsPrefabAsset(rootGo, BELLE_SIGNPOST_PREFAB);
            _log.AppendLine($"BelleSignpost 프리팹 (목재 화살판) → {BELLE_SIGNPOST_PREFAB}");
            return saved;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rootGo);
        }
    }

    static Button CreateSignBoard(RectTransform _parent, string _name, float _y, string _key, string _label,
        bool _isProp, TMP_FontAsset _font, out Image _bgImg, out GameObject _badgeObj, out TextMeshProUGUI _badgeTxt)
    {
        Color bgCol = _isProp ? ColTealHeader : ColParchment;
        Color txtCol = _isProp ? ColCream : ColInkWarm;

        var board = NewRect(_name, _parent);
        SetTopLeft(board, 2f, _y, 118f, 76f);
        _bgImg = board.gameObject.AddComponent<Image>();
        _bgImg.sprite = s_sprites.SignBoard;
        _bgImg.type = s_sprites.SignBoard ? Image.Type.Sliced : Image.Type.Simple;
        _bgImg.color = bgCol;
        _bgImg.raycastTarget = true;
        var btn = board.gameObject.AddComponent<Button>();
        btn.targetGraphic = _bgImg;

        var keyBadge = AddRoundedRect(board, "Key", 12f, 8f, 22f, 20f, new Color(0.15f, 0.11f, 0.08f, 0.80f), s_sprites.RoundRectSm9);
        var keyLbl = AddLabel(keyBadge, "KeyText", _key, 11f, TextAlignmentOptions.Center, ColBrassBright, _font, FontStyles.Bold);
        Stretch(keyLbl.rectTransform);

        var badge = AddSpriteRect(board, "Badge", 82f, 48f, 22f, 22f, s_sprites.Circle, ColCrimson);
        var bLbl = AddLabel(badge, "BadgeText", "", 10.5f, TextAlignmentOptions.Center, ColCream, _font, FontStyles.Bold);
        Stretch(bLbl.rectTransform);
        badge.gameObject.SetActive(false);
        _badgeObj = badge.gameObject;
        _badgeTxt = bLbl;

        var lbl = AddLabel(board, "Label", _label, 16f, TextAlignmentOptions.Center, txtCol, _font, FontStyles.Bold);
        SetTopLeft(lbl.rectTransform, 10f, 28f, 92f, 38f);
        return btn;
    }

    // -----------------------------------------------------------------------
    // [B] 2-Page Leather Trade Notebook Overlay (N)
    // -----------------------------------------------------------------------
    static GameObject BuildNotebookOverlayPrefab(StringBuilder _log, TMP_FontAsset _font)
    {
        var rootGo = new GameObject("BelleNotebookOverlay", typeof(RectTransform));
        try
        {
            rootGo.layer = 5;
            var root = (RectTransform)rootGo.transform;
            Stretch(root);

            var dimImg = rootGo.AddComponent<Image>();
            dimImg.color = new Color(0.08f, 0.05f, 0.04f, 0.74f);
            var backdropBtn = rootGo.AddComponent<Button>();
            backdropBtn.targetGraphic = dimImg;

            // 중앙 1180×680 가죽 표지
            var cover = AddRoundedCard(root, "LeatherCover", 370f, 116f, 1180f, 680f, ColLeather, ColBrass, 4f);
            AddRect(cover, "SpineShadow", 584f, 14f, 12f, 652f, new Color(0.15f, 0.09f, 0.06f, 0.65f));

            // 왼쪽 페이지 (소문 기록 + 진행 중 의뢰)
            var leftPage = AddRoundedCard(cover, "LeftPage", 22f, 20f, 560f, 640f, Hex("#FAF0D2"), Hex("#8A653A"), 2f);
            AddTiledOverlay(leftPage, "Decor_ParchmentGrainL", s_sprites.ParchmentTile, new Color(1f, 1f, 1f, 0.28f), 8f);
            var lHdr1 = AddLabel(leftPage, "RumorsHeader", "수집한 소문 기록 (역 도착 시 자동 기록)", 15.5f, TextAlignmentOptions.Left, Hex("#4A2412"), _font, FontStyles.Bold);
            SetTopLeft(lHdr1.rectTransform, 20f, 14f, 520f, 30f);
            AddRect(leftPage, "Div1", 20f, 46f, 520f, 2f, Hex("#9C764B"));

            var rumorsBox = AddRoundedRect(leftPage, "RumorsBox", 20f, 56f, 520f, 320f, new Color(1f, 0.99f, 0.94f, 0.68f), s_sprites.RoundRectSm9);
            rumorsBox.gameObject.AddComponent<RectMask2D>();
            var rumorsBody = AddLabel(rumorsBox, "RumorsBody", "", 13.5f, TextAlignmentOptions.TopLeft, ColInk, _font, FontStyles.Normal);
            rumorsBody.richText = true;
            rumorsBody.textWrappingMode = TextWrappingModes.Normal;
            SetTopLeft(rumorsBody.rectTransform, 12f, 10f, 496f, 300f);

            var lHdr2 = AddLabel(leftPage, "QuestsHeader", "진행 중인 의뢰", 15.5f, TextAlignmentOptions.Left, Hex("#4A2412"), _font, FontStyles.Bold);
            SetTopLeft(lHdr2.rectTransform, 20f, 390f, 520f, 30f);
            AddRect(leftPage, "Div2", 20f, 422f, 520f, 2f, Hex("#9C764B"));

            var questsBox = AddRoundedRect(leftPage, "QuestsBox", 20f, 432f, 520f, 190f, new Color(0.16f, 0.34f, 0.32f, 0.12f), s_sprites.RoundRectSm9);
            questsBox.gameObject.AddComponent<RectMask2D>();
            var questsBody = AddLabel(questsBox, "QuestsBody", "", 13.5f, TextAlignmentOptions.TopLeft, ColInk, _font, FontStyles.Normal);
            questsBody.richText = true;
            questsBody.textWrappingMode = TextWrappingModes.Normal;
            SetTopLeft(questsBody.rectTransform, 12f, 10f, 496f, 170f);

            // 오른쪽 페이지 (평판 요약 + 태그별 거래 숙련도)
            var rightPage = AddRoundedCard(cover, "RightPage", 598f, 20f, 560f, 640f, Hex("#FAF0D2"), Hex("#8A653A"), 2f);
            AddTiledOverlay(rightPage, "Decor_ParchmentGrainR", s_sprites.ParchmentTile, new Color(1f, 1f, 1f, 0.28f), 8f);
            var rHdr = AddLabel(rightPage, "ProfHeader", "태그별 거래 숙련도 · 레벨당 매입-2%/매각+2%", 15f, TextAlignmentOptions.Left, Hex("#4A2412"), _font, FontStyles.Bold);
            rHdr.overflowMode = TextOverflowModes.Ellipsis;
            SetTopLeft(rHdr.rectTransform, 20f, 14f, 520f, 30f);
            AddRect(rightPage, "Div3", 20f, 46f, 520f, 2f, Hex("#9C764B"));

            var repBox = AddRoundedCard(rightPage, "RepBox", 20f, 56f, 520f, 44f, new Color(0.19f, 0.37f, 0.35f, 0.14f), ColTealHeader, 1.5f);
            var repTxt = AddLabel(repBox, "RepSummary", "현재 총 평판 0 · 화차 편성 1/4량", 14f, TextAlignmentOptions.Center, ColInk, _font, FontStyles.Bold);
            repTxt.richText = true;
            Stretch(repTxt.rectTransform);

            var gridRt = NewRect("ProficiencyGrid", rightPage);
            SetTopLeft(gridRt, 20f, 112f, 520f, 508f);
            var glg = gridRt.gameObject.AddComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(252f, 56f);
            glg.spacing = new Vector2(16f, 12f);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 2;

            // 원형 닫기 버튼 (표지 안쪽 우상단 배치로 OUT_OF_PARENT 회피)
            var closeCircle = AddSpriteRect(cover, "CloseButton", 1126f, 10f, 42f, 42f, s_sprites.Circle, ColCrimson);
            var closeOl = closeCircle.gameObject.AddComponent<Outline>();
            closeOl.effectColor = ColBrassBright;
            closeOl.effectDistance = new Vector2(2f, -2f);
            var closeBtn = closeCircle.gameObject.AddComponent<Button>();
            closeBtn.targetGraphic = closeCircle.GetComponent<Image>();
            var closeLbl = AddLabel(closeCircle, "X", "×", 24f, TextAlignmentOptions.Center, ColCream, _font, FontStyles.Bold);
            Stretch(closeLbl.rectTransform);

            var view = rootGo.AddComponent<BelleNotebookOverlayView>();
            var so = new SerializedObject(view);
            so.FindProperty("root").objectReferenceValue = rootGo;
            so.FindProperty("backdropButton").objectReferenceValue = backdropBtn;
            so.FindProperty("closeButton").objectReferenceValue = closeBtn;
            so.FindProperty("rumorsBodyText").objectReferenceValue = rumorsBody;
            so.FindProperty("questsBodyText").objectReferenceValue = questsBody;
            so.FindProperty("reputationSummaryText").objectReferenceValue = repTxt;
            so.FindProperty("proficiencyGridRoot").objectReferenceValue = gridRt;
            so.FindProperty("templateLabel").objectReferenceValue = repTxt;
            so.ApplyModifiedPropertiesWithoutUndo();

            rootGo.SetActive(false);
            var saved = PrefabUtility.SaveAsPrefabAsset(rootGo, BELLE_NOTEBOOK_PREFAB);
            _log.AppendLine($"BelleNotebookOverlay 프리팹 (2쪽 가죽 수첩) → {BELLE_NOTEBOOK_PREFAB}");
            return saved;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rootGo);
        }
    }

    // -----------------------------------------------------------------------
    // [5] Bottom Full-Width Horizontal Long Living 2D Train (0, 794, 1920 × 286)
    // -----------------------------------------------------------------------
    static GameObject BuildHorizontalRailStripPrefab(StringBuilder _log, UIPalette _palette, TMP_FontAsset _font)
    {
        const int poolSize = 12;
        const float carW = 312f;
        const float carH = 166f;
        const float carGap = 20f;

        var rootGo = new GameObject("RailStrip", typeof(RectTransform));
        try
        {
            rootGo.layer = 5;
            var root = (RectTransform)rootGo.transform;
            SetTopLeft(root, 0f, 794f, 1920f, 286f);
            rootGo.AddComponent<RectMask2D>();

            // 다층 2D 픽셀아트 벨 에포크 배경 (목재 승강장 연석 -> 어두운 벽돌 그늘 벽 -> 자갈·침목·레일 선로)
            var bg = rootGo.AddComponent<Image>();
            bg.color = Hex("#35281F");
            bg.raycastTarget = true;
            AddTiledRect(root, "PlatformEdgeBand", 0f, 0f, 1920f, 68f, s_sprites.WoodPlank, Hex("#B89B75"));
            AddTiledRect(root, "UnderPlatformShade", 0f, 68f, 1920f, 168f, s_sprites.BrickWall, Hex("#694937"));
            AddRect(root, "PlatformGoldTopTrim", 0f, 0f, 1920f, 4f, Hex("#F5D882"));

            // 상단 승강장 황동 리본
            var ribbon = AddRect(root, "PlatformRibbon", 0f, 4f, 1920f, 26f, new Color(0.09f, 0.20f, 0.20f, 0.96f));
            AddRect(ribbon, "RibbonGoldLine", 0f, 24f, 1920f, 2f, ColBrassBright);
            var ribbonTxt = AddLabel(ribbon, "RibbonText", "1번 승강장 정차 중 · 화차 클릭 전환 · 드래그 또는 ◀▶로 편성 순서 변경",
                12f, TextAlignmentOptions.Left, Hex("#FFF0B8"), _font, FontStyles.Bold);
            SetTopLeft(ribbonTxt.rectTransform, 18f, 2f, 1400f, 22f);

            // 픽셀아트 타일링 선로 침목·강철 레일 (가로 스크롤 연출 대상, y=236..278)
            var sleeperGroup = AddTiledRect(root, "Sleeper_Track", -96f, 236f, 2120f, 42f, s_sprites.RailTrack, Color.white);
            // 강철 레일 2줄 하이라이트 (바퀴가 정확히 위에 얹히는 y=244, y=260)
            AddRect(root, "RailSteelTop", 0f, 244f, 1920f, 4f, Hex("#CDD6DC"));
            AddRect(root, "RailSteelBot", 0f, 260f, 1920f, 5f, Hex("#8E9AA2"));

            // 좌측 벨 에포크 2D 기관차 컨테이너 (16, 30, 258, 214) -> 굴뚝·차체·바퀴 모두 내부 수용 (OUT_OF_PARENT=0)
            var locoRoot = NewRect("BelleLocomotive", root);
            SetTopLeft(locoRoot, 16f, 30f, 258f, 214f);
            AddRect(locoRoot, "ChimneyCap", 20f, 0f, 34f, 5f, ColBrassBright);
            var chimney = AddRoundedRect(locoRoot, "Chimney", 24f, 5f, 26f, 13f, Hex("#182B2B"), s_sprites.RoundRectSm9);
            chimney.GetComponent<Image>().raycastTarget = false;

            var locoBody = AddRoundedCard(locoRoot, "LocoBody", 0f, 18f, 258f, 162f, ColDeepTeal, ColBrassBright, 3f);
            AddRect(locoBody, "BoilerBand", 6f, 34f, 246f, 2.5f, ColBrass);

            var locoTitle = AddLabel(locoBody, "LocoTitle", "벨 에포크 기관차", 15f, TextAlignmentOptions.Left, Hex("#FFE7A6"), _font, FontStyles.Bold);
            SetTopLeft(locoTitle.rectTransform, 12f, 8f, 168f, 22f);
            var locoConsistPill = AddRoundedCard(locoBody, "ConsistPill", 184f, 6f, 62f, 23f, new Color(0.10f, 0.20f, 0.20f, 0.92f), ColBrass, 1.5f);
            var locoConsistTxt = AddLabel(locoConsistPill, "Consist", "1/4량", 11.5f, TextAlignmentOptions.Center, ColBrassBright, _font, FontStyles.Bold);
            Stretch(locoConsistTxt.rectTransform);

            var yieldBox = AddRoundedCard(locoBody, "YieldBox", 12f, 44f, 112f, 62f, new Color(0.08f, 0.16f, 0.16f, 0.88f), Hex("#487373"), 1.5f);
            var yieldLbl = AddLabel(yieldBox, "Lbl", "전 열차 정산", 10.5f, TextAlignmentOptions.Left, Hex("#B3CFC6"), _font, FontStyles.Bold);
            SetTopLeft(yieldLbl.rectTransform, 8f, 6f, 96f, 16f);
            var locoYieldTxt = AddLabel(yieldBox, "Val", "+0$", 18f, TextAlignmentOptions.Left, ColEmeraldBright, _font, FontStyles.Bold);
            SetTopLeft(locoYieldTxt.rectTransform, 8f, 26f, 96f, 28f);

            var cargoBox = AddRoundedCard(locoBody, "CargoBox", 134f, 44f, 112f, 62f, new Color(0.08f, 0.16f, 0.16f, 0.88f), Hex("#487373"), 1.5f);
            var cargoLbl = AddLabel(cargoBox, "Lbl", "적재 화물", 10.5f, TextAlignmentOptions.Left, Hex("#B3CFC6"), _font, FontStyles.Bold);
            SetTopLeft(cargoLbl.rectTransform, 8f, 6f, 96f, 16f);
            var locoCargoTxt = AddLabel(cargoBox, "Val", "0묶음", 18f, TextAlignmentOptions.Left, Hex("#FFE59E"), _font, FontStyles.Bold);
            SetTopLeft(locoCargoTxt.rectTransform, 8f, 26f, 96f, 28f);

            var locoHint = AddLabel(locoBody, "Hint", "마을 이동 시 하단 기차가 직접 주행합니다", 11f, TextAlignmentOptions.Center, Hex("#C8D9D2"), _font, FontStyles.Normal);
            SetTopLeft(locoHint.rectTransform, 12f, 118f, 234f, 20f);

            // 기관차 원형 8살 바퀴 3개 (컨테이너 내부 y=180..214 -> 글로벌 y=210..244, 레일에 딱 안착!)
            var allWheels = new List<RectTransform>();
            for (int w = 0; w < 3; w++)
            {
                allWheels.Add(CreateSpokedWheel(locoRoot, $"LocoWheel_{w}", 40f + w * 88f, 180f, 34f));
            }

            // 좌/우 스크롤 버튼
            var leftBtn = CreateMiniButton(root, "ScrollLeftBtn", 282f, 112f, 28f, 52f, "◀", _font);
            var rightBtn = CreateMiniButton(root, "ScrollRightBtn", 1882f, 112f, 28f, 52f, "▶", _font);

            // 가로 화차 스크롤 뷰포트 (x=316, y=32, w=1560, h=224 -> 바퀴 끝 y=244 안 잘림!)
            var scrollGo = new GameObject("ScrollRect", typeof(RectTransform));
            scrollGo.layer = 5;
            var scrollRt = (RectTransform)scrollGo.transform;
            scrollRt.SetParent(root, false);
            SetTopLeft(scrollRt, 316f, 32f, 1560f, 224f);
            var scrollRect = scrollGo.AddComponent<ScrollRect>();
            scrollRect.horizontal = true;
            scrollRect.vertical = false;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 48f;

            var viewport = NewRect("Viewport", scrollRt);
            Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            var vpImg = viewport.gameObject.AddComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0f);
            vpImg.raycastTarget = true;

            var content = NewRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 0f);
            content.anchorMax = new Vector2(0f, 1f);
            content.pivot = new Vector2(0f, 0.5f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(1560f, 0f);

            scrollRect.viewport = viewport;
            scrollRect.content = content;

            var pool = new RailWagonCarView[poolSize];
            for (int i = 0; i < poolSize; i++)
            {
                pool[i] = CreateHorizontalWagonCar(content, i, carW, carH, carGap, _palette, _font, allWheels);
            }

            // 뒤쪽 '+ 화차 연결' 슬롯
            var addSlot = AddRoundedCard(content, "AddWagonSlot", 12f, 16f, 148f, carH, new Color(0.18f, 0.13f, 0.10f, 0.78f), ColBrass, 2f);
            addSlot.anchorMin = new Vector2(0f, 1f);
            addSlot.anchorMax = new Vector2(0f, 1f);
            addSlot.pivot = new Vector2(0f, 1f);
            addSlot.anchoredPosition = new Vector2(12f, -16f);
            var addBtn = addSlot.gameObject.AddComponent<Button>();
            addBtn.targetGraphic = addSlot.GetComponent<Image>();
            var addPlus = AddLabel(addSlot, "Plus", "+", 34f, TextAlignmentOptions.Center, ColBrassBright, _font, FontStyles.Bold);
            SetTopLeft(addPlus.rectTransform, 0f, 20f, 148f, 54f);
            var addTitle = AddLabel(addSlot, "Title", "화차 연결", 14.5f, TextAlignmentOptions.Center, ColCream, _font, FontStyles.Bold);
            SetTopLeft(addTitle.rectTransform, 8f, 80f, 132f, 24f);
            var addSub = AddLabel(addSlot, "Sub", "화차고 열기 (3)", 11.5f, TextAlignmentOptions.Center, Hex("#D9C598"), _font, FontStyles.Normal);
            SetTopLeft(addSub.rectTransform, 8f, 108f, 132f, 22f);

            // 세로 삽입선 (가로 드래그 순서 변경용)
            var insRect = NewRect("InsertionLine", content);
            insRect.anchorMin = new Vector2(0f, 0f);
            insRect.anchorMax = new Vector2(0f, 1f);
            insRect.pivot = new Vector2(0.5f, 0.5f);
            insRect.anchoredPosition = Vector2.zero;
            insRect.sizeDelta = new Vector2(4f, -24f);
            var insImg = insRect.gameObject.AddComponent<Image>();
            insImg.color = ColBrassBright;
            insImg.raycastTarget = false;
            insRect.gameObject.SetActive(false);

            var leftFade = AddRect(viewport, "LeftFade", 0f, 0f, 16f, 224f, new Color(0.12f, 0.09f, 0.07f, 0.55f)).GetComponent<Image>();
            var rightFade = AddRect(viewport, "RightFade", 1544f, 0f, 16f, 224f, new Color(0.12f, 0.09f, 0.07f, 0.55f)).GetComponent<Image>();

            // 가로 주행 모션 (RailTrainMotion)
            var motion = rootGo.AddComponent<RailTrainMotion>();
            var mSo = new SerializedObject(motion);
            mSo.FindProperty("horizontalMotion").boolValue = true;
            mSo.FindProperty("scrollingSleepers").objectReferenceValue = sleeperGroup;
            mSo.FindProperty("sleeperWrapWidth").floatValue = 48f;
            var mp = mSo.FindProperty("movingParts");
            mp.arraySize = 2;
            mp.GetArrayElementAtIndex(0).objectReferenceValue = locoRoot;
            mp.GetArrayElementAtIndex(1).objectReferenceValue = scrollRt;
            var wp = mSo.FindProperty("wheelTransforms");
            wp.arraySize = allWheels.Count;
            for (int i = 0; i < allWheels.Count; i++) wp.GetArrayElementAtIndex(i).objectReferenceValue = allWheels[i];
            mSo.ApplyModifiedPropertiesWithoutUndo();

            var stripView = rootGo.AddComponent<RailStripView>();
            var sSo = new SerializedObject(stripView);
            sSo.FindProperty("scrollRect").objectReferenceValue = scrollRect;
            sSo.FindProperty("viewport").objectReferenceValue = viewport;
            sSo.FindProperty("content").objectReferenceValue = content;
            sSo.FindProperty("scrollUpButton").objectReferenceValue = leftBtn;
            sSo.FindProperty("scrollDownButton").objectReferenceValue = rightBtn;
            sSo.FindProperty("topFade").objectReferenceValue = leftFade;
            sSo.FindProperty("bottomFade").objectReferenceValue = rightFade;
            sSo.FindProperty("insertionLine").objectReferenceValue = insImg;
            sSo.FindProperty("horizontalLayout").boolValue = true;
            sSo.FindProperty("carWidth").floatValue = carW;
            sSo.FindProperty("carHeight").floatValue = carH;
            sSo.FindProperty("carSpacing").floatValue = carGap;
            sSo.FindProperty("topPadding").floatValue = 12f;
            sSo.FindProperty("bottomPadding").floatValue = 24f;
            sSo.FindProperty("platformRibbonText").objectReferenceValue = ribbonTxt;
            sSo.FindProperty("locoConsistText").objectReferenceValue = locoConsistTxt;
            sSo.FindProperty("locoYieldText").objectReferenceValue = locoYieldTxt;
            sSo.FindProperty("locoCargoCountText").objectReferenceValue = locoCargoTxt;
            sSo.FindProperty("addWagonSlotButton").objectReferenceValue = addBtn;
            sSo.FindProperty("addWagonSlotRect").objectReferenceValue = addSlot;
            sSo.FindProperty("addWagonSlotSubText").objectReferenceValue = addSub;
            var poolProp = sSo.FindProperty("carPool");
            poolProp.arraySize = pool.Length;
            for (int i = 0; i < pool.Length; i++) poolProp.GetArrayElementAtIndex(i).objectReferenceValue = pool[i];
            sSo.ApplyModifiedPropertiesWithoutUndo();

            var saved = PrefabUtility.SaveAsPrefabAsset(rootGo, RAIL_STRIP_PREFAB);
            _log.AppendLine($"RailStrip (하단 가로 2D 장대 기차 + 8살 원형 바퀴 1920×286) → {RAIL_STRIP_PREFAB}");
            return saved;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rootGo);
        }
    }

    static RailWagonCarView CreateHorizontalWagonCar(RectTransform _parent, int _poolIdx, float _w, float _h, float _gap,
        UIPalette _palette, TMP_FontAsset _font, List<RectTransform> _wheelList)
    {
        var car = NewRect($"RailWagonCar_{_poolIdx}", _parent);
        car.anchorMin = new Vector2(0f, 1f);
        car.anchorMax = new Vector2(0f, 1f);
        car.pivot = new Vector2(0f, 1f);
        car.anchoredPosition = new Vector2(12f + _poolIdx * (_w + _gap), -16f);
        car.sizeDelta = new Vector2(_w, _h);

        var bg = car.gameObject.AddComponent<Image>();
        bg.sprite = s_sprites.RoundRect9;
        bg.type = s_sprites.RoundRect9 ? Image.Type.Sliced : Image.Type.Simple;
        bg.color = Hex("#5D3525");
        var carOutline = car.gameObject.AddComponent<Outline>();
        carOutline.effectColor = Hex("#3A2117");
        carOutline.effectDistance = new Vector2(2.5f, -2.5f);
        var btn = car.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;

        // 앞쪽 강철 연결기
        AddRect(car, "CouplerLeft", -_gap, _h * 0.56f, _gap, 10f, Hex("#2C3136"));

        // 선택 틴트 + 금색 4변 테두리
        var hl = NewRect("HighlightFill", car);
        Stretch(hl);
        var hlImg = hl.gameObject.AddComponent<Image>();
        hlImg.sprite = s_sprites.RoundRect9;
        hlImg.type = s_sprites.RoundRect9 ? Image.Type.Sliced : Image.Type.Simple;
        hlImg.color = new Color(ColBrassBright.r, ColBrassBright.g, ColBrassBright.b, 0.16f);
        hlImg.raycastTarget = false;
        hlImg.enabled = false;

        var edges = new Image[4];
        edges[0] = AddRect(car, "BorderTop", 4f, 0f, _w - 8f, 3f, ColBrassBright).GetComponent<Image>();
        edges[1] = AddRect(car, "BorderRight", _w - 3f, 4f, 3f, _h - 8f, ColBrassBright).GetComponent<Image>();
        edges[2] = AddRect(car, "BorderBottom", 4f, _h - 3f, _w - 8f, 3f, ColBrassBright).GetComponent<Image>();
        edges[3] = AddRect(car, "BorderLeft", 0f, 4f, 3f, _h - 8f, ColBrassBright).GetComponent<Image>();
        foreach (var e in edges) e.enabled = false;

        // ★ 적합 화차 상단 배지
        var fitBadge = AddRoundedCard(car, "FitBadge", 92f, -12f, 128f, 22f, ColEmerald, ColCream, 1.5f);
        var fitTxt = AddLabel(fitBadge, "Txt", "★ 적합 화차", 11f, TextAlignmentOptions.Center, ColCream, _font, FontStyles.Bold);
        Stretch(fitTxt.rectTransform);
        fitBadge.gameObject.SetActive(false);

        // 헤더 줄: 번호·이름 + ◀▶ 순서 버튼 + 적재 배율 알약
        var titleTxt = AddLabel(car, "HeaderTitle", "01 · 기본 화차", 13.5f, TextAlignmentOptions.Left, Hex("#FFE59E"), _font, FontStyles.Bold);
        titleTxt.overflowMode = TextOverflowModes.Ellipsis;
        titleTxt.textWrappingMode = TextWrappingModes.NoWrap;
        SetTopLeft(titleTxt.rectTransform, 10f, 7f, 148f, 22f);

        var moveL = CreateMiniButton(car, "MoveLeft", 162f, 7f, 22f, 22f, "◀", _font);
        var moveR = CreateMiniButton(car, "MoveRight", 187f, 7f, 22f, 22f, "▶", _font);

        var multPill = AddRoundedCard(car, "MultPill", 216f, 6f, 86f, 24f, ColDeepTeal, ColBrassBright, 1.5f);
        var multTxt = AddLabel(multPill, "MultText", "50% ×1.25", 10.5f, TextAlignmentOptions.Center, Hex("#FFE59E"), _font, FontStyles.Bold);
        Stretch(multTxt.rectTransform);

        // 중앙 좌측: 시안(.tw-cutaway)과 동일한 밝은 양피지 투시창 미니 폴리오미노 격자 (124×86)
        AddRoundedCard(car, "MiniGridBacking", 10f, 36f, 124f, 86f, Hex("#D9C392"), ColWoodDark, 2f);
        var gridContainer = NewRect("MiniGrid", car);
        SetTopLeft(gridContainer, 15f, 40f, 114f, 78f);
        var cells = new Image[RailWagonCarView.MINI_CELL_COUNT];
        const float cellSize = 14f;
        const float stride = 16f;
        for (int row = 0; row < RailWagonCarView.MINI_ROWS; row++)
        {
            for (int col = 0; col < RailWagonCarView.MINI_COLS; col++)
            {
                int idx = row * RailWagonCarView.MINI_COLS + col;
                var cRect = NewRect($"Cell_{col}_{row}", gridContainer);
                cRect.anchorMin = Vector2.zero;
                cRect.anchorMax = Vector2.zero;
                cRect.pivot = Vector2.zero;
                cRect.anchoredPosition = new Vector2(col * stride, row * stride);
                cRect.sizeDelta = new Vector2(cellSize, cellSize);
                var img = cRect.gameObject.AddComponent<Image>();
                img.sprite = s_sprites.SlotCell ? s_sprites.SlotCell : s_sprites.RoundRectSm9;
                img.type = img.sprite ? Image.Type.Sliced : Image.Type.Simple;
                img.color = _palette.MiniGridEmpty;
                img.raycastTarget = false;
                cells[idx] = img;
            }
        }

        // 중앙 우측: 내용물 요약 + 턴 정산
        var sumHdr = AddLabel(car, "SumHdr", "적재 내용물", 10f, TextAlignmentOptions.Left, Hex("#E6D4A8"), _font, FontStyles.Bold);
        SetTopLeft(sumHdr.rectTransform, 144f, 38f, 158f, 15f);
        var summaryTxt = AddLabel(car, "CargoSummary", "비어 있음", 12f, TextAlignmentOptions.TopLeft, ColCream, _font, FontStyles.Normal);
        summaryTxt.textWrappingMode = TextWrappingModes.Normal;
        summaryTxt.overflowMode = TextOverflowModes.Ellipsis;
        SetTopLeft(summaryTxt.rectTransform, 144f, 55f, 158f, 44f);
        var yieldTxt = AddLabel(car, "TurnYield", "정산 +0$/턴", 12f, TextAlignmentOptions.Left, ColEmeraldBright, _font, FontStyles.Bold);
        SetTopLeft(yieldTxt.rectTransform, 144f, 102f, 158f, 19f);

        // 하단 적재 바 + 총 가치 (y=128..148: 바퀴와 완전히 분리!)
        var loadStats = AddLabel(car, "LoadStats", "0/20칸 (0%)", 11f, TextAlignmentOptions.Left, ColCream, _font, FontStyles.Bold);
        SetTopLeft(loadStats.rectTransform, 10f, 130f, 94f, 20f);
        var barTrack = AddRoundedCard(car, "LoadBarTrack", 106f, 135f, 130f, 10f, Hex("#261811"), ColBrass, 1f);
        var barFill = NewRect("Fill", barTrack);
        barFill.anchorMin = Vector2.zero;
        barFill.anchorMax = new Vector2(0.5f, 1f);
        barFill.offsetMin = Vector2.zero;
        barFill.offsetMax = Vector2.zero;
        var barFillImg = barFill.gameObject.AddComponent<Image>();
        barFillImg.sprite = s_sprites.GaugeFill ? s_sprites.GaugeFill : s_sprites.RoundRectSm9;
        barFillImg.type = barFillImg.sprite ? Image.Type.Sliced : Image.Type.Simple;
        barFillImg.color = ColBrassBright;
        barFillImg.raycastTarget = false;
        var totalVal = AddLabel(car, "TotalVal", "0$", 12.5f, TextAlignmentOptions.Right, Hex("#FFE285"), _font, FontStyles.Bold);
        SetTopLeft(totalVal.rectTransform, 240f, 130f, 62f, 20f);

        // 진짜 2D 원형 8살 바퀴 2개 (차체 바로 아래 y=162..194 -> 글로벌 y=210..242, 레일 위 안착 & 텍스트 무겹침!)
        _wheelList.Add(CreateSpokedWheel(car, "WheelL", 58f, _h - 2f, 32f));
        _wheelList.Add(CreateSpokedWheel(car, "WheelR", _w - 58f, _h - 2f, 32f));

        var view = car.gameObject.AddComponent<RailWagonCarView>();
        var so = new SerializedObject(view);
        so.FindProperty("rectTransform").objectReferenceValue = car;
        so.FindProperty("button").objectReferenceValue = btn;
        so.FindProperty("background").objectReferenceValue = bg;
        so.FindProperty("highlightBorder").objectReferenceValue = hlImg;
        so.FindProperty("palette").objectReferenceValue = _palette;
        so.FindProperty("headerTitleText").objectReferenceValue = titleTxt;
        so.FindProperty("loadMultiplierText").objectReferenceValue = multTxt;
        so.FindProperty("cargoSummaryText").objectReferenceValue = summaryTxt;
        so.FindProperty("turnYieldText").objectReferenceValue = yieldTxt;
        so.FindProperty("loadStatsText").objectReferenceValue = loadStats;
        so.FindProperty("totalValueText").objectReferenceValue = totalVal;
        so.FindProperty("loadBarFill").objectReferenceValue = barFill;
        so.FindProperty("loadBarFillImage").objectReferenceValue = barFillImg;
        so.FindProperty("fitTagBadge").objectReferenceValue = fitBadge.gameObject;
        so.FindProperty("moveLeftButton").objectReferenceValue = moveL;
        so.FindProperty("moveRightButton").objectReferenceValue = moveR;
        var edgeProp = so.FindProperty("borderEdges");
        edgeProp.arraySize = 4;
        for (int i = 0; i < 4; i++) edgeProp.GetArrayElementAtIndex(i).objectReferenceValue = edges[i];
        var cellsProp = so.FindProperty("miniGridCells");
        cellsProp.arraySize = cells.Length;
        for (int i = 0; i < cells.Length; i++) cellsProp.GetArrayElementAtIndex(i).objectReferenceValue = cells[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        car.gameObject.SetActive(false);
        return view;
    }

    static RectTransform CreateSpokedWheel(RectTransform _parent, string _name, float _centerX, float _topY, float _diameter)
    {
        var wheel = NewRect(_name, _parent);
        wheel.anchorMin = new Vector2(0f, 1f);
        wheel.anchorMax = new Vector2(0f, 1f);
        wheel.pivot = new Vector2(0.5f, 0.5f);
        wheel.anchoredPosition = new Vector2(_centerX, -(_topY + _diameter * 0.5f));
        wheel.sizeDelta = new Vector2(_diameter, _diameter);
        var img = wheel.gameObject.AddComponent<Image>();
        img.sprite = s_sprites.SpokedWheel;
        img.color = Color.white;
        img.raycastTarget = false;
        return wheel;
    }

    // -----------------------------------------------------------------------
    // [4] Right-Center Wagon Inventory + Clean Vertical Deep-Teal Console (948, 118, 958 × 668)
    // -----------------------------------------------------------------------
    static GameObject BuildTrainWindowPrefab(StringBuilder _log, UIPalette _palette, TMP_FontAsset _font)
    {
        var layoutRoot = PrefabUtility.LoadPrefabContents(GAMEPLAY_LAYOUT_PREFAB);
        var rootGo = RelayoutWindowKit.CreateWindow("TrainWindow", null, "01 · 화차", 948f, 118f, 958f, 668f, false,
            out var floatingWin, out var titleBar, out var titleText, out var closeBtn);
        try
        {
            rootGo.layer = 5;
            var root = (RectTransform)rootGo.transform;
            SetTopLeft(root, 948f, 118f, 958f, 668f);

            var rootBg = rootGo.GetComponent<Image>();
            rootBg.sprite = s_sprites.RoundRect9;
            rootBg.type = s_sprites.RoundRect9 ? Image.Type.Sliced : Image.Type.Simple;
            rootBg.color = Hex("#683D2A");
            RemovePaletteBinder(rootGo);
            var rootOutline = rootGo.GetComponent<Outline>();
            if (rootOutline) { rootOutline.effectColor = ColBrassBright; rootOutline.effectDistance = new Vector2(3f, -3f); }

            // 헤더 바 (44px)
            titleBar.sizeDelta = new Vector2(0f, 44f);
            var tbImg = titleBar.GetComponent<Image>();
            tbImg.color = ColDeepTeal;
            RemovePaletteBinder(titleBar.gameObject);
            titleText.fontSize = 17f;
            titleText.color = Hex("#FFE7A6");
            RemovePaletteBinder(titleText.gameObject);
            RelayoutWindowKit.ReserveTitleRight(titleText, 380f);

            var fitTagsHeader = AddLabel(titleBar, "FitTagsHeader", "적합 화물 (+15%)", 12.5f, TextAlignmentOptions.Right, Hex("#F4E0A8"), _font, FontStyles.Bold);
            fitTagsHeader.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            fitTagsHeader.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            fitTagsHeader.rectTransform.pivot = new Vector2(1f, 0.5f);
            fitTagsHeader.rectTransform.anchoredPosition = new Vector2(-170f, 0f);
            fitTagsHeader.rectTransform.sizeDelta = new Vector2(210f, 24f);

            var dualBtnCard = AddRoundedCard(titleBar, "DualWagonButton", 0f, 0f, 124f, 28f, ColTealHeader, ColBrassBright, 1.5f);
            dualBtnCard.anchorMin = new Vector2(1f, 0.5f);
            dualBtnCard.anchorMax = new Vector2(1f, 0.5f);
            dualBtnCard.pivot = new Vector2(1f, 0.5f);
            dualBtnCard.anchoredPosition = new Vector2(-36f, 0f);
            var dualBtn = dualBtnCard.gameObject.AddComponent<Button>();
            dualBtn.targetGraphic = dualBtnCard.GetComponent<Image>();
            var dualLbl = AddLabel(dualBtnCard, "Label", "2량 동시 보기", 12f, TextAlignmentOptions.Center, ColCream, _font, FontStyles.Bold);
            Stretch(dualLbl.rectTransform);

            // 좌측 대형 화차 적재 격자 영역 (14, 54, 582, 598)
            var bayBg = AddRoundedCard(root, "CargoBayFrame", 14f, 54f, 582f, 598f, Hex("#E3C895"), ColWoodDark, 2.5f);
            AddTiledOverlay(bayBg, "Decor_BayParchmentGrain", s_sprites.ParchmentTile, new Color(1f, 1f, 1f, 0.25f), 8f);
            var oldTrainInv = FindDeep(layoutRoot.transform, "Train Inventory");
            var clonedTrainInv = UnityEngine.Object.Instantiate(oldTrainInv.gameObject, bayBg);
            clonedTrainInv.name = "TrainInventoryBody";
            clonedTrainInv.SetActive(true);
            if (clonedTrainInv.TryGetComponent<Image>(out var trainBodyBg)) trainBodyBg.enabled = false;
            var bodyRt = (RectTransform)clonedTrainInv.transform;
            bodyRt.anchorMin = Vector2.zero;
            bodyRt.anchorMax = Vector2.one;
            bodyRt.offsetMin = new Vector2(10f, 38f);
            bodyRt.offsetMax = new Vector2(-10f, -10f);

            var invView = clonedTrainInv.GetComponent<PuzzleInventoryView>();
            var invSo = new SerializedObject(invView);
            HideChild(clonedTrainInv.transform, "BoardTitle");
            HideChild(clonedTrainInv.transform, "BoardValue");
            HideChild(clonedTrainInv.transform, "MoveGuide");
            HideChild(clonedTrainInv.transform, "BoardInfo");
            HideChild(clonedTrainInv.transform, "WagonIcon");
            HideChild(clonedTrainInv.transform, "WagonImage");
            HideChild(clonedTrainInv.transform, "SynergySettlementNotice");
            HideChild(clonedTrainInv.transform, "WagonActiveEffects");
            HideChild(clonedTrainInv.transform, "Wagon Refrigeration Button");
            HideChild(clonedTrainInv.transform, "LocomotiveArtwork");
            HideChild(clonedTrainInv.transform, "ProficiencyChips");
            HideChild(clonedTrainInv.transform, "HeaderDivider");

            var boardImg = invSo.FindProperty("board").objectReferenceValue as Image;
            var boardRt = boardImg.rectTransform;
            boardImg.enabled = false;

            var viewport = NewRect("BoardViewport", bodyRt);
            Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = NewRect("BoardContent", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(0f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(562f, 550f);
            while (boardRt.childCount > 0) boardRt.GetChild(0).SetParent(content, false);

            invSo.FindProperty("dynamicCellSizing").boolValue = true;
            invSo.FindProperty("boardViewport").objectReferenceValue = viewport;
            invSo.FindProperty("boardContent").objectReferenceValue = content;
            invSo.FindProperty("minDynamicCellSize").floatValue = 44f;
            invSo.FindProperty("maxDynamicCellSize").floatValue = 76f;
            invSo.ApplyModifiedPropertiesWithoutUndo();
            ApplyPixelSlotCells(clonedTrainInv.transform);

            // 하단 조작 안내 스트립 (1줄 고정, 넘침 방지)
            var hintStrip = AddRoundedRect(bayBg, "ControlsStrip", 8f, 564f, 566f, 26f, new Color(0.24f, 0.16f, 0.11f, 0.90f), s_sprites.RoundRectSm9);
            var controlsHint = AddLabel(hintStrip, "HintText", "클릭·드래그: 이동 · [R] 회전 · Ctrl+클릭: 빠른 거래 · 호버 시 시세 TOP 3 표시",
                11.5f, TextAlignmentOptions.Center, ColCream, _font, FontStyles.Bold);
            controlsHint.textWrappingMode = TextWrappingModes.NoWrap;
            controlsHint.overflowMode = TextOverflowModes.Ellipsis;
            Stretch(controlsHint.rectTransform);

            // 우측 깔끔한 세로 딥틸 화차 콘솔 (608, 54, 336, 536)
            var consoleRt = AddRoundedCard(root, "WagonConsole", 608f, 54f, 336f, 536f, ColDeepTeal, ColBrass, 2.5f);

            var cKicker = AddLabel(consoleRt, "Kicker", "적재율 · 유물 증폭", 11f, TextAlignmentOptions.Left, Hex("#AAC6BB"), _font, FontStyles.Bold);
            SetTopLeft(cKicker.rectTransform, 16f, 12f, 160f, 16f);
            var cPctMult = AddLabel(consoleRt, "PctMult", "0% · ×1.0", 25f, TextAlignmentOptions.Left, ColBrassBright, _font, FontStyles.Bold);
            SetTopLeft(cPctMult.rectTransform, 16f, 29f, 180f, 38f);

            var cYieldLbl = AddLabel(consoleRt, "YieldLbl", "이번 이동 정산", 11f, TextAlignmentOptions.Right, Hex("#CBD9CF"), _font, FontStyles.Bold);
            SetTopLeft(cYieldLbl.rectTransform, 198f, 12f, 122f, 16f);
            var cYieldVal = AddLabel(consoleRt, "YieldVal", "+0$", 22f, TextAlignmentOptions.Right, ColEmeraldBright, _font, FontStyles.Bold);
            SetTopLeft(cYieldVal.rectTransform, 198f, 30f, 122f, 34f);

            var gaugeTrack = AddRoundedCard(consoleRt, "FillGaugeTrack", 16f, 76f, 304f, 18f, Hex("#162E2E"), ColBrass, 1.5f);
            var gaugeFill = NewRect("Fill", gaugeTrack);
            gaugeFill.anchorMin = Vector2.zero;
            gaugeFill.anchorMax = new Vector2(0.5f, 1f);
            gaugeFill.offsetMin = Vector2.zero;
            gaugeFill.offsetMax = Vector2.zero;
            var gaugeFillImg = gaugeFill.gameObject.AddComponent<Image>();
            gaugeFillImg.sprite = s_sprites.GaugeFill ? s_sprites.GaugeFill : s_sprites.RoundRectSm9;
            gaugeFillImg.type = gaugeFillImg.sprite ? Image.Type.Sliced : Image.Type.Simple;
            gaugeFillImg.color = ColBrassBright;
            gaugeFillImg.raycastTarget = false;
            AddRect(gaugeTrack, "Tick50", 152f, 0f, 2f, 18f, ColCream);
            AddRect(gaugeTrack, "Tick75", 228f, 0f, 2f, 18f, ColCream);

            var t50 = AddLabel(consoleRt, "Lbl50", "50% ×1.25", 10.5f, TextAlignmentOptions.Center, Hex("#FFF0B8"), _font, FontStyles.Bold);
            SetTopLeft(t50.rectTransform, 108f, 96f, 80f, 20f);
            var t75 = AddLabel(consoleRt, "Lbl75", "75% ×1.5", 10.5f, TextAlignmentOptions.Center, Hex("#FFF0B8"), _font, FontStyles.Bold);
            SetTopLeft(t75.rectTransform, 190f, 96f, 68f, 20f);
            var t100 = AddLabel(consoleRt, "Lbl100", "100% ×2", 10.5f, TextAlignmentOptions.Right, ColEmeraldBright, _font, FontStyles.Bold);
            SetTopLeft(t100.rectTransform, 260f, 96f, 60f, 20f);

            var chipVal = CreateConsoleChip(consoleRt, "ChipVal", 16f, 124f, 147f, 60f, "현재 화물 가치", "0$", _font);
            var chipFree = CreateConsoleChip(consoleRt, "ChipFree", 173f, 124f, 147f, 60f, "빈 칸 수", "0칸", _font);
            var chipOcc = CreateConsoleChip(consoleRt, "ChipOcc", 16f, 192f, 147f, 60f, "적재 칸수", "0 / 0", _font);
            var chipCount = CreateConsoleChip(consoleRt, "ChipCount", 173f, 192f, 147f, 60f, "보유 화물", "0묶음", _font);

            var relicBox = AddRoundedCard(consoleRt, "RelicBox", 16f, 264f, 304f, 152f, new Color(0.06f, 0.14f, 0.14f, 0.85f), Hex("#5B8D87"), 1.5f);
            var relicTitle = AddLabel(relicBox, "RelicTitle", "화차 유물 효과", 14.5f, TextAlignmentOptions.Left, ColBrassBright, _font, FontStyles.Bold);
            SetTopLeft(relicTitle.rectTransform, 12f, 9f, 280f, 24f);
            var relicDesc = AddLabel(relicBox, "RelicDesc", "50%/75%/100% 적재 구간마다 정산 배율 증폭.", 12f, TextAlignmentOptions.TopLeft, Hex("#F2F7F4"), _font, FontStyles.Normal);
            relicDesc.textWrappingMode = TextWrappingModes.Normal;
            SetTopLeft(relicDesc.rectTransform, 12f, 36f, 280f, 108f);

            var previewBox = AddRoundedCard(consoleRt, "PreviewBanner", 16f, 428f, 304f, 92f, Hex("#FAF0D2"), ColBrass, 2f);
            var previewTxt = AddLabel(previewBox, "PreviewText", "화물을 호버하거나 드래그하면 적재율과 배율 변화가 실시간 표시됩니다.", 12f, TextAlignmentOptions.MidlineLeft, ColInkWarm, _font, FontStyles.Bold);
            previewTxt.richText = true;
            previewTxt.textWrappingMode = TextWrappingModes.Normal;
            SetTopLeft(previewTxt.rectTransform, 12f, 8f, 280f, 76f);

            // 하단 노선도(M) + 다음 역으로 출발 CTA (608, 600, 336, 52)
            var mapCtaCard = AddRoundedCard(root, "ConsoleMapBtn", 608f, 600f, 134f, 52f, ColParchment, ColWoodDark, 2.5f);
            var mapCtaBtn = mapCtaCard.gameObject.AddComponent<Button>();
            mapCtaBtn.targetGraphic = mapCtaCard.GetComponent<Image>();
            var mapCtaLbl = AddLabel(mapCtaCard, "Label", "노선도 (M)", 14f, TextAlignmentOptions.Center, ColInkWarm, _font, FontStyles.Bold);
            Stretch(mapCtaLbl.rectTransform);

            var depCtaCard = AddRoundedCard(root, "ConsoleDepartBtn", 750f, 600f, 194f, 52f, ColTealHeader, ColBrassBright, 2.5f);
            var depCtaBtn = depCtaCard.gameObject.AddComponent<Button>();
            depCtaBtn.targetGraphic = depCtaCard.GetComponent<Image>();
            var depCtaLbl = AddLabel(depCtaCard, "Label", "다음 역으로 출발 >", 15f, TextAlignmentOptions.Center, ColCream, _font, FontStyles.Bold);
            Stretch(depCtaLbl.rectTransform);

            var consoleView = consoleRt.gameObject.AddComponent<WagonConsolePanelView>();
            var cSo = new SerializedObject(consoleView);
            cSo.FindProperty("loadPercentMultText").objectReferenceValue = cPctMult;
            cSo.FindProperty("turnYieldText").objectReferenceValue = cYieldVal;
            cSo.FindProperty("loadGaugeFill").objectReferenceValue = gaugeFill;
            cSo.FindProperty("loadGaugeFillImage").objectReferenceValue = gaugeFillImg;
            cSo.FindProperty("cargoValueChipText").objectReferenceValue = chipVal;
            cSo.FindProperty("freeCellsChipText").objectReferenceValue = chipFree;
            cSo.FindProperty("occupiedChipText").objectReferenceValue = chipOcc;
            cSo.FindProperty("cargoCountChipText").objectReferenceValue = chipCount;
            cSo.FindProperty("relicTitleText").objectReferenceValue = relicTitle;
            cSo.FindProperty("relicDescText").objectReferenceValue = relicDesc;
            cSo.FindProperty("previewBannerText").objectReferenceValue = previewTxt;
            cSo.FindProperty("openMapButton").objectReferenceValue = mapCtaBtn;
            cSo.FindProperty("departButton").objectReferenceValue = depCtaBtn;
            cSo.ApplyModifiedPropertiesWithoutUndo();

            var twView = rootGo.AddComponent<TrainWindowView>();
            var twSo = new SerializedObject(twView);
            twSo.FindProperty("floatingWindow").objectReferenceValue = floatingWin;
            twSo.FindProperty("titleText").objectReferenceValue = titleText;
            twSo.FindProperty("controlsHintText").objectReferenceValue = controlsHint;
            twSo.FindProperty("inventoryView").objectReferenceValue = invView;
            twSo.FindProperty("wagonConsole").objectReferenceValue = consoleView;
            twSo.FindProperty("dualWagonButton").objectReferenceValue = dualBtn;
            twSo.FindProperty("fitTagsHeaderText").objectReferenceValue = fitTagsHeader;
            twSo.ApplyModifiedPropertiesWithoutUndo();

            var fwSo = new SerializedObject(floatingWin);
            fwSo.FindProperty("defaultPosition").vector2Value = new Vector2(948f, 118f);
            fwSo.FindProperty("defaultSize").vector2Value = new Vector2(958f, 668f);
            fwSo.FindProperty("lockedToDefaultRect").boolValue = true;
            fwSo.ApplyModifiedPropertiesWithoutUndo();

            var saved = PrefabUtility.SaveAsPrefabAsset(rootGo, TRAIN_WINDOW_PREFAB);
            _log.AppendLine($"TrainWindow (우중단 화차 인벤토리 + 세로 딥틸 콘솔 958×668) → {TRAIN_WINDOW_PREFAB}");
            return saved;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rootGo);
            PrefabUtility.UnloadPrefabContents(layoutRoot);
        }
    }

    static TextMeshProUGUI CreateConsoleChip(RectTransform _parent, string _name, float _x, float _y, float _w, float _h,
        string _title, string _value, TMP_FontAsset _font)
    {
        var card = AddRoundedCard(_parent, _name, _x, _y, _w, _h, new Color(0.11f, 0.22f, 0.22f, 0.92f), Hex("#477270"), 1.5f);
        var t = AddLabel(card, "Title", _title, 11f, TextAlignmentOptions.Left, Hex("#B4CEC5"), _font, FontStyles.Bold);
        SetTopLeft(t.rectTransform, 10f, 6f, _w - 20f, 16f);
        var v = AddLabel(card, "Value", _value, 17f, TextAlignmentOptions.Left, ColCream, _font, FontStyles.Bold);
        SetTopLeft(v.rectTransform, 10f, 24f, _w - 20f, 30f);
        return v;
    }

    // -----------------------------------------------------------------------
    // [3] Left Station Booth Facility Full Belle Époque Restyle (148, 118, 786 × 668)
    // -----------------------------------------------------------------------
    static void StyleFacilityBooth(StringBuilder _log, string _prefabPath, string _windowId,
        Color _boothBg, Color _borderTint, TMP_FontAsset _font)
    {
        if (!File.Exists(_prefabPath)) return;
        const float boothW = 786f;
        const float boothH = 668f;
        var root = PrefabUtility.LoadPrefabContents(_prefabPath);
        try
        {
            var rt = (RectTransform)root.transform;
            SetTopLeft(rt, 148f, 118f, boothW, boothH);

            var fw = root.GetComponent<FloatingWindow>();
            if (fw)
            {
                var so = new SerializedObject(fw);
                if (!string.IsNullOrEmpty(_windowId)) so.FindProperty("windowId").stringValue = _windowId;
                so.FindProperty("defaultPosition").vector2Value = new Vector2(148f, 118f);
                so.FindProperty("defaultSize").vector2Value = new Vector2(boothW, boothH);
                so.FindProperty("lockedToDefaultRect").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // 외곽을 벨 에포크 따뜻한 목재/벽돌 부스 프레임으로 전환
            RemovePaletteBinder(root);
            var rootBg = root.GetComponent<Image>();
            if (rootBg)
            {
                rootBg.sprite = s_sprites.RoundRect9;
                rootBg.type = s_sprites.RoundRect9 ? Image.Type.Sliced : Image.Type.Simple;
                rootBg.color = _boothBg;
            }
            var outline = root.GetComponent<Outline>();
            if (outline)
            {
                outline.effectColor = _borderTint;
                outline.effectDistance = new Vector2(3f, -3f);
            }

            // 부스 상단 어닝 (24px, 타일링) + 바로 아래 딥틸 제목줄 (34px)
            RemoveChildrenNamed(rt, "BelleAwning");
            var awningRt = NewRect("BelleAwning", rt);
            awningRt.anchorMin = new Vector2(0f, 1f);
            awningRt.anchorMax = new Vector2(1f, 1f);
            awningRt.pivot = new Vector2(0.5f, 1f);
            awningRt.anchoredPosition = Vector2.zero;
            awningRt.sizeDelta = new Vector2(0f, 24f);
            var awningImg = awningRt.gameObject.AddComponent<Image>();
            awningImg.sprite = s_sprites.AwningStripe;
            awningImg.type = s_sprites.AwningStripe ? Image.Type.Tiled : Image.Type.Simple;
            awningImg.color = Color.white;
            awningImg.raycastTarget = false;
            awningRt.SetAsFirstSibling();

            var titleBar = rt.Find("TitleBar") as RectTransform;
            if (titleBar)
            {
                titleBar.anchoredPosition = new Vector2(0f, -24f);
                titleBar.sizeDelta = new Vector2(0f, 34f);
                RemovePaletteBinder(titleBar.gameObject);
                if (titleBar.TryGetComponent<Image>(out var tbImg)) tbImg.color = ColDeepTeal;
                var closeBtn = titleBar.Find("CloseButton");
                if (closeBtn) closeBtn.gameObject.SetActive(false);
                var titleTmp = titleBar.GetComponentInChildren<TextMeshProUGUI>(true);
                if (titleTmp)
                {
                    RemovePaletteBinder(titleTmp.gameObject);
                    titleTmp.color = Hex("#FFE7A6");
                    titleTmp.fontSize = 16.5f;
                    titleTmp.fontStyle = FontStyles.Bold;
                }
            }

            // 시설별 내부 벨 에포크 스타일·폭 보정 (TitleBar 끝 y = -58px)
            if (_windowId == "market")
            {
                StyleMarketInterior(rt);
            }
            else if (_windowId == "tavern")
            {
                StyleTavernInterior(rt);
            }
            else if (_windowId == "station_hall")
            {
                StyleStationHallInterior(rt, boothW);
            }
            else if (_windowId == "workshop")
            {
                StyleWorkshopInterior(rt);
            }

            PrefabUtility.SaveAsPrefabAsset(root, _prefabPath);
            _log.AppendLine($"좌측 역 부스 전면 리스타일 ({_windowId} 786×668 + 어닝) → {_prefabPath}");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void StyleMarketInterior(RectTransform _root)
    {
        var body = _root.Find("MarketInventoryBody") as RectTransform;
        if (body)
        {
            if (body.TryGetComponent<Image>(out var bodyImg)) bodyImg.enabled = false;
            body.offsetMin = new Vector2(10f, 44f);
            body.offsetMax = new Vector2(-10f, -62f);

            // 시세 띠 배경: 밝은 파스텔 등급 색(물가/풍부/선호/희귀)이 또렷하게 읽히도록 딥틸 황동 배너로 구성
            var infoPanel = FindDeep(body, "MarketInfoPanel") as RectTransform;
            if (infoPanel)
            {
                RemovePaletteBinder(infoPanel.gameObject);
                if (!infoPanel.TryGetComponent<Image>(out var ipImg)) ipImg = infoPanel.gameObject.AddComponent<Image>();
                ipImg.sprite = s_sprites.RoundRectSm9;
                ipImg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                ipImg.color = ColDeepTeal;
                ipImg.raycastTarget = false;
            }
            var tradePrefs = body.GetComponentInChildren<CityTradePreferencesView>(true);
            if (tradePrefs)
            {
                foreach (var tmp in tradePrefs.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    RemovePaletteBinder(tmp.gameObject);
                    tmp.color = ColCream;
                }
            }

            // 보드 뷰포트 뒤 따뜻한 양피지 보드 웰
            var vp = FindDeep(body, "BoardViewport") as RectTransform;
            if (vp)
            {
                vp.offsetMin = new Vector2(4f, 4f);
                vp.offsetMax = new Vector2(-4f, -72f);
                if (!vp.TryGetComponent<Image>(out var vpBg)) vpBg = vp.gameObject.AddComponent<Image>();
                vpBg.sprite = s_sprites.RoundRectSm9;
                vpBg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                vpBg.color = Hex("#D8BE8B");
                vpBg.raycastTarget = false;
            }

            var invView = body.GetComponent<PuzzleInventoryView>();
            if (invView)
            {
                var ivSo = new SerializedObject(invView);
                ivSo.FindProperty("maxDynamicCellSize").floatValue = 52f;
                ivSo.ApplyModifiedPropertiesWithoutUndo();
            }
            ApplyPixelSlotCells(body);
            StyleMarketPriceChips(body);
        }

        // 하단 안내 바 -> 따뜻한 양피지 바 (.mkt-tip-line)
        var bottomBar = _root.Find("BottomBar") as RectTransform;
        if (bottomBar)
        {
            bottomBar.anchoredPosition = new Vector2(0f, 10f);
            bottomBar.sizeDelta = new Vector2(-20f, 28f);
            RemovePaletteBinder(bottomBar.gameObject);
            if (bottomBar.TryGetComponent<Image>(out var bbImg))
            {
                bbImg.sprite = s_sprites.RoundRectSm9;
                bbImg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                bbImg.color = Hex("#F3E1B7");
            }
            foreach (var txt in bottomBar.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                RemovePaletteBinder(txt.gameObject);
                txt.color = txt.name == "RestockText" ? Hex("#8C3626") : ColInkWarm;
                txt.fontStyle = FontStyles.Bold;
            }
        }
    }

    static void StyleTavernInterior(RectTransform _root)
    {
        var rumorBar = _root.Find("RumorBar") as RectTransform;
        if (rumorBar)
        {
            rumorBar.anchoredPosition = new Vector2(0f, -64f);
            rumorBar.sizeDelta = new Vector2(-20f, 54f);
            RemovePaletteBinder(rumorBar.gameObject);
            if (rumorBar.TryGetComponent<Image>(out var rbImg))
            {
                rbImg.sprite = s_sprites.RoundRectSm9;
                rbImg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                rbImg.color = Hex("#F3E1B7");
            }
            var rumorTxt = rumorBar.Find("RumorText")?.GetComponent<TextMeshProUGUI>();
            if (rumorTxt)
            {
                RemovePaletteBinder(rumorTxt.gameObject);
                rumorTxt.color = ColInkWarm;
            }
            var rumorBtn = rumorBar.Find("RumorButton") as RectTransform;
            if (rumorBtn)
            {
                if (rumorBtn.sizeDelta.x < 138f) rumorBtn.sizeDelta = new Vector2(138f, rumorBtn.sizeDelta.y);
                if (rumorBtn.TryGetComponent<Image>(out var btnImg))
                {
                    btnImg.sprite = s_sprites.RoundRectSm9;
                    btnImg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                    btnImg.color = ColDeepTeal;
                }
                var btnLbl = rumorBtn.GetComponentInChildren<TextMeshProUGUI>(true);
                if (btnLbl)
                {
                    RemovePaletteBinder(btnLbl.gameObject);
                    btnLbl.fontSize = 11f;
                    btnLbl.color = ColCream;
                }
                if (rumorTxt && rumorTxt.rectTransform.offsetMin.x < 152f)
                {
                    rumorTxt.rectTransform.offsetMin = new Vector2(152f, rumorTxt.rectTransform.offsetMin.y);
                }
            }
        }

        var questBody = _root.Find("QuestBoardBody") as RectTransform;
        if (questBody)
        {
            if (questBody.TryGetComponent<Image>(out var qbImg)) qbImg.enabled = false;
            questBody.offsetMin = new Vector2(12f, 142f);
            questBody.offsetMax = new Vector2(-12f, -124f);
            var vp = FindDeep(questBody, "BoardViewport") as RectTransform;
            if (vp)
            {
                if (!vp.TryGetComponent<Image>(out var vpBg)) vpBg = vp.gameObject.AddComponent<Image>();
                vpBg.sprite = s_sprites.RoundRectSm9;
                vpBg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                vpBg.color = Hex("#D8BE8B");
                vpBg.raycastTarget = false;
            }
            ApplyPixelSlotCells(questBody);
        }

        var detailCard = _root.Find("QuestDetailCard") as RectTransform;
        if (detailCard)
        {
            detailCard.anchoredPosition = new Vector2(0f, 10f);
            detailCard.sizeDelta = new Vector2(-20f, 124f);
            RemovePaletteBinder(detailCard.gameObject);
            if (detailCard.TryGetComponent<Image>(out var cImg))
            {
                cImg.sprite = s_sprites.RoundRectSm9;
                cImg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                cImg.color = Hex("#F3E1B7");
            }
            foreach (var txt in detailCard.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (txt.transform.parent && txt.transform.parent.name.StartsWith("Stat_")) continue;
                RemovePaletteBinder(txt.gameObject);
                txt.color = txt.name == "DetailPenalty" ? ColCrimson : ColInkWarm;
            }
        }
    }

    static void StyleStationHallInterior(RectTransform _root, float _boothW)
    {
        var scroll = _root.Find("ProductListScroll") as RectTransform;
        if (scroll)
        {
            scroll.offsetMin = new Vector2(16f, 96f);
            scroll.offsetMax = new Vector2(-16f, -64f);
        }
        var sellDrop = _root.Find("SellDropZone") as RectTransform;
        if (sellDrop)
        {
            sellDrop.anchorMin = Vector2.zero;
            sellDrop.anchorMax = Vector2.zero;
            sellDrop.pivot = Vector2.zero;
            sellDrop.anchoredPosition = new Vector2(16f, 16f);
            sellDrop.sizeDelta = new Vector2(_boothW - 200f, 72f);
            RemovePaletteBinder(sellDrop.gameObject);
            if (sellDrop.TryGetComponent<Image>(out var sdImg))
            {
                sdImg.sprite = s_sprites.RoundRectSm9;
                sdImg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                sdImg.color = Hex("#F2DFB4");
            }
            foreach (var txt in sellDrop.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                RemovePaletteBinder(txt.gameObject);
                txt.color = ColInkWarm;
                txt.fontStyle = FontStyles.Bold;
            }
        }
        var depBtn = _root.Find("DepartButton") as RectTransform;
        if (depBtn)
        {
            depBtn.anchorMin = new Vector2(1f, 0f);
            depBtn.anchorMax = new Vector2(1f, 0f);
            depBtn.pivot = new Vector2(1f, 0f);
            depBtn.anchoredPosition = new Vector2(-16f, 16f);
            depBtn.sizeDelta = new Vector2(156f, 72f);
            RemovePaletteBinder(depBtn.gameObject);
            if (depBtn.TryGetComponent<Image>(out var dbImg))
            {
                dbImg.sprite = s_sprites.RoundRectSm9;
                dbImg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                dbImg.color = ColTealHeader;
            }
            foreach (var txt in depBtn.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                RemovePaletteBinder(txt.gameObject);
                txt.color = ColCream;
                txt.fontStyle = FontStyles.Bold;
            }
        }
        foreach (var row in _root.GetComponentsInChildren<PuzzleWagonProductRow>(true))
        {
            if (row.transform is RectTransform rrt)
            {
                if (rrt.parent == _root)
                {
                    rrt.anchorMin = new Vector2(0f, 1f);
                    rrt.anchorMax = new Vector2(0f, 1f);
                    rrt.pivot = new Vector2(0f, 1f);
                    rrt.anchoredPosition = new Vector2(16f, -66f);
                }
                rrt.sizeDelta = new Vector2(_boothW - 48f, 120f);
                if (rrt.TryGetComponent<Image>(out var rowImg))
                {
                    rowImg.sprite = s_sprites.RoundRectSm9;
                    rowImg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                }
            }
            foreach (var btn in row.GetComponentsInChildren<Button>(true))
            {
                if (btn.targetGraphic is Image bImg && bImg.sprite == null)
                {
                    bImg.sprite = s_sprites.RoundRectSm9;
                    bImg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                }
            }
        }
    }

    static void StyleWorkshopInterior(RectTransform _root)
    {
        // 제목줄이 -24..-58로 내려간 만큼 상단 안내/섹션 여백 정리
        foreach (Transform child in _root)
        {
            if (child.name == "BelleAwning" || child.name == "TitleBar") continue;
            if (child is RectTransform crt && crt.anchorMin.y > 0.5f && crt.anchoredPosition.y > -64f && crt.anchoredPosition.y < -20f)
            {
                crt.anchoredPosition = new Vector2(crt.anchoredPosition.x, crt.anchoredPosition.y - 24f);
            }
        }
        ApplyPixelSlotCells(_root);
        foreach (var btn in _root.GetComponentsInChildren<Button>(true))
        {
            if (btn.targetGraphic is Image bImg && bImg.sprite == null)
            {
                bImg.sprite = s_sprites.RoundRectSm9;
                bImg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
            }
        }
    }

    // -----------------------------------------------------------------------
    // [C] Stamped Parchment Debt Notice (CityHallWindow: centered 660 × 520)
    // -----------------------------------------------------------------------
    static void StyleDebtNoticeWindow(StringBuilder _log, string _prefabPath, TMP_FontAsset _font)
    {
        if (!File.Exists(_prefabPath)) return;
        var root = PrefabUtility.LoadPrefabContents(_prefabPath);
        try
        {
            var rt = (RectTransform)root.transform;
            SetTopLeft(rt, 630f, 128f, 660f, 520f);
            var fw = root.GetComponent<FloatingWindow>();
            if (fw)
            {
                var so = new SerializedObject(fw);
                so.FindProperty("defaultPosition").vector2Value = new Vector2(630f, 128f);
                so.FindProperty("defaultSize").vector2Value = new Vector2(660f, 520f);
                so.FindProperty("lockedToDefaultRect").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            var bg = root.GetComponent<Image>();
            if (bg)
            {
                RemovePaletteBinder(root);
                bg.sprite = s_sprites.RoundRect9;
                bg.type = s_sprites.RoundRect9 ? Image.Type.Sliced : Image.Type.Simple;
                bg.color = Hex("#FAF0D2");
            }
            var outline = root.GetComponent<Outline>();
            if (outline)
            {
                outline.effectColor = Hex("#7A4928");
                outline.effectDistance = new Vector2(4f, -4f);
            }

            var tb = root.transform.Find("TitleBar");
            if (tb)
            {
                RemovePaletteBinder(tb.gameObject);
                if (tb.TryGetComponent<Image>(out var tbImg)) tbImg.color = ColDeepTeal;
            }

            // 시세 정보(물가/선호/풍부/희귀)는 밝은 양피지 대신 딥틸 픽셀 배너 위에 올려 고대비 가독성 확보
            var prefsView = root.GetComponentInChildren<CityTradePreferencesView>(true);
            Transform prefsTf = prefsView ? prefsView.transform : null;
            if (prefsTf)
            {
                RemovePaletteBinder(prefsTf.gameObject);
                if (!prefsTf.TryGetComponent<Image>(out var pBg)) pBg = prefsTf.gameObject.AddComponent<Image>();
                pBg.sprite = s_sprites.RoundRectSm9;
                pBg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                pBg.color = ColDeepTeal;
                pBg.raycastTarget = false;
            }

            foreach (var txt in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (tb && txt.transform.IsChildOf(tb)) continue;
                if (prefsTf && txt.transform.IsChildOf(prefsTf))
                {
                    RemovePaletteBinder(txt.gameObject);
                    txt.color = ColCream;
                    continue;
                }
                RemovePaletteBinder(txt.gameObject);
                txt.color = ColInk;
            }
            foreach (var btn in root.GetComponentsInChildren<Button>(true))
            {
                if (tb && btn.transform.IsChildOf(tb)) continue;
                if (btn.targetGraphic is Image bImg)
                {
                    bImg.sprite = s_sprites.RoundRectSm9;
                    bImg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                }
                foreach (var bTxt in btn.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    bTxt.color = ColCream;
                }
            }

            RemoveChildrenNamed(rt, "RmcWaxSeal");
            var seal = AddSpriteRect(rt, "RmcWaxSeal", 574f, 44f, 66f, 66f, s_sprites.WaxSeal, Color.white);
            var sealLbl = AddLabel(seal, "Txt", "RMC", 16f, TextAlignmentOptions.Center, ColCream, _font, FontStyles.Bold);
            Stretch(sealLbl.rectTransform);

            PrefabUtility.SaveAsPrefabAsset(root, _prefabPath);
            _log.AppendLine($"CityHallWindow → 벨 에포크 양피지 채무 통지서(원형 RMC 인장) 스타일 적용");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // -----------------------------------------------------------------------
    // [A] Parchment World Map Host (NotebookWindow.prefab: clamped inside upper area!)
    // -----------------------------------------------------------------------
    static void StyleNotebookMapWindow(StringBuilder _log, string _prefabPath, TMP_FontAsset _font)
    {
        if (!File.Exists(_prefabPath)) return;
        var root = PrefabUtility.LoadPrefabContents(_prefabPath);
        try
        {
            var rt = (RectTransform)root.transform;
            // 하단 286px 기차 영역을 절대 침범하지 않도록 상단 작업 영역(148, 118, 786×668) 안으로 제한한다.
            SetTopLeft(rt, 148f, 118f, 786f, 668f);
            var fw = root.GetComponent<FloatingWindow>();
            if (fw)
            {
                var so = new SerializedObject(fw);
                so.FindProperty("defaultPosition").vector2Value = new Vector2(148f, 118f);
                so.FindProperty("defaultSize").vector2Value = new Vector2(786f, 668f);
                so.FindProperty("lockedToDefaultRect").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // EmbeddedMap 내부 MapPanel을 프리팹 단계에서부터 양피지·딥틸 버튼으로 리스타일
            var mapPanel = FindDeep(root.transform, "MapPanel");
            if (mapPanel)
            {
                if (mapPanel.TryGetComponent<Image>(out var mpImg))
                {
                    mpImg.color = Hex("#EEDAA9");
                }
                foreach (var child in mapPanel.GetComponentsInChildren<RectTransform>(true))
                {
                    switch (child.name)
                    {
                        case "CityInformation":
                        case "CityQuestInformation":
                        case "ZoomPercent":
                            if (child.TryGetComponent<TextMeshProUGUI>(out var tmp))
                            {
                                tmp.color = ColInkWarm;
                                tmp.fontStyle = FontStyles.Bold;
                            }
                            break;
                        case "ZoomOut":
                        case "ZoomIn":
                        case "FitMap":
                        case "LocateCurrent":
                            if (child.TryGetComponent<Image>(out var bImg))
                            {
                                bImg.sprite = s_sprites.RoundRectSm9;
                                bImg.type = s_sprites.RoundRectSm9 ? Image.Type.Sliced : Image.Type.Simple;
                                bImg.color = ColTealHeader;
                            }
                            foreach (var l in child.GetComponentsInChildren<TextMeshProUGUI>(true))
                            {
                                l.color = ColCream;
                                l.fontStyle = FontStyles.Bold;
                            }
                            break;
                    }
                }
            }

            PrefabUtility.SaveAsPrefabAsset(root, _prefabPath);
            _log.AppendLine($"NotebookWindow → 상단 영역 고정(786×668) + 양피지 노선도 스타일 적용");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // -----------------------------------------------------------------------
    // [D] Hover Cargo Tooltip (Belle Époque Deep-Teal + Brass)
    // -----------------------------------------------------------------------
    static void StyleTooltipPrefab(StringBuilder _log)
    {
        if (!File.Exists(TOOLTIP_PREFAB)) return;
        var root = PrefabUtility.LoadPrefabContents(TOOLTIP_PREFAB);
        try
        {
            var bg = root.GetComponent<Image>();
            if (bg)
            {
                RemovePaletteBinder(root);
                bg.sprite = s_sprites.RoundRect9;
                bg.type = s_sprites.RoundRect9 ? Image.Type.Sliced : Image.Type.Simple;
                bg.color = new Color(ColDeepTeal.r, ColDeepTeal.g, ColDeepTeal.b, 0.97f);
            }
            var ol = root.GetComponent<Outline>() ?? root.AddComponent<Outline>();
            ol.effectColor = ColBrassBright;
            ol.effectDistance = new Vector2(2.5f, -2.5f);

            PrefabUtility.SaveAsPrefabAsset(root, TOOLTIP_PREFAB);
            _log.AppendLine($"PuzzleItemTooltip → 벨 에포크 딥틸·황동 픽셀아트 스타일 적용");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // 나머지 공용 UI 프리팹(배너·일시정지·목표안내·타이틀·결과모달)도 2D 픽셀 9-슬라이스 프레임으로 통일한다.
    static void StyleGlobalPixelPrefabs(StringBuilder _log)
    {
        string[] paths =
        {
            RELAYOUT_DIR + "/StatusBanner.prefab",
            RELAYOUT_DIR + "/TravelBanner.prefab",
            RELAYOUT_DIR + "/RunEndModal.prefab",
            "Assets/Art/UI/Pause Menu Overlay.prefab",
            "Assets/Art/UI/RepaymentObjective.prefab",
            "Assets/Art/UI/Title/TitleScreen.prefab"
        };
        int styledCount = 0;
        foreach (string path in paths)
        {
            if (!File.Exists(path)) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                foreach (var btn in root.GetComponentsInChildren<Button>(true))
                {
                    if (btn.targetGraphic is Image bImg && bImg.sprite == null && bImg.color.a > 0.2f)
                    {
                        bImg.sprite = s_sprites.RoundRectSm9;
                        bImg.type = Image.Type.Sliced;
                        changed = true;
                    }
                }
                foreach (var img in root.GetComponentsInChildren<Image>(true))
                {
                    if (img.sprite != null || img.color.a < 0.5f) continue;
                    var r = img.rectTransform.rect;
                    // 전체 화면 딤 배경(>=1600px)이나 얇은 구분선(<=6px)은 제외하고 카드·모달 패널에만 픽셀 테두리 적용
                    if (r.width >= 1600f || r.height >= 900f || r.width <= 8f || r.height <= 8f) continue;
                    img.sprite = (r.width >= 260f && r.height >= 120f) ? s_sprites.RoundRect9 : s_sprites.RoundRectSm9;
                    img.type = Image.Type.Sliced;
                    changed = true;
                }
                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    styledCount++;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
        _log.AppendLine($"전역 공용 UI 프리팹 2D 픽셀 9-슬라이스 통일 완료: {styledCount}종");
    }

    static void ApplyPixelSlotCells(Transform _root)
    {
        if (!_root || !s_sprites.SlotCell) return;
        foreach (var inv in _root.GetComponentsInChildren<PuzzleInventoryView>(true))
        {
            var so = new SerializedObject(inv);
            var cellsProp = so.FindProperty("boardCells");
            if (cellsProp == null) continue;
            for (int i = 0; i < cellsProp.arraySize; i++)
            {
                var cellImg = cellsProp.GetArrayElementAtIndex(i).objectReferenceValue as Image;
                if (!cellImg) continue;
                cellImg.sprite = s_sprites.SlotCell;
                cellImg.type = Image.Type.Sliced;
                // 프리팹 단계에서는 런타임 SetBoardSize 전까지 비표시(alpha 0) 상태를 유지해 동적 리사이즈 전 셀이 레이아웃 감사에 걸리지 않게 한다.
                cellImg.color = new Color(0.36f, 0.30f, 0.25f, 0f);
            }
        }
    }

    static void StyleMarketPriceChips(Transform _root)
    {
        if (!_root || !s_sprites.RoundRectSm9) return;
        foreach (var slot in _root.GetComponentsInChildren<PuzzleSlotVisual>(true))
        {
            var so = new SerializedObject(slot);
            var chipGo = so.FindProperty("deltaChip")?.objectReferenceValue as GameObject;
            if (chipGo && chipGo.TryGetComponent<Image>(out var chipImg))
            {
                chipImg.sprite = s_sprites.RoundRectSm9;
                chipImg.type = Image.Type.Sliced;
                chipImg.color = new Color(0.09f, 0.20f, 0.20f, 0.96f);
            }
            var chipLbl = so.FindProperty("deltaLabel")?.objectReferenceValue as TextMeshProUGUI;
            if (chipLbl)
            {
                chipLbl.fontStyle = FontStyles.Bold;
            }
        }
    }

    // -----------------------------------------------------------------------
    // Wire Everything cleanly into GameCanvas.prefab
    // -----------------------------------------------------------------------
    static void WireGameCanvas(
        StringBuilder _log,
        GameObject _backdropPrefab,
        GameObject _topHudPrefab,
        GameObject _signpostPrefab,
        GameObject _notebookPrefab,
        GameObject _railPrefab,
        GameObject _trainWindowPrefab)
    {
        var root = PrefabUtility.LoadPrefabContents(GAME_CANVAS_PREFAB);
        try
        {
            var worldCanvas = root.transform.Find("WorldSceneCanvas");
            var fixedCanvas = root.transform.Find("FixedFrameCanvas");
            var floatCanvas = root.transform.Find("FloatingWindowCanvas");
            var overlayCanvas = root.transform.Find("OverlayCanvas");

            if (worldCanvas)
            {
                DeactivateChild(worldCanvas, "PlatformScene");
                DeactivateChild(worldCanvas, "TownScene");
                RemoveChildrenNamed(worldCanvas, "BelleBackdrop");
                var bd = (GameObject)PrefabUtility.InstantiatePrefab(_backdropPrefab, worldCanvas);
                bd.name = "BelleBackdrop";
                bd.transform.SetAsFirstSibling();
            }

            TopHudView topHudView = null;
            RailStripView railStripView = null;
            BelleWorkspaceController workspaceCtrl = null;
            if (fixedCanvas)
            {
                DeactivateChild(fixedCanvas, "QuickToolbar");
                RemoveChildrenNamed(fixedCanvas, "TopHUD");
                var hudGo = (GameObject)PrefabUtility.InstantiatePrefab(_topHudPrefab, fixedCanvas);
                hudGo.name = "TopHUD";
                topHudView = hudGo.GetComponent<TopHudView>();

                RemoveChildrenNamed(fixedCanvas, "RailStrip");
                var railGo = (GameObject)PrefabUtility.InstantiatePrefab(_railPrefab, fixedCanvas);
                railGo.name = "RailStrip";
                railStripView = railGo.GetComponent<RailStripView>();

                RemoveChildrenNamed(fixedCanvas, "BelleSignpost");
                var signGo = (GameObject)PrefabUtility.InstantiatePrefab(_signpostPrefab, fixedCanvas);
                signGo.name = "BelleSignpost";
                workspaceCtrl = signGo.GetComponent<BelleWorkspaceController>();

                var banner = fixedCanvas.Find("StatusBanner") as RectTransform;
                if (banner) SetTopLeft(banner, 690f, 114f, 540f, 34f);
            }

            TrainWindowView firstTrainWin = null;
            TrainWindowManager twMgr = floatCanvas ? floatCanvas.GetComponent<TrainWindowManager>() : null;
            if (floatCanvas)
            {
                DeactivateChild(floatCanvas, "LensWindow");
                var oldTrainWins = floatCanvas.GetComponentsInChildren<TrainWindowView>(true);
                int count = Mathf.Max(2, oldTrainWins.Length);
                for (int i = 0; i < oldTrainWins.Length; i++)
                {
                    if (oldTrainWins[i]) UnityEngine.Object.DestroyImmediate(oldTrainWins[i].gameObject);
                }

                var newWins = new TrainWindowView[count];
                for (int i = 0; i < count; i++)
                {
                    var twGo = (GameObject)PrefabUtility.InstantiatePrefab(_trainWindowPrefab, floatCanvas);
                    twGo.name = i == 0 ? "TrainWindow" : $"TrainWindow_{i}";
                    if (i == 0)
                    {
                        var twClose = twGo.transform.Find("TitleBar/CloseButton");
                        if (twClose) twClose.gameObject.SetActive(false);
                    }
                    var tw = twGo.GetComponent<TrainWindowView>();
                    var fw = tw.FloatingWindow;
                    if (fw)
                    {
                        var fwSo = new SerializedObject(fw);
                        fwSo.FindProperty("windowId").stringValue = i == 0 ? "train_0" : $"train_{i}";
                        var slotPos = TrainWindowManager.GetDefaultSlotPosition(i);
                        fwSo.FindProperty("defaultPosition").vector2Value = slotPos;
                        fwSo.FindProperty("defaultSize").vector2Value = new Vector2(958f, 668f);
                        fwSo.FindProperty("lockedToDefaultRect").boolValue = i == 0;
                        fwSo.ApplyModifiedPropertiesWithoutUndo();
                    }
                    newWins[i] = tw;
                }
                firstTrainWin = newWins[0];

                if (twMgr)
                {
                    var mgrSo = new SerializedObject(twMgr);
                    var arr = mgrSo.FindProperty("windows");
                    arr.arraySize = newWins.Length;
                    for (int i = 0; i < newWins.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = newWins[i];
                    mgrSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            BelleNotebookOverlayView notebookOverlay = null;
            if (overlayCanvas)
            {
                RemoveChildrenNamed(overlayCanvas, "BelleNotebookOverlay");
                var nbGo = (GameObject)PrefabUtility.InstantiatePrefab(_notebookPrefab, overlayCanvas);
                nbGo.name = "BelleNotebookOverlay";
                notebookOverlay = nbGo.GetComponent<BelleNotebookOverlayView>();
            }

            var cityView = root.GetComponentInChildren<PuzzleCityView>(true);
            if (cityView && topHudView)
            {
                var cvSo = new SerializedObject(cityView);
                cvSo.FindProperty("topHudView").objectReferenceValue = topHudView;
                cvSo.ApplyModifiedPropertiesWithoutUndo();
            }

            var invPresenter = root.GetComponentInChildren<PuzzleInventoryPresenter>(true);
            if (invPresenter)
            {
                var ipSo = new SerializedObject(invPresenter);
                ipSo.FindProperty("railStripView").objectReferenceValue = railStripView;
                if (firstTrainWin)
                {
                    ipSo.FindProperty("trainWindowView").objectReferenceValue = firstTrainWin;
                    ipSo.FindProperty("relayoutTrainView").objectReferenceValue = firstTrainWin.InventoryView;
                }
                ipSo.ApplyModifiedPropertiesWithoutUndo();
            }

            if (topHudView && invPresenter)
            {
                var hudSo = new SerializedObject(topHudView);
                hudSo.FindProperty("inventoryPresenter").objectReferenceValue = invPresenter;
                hudSo.ApplyModifiedPropertiesWithoutUndo();
            }

            if (workspaceCtrl)
            {
                var wSo = new SerializedObject(workspaceCtrl);
                wSo.FindProperty("marketWindow").objectReferenceValue = root.GetComponentInChildren<MarketWindowView>(true);
                wSo.FindProperty("tavernWindow").objectReferenceValue = root.GetComponentInChildren<TavernWindowView>(true);
                wSo.FindProperty("stationHallWindow").objectReferenceValue = root.GetComponentInChildren<StationHallWindowView>(true);
                wSo.FindProperty("workshopWindow").objectReferenceValue = root.GetComponentInChildren<WorkshopWindowView>(true);
                wSo.FindProperty("cityHallWindow").objectReferenceValue = root.GetComponentInChildren<CityHallWindowView>(true);
                wSo.FindProperty("mapNotebookWindow").objectReferenceValue = root.GetComponentInChildren<NotebookWindowView>(true);
                wSo.FindProperty("tradeNotebookOverlay").objectReferenceValue = notebookOverlay;
                wSo.FindProperty("trainWindowManager").objectReferenceValue = twMgr;
                wSo.FindProperty("railStripView").objectReferenceValue = railStripView;
                wSo.FindProperty("statusBannerView").objectReferenceValue = root.GetComponentInChildren<StatusBannerView>(true);
                wSo.FindProperty("inventoryPresenter").objectReferenceValue = invPresenter;
                wSo.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(root, GAME_CANVAS_PREFAB);
            _log.AppendLine($"GameCanvas.prefab 배선 완료 → {GAME_CANVAS_PREFAB}");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------
    static Color Hex(string _hex)
    {
        return ColorUtility.TryParseHtmlString(_hex, out var c) ? c : Color.magenta;
    }

    static RectTransform NewRect(string _name, Transform _parent)
    {
        var go = new GameObject(_name, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(_parent, false);
        return (RectTransform)go.transform;
    }

    static void Stretch(RectTransform _rt)
    {
        _rt.anchorMin = Vector2.zero;
        _rt.anchorMax = Vector2.one;
        _rt.pivot = new Vector2(0.5f, 0.5f);
        _rt.offsetMin = Vector2.zero;
        _rt.offsetMax = Vector2.zero;
    }

    static void SetTopLeft(RectTransform _rt, float _x, float _y, float _w, float _h)
    {
        _rt.anchorMin = new Vector2(0f, 1f);
        _rt.anchorMax = new Vector2(0f, 1f);
        _rt.pivot = new Vector2(0f, 1f);
        _rt.anchoredPosition = new Vector2(_x, -_y);
        _rt.sizeDelta = new Vector2(_w, _h);
    }

    static RectTransform AddRect(RectTransform _parent, string _name, float _x, float _y, float _w, float _h, Color _color)
    {
        var rt = NewRect(_name, _parent);
        SetTopLeft(rt, _x, _y, _w, _h);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = _color;
        img.raycastTarget = false;
        return rt;
    }

    static RectTransform AddTiledRect(RectTransform _parent, string _name, float _x, float _y, float _w, float _h, Sprite _sprite, Color _color)
    {
        var rt = NewRect(_name, _parent);
        SetTopLeft(rt, _x, _y, _w, _h);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = _sprite;
        img.type = _sprite ? Image.Type.Tiled : Image.Type.Simple;
        img.color = _color;
        img.raycastTarget = false;
        return rt;
    }

    static void AddTiledOverlay(RectTransform _parent, string _name, Sprite _sprite, Color _color, float _inset)
    {
        if (!_sprite) return;
        var rt = NewRect(_name, _parent);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(_inset, _inset);
        rt.offsetMax = new Vector2(-_inset, -_inset);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = _sprite;
        img.type = Image.Type.Tiled;
        img.color = _color;
        img.raycastTarget = false;
    }

    static RectTransform AddRoundedRect(RectTransform _parent, string _name, float _x, float _y, float _w, float _h, Color _color, Sprite _sprite)
    {
        var rt = NewRect(_name, _parent);
        SetTopLeft(rt, _x, _y, _w, _h);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = _sprite;
        img.type = _sprite ? Image.Type.Sliced : Image.Type.Simple;
        img.color = _color;
        img.raycastTarget = false;
        return rt;
    }

    static RectTransform AddSpriteRect(RectTransform _parent, string _name, float _x, float _y, float _w, float _h, Sprite _sprite, Color _color)
    {
        var rt = NewRect(_name, _parent);
        SetTopLeft(rt, _x, _y, _w, _h);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = _sprite;
        img.type = Image.Type.Simple;
        img.preserveAspect = true;
        img.color = _color;
        img.raycastTarget = false;
        return rt;
    }

    static RectTransform AddRoundedCard(RectTransform _parent, string _name, float _x, float _y, float _w, float _h,
        Color _bg, Color _border, float _borderPx)
    {
        var rt = NewRect(_name, _parent);
        SetTopLeft(rt, _x, _y, _w, _h);
        var img = rt.gameObject.AddComponent<Image>();
        Sprite sp = (_w < 160f || _h < 44f) ? s_sprites.RoundRectSm9 : s_sprites.RoundRect9;
        img.sprite = sp;
        img.type = sp ? Image.Type.Sliced : Image.Type.Simple;
        img.color = _bg;
        img.raycastTarget = true;
        var ol = rt.gameObject.AddComponent<Outline>();
        ol.effectColor = _border;
        ol.effectDistance = new Vector2(_borderPx, -_borderPx);
        return rt;
    }

    static TextMeshProUGUI AddLabel(RectTransform _parent, string _name, string _text, float _size,
        TextAlignmentOptions _align, Color _color, TMP_FontAsset _font, FontStyles _style)
    {
        var rt = NewRect(_name, _parent);
        var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (_font) tmp.font = _font;
        tmp.text = _text;
        tmp.fontSize = _size;
        tmp.fontStyle = _style;
        tmp.alignment = _align;
        tmp.color = _color;
        tmp.enableAutoSizing = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        return tmp;
    }

    static Button CreateMiniButton(RectTransform _parent, string _name, float _x, float _y, float _w, float _h, string _text, TMP_FontAsset _font)
    {
        var card = AddRoundedCard(_parent, _name, _x, _y, _w, _h, ColDeepTeal, ColBrass, 1.5f);
        var btn = card.gameObject.AddComponent<Button>();
        btn.targetGraphic = card.GetComponent<Image>();
        var lbl = AddLabel(card, "Txt", _text, 12f, TextAlignmentOptions.Center, ColBrassBright, _font, FontStyles.Bold);
        Stretch(lbl.rectTransform);
        return btn;
    }

    static Transform FindDeep(Transform _root, string _name)
    {
        if (!_root) return null;
        if (_root.name == _name) return _root;
        for (int i = 0; i < _root.childCount; i++)
        {
            var found = FindDeep(_root.GetChild(i), _name);
            if (found) return found;
        }
        return null;
    }

    static void HideChild(Transform _root, string _name)
    {
        var t = FindDeep(_root, _name);
        if (t) t.gameObject.SetActive(false);
    }

    static void DeactivateChild(Transform _root, string _name)
    {
        if (!_root) return;
        var t = _root.Find(_name);
        if (t) t.gameObject.SetActive(false);
    }

    static void RemoveChildrenNamed(Transform _parent, string _name)
    {
        if (!_parent) return;
        for (int i = _parent.childCount - 1; i >= 0; i--)
        {
            var c = _parent.GetChild(i);
            if (c.name == _name) UnityEngine.Object.DestroyImmediate(c.gameObject);
        }
    }

    static void RemovePaletteBinder(GameObject _go)
    {
        if (!_go) return;
        var binder = _go.GetComponent<UIPaletteBinder>();
        if (binder) UnityEngine.Object.DestroyImmediate(binder);
    }
}
