using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// v5.4 벨 에포크 100% 순수 2D 픽셀아트 UI 스프라이트 생성기 (16종, FilterMode.Point, Uncompressed).
// 모든 텍스처를 정수 픽셀 격자(16×16 ~ 48×32) 위에 도트 아트로 직접 찍어 2× 배율(PPU=50)로 또렷하게 렌더링한다.
public static class BelleEpoqueSpriteGen
{
    public const string SPRITE_DIR = "Assets/Art/UI/Relayout/Sprites";

    public struct SpriteSet
    {
        public Sprite RoundRect9;      // 24×24 9-slice 4모서리 리벳 픽셀 패널
        public Sprite RoundRectSm9;    // 16×16 9-slice 픽셀 버튼/칩/알약
        public Sprite Circle;          // 24×24 픽셀 원형 메달
        public Sprite SpokedWheel;     // 24×24 16비트 8살 황동 기차 바퀴
        public Sprite PocketWatch;     // 32×32 16비트 용두·고리 포함 회중시계
        public Sprite AwningStripe;    // 32×12 타일링 스캘럽 어닝
        public Sprite SignBoard;       // 40×20 9-slice 목재 화살표 이정표
        public Sprite CoinBadge;       // 24×24 16비트 금화
        public Sprite WaxSeal;         // 24×24 16비트 붉은 밀랍 인장
        public Sprite BrickWall;       // 32×16 타일링 역사 테라코타 벽돌
        public Sprite WoodPlank;       // 32×16 타일링 목재 판자
        public Sprite ParchmentTile;   // 32×32 타일링 양피지 도트 질감
        public Sprite RailTrack;       // 24×16 타일링 선로 침목·강철 레일
        public Sprite SkylightTile;    // 32×24 타일링 유리 스카이라이트
        public Sprite SlotCell;        // 16×16 9-slice 인벤토리 오목 픽셀 슬롯
        public Sprite GaugeFill;       // 16×8  9-slice 광택 픽셀 게이지 바
    }

    static readonly Color PxInk = Hex("#1A120D");
    static readonly Color PxDarkWood = Hex("#3A2318");
    static readonly Color PxBrass = Hex("#C9963F");
    static readonly Color PxBrassHi = Hex("#F5D77A");
    static readonly Color PxBrassLo = Hex("#8A5F24");

    public static SpriteSet EnsureAllSprites()
    {
        if (!Directory.Exists(SPRITE_DIR))
        {
            Directory.CreateDirectory(SPRITE_DIR);
        }

        string pRound = SPRITE_DIR + "/BelleRoundRect9.png";
        string pRoundSm = SPRITE_DIR + "/BelleRoundRectSm9.png";
        string pCircle = SPRITE_DIR + "/BelleCircle.png";
        string pWheel = SPRITE_DIR + "/BelleSpokedWheel.png";
        string pWatch = SPRITE_DIR + "/BellePocketWatch.png";
        string pAwning = SPRITE_DIR + "/BelleAwningStripe.png";
        string pSign = SPRITE_DIR + "/BelleSignBoard.png";
        string pCoin = SPRITE_DIR + "/BelleCoinBadge.png";
        string pWax = SPRITE_DIR + "/BelleWaxSeal.png";
        string pBrick = SPRITE_DIR + "/BelleBrickWall.png";
        string pWood = SPRITE_DIR + "/BelleWoodPlank.png";
        string pParch = SPRITE_DIR + "/BelleParchmentTile.png";
        string pRail = SPRITE_DIR + "/BelleRailTrack.png";
        string pSky = SPRITE_DIR + "/BelleSkylightTile.png";
        string pSlot = SPRITE_DIR + "/BelleSlotCell.png";
        string pGauge = SPRITE_DIR + "/BelleGaugeFill.png";
        const string pCursor = "Assets/Art/UI/Cursors/Cursor_BrassCompass.png";

        WritePixelPanel9(pRound, 24, true);
        WritePixelPanel9(pRoundSm, 16, false);
        WritePixelCircle(pCircle, 24);
        WritePixelWheel(pWheel, 24);
        WritePixelPocketWatch(pWatch, 32);
        WritePixelAwning(pAwning, 32, 12);
        WritePixelSignBoard(pSign, 40, 20);
        WritePixelCoin(pCoin, 24);
        WritePixelWaxSeal(pWax, 24);
        WritePixelBrickWall(pBrick, 32, 16);
        WritePixelWoodPlank(pWood, 32, 16);
        WritePixelParchmentTile(pParch, 32, 32);
        WritePixelRailTrack(pRail, 24, 16);
        WritePixelSkylight(pSky, 32, 24);
        WritePixelSlotCell(pSlot, 16);
        WritePixelGaugeFill(pGauge, 16, 8);
        WritePixelBrassCursor(pCursor, 32);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        // PPU=50 → 100 PPU 기준 1920×1080 캔버스에서 1도트 = 정확히 2×2 선명한 픽셀!
        ConfigurePixelSprite(pRound, new Vector4(7f, 7f, 7f, 7f), TextureWrapMode.Clamp, 50f);
        ConfigurePixelSprite(pRoundSm, new Vector4(4f, 4f, 4f, 4f), TextureWrapMode.Clamp, 50f);
        ConfigurePixelSprite(pCircle, Vector4.zero, TextureWrapMode.Clamp, 50f);
        ConfigurePixelSprite(pWheel, Vector4.zero, TextureWrapMode.Clamp, 50f);
        ConfigurePixelSprite(pWatch, Vector4.zero, TextureWrapMode.Clamp, 50f);
        ConfigurePixelSprite(pAwning, Vector4.zero, TextureWrapMode.Repeat, 50f);
        ConfigurePixelSprite(pSign, new Vector4(8f, 5f, 12f, 5f), TextureWrapMode.Clamp, 50f);
        ConfigurePixelSprite(pCoin, Vector4.zero, TextureWrapMode.Clamp, 50f);
        ConfigurePixelSprite(pWax, Vector4.zero, TextureWrapMode.Clamp, 50f);
        ConfigurePixelSprite(pBrick, Vector4.zero, TextureWrapMode.Repeat, 50f);
        ConfigurePixelSprite(pWood, Vector4.zero, TextureWrapMode.Repeat, 50f);
        ConfigurePixelSprite(pParch, Vector4.zero, TextureWrapMode.Repeat, 50f);
        ConfigurePixelSprite(pRail, Vector4.zero, TextureWrapMode.Repeat, 50f);
        ConfigurePixelSprite(pSky, Vector4.zero, TextureWrapMode.Repeat, 50f);
        ConfigurePixelSprite(pSlot, new Vector4(3f, 3f, 3f, 3f), TextureWrapMode.Clamp, 50f);
        ConfigurePixelSprite(pGauge, new Vector4(3f, 2f, 3f, 2f), TextureWrapMode.Clamp, 50f);
        ConfigurePixelCursor(pCursor);

        return new SpriteSet
        {
            RoundRect9 = AssetDatabase.LoadAssetAtPath<Sprite>(pRound),
            RoundRectSm9 = AssetDatabase.LoadAssetAtPath<Sprite>(pRoundSm),
            Circle = AssetDatabase.LoadAssetAtPath<Sprite>(pCircle),
            SpokedWheel = AssetDatabase.LoadAssetAtPath<Sprite>(pWheel),
            PocketWatch = AssetDatabase.LoadAssetAtPath<Sprite>(pWatch),
            AwningStripe = AssetDatabase.LoadAssetAtPath<Sprite>(pAwning),
            SignBoard = AssetDatabase.LoadAssetAtPath<Sprite>(pSign),
            CoinBadge = AssetDatabase.LoadAssetAtPath<Sprite>(pCoin),
            WaxSeal = AssetDatabase.LoadAssetAtPath<Sprite>(pWax),
            BrickWall = AssetDatabase.LoadAssetAtPath<Sprite>(pBrick),
            WoodPlank = AssetDatabase.LoadAssetAtPath<Sprite>(pWood),
            ParchmentTile = AssetDatabase.LoadAssetAtPath<Sprite>(pParch),
            RailTrack = AssetDatabase.LoadAssetAtPath<Sprite>(pRail),
            SkylightTile = AssetDatabase.LoadAssetAtPath<Sprite>(pSky),
            SlotCell = AssetDatabase.LoadAssetAtPath<Sprite>(pSlot),
            GaugeFill = AssetDatabase.LoadAssetAtPath<Sprite>(pGauge),
        };
    }

    static void ConfigurePixelSprite(string _path, Vector4 _border, TextureWrapMode _wrap, float _ppu)
    {
        var importer = AssetImporter.GetAtPath(_path) as TextureImporter;
        if (!importer) return;
        bool dirty = false;
        if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; dirty = true; }
        if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; dirty = true; }
        if (importer.spriteBorder != _border) { importer.spriteBorder = _border; dirty = true; }
        if (importer.wrapMode != _wrap) { importer.wrapMode = _wrap; dirty = true; }
        if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
        if (importer.filterMode != FilterMode.Point) { importer.filterMode = FilterMode.Point; dirty = true; }
        if (!Mathf.Approximately(importer.spritePixelsPerUnit, _ppu)) { importer.spritePixelsPerUnit = _ppu; dirty = true; }
        if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
        if (dirty) importer.SaveAndReimport();
    }

    static Color Hex(string _h) => ColorUtility.TryParseHtmlString(_h, out var c) ? c : Color.magenta;

    static void SavePixels(string _path, int _w, int _h, Color[,] _grid)
    {
        var tex = new Texture2D(_w, _h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        var flat = new Color[_w * _h];
        // _grid[x, yTop] (yTop=0이 상단) → Unity y=0이 하단
        for (int y = 0; y < _h; y++)
        {
            int yTop = _h - 1 - y;
            for (int x = 0; x < _w; x++)
            {
                flat[y * _w + x] = _grid[x, yTop];
            }
        }
        tex.SetPixels(flat);
        tex.Apply();
        File.WriteAllBytes(_path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
    }

    // 1 & 2: 9-slice 픽셀 베벨 패널 (틴트 가능한 흰색 계열, 1px 어두운 외곽선 + 1px 상좌 하이라이트 + 1px 하우 음영 + 선택적 4모서리 리벳)
    static void WritePixelPanel9(string _path, int _size, bool _withRivets)
    {
        var g = new Color[_size, _size];
        int last = _size - 1;
        Color outline = new Color(0.28f, 0.24f, 0.20f, 1f);
        Color hi = new Color(1f, 1f, 1f, 1f);
        Color mid = new Color(0.93f, 0.92f, 0.90f, 1f);
        Color lo = new Color(0.76f, 0.74f, 0.71f, 1f);
        Color rivet = new Color(0.62f, 0.58f, 0.52f, 1f);
        Color rivetHi = new Color(1f, 1f, 0.96f, 1f);

        for (int y = 0; y < _size; y++)
        {
            for (int x = 0; x < _size; x++)
            {
                // 2px 픽셀 계단형 모서리 컷
                bool cornerCut = (x == 0 && y == 0) || (x == last && y == 0) || (x == 0 && y == last) || (x == last && y == last);
                if (cornerCut) { g[x, y] = Color.clear; continue; }

                bool isOuter = x == 0 || y == 0 || x == last || y == last
                    || ((x == 1 || x == last - 1) && (y == 1 || y == last - 1));
                if (isOuter) { g[x, y] = outline; continue; }

                bool isTopLeftBevel = y == 1 || x == 1;
                bool isBotRightShadow = y == last - 1 || x == last - 1;
                if (isBotRightShadow) g[x, y] = lo;
                else if (isTopLeftBevel) g[x, y] = hi;
                else g[x, y] = mid;
            }
        }

        if (_withRivets && _size >= 20)
        {
            int[] rx = { 3, _size - 5 };
            int[] ry = { 3, _size - 5 };
            foreach (int cx in rx)
            {
                foreach (int cy in ry)
                {
                    g[cx, cy] = rivetHi;
                    g[cx + 1, cy] = rivet;
                    g[cx, cy + 1] = rivet;
                    g[cx + 1, cy + 1] = outline;
                }
            }
        }
        SavePixels(_path, _size, _size, g);
    }

    // 3: 24×24 픽셀 원형 메달 (틴트 가능)
    static void WritePixelCircle(string _path, int _size)
    {
        var g = new Color[_size, _size];
        float c = (_size - 1) * 0.5f;
        float r = _size * 0.5f - 0.6f;
        for (int y = 0; y < _size; y++)
        {
            for (int x = 0; x < _size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                if (d > r) { g[x, y] = Color.clear; continue; }
                if (d > r - 1.3f) g[x, y] = new Color(0.32f, 0.28f, 0.25f, 1f);
                else if (y < c - 3 && x < c + 2 && d > r - 3.6f) g[x, y] = Color.white;
                else if (y > c + 4 && d > r - 3.6f) g[x, y] = new Color(0.76f, 0.74f, 0.72f, 1f);
                else g[x, y] = new Color(0.94f, 0.93f, 0.92f, 1f);
            }
        }
        SavePixels(_path, _size, _size, g);
    }

    // 4: 24×24 16비트 8살 황동 기차 바퀴
    static void WritePixelWheel(string _path, int _size)
    {
        var g = new Color[_size, _size];
        float c = (_size - 1) * 0.5f;
        Color tire = Hex("#262B2E");
        Color tireHi = Hex("#525B61");
        Color inside = new Color(0.10f, 0.08f, 0.07f, 0.85f);

        for (int y = 0; y < _size; y++)
        {
            for (int x = 0; x < _size; x++)
            {
                float dx = x - c, dy = y - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > 11.4f) { g[x, y] = Color.clear; continue; }
                if (d > 10.3f) { g[x, y] = PxInk; continue; }
                if (d > 8.2f) { g[x, y] = (dy < -2f && d > 9.1f) ? tireHi : tire; continue; }
                if (d > 6.8f) { g[x, y] = dy < 0f ? PxBrassHi : PxBrass; continue; }
                if (d <= 2.4f) { g[x, y] = d <= 1.1f ? PxInk : PxBrassHi; continue; }

                // 8방향 픽셀 살 (가로·세로·대각선)
                bool isAxis = Mathf.Abs(dx) <= 0.85f || Mathf.Abs(dy) <= 0.85f;
                bool isDiag = Mathf.Abs(Mathf.Abs(dx) - Mathf.Abs(dy)) <= 0.95f;
                g[x, y] = (isAxis || isDiag) ? (dy < 0f ? PxBrassHi : PxBrass) : inside;
            }
        }
        SavePixels(_path, _size, _size, g);
    }

    // 5: 32×32 16비트 용두(크라운) 포함 벨 에포크 회중시계
    static void WritePixelPocketWatch(string _path, int _size)
    {
        var g = new Color[_size, _size];
        float cx = 15.5f, cy = 17.5f;
        Color tealRim = Hex("#1D393B");
        Color dial = Hex("#FFF4D4");
        Color dialShade = Hex("#E8D39E");
        Color handDark = Hex("#1C2428");
        Color handRed = Hex("#B03028");

        // 상단 용두 + 고리 (y=0..5)
        for (int x = 13; x <= 18; x++)
        {
            g[x, 0] = PxBrassHi; g[x, 1] = PxInk;
            g[x, 4] = PxBrass; g[x, 5] = PxBrassLo;
        }
        g[12, 1] = PxBrass; g[19, 1] = PxBrass;
        g[12, 2] = PxBrass; g[19, 2] = PxBrass;
        g[13, 3] = PxBrassHi; g[14, 3] = PxBrass; g[15, 3] = PxBrassHi; g[16, 3] = PxBrass; g[17, 3] = PxBrass; g[18, 3] = PxBrassLo;

        for (int y = 4; y < _size; y++)
        {
            for (int x = 0; x < _size; x++)
            {
                float dx = x - cx, dy = y - cy;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > 13.4f) continue;
                if (d > 12.2f) { g[x, y] = PxInk; continue; }
                if (d > 10.2f) { g[x, y] = (dx + dy < -2f) ? PxBrassHi : (dx + dy > 6f ? PxBrassLo : PxBrass); continue; }
                if (d > 9.1f) { g[x, y] = tealRim; continue; }
                g[x, y] = (d > 7.6f && dy > 2f) ? dialShade : dial;
            }
        }

        // 12/3/6/9시 눈금
        g[15, 9] = g[16, 9] = g[15, 10] = handDark;
        g[15, 25] = g[16, 25] = handDark;
        g[7, 17] = g[8, 17] = handDark;
        g[23, 17] = g[24, 17] = handDark;

        // 시침 (10시 방향) & 분침 (2시 방향, 붉은색)
        for (int i = 1; i <= 5; i++) { g[15 - i, 17 - i] = handDark; g[16 - i, 17 - i] = handDark; }
        for (int i = 1; i <= 7; i++) { g[16 + i, 17 - (i * 2) / 3] = handRed; }

        // 중앙 황동 핀
        g[15, 17] = g[16, 17] = g[15, 18] = g[16, 18] = PxBrass;
        g[15, 17] = handRed;

        SavePixels(_path, _size, _size, g);
    }

    // 6: 32×12 타일링 16비트 스캘럽 어닝
    static void WritePixelAwning(string _path, int _w, int _h)
    {
        var g = new Color[_w, _h];
        Color creamHi = Hex("#FFF3CE");
        Color cream = Hex("#F0D69A");
        Color creamLo = Hex("#CFAF70");
        Color brickHi = Hex("#C46346");
        Color brick = Hex("#A34831");
        Color brickLo = Hex("#732E1E");

        for (int x = 0; x < _w; x++)
        {
            bool isCream = x < 16;
            int sx = x % 16;
            // 픽셀 계단 스캘럽 하단 높이
            int bottom = (sx <= 1 || sx >= 14) ? 9 : (sx <= 3 || sx >= 12) ? 10 : 11;
            for (int y = 0; y < _h; y++)
            {
                if (y > bottom) { g[x, y] = Color.clear; continue; }
                if (y == bottom) { g[x, y] = PxInk; continue; }
                if (y == bottom - 1) { g[x, y] = isCream ? creamLo : brickLo; continue; }
                if (y <= 1) { g[x, y] = isCream ? creamHi : brickHi; continue; }
                if (sx == 0 || sx == 15) { g[x, y] = isCream ? creamLo : brickLo; continue; }
                g[x, y] = isCream ? cream : brick;
            }
        }
        SavePixels(_path, _w, _h, g);
    }

    // 7: 40×20 목재 화살표 이정표 판자 (틴트 가능, 나뭇결 + 왼쪽 못 2개)
    static void WritePixelSignBoard(string _path, int _w, int _h)
    {
        var g = new Color[_w, _h];
        Color outline = new Color(0.24f, 0.18f, 0.14f, 1f);
        Color hi = new Color(1f, 1f, 0.98f, 1f);
        Color mid = new Color(0.92f, 0.90f, 0.87f, 1f);
        Color grain = new Color(0.84f, 0.81f, 0.77f, 1f);
        Color lo = new Color(0.72f, 0.69f, 0.65f, 1f);

        for (int y = 0; y < _h; y++)
        {
            int dy = Mathf.Abs(y - 9);
            int maxX = (_w - 1) - (dy * 8) / 9;
            int minX = (dy <= 4) ? 1 : 0;
            for (int x = 0; x < _w; x++)
            {
                if (x < minX || x > maxX) { g[x, y] = Color.clear; continue; }
                if (y == 0 || y == _h - 1 || x == minX || x == maxX) { g[x, y] = outline; continue; }
                if (y == 1 || x == minX + 1) { g[x, y] = hi; continue; }
                if (y == _h - 2 || x == maxX - 1) { g[x, y] = lo; continue; }
                // 가로 나뭇결 도트
                g[x, y] = ((y == 5 || y == 13) && (x % 5 != 0)) ? grain : mid;
            }
        }
        // 왼쪽 철못 2개
        g[4, 4] = outline; g[5, 4] = hi;
        g[4, 15] = outline; g[5, 15] = hi;
        SavePixels(_path, _w, _h, g);
    }

    // 8: 24×24 16비트 황금 동전
    static void WritePixelCoin(string _path, int _size)
    {
        var g = new Color[_size, _size];
        float c = (_size - 1) * 0.5f;
        Color goldHi = Hex("#FFF0A3");
        Color gold = Hex("#F2C957");
        Color goldMid = Hex("#D69E33");
        Color bronze = Hex("#8C5B1A");

        for (int y = 0; y < _size; y++)
        {
            for (int x = 0; x < _size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                if (d > 11.4f) { g[x, y] = Color.clear; continue; }
                if (d > 10.3f) { g[x, y] = PxInk; continue; }
                if (d > 8.6f) { g[x, y] = (x + y < _size - 2) ? goldHi : goldMid; continue; }
                if (d > 7.4f) { g[x, y] = bronze; continue; }
                // 대각선 광택
                bool gleam = (x + y >= 14 && x + y <= 16) || (x + y == 20);
                g[x, y] = gleam ? goldHi : (y > c + 3 ? goldMid : gold);
            }
        }
        SavePixels(_path, _size, _size, g);
    }

    // 9: 24×24 16비트 붉은 밀랍 인장
    static void WritePixelWaxSeal(string _path, int _size)
    {
        var g = new Color[_size, _size];
        float c = (_size - 1) * 0.5f;
        Color waxHi = Hex("#D46050");
        Color wax = Hex("#A83830");
        Color waxLo = Hex("#73211C");

        for (int y = 0; y < _size; y++)
        {
            for (int x = 0; x < _size; x++)
            {
                float dx = x - c, dy = y - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float r = 10.3f + 0.9f * Mathf.Sin(ang * 7f);
                if (d > r) { g[x, y] = Color.clear; continue; }
                if (d > r - 1.1f) { g[x, y] = PxInk; continue; }
                if (Mathf.Abs(d - 7.4f) < 1.0f) { g[x, y] = (dx + dy < 0f) ? waxHi : waxLo; continue; }
                g[x, y] = (dy > 4f) ? waxLo : wax;
            }
        }
        SavePixels(_path, _size, _size, g);
    }

    // 10: 32×16 타일링 테라코타 벽돌 벽
    static void WritePixelBrickWall(string _path, int _w, int _h)
    {
        var g = new Color[_w, _h];
        Color mortar = Hex("#633324");
        Color b1 = Hex("#B05A3C");
        Color b2 = Hex("#9E4D33");
        Color bHi = Hex("#C97150");
        Color bLo = Hex("#873F2A");

        for (int y = 0; y < _h; y++)
        {
            int row = y / 8;
            int ry = y % 8;
            int xShift = (row % 2 == 1) ? 8 : 0;
            for (int x = 0; x < _w; x++)
            {
                int bx = (x + xShift) % 16;
                int brickId = ((x + xShift) / 16 + row * 3) % 3;
                if (ry == 0 || bx == 0) { g[x, y] = mortar; continue; }
                if (ry == 1) { g[x, y] = bHi; continue; }
                if (ry == 7) { g[x, y] = bLo; continue; }
                g[x, y] = brickId == 0 ? b1 : (brickId == 1 ? b2 : (((x + y) % 5 == 0) ? bLo : b1));
            }
        }
        SavePixels(_path, _w, _h, g);
    }

    // 11: 32×16 타일링 목재 판자
    static void WritePixelWoodPlank(string _path, int _w, int _h)
    {
        var g = new Color[_w, _h];
        Color seam = Hex("#3A2318");
        Color wHi = Hex("#9E6B47");
        Color wMid = Hex("#855638");
        Color wLo = Hex("#6D432A");

        for (int y = 0; y < _h; y++)
        {
            int py = y % 8;
            for (int x = 0; x < _w; x++)
            {
                if (py == 0) { g[x, y] = seam; continue; }
                if (py == 1) { g[x, y] = wHi; continue; }
                if (py == 7) { g[x, y] = wLo; continue; }
                bool vertSeam = (y < 8 && x == 0) || (y >= 8 && x == 16);
                if (vertSeam) { g[x, y] = seam; continue; }
                g[x, y] = ((x + py * 3) % 7 == 0) ? wLo : wMid;
            }
        }
        SavePixels(_path, _w, _h, g);
    }

    // 12: 32×32 타일링 양피지 도트 질감 (은은한 디더링으로 글자 가독성 극대화)
    static void WritePixelParchmentTile(string _path, int _w, int _h)
    {
        var g = new Color[_w, _h];
        Color pBase = new Color(1f, 0.99f, 0.96f, 1f);
        Color pDot = new Color(0.95f, 0.92f, 0.85f, 1f);
        Color pLine = new Color(0.97f, 0.94f, 0.88f, 1f);
        for (int y = 0; y < _h; y++)
        {
            for (int x = 0; x < _w; x++)
            {
                if (y % 8 == 0 && (x % 2 == 0)) g[x, y] = pLine;
                else if (((x * 13 + y * 29) % 19) == 0) g[x, y] = pDot;
                else g[x, y] = pBase;
            }
        }
        SavePixels(_path, _w, _h, g);
    }

    // 13: 24×16 타일링 픽셀 선로 (자갈 + 침목 + 강철 레일 2줄)
    static void WritePixelRailTrack(string _path, int _w, int _h)
    {
        var g = new Color[_w, _h];
        Color ballast1 = Hex("#3A2E24");
        Color ballast2 = Hex("#4B3C2F");
        Color ballast3 = Hex("#2C221A");
        Color sleeper = Hex("#5C3D28");
        Color sleeperHi = Hex("#755036");
        Color railHi = Hex("#D6DFE6");
        Color railMid = Hex("#8C99A3");

        for (int y = 0; y < _h; y++)
        {
            for (int x = 0; x < _w; x++)
            {
                // 자갈 바닥
                int h = (x * 7 + y * 13) % 5;
                g[x, y] = h == 0 ? ballast2 : (h == 1 ? ballast3 : ballast1);

                // 세로 침목 (x=4..10, y=1..14)
                if (x >= 4 && x <= 10 && y >= 1 && y <= 14)
                {
                    g[x, y] = x == 4 ? sleeperHi : (x == 10 ? PxInk : sleeper);
                }

                // 상단/하단 강철 레일
                if (y == 3) g[x, y] = railHi;
                else if (y == 4) g[x, y] = railMid;
                else if (y == 5) g[x, y] = PxInk;
                else if (y == 11) g[x, y] = railHi;
                else if (y == 12) g[x, y] = railMid;
                else if (y == 13) g[x, y] = PxInk;
            }
        }
        SavePixels(_path, _w, _h, g);
    }

    // 14: 32×24 타일링 벨 에포크 스카이라이트 유리 천장
    static void WritePixelSkylight(string _path, int _w, int _h)
    {
        var g = new Color[_w, _h];
        Color glassHi = Hex("#C7E0DC");
        Color glass = Hex("#9EC2BF");
        Color glassLo = Hex("#82AAA8");
        Color mullion = Hex("#2E5254");

        for (int y = 0; y < _h; y++)
        {
            for (int x = 0; x < _w; x++)
            {
                if (x == 0 || x == 1 || y == _h - 1 || y == _h - 2) { g[x, y] = mullion; continue; }
                if (y < 6) g[x, y] = glassHi;
                else if ((x + y) % 9 == 0) g[x, y] = glassHi;
                else if (y > 16) g[x, y] = glassLo;
                else g[x, y] = glass;
            }
        }
        SavePixels(_path, _w, _h, g);
    }

    // 15: 16×16 9-slice 오목 픽셀 인벤토리 슬롯 셀 (틴트 가능, 어두운/밝은 화물 모두 돋보이는 대비)
    static void WritePixelSlotCell(string _path, int _size)
    {
        var g = new Color[_size, _size];
        int last = _size - 1;
        Color outer = new Color(0.45f, 0.40f, 0.34f, 1f);
        Color innerShadow = new Color(0.70f, 0.68f, 0.65f, 1f);
        Color center = new Color(0.92f, 0.90f, 0.87f, 1f);
        Color innerHi = new Color(1f, 0.98f, 0.94f, 1f);

        for (int y = 0; y < _size; y++)
        {
            for (int x = 0; x < _size; x++)
            {
                if (x == 0 || y == 0 || x == last || y == last) g[x, y] = outer;
                else if (x == 1 || y == 1) g[x, y] = innerShadow;
                else if (x == last - 1 || y == last - 1) g[x, y] = innerHi;
                else g[x, y] = center;
            }
        }
        SavePixels(_path, _size, _size, g);
    }

    // 16: 16×8 9-slice 16비트 광택 픽셀 게이지 채움
    static void WritePixelGaugeFill(string _path, int _w, int _h)
    {
        var g = new Color[_w, _h];
        for (int y = 0; y < _h; y++)
        {
            for (int x = 0; x < _w; x++)
            {
                if (y == 0) g[x, y] = Color.white;
                else if (y == 1) g[x, y] = new Color(0.98f, 0.98f, 0.96f, 1f);
                else if (y == _h - 1) g[x, y] = new Color(0.72f, 0.70f, 0.68f, 1f);
                else g[x, y] = new Color(0.90f, 0.90f, 0.88f, 1f);
            }
        }
        SavePixels(_path, _w, _h, g);
    }

    // 17: 32×32 16비트 2D 픽셀아트 황동 나침반 마우스 커서 (핫스팟 좌상단)
    static void WritePixelBrassCursor(string _path, int _size)
    {
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        var g = new Color[_size, _size];
        Color ivory = Hex("#FAF0D4");
        Color ivoryShade = Hex("#DFC99B");

        // 16×16 논리 픽셀을 2×2로 찍어 32×32 커서에서 선명한 도트 느낌 구현
        string[] art =
        {
            "K...............",
            "KBK.............",
            "KHBK............",
            "KHIBK...........",
            "KHIIBK..........",
            "KHIIIBK.........",
            "KHIIIIBK........",
            "KHIIISIBK.......",
            "KHIIISIIBK......",
            "KHIIISIIIBK.....",
            "KHIIIBKKKKKK....",
            "KHIBBK..........",
            "KHBK.KBK........",
            "KK...KIBK.......",
            "......KIBK......",
            ".......KKK......",
        };
        for (int py = 0; py < 16; py++)
        {
            string row = art[py];
            for (int px = 0; px < 16; px++)
            {
                char ch = row[px];
                if (ch == '.') continue;
                Color c = ch switch
                {
                    'K' => PxInk,
                    'B' => PxBrass,
                    'H' => PxBrassHi,
                    'I' => ivory,
                    'S' => ivoryShade,
                    _ => Color.clear
                };
                for (int dy = 0; dy < 2; dy++)
                    for (int dx = 0; dx < 2; dx++)
                        g[px * 2 + dx, py * 2 + dy] = c;
            }
        }
        SavePixels(_path, _size, _size, g);
    }

    static void ConfigurePixelCursor(string _path)
    {
        var imp = AssetImporter.GetAtPath(_path) as TextureImporter;
        if (!imp) return;
        bool dirty = false;
        if (imp.textureType != TextureImporterType.Cursor) { imp.textureType = TextureImporterType.Cursor; dirty = true; }
        if (!imp.isReadable) { imp.isReadable = true; dirty = true; }
        if (imp.mipmapEnabled) { imp.mipmapEnabled = false; dirty = true; }
        if (imp.filterMode != FilterMode.Point) { imp.filterMode = FilterMode.Point; dirty = true; }
        if (imp.textureCompression != TextureImporterCompression.Uncompressed) { imp.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
        if (!imp.alphaIsTransparency) { imp.alphaIsTransparency = true; dirty = true; }
        if (dirty) imp.SaveAndReimport();
    }
}
