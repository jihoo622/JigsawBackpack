using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PuzzleItemTooltipView : PanelBase
{
    // 호버마다 열리고 닫히므로 분석 로그의 패널 열림에서 제외한다.
    protected override bool TransientVisibility
    {
        get
        {
            return true;
        }
    }

    [SerializeField] Canvas canvas;
    [SerializeField] RectTransform panelRect;
    [SerializeField] CanvasGroup canvasGroup;
    [SerializeField] RectTransform pointer;
    [SerializeField] TextMeshProUGUI itemNameText;
    [SerializeField] TextMeshProUGUI headerStatusText;
    [SerializeField] TagBadgeGroup categoryBadgeGroup;
    [System.Serializable]
    struct EffectRow
    {
        public TextMeshProUGUI labelText;
        public TextMeshProUGUI valueText;
    }

    [SerializeField] RectTransform bodyRect;
    [SerializeField] TextMeshProUGUI baseValueLabelText;
    [SerializeField] TextMeshProUGUI baseValueValueText;
    [SerializeField] RectTransform activeEffectsSection;
    [SerializeField] TextMeshProUGUI activeEffectsText;
    [SerializeField] TextMeshProUGUI activeEffectsMessageText;
    [SerializeField] RectTransform activeEffectsListRoot;
    [SerializeField] EffectRow[] activeEffectRows;
    [SerializeField] TextMeshProUGUI actualValueLabelText;
    [SerializeField] TextMeshProUGUI actualValueValueText;
    [SerializeField] TextMeshProUGUI sellRateLabelText;
    [SerializeField] TextMeshProUGUI sellRateValueText;
    [SerializeField] TextMeshProUGUI buyRateLabelText;
    [SerializeField] TextMeshProUGUI buyRateValueText;
    [SerializeField] GameObject generalEffectSection;
    [SerializeField] TextMeshProUGUI generalEffectHeaderText;
    [SerializeField] RectTransform generalEffectListRoot;
    [SerializeField] TextMeshProUGUI[] generalEffectSlots;
    [SerializeField] GameObject synergySection;
    [SerializeField] TextMeshProUGUI synergyHeaderText;
    [SerializeField] RectTransform synergyListRoot;
    [SerializeField] EffectRow[] synergyRows;
    [SerializeField] TextMeshProUGUI futureValueLabelText;
    [SerializeField] TextMeshProUGUI futureValueValueText;
    [SerializeField] TextMeshProUGUI freshnessLabelText;
    [SerializeField] TextMeshProUGUI freshnessValueText;
    [SerializeField] TextMeshProUGUI shelfLifeLabelText;
    [SerializeField] TextMeshProUGUI shelfLifeValueText;
    [SerializeField] GameObject cityTradeSection;
    [SerializeField] TextMeshProUGUI cityTradeHeaderText;
    [SerializeField] CityTradePreferencesView cityTradePreferences;

    // v5.3 통합 행선지 시세 렌즈 (TOP 3) + 적합 화차 배지 (호버 툴팁 내부에 런타임으로 구성)
    GameObject lensSection;
    TextMeshProUGUI lensFitText;
    TextMeshProUGUI lensHeaderText;
    readonly List<GameObject> lensRowObjects = new();
    readonly List<Image> lensRowBgs = new();
    readonly List<TextMeshProUGUI> lensRowCityTexts = new();
    readonly List<TextMeshProUGUI> lensRowPriceTexts = new();

    [Header("Layout & Movement")]
    [SerializeField] float defaultFollowSpeed = 25f;
    [SerializeField] float pointerOffset = 24f;
    [SerializeField] float pointerTopInset = 32f;
    [SerializeField] float pointerEdgeInset = 20f;
    [SerializeField] float screenMargin = 20f;
    [SerializeField] float screenBottomMargin = 228f;

    float FollowSpeed => defaultFollowSpeed;

    RectTransform canvasRectTransform;
    Vector2 targetCanvasPosition;
    Color defaultTitleColor;
    bool hasDefaultTitleColor;
    bool pointerFlipped;
    bool needsSnap;
    protected override void Awake()
    {
        base.Awake();
        EnsureInitialized();
    }

    void EnsureInitialized()
    {
        if (!canvas || canvas.gameObject == gameObject)
        {
            canvas = transform.parent ? transform.parent.GetComponentInParent<Canvas>(true) : null;
        }
        if (canvas && !canvasRectTransform)
        {
            canvasRectTransform = canvas.transform as RectTransform;
        }
        if (!panelRect)
        {
            panelRect = transform as RectTransform;
        }
        if (!canvasGroup)
        {
            canvasGroup = GetComponent<CanvasGroup>();
        }
        if (canvasGroup)
        {
            canvasGroup.blocksRaycasts = false;
            canvasGroup.interactable = false;
        }
        if (itemNameText && !hasDefaultTitleColor)
        {
            defaultTitleColor = itemNameText.color;
            hasDefaultTitleColor = true;
        }
        // v5.3 벨 에포크 딥틸 + 황동 테두리 툴팁 스타일 일관화
        ApplyBelleTooltipTheme();
    }

    void ApplyBelleTooltipTheme()
    {
        Color deepTeal = new Color(0.09f, 0.21f, 0.21f, 0.99f);
        Color brass = new Color(0.96f, 0.84f, 0.43f, 1f);
        if (panelRect)
        {
            if (panelRect.TryGetComponent<Image>(out var panelBg)) panelBg.color = deepTeal;
            var bgChild = panelRect.Find("Background");
            if (bgChild && bgChild.TryGetComponent<Image>(out var childBg)) childBg.color = deepTeal;
            var outline = panelRect.GetComponent<Outline>();
            if (!outline) outline = panelRect.gameObject.AddComponent<Outline>();
            outline.effectColor = brass;
            outline.effectDistance = new Vector2(2.5f, -2.5f);
        }
        if (pointer && pointer.TryGetComponent<Image>(out var ptrImg))
        {
            ptrImg.color = deepTeal;
        }
    }

    void BeginShow(string _title, Color? _titleColor = null, string _headerStatus = null)
    {
        EnsureInitialized();
        ApplyBelleTooltipTheme();
        if (synergySection)
        {
            synergySection.SetActive(false);
        }
        if (cityTradeSection)
        {
            cityTradeSection.SetActive(false);
        }
        if (lensSection)
        {
            lensSection.SetActive(false);
        }
        cityTradePreferences?.Hide();
        needsSnap = true;
        SetOpen(true);

        if (panelRect)
        {
            panelRect.SetAsLastSibling();
        }

        if (itemNameText)
        {
            itemNameText.text = _title ?? string.Empty;
            if (_titleColor.HasValue)
            {
                itemNameText.color = _titleColor.Value;
            }
            else if (hasDefaultTitleColor)
            {
                itemNameText.color = defaultTitleColor;
            }
        }

        if (headerStatusText)
        {
            bool hasStatus = !string.IsNullOrEmpty(_headerStatus);
            headerStatusText.gameObject.SetActive(hasStatus);
            if (hasStatus)
            {
                headerStatusText.color = Presentation.PuzzleTooltipText;
                headerStatusText.text = _headerStatus;
            }
        }
    }

    void HideAllStatRows()
    {
        SetRowActive(baseValueLabelText, baseValueValueText, false);
        SetRowActive(actualValueLabelText, actualValueValueText, false);
        SetRowActive(sellRateLabelText, sellRateValueText, false);
        SetRowActive(buyRateLabelText, buyRateValueText, false);
        SetRowActive(futureValueLabelText, futureValueValueText, false);
        SetRowActive(freshnessLabelText, freshnessValueText, false);
        SetRowActive(shelfLifeLabelText, shelfLifeValueText, false);
    }

    void SetPlainRow(TextMeshProUGUI _label, TextMeshProUGUI _value, string _labelText, string _valueText)
    {
        SetRow(_label, _value, _labelText, _valueText);
    }

    void PopulatePlainEffectSection(IReadOnlyList<string> _lines, bool _showHeader = false, string _headerText = null)
    {
        if (!generalEffectSection)
        {
            return;
        }

        bool hasLines = _lines != null && _lines.Count > 0;
        generalEffectSection.SetActive(hasLines);
        if (!hasLines)
        {
            return;
        }

        if (generalEffectHeaderText)
        {
            generalEffectHeaderText.gameObject.SetActive(_showHeader && !string.IsNullOrEmpty(_headerText));
            if (_showHeader && !string.IsNullOrEmpty(_headerText))
            {
                generalEffectHeaderText.color = Presentation.PuzzleTooltipText;
                generalEffectHeaderText.text = _headerText;
            }
        }

        if (generalEffectSlots == null)
        {
            return;
        }

        for (int i = 0; i < generalEffectSlots.Length; i++)
        {
            var slot = generalEffectSlots[i];
            if (!slot)
            {
                continue;
            }

            bool used = i < _lines.Count;
            slot.gameObject.SetActive(used);
            if (used)
            {
                slot.color = Presentation.PuzzleTooltipText;
                slot.text = i == generalEffectSlots.Length - 1 && _lines.Count > generalEffectSlots.Length
                    ? string.Join("\n", _lines.Skip(i))
                    : _lines[i];
            }
        }
    }

    internal void Show(PuzzleItemDefinition _item, decimal _actualValue, PuzzleTradeRate _rate,
        IReadOnlyList<string> _generalEffects, IReadOnlyList<PuzzleTooltipEffectEntry> _synergyEffects, decimal? _futureValue, Vector2 _screenPosition,
        bool _isTrainInventory, int? _freshness, long? _minutesUntilNextFreshnessBand, long? _previewHours, string _previewCityName,
        long? _previewActivations, long? _tradePrice, IReadOnlyList<PuzzleSynergyBonus> _activeEffects, int _appliedPreservation,
        bool _isActionBoard = false)
    {
        if (_item == null)
        {
            Close();
            return;
        }

        BeginShow(_item.DisplayName);

        // 2026-11-19: 상점 툴팁 정보량을 줄이기 위해 시장에서는 '현재 적용 효과' 섹션을 숨긴다(JSON 데이터·표시 코드 흔적 유지).
        bool showActiveEffects = _isTrainInventory || _isActionBoard;
        if (activeEffectsSection)
        {
            activeEffectsSection.gameObject.SetActive(showActiveEffects);
        }

        UpdateCategoryBadges(_item);

        SetRow(baseValueLabelText, baseValueValueText,
            Presentation.PuzzleTooltipBaseValueLabel, Presentation.PuzzleTooltipActualValueValue(_item.BaseValue));
        if (showActiveEffects)
        {
            UpdateActiveEffects(_isTrainInventory, _isActionBoard, _activeEffects, _appliedPreservation);
            SetRow(actualValueLabelText, actualValueValueText,
                Presentation.PuzzleTooltipActualValueLabel(), Presentation.PuzzleTooltipActualValueValue(_actualValue));
        }
        else
        {
            // 상점(시장)에서는 아직 보유 전이라 '현재 가치'가 기본 가치와 동일하므로 숨긴다.
            SetRowActive(actualValueLabelText, actualValueValueText, false);
        }

        if (_isTrainInventory || _isActionBoard)
        {
            int sellPercent = _rate.SellPercent;
            string price = _tradePrice.HasValue
                ? Presentation.PuzzleTooltipFinalSellPriceValue(_tradePrice.Value, _actualValue)
                : Presentation.PuzzleTooltipPriceUnavailable;
            SetRow(sellRateLabelText, sellRateValueText,
                Presentation.PuzzleTooltipSellRateLabel(), Presentation.PuzzleTooltipSellRateValue(sellPercent));
            SetRow(buyRateLabelText, buyRateValueText,
                Presentation.PuzzleTooltipFinalSellPriceLabel(), price);
        }
        else
        {
            int buyPercent = _rate.BuyPercent;
            string price = _tradePrice.HasValue
                ? Presentation.PuzzleTooltipFinalBuyPriceValue(_tradePrice.Value, _actualValue)
                : Presentation.PuzzleTooltipPriceUnavailable;
            SetRow(sellRateLabelText, sellRateValueText,
                Presentation.PuzzleTooltipBuyRateLabel(), Presentation.PuzzleTooltipBuyRateValue(buyPercent));
            SetRow(buyRateLabelText, buyRateValueText,
                Presentation.PuzzleTooltipFinalBuyPriceLabel(), price);
        }

        UpdateEffectSection(generalEffectSection, generalEffectHeaderText, generalEffectSlots, _generalEffects,
            Presentation.PuzzleTooltipGeneralEffectHeader(), _showEmpty: (_synergyEffects?.Count ?? 0) == 0);
        // UpdateSynergySection(_synergyEffects);

        if (futureValueLabelText || futureValueValueText)
        {
            if (_isTrainInventory && _futureValue.HasValue && _previewHours.HasValue && _previewActivations.HasValue)
            {
                SetRow(futureValueLabelText, futureValueValueText,
                    Presentation.PuzzleTooltipFutureValueLabel(_previewHours.Value, _previewCityName, _previewActivations.Value),
                    Presentation.PuzzleTooltipFutureValueValue(_futureValue.Value, _actualValue));
                SetRowActive(futureValueLabelText, futureValueValueText, true);
            }
            else
            {
                SetRowActive(futureValueLabelText, futureValueValueText, false);
            }
        }

        if (freshnessLabelText || freshnessValueText)
        {
            if (_freshness.HasValue)
            {
                SetRow(freshnessLabelText, freshnessValueText,
                    Presentation.PuzzleTooltipFreshnessLabel(), Presentation.PuzzleTooltipFreshnessValue(_freshness.Value));
                SetRowActive(freshnessLabelText, freshnessValueText, true);
            }
            else
            {
                SetRowActive(freshnessLabelText, freshnessValueText, false);
            }
        }

        if (_minutesUntilNextFreshnessBand is long remaining && _freshness is int freshness)
        {
            SetRow(shelfLifeLabelText, shelfLifeValueText,
                Presentation.PuzzleTooltipShelfLifeLabel(), Presentation.PuzzleTooltipShelfLifeValue(remaining, freshness));
        }
        SetRowActive(shelfLifeLabelText, shelfLifeValueText, _minutesUntilNextFreshnessBand.HasValue && _freshness.HasValue);

        RebuildLayouts();
        SetPointerPosition(_screenPosition);
    }

    internal void ShowKeyword(string _title, string _description, Vector2 _screenPosition)
    {
        ShowEntityInfo(_title, null, string.IsNullOrEmpty(_description) ? null : new[] { _description }, _screenPosition);
    }

    /// <summary>
    /// 엔티티 링크(지역·마을·태그·의뢰) 및 안내 문구를 기존 툴팁 카드 레이아웃으로 표시한다.
    /// </summary>
    internal void ShowEntityInfo(string _title, Color? _titleColor, IReadOnlyList<string> _lines,
        Vector2 _screenPosition, IReadOnlyList<string> _tags = null,
        IReadOnlyList<(string label, string value)> _statRows = null, bool _aboveAnchor = false,
        string _effectHeader = null, IReadOnlyList<string> _effectLines = null,
        PuzzleCityTradePreferencesData? _tradePreferences = null, string _headerStatus = null,
        string _infoHeader = null)
    {
        BeginShow(_title, _titleColor, _headerStatus);
        UpdateCategoryBadges(_tags);
        if (_statRows != null && _statRows.Count > 0)
        {
            ApplyPlainStatRows(_statRows);
        }
        else
        {
            HideAllStatRows();
        }
        PopulateActiveEffectSection(_effectHeader, _effectLines);
        PopulateCityTradeSection(_tradePreferences);
        PopulatePlainEffectSection(_lines, !string.IsNullOrEmpty(_infoHeader), _infoHeader);
        RebuildLayouts();
        if (_aboveAnchor)
        {
            SetPositionAboveAnchor(_screenPosition);
        }
        else
        {
            SetPointerPosition(_screenPosition);
        }
    }

    void PopulateCityTradeSection(PuzzleCityTradePreferencesData? _tradePreferences)
    {
        bool show = _tradePreferences is { IsValid: true } && cityTradeSection && cityTradePreferences;
        if (cityTradeSection)
        {
            cityTradeSection.SetActive(show);
        }
        if (!show)
        {
            cityTradePreferences?.Hide();
            return;
        }
        if (cityTradeHeaderText)
        {
            cityTradeHeaderText.color = Presentation.PuzzleTooltipText;
            cityTradeHeaderText.text = "시세";
        }
        cityTradePreferences.Show(_tradePreferences.Value);
    }

    void PopulateActiveEffectSection(string _headerText, IReadOnlyList<string> _lines)
    {
        if (!activeEffectsSection)
        {
            return;
        }

        bool hasLines = _lines != null && _lines.Count > 0;
        activeEffectsSection.gameObject.SetActive(hasLines);
        if (!hasLines)
        {
            return;
        }

        if (activeEffectsText)
        {
            bool showHeader = !string.IsNullOrEmpty(_headerText);
            activeEffectsText.gameObject.SetActive(showHeader);
            if (showHeader)
            {
                activeEffectsText.color = Presentation.PuzzleTooltipText;
                activeEffectsText.text = _headerText;
            }
        }

        int rowCount = activeEffectRows?.Length ?? 0;
        bool useRows = activeEffectsListRoot && rowCount > 0;
        if (activeEffectsListRoot)
        {
            activeEffectsListRoot.gameObject.SetActive(useRows);
        }
        if (activeEffectsMessageText)
        {
            activeEffectsMessageText.gameObject.SetActive(!useRows);
            if (!useRows)
            {
                activeEffectsMessageText.color = Presentation.PuzzleTooltipText;
                activeEffectsMessageText.text = string.Join("\n", _lines);
            }
        }
        if (!useRows)
        {
            return;
        }

        for (int i = 0; i < rowCount; i++)
        {
            EffectRow row = activeEffectRows[i];
            if (i < _lines.Count)
            {
                string line = i == rowCount - 1 && _lines.Count > rowCount
                    ? string.Join("\n", _lines.Skip(i))
                    : _lines[i];
                SetRow(row.labelText, row.valueText, line, string.Empty);
            }
            else
            {
                SetRowActive(row.labelText, row.valueText, false);
            }
        }
    }

    /// <summary>
    /// 의뢰·소문의 화물 품목 링크 정보를 기존 아이템 툴팁 레이아웃(태그 배지, 기본 능력치, 일반 효과)으로 표시한다.
    /// </summary>
    internal void ShowPieceInfo(PuzzlePieceData _piece, IReadOnlyList<string> _statLabels,
        IReadOnlyList<string> _statValues, IReadOnlyList<string> _generalEffects,
        IReadOnlyList<PuzzleTooltipEffectEntry> _synergies, Vector2 _screenPosition)
    {
        if (_piece == null)
        {
            Close();
            return;
        }

        BeginShow(_piece.displayName);
        UpdateCategoryBadges(_piece.tags);

        int statCount = Mathf.Min(_statLabels?.Count ?? 0, _statValues?.Count ?? 0);
        var statRows = new List<(string label, string value)>(statCount);
        for (int i = 0; i < statCount; i++)
        {
            statRows.Add((_statLabels[i], _statValues[i]));
        }
        ApplyPlainStatRows(statRows);

        if (activeEffectsSection)
        {
            activeEffectsSection.gameObject.SetActive(false);
        }

        UpdateEffectSection(generalEffectSection, generalEffectHeaderText, generalEffectSlots, _generalEffects,
            Presentation.PuzzleTooltipGeneralEffectHeader(), _showEmpty: (_synergies?.Count ?? 0) == 0);
        // UpdateSynergySection(_synergies);
        RebuildLayouts();
        SetPointerPosition(_screenPosition);
    }

    /// <summary>
    /// 세계 지도의 마을 정보와 이동 견적을 기존 툴팁 레이아웃으로 표시한다.
    /// </summary>
    internal void ShowTravelPreview(string _title, Color _titleColor,
        IReadOnlyList<(string label, string value)> _statRows, IReadOnlyList<string> _infoLines, Vector2 _screenPosition)
    {
        ShowEntityInfo(_title, _titleColor, _infoLines, _screenPosition, _statRows: _statRows);
    }

    void ApplyPlainStatRows(IReadOnlyList<(string label, string value)> _rows)
    {
        SetPlainStatSlot(baseValueLabelText, baseValueValueText, _rows, 0);
        SetPlainStatSlot(actualValueLabelText, actualValueValueText, _rows, 1);
        SetPlainStatSlot(sellRateLabelText, sellRateValueText, _rows, 2);
        SetPlainStatSlot(buyRateLabelText, buyRateValueText, _rows, 3);
        SetPlainStatSlot(futureValueLabelText, futureValueValueText, _rows, 4);
        SetPlainStatSlot(freshnessLabelText, freshnessValueText, _rows, 5);
        SetPlainStatSlot(shelfLifeLabelText, shelfLifeValueText, _rows, 6);
    }

    void SetPlainStatSlot(TextMeshProUGUI _label, TextMeshProUGUI _value,
        IReadOnlyList<(string label, string value)> _rows, int _index)
    {
        if (_rows != null && _index < _rows.Count)
        {
            SetPlainRow(_label, _value, _rows[_index].label, _rows[_index].value);
        }
        else
        {
            SetRowActive(_label, _value, false);
        }
    }

    void RefreshBottomRules()
    {
        if (!bodyRect)
        {
            return;
        }

        bool hasVisibleContentBelow = false;
        for (int i = bodyRect.childCount - 1; i >= 0; i--)
        {
            var section = bodyRect.GetChild(i);
            if (!section.gameObject.activeSelf)
            {
                continue;
            }

            var bottomRule = section.Find("Bottom Rule");
            if (bottomRule)
            {
                bottomRule.gameObject.SetActive(hasVisibleContentBelow);
            }
            hasVisibleContentBelow = true;
        }
    }

    static bool PrepareEffectSection(GameObject _section, TextMeshProUGUI _header, string _title, int _effectCount, bool _showEmpty)
    {
        if (!_section)
        {
            return false;
        }

        bool visible = _effectCount > 0 || _showEmpty;
        _section.SetActive(visible);
        if (!visible)
        {
            return false;
        }

        if (_header)
        {
            _header.gameObject.SetActive(true);
            _header.color = Presentation.PuzzleTooltipText;
            _header.text = _title;
        }
        return true;
    }

    static void UpdateEffectSection(GameObject _section, TextMeshProUGUI _header, TextMeshProUGUI[] _slots,
        IReadOnlyList<string> _effects, string _title, bool _showEmpty)
    {
        int effectCount = _effects?.Count ?? 0;
        if (!PrepareEffectSection(_section, _header, _title, effectCount, _showEmpty) || _slots == null)
        {
            return;
        }

        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            bool used = i < effectCount || (effectCount == 0 && i == 0);
            slot.gameObject.SetActive(used);
            if (used)
            {
                slot.text = effectCount == 0
                    ? Presentation.PuzzleTooltipNoEffect()
                    : i == _slots.Length - 1 && effectCount > _slots.Length
                        ? string.Join("\n", _effects.Skip(i))
                        : _effects[i];
            }
        }
    }

    void UpdateSynergySection(IReadOnlyList<PuzzleTooltipEffectEntry> _effects,
        string _header = null, string _emptyText = null)
    {
        int effectCount = _effects?.Count ?? 0;
        bool showEmpty = !string.IsNullOrEmpty(_emptyText);
        string header = string.IsNullOrEmpty(_header) ? Presentation.PuzzleTooltipValueSynergyHeader() : _header;
        if (!PrepareEffectSection(synergySection, synergyHeaderText, header, effectCount, showEmpty) || synergyRows == null)
        {
            return;
        }

        if (effectCount == 0)
        {
            for (int i = 0; i < synergyRows.Length; i++)
            {
                EffectRow row = synergyRows[i];
                if (i == 0)
                {
                    SetPlainRow(row.labelText, row.valueText, _emptyText, string.Empty);
                }
                else
                {
                    SetRowActive(row.labelText, row.valueText, false);
                }
            }
            return;
        }

        for (int i = 0; i < synergyRows.Length; i++)
        {
            EffectRow row = synergyRows[i];
            if (i < effectCount)
            {
                if (i == synergyRows.Length - 1 && effectCount > synergyRows.Length)
                {
                    string combined = string.Join("\n", _effects.Skip(i).Select(JoinEffectEntry));
                    SetPlainRow(row.labelText, row.valueText, combined, string.Empty);
                }
                else
                {
                    SetPlainRow(row.labelText, row.valueText, _effects[i].Description, _effects[i].Value);
                }
            }
            else
            {
                SetRowActive(row.labelText, row.valueText, false);
            }
        }
    }

    static string JoinEffectEntry(PuzzleTooltipEffectEntry _entry)
    {
        return string.IsNullOrEmpty(_entry.Value) ? _entry.Description : $"{_entry.Description} {_entry.Value}";
    }

    void UpdateCategoryBadges(PuzzleItemDefinition _item)
    {
        UpdateCategoryBadges(_item != null ? _item.Tags : null);
    }

    void UpdateCategoryBadges(IReadOnlyList<string> _rawTags)
    {
        categoryBadgeGroup?.ShowTags(_rawTags);
    }

    void RebuildLayouts()
    {
        RefreshBottomRules();
        Canvas.ForceUpdateCanvases();
        categoryBadgeGroup?.RebuildLayout();
        if (activeEffectsListRoot && activeEffectsListRoot.gameObject.activeSelf)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(activeEffectsListRoot);
        }
        if (activeEffectsSection)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(activeEffectsSection);
        }
        if (cityTradeSection && cityTradeSection.activeSelf)
        {
            cityTradePreferences?.RebuildLayout();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)cityTradeSection.transform);
        }
        RebuildEffectLayout(generalEffectSection, generalEffectListRoot);
        RebuildEffectLayout(synergySection, synergyListRoot);
        if (bodyRect)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(bodyRect);
        }
        if (itemNameText && itemNameText.transform.parent is RectTransform titleRowRect)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(titleRowRect);
            if (titleRowRect.parent is RectTransform headerRect)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(headerRect);
            }
        }
        if (panelRect)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRect);
        }
    }

    static void RebuildEffectLayout(GameObject _section, RectTransform _list)
    {
        if (_section && _section.activeSelf)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(_list);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_section.transform);
        }
    }

    internal void SetPositionAboveAnchor(Vector2 _screenPosition)
    {
        EnsureInitialized();
        Camera cam = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        if (!canvasRectTransform || !panelRect ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRectTransform, _screenPosition, cam, out var anchor))
        {
            return;
        }

        const float anchorGap = 8f;
        Rect bounds = canvasRectTransform.rect;
        Vector2 size = panelRect.rect.size;
        float left = bounds.xMin + screenMargin;
        float top = bounds.yMax - screenMargin;
        float minTop = Mathf.Min(top, bounds.yMin + screenMargin + size.y);
        targetCanvasPosition = new Vector2(
            Mathf.Clamp(anchor.x - size.x * 0.5f, left, Mathf.Max(left, bounds.xMax - screenMargin - size.x)),
            Mathf.Clamp(anchor.y + anchorGap + size.y, minTop, top));
        if (pointer)
        {
            pointer.gameObject.SetActive(true);
            pointer.anchorMin = pointer.anchorMax = Vector2.zero;
            pointer.localScale = Vector3.one;
            pointer.localRotation = Quaternion.Euler(0f, 0f, 90f);
            float inset = Mathf.Min(pointerEdgeInset, size.x * 0.5f);
            pointer.anchoredPosition = new Vector2(
                Mathf.Clamp(anchor.x - targetCanvasPosition.x, inset, size.x - inset), 0f);
        }
        panelRect.anchoredPosition = targetCanvasPosition;
        needsSnap = false;
    }

    public void SetPointerPosition(Vector2 _screenPosition)
    {
        EnsureInitialized();
        if (!canvasRectTransform || !panelRect)
        {
            return;
        }

        Camera cam = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRectTransform, _screenPosition, cam, out Vector2 localPoint))
        {
            return;
        }

        float width = panelRect.rect.width;
        float height = panelRect.rect.height;

        float offset = pointerOffset;
        float posX = localPoint.x + offset;
        float posY = localPoint.y + pointerTopInset;

        Rect cRect = canvasRectTransform.rect;
        float margin = screenMargin;
        float bottomMargin = Mathf.Max(screenMargin, screenBottomMargin);
        cRect = Rect.MinMaxRect(cRect.xMin + margin, cRect.yMin + bottomMargin, cRect.xMax - margin, cRect.yMax - margin);

        // 화면 우측을 벗어나면 마우스 좌측으로 플립
        bool flipped = posX + width > cRect.xMax;
        if (flipped)
        {
            posX = localPoint.x - offset - width;
        }
        posX = Mathf.Clamp(posX, cRect.xMin, Mathf.Max(cRect.xMin, cRect.xMax - width));

        posY = Mathf.Clamp(posY, Mathf.Min(cRect.yMax, cRect.yMin + height), cRect.yMax);

        if (pointer)
        {
            pointer.gameObject.SetActive(true);
            needsSnap |= pointerFlipped != flipped;
            pointerFlipped = flipped;
            float edge = flipped ? 1f : 0f;
            pointer.anchorMin = pointer.anchorMax = new Vector2(edge, 1f);
            pointer.localScale = new Vector3(flipped ? -1f : 1f, 1f, 1f);
            pointer.localRotation = Quaternion.identity;
            pointer.anchoredPosition = new Vector2(0f,
                Mathf.Clamp(localPoint.y - posY, -height + pointerEdgeInset, -pointerEdgeInset));
        }

        targetCanvasPosition = new Vector2(posX, posY);

        if (needsSnap)
        {
            panelRect.anchoredPosition = targetCanvasPosition;
            needsSnap = false;
        }
    }

    void Update()
    {
        if (!IsOpen || !panelRect)
        {
            return;
        }

        panelRect.anchoredPosition = Vector2.Lerp(panelRect.anchoredPosition, targetCanvasPosition, Time.unscaledDeltaTime * FollowSpeed);
    }

    void UpdateActiveEffects(bool _isTrainInventory, bool _isActionBoard, IReadOnlyList<PuzzleSynergyBonus> _activeEffects,
        int _appliedPreservation)
    {
        int valueCount = _isTrainInventory ? _activeEffects?.Count ?? 0 : 0;
        bool hasPreservation = _isTrainInventory && _appliedPreservation > 0;
        int activeCount = valueCount + (hasPreservation ? 1 : 0);
        PuzzleTooltipEffectEntry preservation = hasPreservation
            ? Presentation.PuzzleAppliedPreservationEffect(_appliedPreservation)
            : default;
        int rowCount = activeEffectRows?.Length ?? 0;
        bool useRows = activeEffectsListRoot && activeCount > 0 && activeCount <= rowCount;
        if (activeEffectsText)
        {
            activeEffectsText.gameObject.SetActive(true);
            activeEffectsText.text = valueCount > 0 && !hasPreservation
                ? Presentation.PuzzleTooltipActiveEffectsHeader()
                : Presentation.PuzzleTooltipActiveEffectsTitle;
        }
        if (activeEffectsMessageText)
        {
            activeEffectsMessageText.gameObject.SetActive(!useRows);
            if (!useRows)
            {
                activeEffectsMessageText.color = Presentation.PuzzleTooltipText;
                string valueSummary = valueCount > 0 ? Presentation.PuzzleTooltipActiveEffectsSummary(_activeEffects) : null;
                string preservationLine = hasPreservation ? JoinEffectEntry(preservation) : null;
                activeEffectsMessageText.text = activeCount > 0
                    ? string.Join("\n", new[] { valueSummary, preservationLine }.Where(_line => !string.IsNullOrEmpty(_line)))
                    : _isTrainInventory || _isActionBoard ? Presentation.PuzzleNoActiveEffects : Presentation.PuzzleMarketNoSettlement;
            }
        }

        if (activeEffectsListRoot)
        {
            activeEffectsListRoot.gameObject.SetActive(useRows);
        }

        if (!useRows)
        {
            return;
        }

        for (int i = 0; i < rowCount; i++)
        {
            EffectRow row = activeEffectRows[i];
            bool active = i < activeCount;
            if (i < valueCount)
            {
                SetRow(row.labelText, row.valueText,
                    Presentation.PuzzleTooltipActiveEffectLabel(_activeEffects[i]),
                    Presentation.PuzzleTooltipActiveEffectValue(_activeEffects[i]));
            }
            else if (active)
            {
                SetRow(row.labelText, row.valueText, preservation.Description, preservation.Value);
            }
            else
            {
                SetRowActive(row.labelText, row.valueText, false);
            }
        }
    }

    void SetRow(TextMeshProUGUI _label, TextMeshProUGUI _value, string _labelText, string _valueText)
    {
        SetRowActive(_label, _value, true);
        if (_label)
        {
            _label.color = Presentation.PuzzleTooltipText;
            _label.text = _labelText;
        }
        if (_value)
        {
            _value.color = Presentation.PuzzleTooltipText;
            _value.text = _valueText;
            _value.gameObject.SetActive(!string.IsNullOrEmpty(_valueText));
        }
    }

    void SetRowActive(TextMeshProUGUI _label, TextMeshProUGUI _value, bool _active)
    {
        Transform row = _label ? _label.transform.parent : _value ? _value.transform.parent : null;
        if (!row)
        {
            return;
        }

        row.gameObject.SetActive(_active);
        if (_active)
        {
            if (_label)
            {
                _label.gameObject.SetActive(true);
            }
            if (_value)
            {
                _value.gameObject.SetActive(true);
            }
        }
    }

    // v5.3: 호버 중인 화물의 적합 화차 안내 및 행선지 시세 TOP 3를 툴팁 하단에 직접 표시한다.
    internal void SetDestinationLens(string _fitSummary, bool _hasFitWagon,
        IReadOnlyList<(string cityLabel, string priceLabel, bool isTop, bool isPositive)> _rows,
        Vector2 _screenPosition)
    {
        bool hasFit = !string.IsNullOrEmpty(_fitSummary);
        bool hasRows = _rows != null && _rows.Count > 0;
        if (!hasFit && !hasRows)
        {
            if (lensSection) lensSection.SetActive(false);
            return;
        }

        EnsureDestinationLensSection();
        if (!lensSection)
        {
            return;
        }
        lensSection.SetActive(true);
        lensSection.transform.SetAsLastSibling();

        if (lensFitText)
        {
            lensFitText.gameObject.SetActive(hasFit);
            if (hasFit)
            {
                lensFitText.text = _fitSummary;
                lensFitText.color = _hasFitWagon
                    ? new Color(0.66f, 0.89f, 0.67f, 1f)
                    : new Color(0.80f, 0.85f, 0.82f, 1f);
            }
        }

        if (lensHeaderText)
        {
            lensHeaderText.gameObject.SetActive(hasRows);
        }

        int count = hasRows ? Mathf.Min(_rows.Count, lensRowObjects.Count) : 0;
        for (int i = 0; i < lensRowObjects.Count; i++)
        {
            bool active = i < count;
            lensRowObjects[i].SetActive(active);
            if (!active)
            {
                continue;
            }
            var row = _rows[i];
            lensRowBgs[i].color = row.isTop
                ? new Color(0.98f, 0.92f, 0.76f, 0.98f)
                : new Color(0.95f, 0.89f, 0.76f, 0.94f);
            lensRowCityTexts[i].text = $"{i + 1}. {row.cityLabel}";
            lensRowCityTexts[i].color = new Color(0.12f, 0.07f, 0.04f, 1f);
            lensRowPriceTexts[i].text = row.priceLabel;
            lensRowPriceTexts[i].color = row.isPositive
                ? new Color(0.05f, 0.39f, 0.20f, 1f)
                : new Color(0.62f, 0.12f, 0.09f, 1f);
        }

        RebuildLayouts();
        SetPointerPosition(_screenPosition);
    }

    void EnsureDestinationLensSection()
    {
        if (lensSection || !bodyRect)
        {
            return;
        }
        var font = itemNameText ? itemNameText.font : null;

        lensSection = new GameObject("DestinationLensSection", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
        lensSection.layer = gameObject.layer;
        var secRt = (RectTransform)lensSection.transform;
        secRt.SetParent(bodyRect, false);
        var vlg = lensSection.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 4f;
        vlg.padding = new RectOffset(0, 0, 6, 2);
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        // 구분선
        var divGo = new GameObject("Divider", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        divGo.layer = gameObject.layer;
        divGo.transform.SetParent(secRt, false);
        var divImg = divGo.GetComponent<Image>();
        divImg.color = new Color(0.79f, 0.59f, 0.25f, 0.55f);
        divImg.raycastTarget = false;
        var divLe = divGo.GetComponent<LayoutElement>();
        divLe.minHeight = 1.5f;
        divLe.preferredHeight = 1.5f;

        // 적합 화차 요약 줄
        var fitGo = new GameObject("FitSummary", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        fitGo.layer = gameObject.layer;
        fitGo.transform.SetParent(secRt, false);
        lensFitText = fitGo.GetComponent<TextMeshProUGUI>();
        if (font) lensFitText.font = font;
        lensFitText.fontSize = 13f;
        lensFitText.fontStyle = FontStyles.Bold;
        lensFitText.textWrappingMode = TextWrappingModes.Normal;
        lensFitText.raycastTarget = false;

        // 행선지 시세 렌즈 제목
        var hdrGo = new GameObject("LensHeader", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        hdrGo.layer = gameObject.layer;
        hdrGo.transform.SetParent(secRt, false);
        lensHeaderText = hdrGo.GetComponent<TextMeshProUGUI>();
        if (font) lensHeaderText.font = font;
        lensHeaderText.fontSize = 12f;
        lensHeaderText.fontStyle = FontStyles.Bold;
        lensHeaderText.color = new Color(0.95f, 0.79f, 0.41f, 1f);
        lensHeaderText.text = "행선지 시세 렌즈 (TOP 3)";
        lensHeaderText.raycastTarget = false;

        // TOP 3 카드 행 (고정 좌/우 앵커 비율로 도시명·가격 폭 붕괴 완전 방지)
        for (int i = 0; i < 3; i++)
        {
            var rowGo = new GameObject($"LensRow_{i}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            rowGo.layer = gameObject.layer;
            rowGo.transform.SetParent(secRt, false);
            var rowBg = rowGo.GetComponent<Image>();
            rowBg.raycastTarget = false;
            var rowLe = rowGo.GetComponent<LayoutElement>();
            rowLe.minHeight = 28f;
            rowLe.preferredHeight = 28f;

            var cityGo = new GameObject("City", typeof(RectTransform), typeof(TextMeshProUGUI));
            cityGo.layer = gameObject.layer;
            var cityRt = (RectTransform)cityGo.transform;
            cityRt.SetParent(rowGo.transform, false);
            cityRt.anchorMin = new Vector2(0f, 0f);
            cityRt.anchorMax = new Vector2(0.62f, 1f);
            cityRt.offsetMin = new Vector2(8f, 0f);
            cityRt.offsetMax = new Vector2(-4f, 0f);
            var cityTxt = cityGo.GetComponent<TextMeshProUGUI>();
            if (font) cityTxt.font = font;
            cityTxt.fontSize = 13f;
            cityTxt.fontStyle = FontStyles.Bold;
            cityTxt.alignment = TextAlignmentOptions.MidlineLeft;
            cityTxt.overflowMode = TextOverflowModes.Ellipsis;
            cityTxt.textWrappingMode = TextWrappingModes.NoWrap;
            cityTxt.raycastTarget = false;

            var priceGo = new GameObject("Price", typeof(RectTransform), typeof(TextMeshProUGUI));
            priceGo.layer = gameObject.layer;
            var priceRt = (RectTransform)priceGo.transform;
            priceRt.SetParent(rowGo.transform, false);
            priceRt.anchorMin = new Vector2(0.62f, 0f);
            priceRt.anchorMax = new Vector2(1f, 1f);
            priceRt.offsetMin = new Vector2(4f, 0f);
            priceRt.offsetMax = new Vector2(-8f, 0f);
            var priceTxt = priceGo.GetComponent<TextMeshProUGUI>();
            if (font) priceTxt.font = font;
            priceTxt.fontSize = 13f;
            priceTxt.fontStyle = FontStyles.Bold;
            priceTxt.alignment = TextAlignmentOptions.MidlineRight;
            priceTxt.textWrappingMode = TextWrappingModes.NoWrap;
            priceTxt.raycastTarget = false;

            lensRowObjects.Add(rowGo);
            lensRowBgs.Add(rowBg);
            lensRowCityTexts.Add(cityTxt);
            lensRowPriceTexts.Add(priceTxt);
        }

        lensSection.SetActive(false);
    }

}
