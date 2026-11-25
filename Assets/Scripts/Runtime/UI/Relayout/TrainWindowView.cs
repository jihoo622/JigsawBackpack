using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// S3/S5: 기차 화차 부동 창(510, 544, 목업 concept-3b). 제목, 렌즈 버튼, 가치/다음 정산 요약, 동적 보드(7×5, 56px),
// 우측 열의 시너지 요약(화차 자신의 다음 정산 Δ)과 조작 안내, 2줄 렌즈 요약(R14).
[DisallowMultipleComponent]
public sealed class TrainWindowView : MonoBehaviour
{
    [SerializeField] FloatingWindow floatingWindow;
    [SerializeField] TextMeshProUGUI titleText;
    [SerializeField] TextMeshProUGUI nextSettlementText;
    [SerializeField] TextMeshProUGUI synergyLabelText;
    [SerializeField] TextMeshProUGUI synergyNumberText;
    [SerializeField] TextMeshProUGUI controlsHintText;
    [SerializeField] TextMeshProUGUI lensTradeLine;
    [SerializeField] TextMeshProUGUI lensSpotLine;
    [SerializeField] PuzzleInventoryView inventoryView;
    [SerializeField] Button lensButton;
    [SerializeField] TextMeshProUGUI lensLabel;
    // v5.3 벨 에포크 우중단 화차 인벤토리: 깔끔한 세로 딥틸 화차 콘솔 + 2량 동시 보기 토글
    [SerializeField] WagonConsolePanelView wagonConsole;
    [SerializeField] Button dualWagonButton;
    [SerializeField] TextMeshProUGUI fitTagsHeaderText;

    public FloatingWindow FloatingWindow => floatingWindow;
    public PuzzleInventoryView InventoryView => inventoryView;
    public WagonConsolePanelView WagonConsole => wagonConsole;
    public PuzzleInventory BoundWagon { get; set; }
    public int BoundWagonIndex { get; set; } = -1;

    public event Action LensRequested;

    // 8단계: 드래그 중인 화물의 적합 화차를 창 테두리로 알려 준다(계획 9장). 프리팹에 없는 요소라 처음 켤 때 만든다.
    const float FitBorderThickness = 3f;
    readonly Image[] fitBorderEdges = new Image[4];
    bool fitHighlight;
    bool fitHighlightResolved;
    Color titleTextColor = Color.white;

    void Awake()
    {
        SetLensSummary(string.Empty, string.Empty);
    }

    void OnEnable()
    {
        if (lensLabel)
        {
            lensLabel.text = Presentation.TrainWindowLensButton;
        }
        if (synergyLabelText)
        {
            synergyLabelText.text = BasicData.Text("presentation.inventory.synergySettlementNotice");
        }
        if (controlsHintText)
        {
            // v5.3 세로 화차 콘솔 레이아웃에서는 하단 1줄 안내 띠에 맞춰 줄바꿈 대신 가운뎃점으로 이어 쓴다.
            controlsHintText.text = wagonConsole
                ? Presentation.PuzzleMoveGuide.Replace("    ", " · ")
                : Presentation.PuzzleMoveGuide.Replace("    ", "\n");
        }
        if (lensButton)
        {
            lensButton.onClick.AddListener(OnLensClicked);
        }
        if (dualWagonButton)
        {
            dualWagonButton.onClick.AddListener(OnDualWagonClicked);
        }
    }

    void OnDisable()
    {
        if (lensButton)
        {
            lensButton.onClick.RemoveListener(OnLensClicked);
        }
        if (dualWagonButton)
        {
            dualWagonButton.onClick.RemoveListener(OnDualWagonClicked);
        }
        // 창이 닫히면 강조가 남아도 의미 없다. 다시 열 때 드래그가 있으면 다시 켜진다.
        fitHighlight = false;
        SetFitBorder(false);
    }

    void OnDualWagonClicked()
    {
        var workspace = SceneServices.Find<BelleWorkspaceController>(gameObject.scene);
        workspace?.ToggleDualWagonView();
    }

    public void SetPreviewCargo(PuzzleItemDefinition _candidate)
    {
        if (wagonConsole)
        {
            wagonConsole.SetPreviewCargo(_candidate);
        }
    }

    // 드래그 중인 화물을 받는 화차인지 창 전체 테두리(금색)와 제목 색으로 나타낸다.
    public void SetFitHighlight(bool _match)
    {
        if (fitHighlight == _match)
        {
            return;
        }
        fitHighlight = _match;
        if (!floatingWindow)
        {
            return;
        }
        EnsureFitBorder();
        SetFitBorder(_match);
        if (titleText)
        {
            titleText.color = _match ? FitBorderColor() : titleTextColor;
        }
    }

    static Color FitBorderColor()
    {
        var palette = Resources.Load<UIPalette>("UI/UIPalette");
        return palette != null ? palette.GoldAccent : new Color(0.94f, 0.71f, 0.16f, 1f);
    }

    // 창 가장자리를 따라 금색 4변을 만든다. RailWagonCarView의 선택 테두리와 같은 방식(외곽선 컴포넌트는 흐려져 쓰지 않는다).
    void EnsureFitBorder()
    {
        if (fitHighlightResolved || !floatingWindow)
        {
            return;
        }
        fitHighlightResolved = true;
        if (titleText)
        {
            titleTextColor = titleText.color;
        }
        var parent = (RectTransform)floatingWindow.transform;
        float t = FitBorderThickness;
        CreateFitEdge(0, parent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(t, -t), new Vector2(-t, 0f));
        CreateFitEdge(1, parent, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(t, 0f), new Vector2(-t, t));
        CreateFitEdge(2, parent, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, t), new Vector2(t, -t));
        CreateFitEdge(3, parent, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-t, -t), new Vector2(0f, t));
    }

    void CreateFitEdge(int _index, RectTransform _parent, Vector2 _anchorMin, Vector2 _anchorMax,
        Vector2 _offsetMin, Vector2 _offsetMax)
    {
        var go = new GameObject("FitBorder" + _index, typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)go.transform;
        rect.SetParent(_parent, false);
        rect.anchorMin = _anchorMin;
        rect.anchorMax = _anchorMax;
        rect.offsetMin = _offsetMin;
        rect.offsetMax = _offsetMax;
        var image = go.GetComponent<Image>();
        // 테두리는 클릭을 가로막지 않는다.
        image.raycastTarget = false;
        image.color = FitBorderColor();
        image.enabled = false;
        fitBorderEdges[_index] = image;
    }

    void SetFitBorder(bool _visible)
    {
        for (int i = 0; i < fitBorderEdges.Length; i++)
        {
            if (fitBorderEdges[i])
            {
                fitBorderEdges[i].enabled = _visible;
            }
        }
    }

    void OnLensClicked()
    {
        LensRequested?.Invoke();
    }

    public void SetHeader(PuzzleInventory _wagon, long _remainingSettlementHours, decimal _synergyDelta)
    {
        if (titleText && _wagon != null)
        {
            titleText.text = Presentation.TrainWindowTitle(_wagon);
        }
        if (nextSettlementText)
        {
            nextSettlementText.text = Presentation.GaugeInline(_remainingSettlementHours, _synergyDelta);
        }
        // 우측 시너지 요약은 이 화차 한 칸의 다음 정산 Δ(Σ 최종가치-기본가치)를 보여준다.
        if (synergyNumberText)
        {
            synergyNumberText.text = _wagon != null
                ? string.Format(CultureInfo.InvariantCulture, "{0:+#,0.##;-#,0.##;0}$", _wagon.SettlementGain)
                : string.Empty;
        }
        if (fitTagsHeaderText && _wagon != null)
        {
            var fit = _wagon.Fit;
            if (fit != null && fit.allCargo)
                fitTagsHeaderText.text = $"모든 화물 적합 (+{fit.valuePercentPerTurn}%)";
            else if (fit != null && fit.tags != null && fit.tags.Length > 0)
                fitTagsHeaderText.text = $"{string.Join("·", System.Linq.Enumerable.Select(fit.tags, Presentation.PuzzleTagLabel))} 적합 (+{fit.valuePercentPerTurn}%)";
            else
                fitTagsHeaderText.text = string.Empty;
        }
        if (wagonConsole && _wagon != null)
        {
            wagonConsole.Refresh(_wagon, SceneServices.For<PuzzleInventoryService>(gameObject.scene));
        }
    }

    // R14: 잡은 화물의 거래 견적·잔액 변화(1줄)와 가리킨 자리의 다음 정산 Δ(2줄).
    public void SetLensSummary(string _tradeLine, string _spotLine)
    {
        bool hasTrade = !string.IsNullOrEmpty(_tradeLine);
        bool hasSpot = !string.IsNullOrEmpty(_spotLine);
        if (lensTradeLine)
        {
            lensTradeLine.richText = true;
            lensTradeLine.text = hasTrade ? _tradeLine : Presentation.TrainWindowLensIdle;
        }
        if (lensSpotLine)
        {
            lensSpotLine.richText = true;
            lensSpotLine.text = hasSpot ? _spotLine : string.Empty;
        }
    }
}
