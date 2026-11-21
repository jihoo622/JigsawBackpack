using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// 화차 3택 1 선택 창(로그라이크 피벗 8단계·계획 9장). 시작 보너스와 청구 보상이 같은 창을 쓴다.
// 시청의 빚 버튼처럼 프리팹에 없는 창이라 처음 보여 줄 때 런타임으로 만든다.
// 선택을 끝내기까지 출발·대기가 막히므로(세션 측 검사) 배경 클릭은 통과시키지 않는다.
[DisallowMultipleComponent]
public sealed class WagonRewardModalView : MonoBehaviour
{
    const float PanelWidth = 720f;
    const float PanelHeight = 322f;
    const float MarginX = 20f;
    const float TitleY = 16f;
    const float HintY = 46f;
    const float CardY = 84f;
    const float CardWidth = 213f;
    const float CardHeight = 176f;
    const float CardGap = 12f;
    const float CardBodyY = 30f;
    const float CardBodyHeight = 88f;
    const float MiniBoardY = 122f;
    const float MiniBoardHeight = 46f;
    const float SkipY = 272f;
    const float RowHeight = 30f;
    const int CardCount = 3;

    UIPalette palette;
    TextMeshProUGUI textTemplate;
    GameObject backdrop;
    TextMeshProUGUI titleText, hintText, noticeText;
    readonly Button[] cards = new Button[CardCount];
    readonly TextMeshProUGUI[] cardTitles = new TextMeshProUGUI[CardCount];
    readonly TextMeshProUGUI[] cardBodies = new TextMeshProUGUI[CardCount];
    Button skipButton;
    // 만들기에 실패하면 다시 시도하지 않는다(매번 씬을 뒤지는 값비싼 시도를 막는다).
    bool built, buildFailed;

    public bool IsOpen => backdrop != null && backdrop.activeSelf;

    void Awake()
    {
        // 창을 띄우는 캔버스 전체를 덮는다.
        Stretch(gameObject);
    }

    // 선택 창을 띄운다. 선택 대기 항목이 없으면 창을 감춘다.
    public void Show(PuzzleInventoryService _session)
    {
        if (_session == null || !_session.HasPendingWagonRewardChoice)
        {
            Hide();
            return;
        }
        if (buildFailed || (!built && !Build()))
        {
            return;
        }
        backdrop.SetActive(true);
        transform.SetAsLastSibling();
        Refresh(_session);
    }

    public void Hide()
    {
        if (backdrop != null)
        {
            backdrop.SetActive(false);
        }
    }

    // 선택 창 전체. 라벨 서식을 물려받을 TextMeshProUGUI를 씬에서 찾지 못하면 만들지 않는다.
    bool Build()
    {
        palette = Resources.Load<UIPalette>("UI/UIPalette");
        // 켜진 라벨을 서식 원본으로 쓴다. 꺼진 것만 있으면 켜서 복제한다.
        textTemplate = FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .FirstOrDefault(_text => _text != null && _text.font != null) ??
            FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(_text => _text != null && _text.font != null);
        if (textTemplate == null)
        {
            Debug.LogError("[WagonRewardModalView] 서식으로 쓸 TMP 텍스트를 찾지 못해 화차 선택 창을 만들지 못했습니다.", this);
            buildFailed = true;
            return false;
        }

        backdrop = CreatePanel(transform, "WagonRewardModal", true);
        Stretch(backdrop);
        var dimmer = backdrop.GetComponent<Image>();
        dimmer.color = new Color(0f, 0f, 0f, 0.62f);

        var panel = CreatePanel(backdrop.transform, "Panel", false);
        var panelRect = (RectTransform)panel.transform;
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = Vector2.zero;
        panelRect.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        panel.GetComponent<Image>().color = palette != null ? palette.Panel : new Color(0.06f, 0.09f, 0.14f, 0.98f);

        titleText = CreateLabel(panel.transform, "Title", 0f, TitleY, PanelWidth, 24f, 18f,
            TextAlignmentOptions.TopLeft);
        titleText.color = palette != null ? palette.TitleText : Color.white;
        hintText = CreateLabel(panel.transform, "Hint", MarginX, HintY, PanelWidth - MarginX * 2f, 30f, 12f,
            TextAlignmentOptions.TopLeft);
        hintText.color = palette != null ? palette.TextSub : Color.gray;

        for (int i = 0; i < CardCount; i++)
        {
            float x = MarginX + i * (CardWidth + CardGap);
            // 버튼은 자기 Image로 클릭을 받으므로 카드는 raycast target로 둔다.
            var card = CreatePanel(panel.transform, "WagonCard" + (i + 1), true);
            var cardRect = (RectTransform)card.transform;
            cardRect.anchorMin = new Vector2(0f, 1f);
            cardRect.anchorMax = new Vector2(0f, 1f);
            cardRect.pivot = new Vector2(0f, 1f);
            cardRect.anchoredPosition = new Vector2(x, -CardY);
            cardRect.sizeDelta = new Vector2(CardWidth, CardHeight);
            card.GetComponent<Image>().color = palette != null ? palette.Panel2 : new Color(0.08f, 0.13f, 0.2f, 1f);

            var button = card.AddComponent<Button>();
            int index = i;
            button.onClick.AddListener(() => OnCardClicked(index));
            cards[i] = button;
            cardTitles[i] = CreateLabel(card.transform, "Name", 10f, 8f, CardWidth - 20f, 22f, 15f,
                TextAlignmentOptions.TopLeft);
            cardTitles[i].color = palette != null ? palette.TitleText : Color.white;
            cardBodies[i] = CreateLabel(card.transform, "Detail", 10f, CardBodyY, CardWidth - 20f, CardBodyHeight, 11f,
                TextAlignmentOptions.TopLeft);
            cardBodies[i].color = palette != null ? palette.Text : Color.white;
            cardBodies[i].richText = true;
            BuildMiniBoard(card.transform, index);
        }

        skipButton = CreateButton(panel.transform, "SkipButton", MarginX, SkipY, 150f, OnSkipClicked);
        noticeText = CreateLabel(panel.transform, "Notice", MarginX + 162f, SkipY + 6f,
            PanelWidth - MarginX * 2f - 162f, RowHeight, 12f, TextAlignmentOptions.Left);
        noticeText.color = palette != null ? palette.TextSub : Color.gray;
        built = true;
        return true;
    }

    // 카드 위 화차 보드 미리 보기(8장: 크기 확대가 한눈에 보이게 칸 모양을 그린다).
    void BuildMiniBoard(Transform _card, int _index)
    {
        var go = new GameObject("MiniBoard", typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)go.transform;
        rect.SetParent(_card, false);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(10f, -MiniBoardY);
        rect.sizeDelta = new Vector2(CardWidth - 20f, MiniBoardHeight);
        go.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
        go.AddComponent<WagonRewardMiniBoard>().Bind(rect.sizeDelta, palette);
    }

    void Refresh(PuzzleInventoryService _session)
    {
        var choices = _session.PendingWagonRewardChoices;
        bool start = _session.PendingWagonRewardSource == PuzzleInventoryService.WagonRewardSource.RunStart;
        titleText.text = start ? Presentation.WagonRewardBonusTitle : Presentation.WagonRewardBillTitle;
        hintText.text = Presentation.WagonRewardHint;

        for (int i = 0; i < CardCount; i++)
        {
            var product = i < choices.Count ? choices[i] : null;
            cards[i].gameObject.SetActive(product != null);
            if (product == null)
            {
                continue;
            }
            cardTitles[i].text = product.displayName;
            var mini = cards[i].GetComponentInChildren<WagonRewardMiniBoard>(true);
            if (mini != null)
            {
                mini.Show(product.board);
            }
            var body = new List<string> { Presentation.WagonRewardSize(product) };
            string fit = Presentation.WagonFitBadge(product.fit);
            if (!string.IsNullOrEmpty(fit))
            {
                body.Add(fit);
            }
            string process = Presentation.WagonRewardProcess(product);
            if (!string.IsNullOrEmpty(process))
            {
                body.Add(process);
            }
            body.Add(Presentation.WagonRewardFree);
            cardBodies[i].text = string.Join("\n", body) + "\n" + product.description;
        }

        SetButtonLabel(skipButton, Presentation.WagonRewardSkip, true);
        // 한도가 가득 찬 경우 카드를 눌러도 실패 문구만 뜨므로, 미리 알려 준다(화차를 팔면 다시 고를 수 있다).
        noticeText.text = _session.WagonCount >= _session.MaxWagonCount
            ? Presentation.WagonRewardMaxWagons(_session.MaxWagonCount)
            : string.Empty;
    }

    void OnCardClicked(int _index)
    {
        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (session == null)
        {
            return;
        }
        if (!session.TryChooseWagonReward(_index, out string failure))
        {
            if (noticeText != null && !string.IsNullOrEmpty(failure))
            {
                noticeText.color = palette != null ? palette.Negative : Color.red;
                noticeText.text = failure;
            }
            return;
        }
        if (noticeText != null && palette != null)
        {
            noticeText.color = palette.TextSub;
        }
        // 선택이 남았으면(한도 초과 등) 창을 열어 두고, 끝났으면 감춘다.
        if (!session.HasPendingWagonRewardChoice)
        {
            Hide();
        }
    }

    void OnSkipClicked()
    {
        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        session?.SkipWagonReward();
        Hide();
    }

    static void SetButtonLabel(Button _button, string _label, bool _interactable)
    {
        if (_button == null)
        {
            return;
        }
        _button.interactable = _interactable;
        var label = _button.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null)
        {
            label.text = _label;
        }
    }

    GameObject CreatePanel(Transform _parent, string _name, bool _raycastBlocker)
    {
        var go = new GameObject(_name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(_parent, false);
        var image = go.GetComponent<Image>();
        image.raycastTarget = _raycastBlocker;
        return go;
    }

    static void Stretch(GameObject _go)
    {
        var rect = (RectTransform)_go.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    // 기존 TMP 라벨을 복제해 폰트·머티리얼을 그대로 쓰는다(시청의 빚 버튼과 같은 방식).
    TextMeshProUGUI CreateLabel(Transform _parent, string _name, float _x, float _topY, float _width, float _height,
        float _fontSize, TextAlignmentOptions _alignment)
    {
        var label = Instantiate(textTemplate, _parent);
        label.gameObject.SetActive(true);
        label.name = _name;
        var binder = label.GetComponent<UIPaletteBinder>();
        if (binder != null)
        {
            Destroy(binder);
        }
        var rect = label.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(_x, -_topY);
        rect.sizeDelta = new Vector2(_width, _height);
        label.text = string.Empty;
        label.fontSize = _fontSize;
        label.alignment = _alignment;
        label.color = palette != null ? palette.Text : Color.white;
        label.raycastTarget = false;
        // 라벨 원본의 줄바꿈 설정을 그대로 쓰고, 넘치면 말줄임으로 잘라 보인다.
        label.overflowMode = TextOverflowModes.Ellipsis;
        return label;
    }

    Button CreateButton(Transform _parent, string _name, float _x, float _topY, float _width, UnityAction _onClick)
    {
        var go = new GameObject(_name, typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = (RectTransform)go.transform;
        rect.SetParent(_parent, false);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(_x, -_topY);
        rect.sizeDelta = new Vector2(_width, RowHeight);
        go.GetComponent<Image>().color = palette != null ? palette.Panel2 : new Color(0.08f, 0.13f, 0.2f, 1f);
        var button = go.GetComponent<Button>();
        var label = CreateLabel(go.transform, "Label", 0f, 0f, _width, RowHeight, 13f, TextAlignmentOptions.Center);
        label.raycastTarget = true;
        button.onClick.AddListener(_onClick);
        return button;
    }
}

// 카드 안 화차 보드 미리 보기. 막힌 칸은 어둡게, 전용 구역은 테두리로 구분해 크기를 보여 준다.
sealed class WagonRewardMiniBoard : MonoBehaviour
{
    const float CellSize = 9f;
    const float CellGap = 1f;
    readonly List<Image> cells = new();
    UIPalette palette;
    Vector2 areaSize;

    public void Bind(Vector2 _areaSize, UIPalette _palette)
    {
        areaSize = _areaSize;
        palette = _palette;
    }

    public void Show(PuzzleBoardData _board)
    {
        if (_board == null || areaSize.x <= 0f)
        {
            return;
        }
        float cell = Mathf.Min(CellSize, Mathf.Min(areaSize.x / Math.Max(1, _board.width),
            areaSize.y / Math.Max(1, _board.height)));
        float step = cell + CellGap;
        float originX = (areaSize.x - (step * _board.width - CellGap)) * 0.5f;
        float originY = -(areaSize.y - (step * _board.height - CellGap)) * 0.5f;
        var blocked = new HashSet<(int, int)>(_board.blockedCells.Select(_cell => (_cell.x, _cell.y)));
        int needed = _board.width * _board.height;
        while (cells.Count < needed)
        {
            var go = new GameObject("Cell", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            cells.Add(go.GetComponent<Image>());
        }
        for (int index = 0; index < cells.Count; index++)
        {
            int x = index % _board.width;
            int y = index / _board.width;
            var image = cells[index];
            bool visible = index < needed;
            image.enabled = visible;
            if (!visible)
            {
                continue;
            }
            var rect = image.rectTransform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(originX + x * step, originY - y * step);
            rect.sizeDelta = new Vector2(cell, cell);
            // y가 위부터 내려가는 화면 방향과 다르므로 뒤집는다(화차 보드 y=0이 아래).
            bool isBlocked = blocked.Contains((x, _board.height - 1 - y));
            image.color = isBlocked
                ? (palette != null ? palette.MiniGridBlocked : new Color(0.06f, 0.09f, 0.14f, 1f))
                : InZone(_board, x, _board.height - 1 - y)
                    ? (palette != null ? palette.BorderBright : new Color(0.24f, 0.36f, 0.5f, 1f))
                    : (palette != null ? palette.MiniGridEmpty : new Color(0.28f, 0.33f, 0.41f, 1f));
        }
    }

    static bool InZone(PuzzleBoardData _board, int _x, int _y)
    {
        return _board.zones != null && _board.zones.Any(_zone =>
            _x >= _zone.x && _x < _zone.x + _zone.width && _y >= _zone.y && _y < _zone.y + _zone.height);
    }
}
