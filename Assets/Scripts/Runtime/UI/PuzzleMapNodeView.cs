using System;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine;

public sealed class PuzzleMapNodeView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, ICanvasRaycastFilter
{
    [SerializeField] string cityId;
    [SerializeField] Image marker;
    [SerializeField] TMPro.TextMeshProUGUI label;
    [SerializeField] Image stationRing;
    [SerializeField] bool interchange;
    [SerializeField] Image currentHalo;
    [SerializeField] TMPro.TextMeshProUGUI currentBadge;
    [SerializeField] Image labelConnector;
    // 이름 뒤 어두운 판. 이름 상자 크기·위치를 그대로 따른다.
    [SerializeField] Image labelPlate;

    [Header("Badges")]
    [SerializeField] TMPro.TextMeshProUGUI rumorBadge;
    [SerializeField] TMPro.TextMeshProUGUI questBadge;
    // 런 육각 지도의 역 타입 표식(차·육·제, 미공개는 ?). 고정 프리팹에는 없고 런 노드만 만든다(계획 6장).
    [SerializeField] TMPro.TextMeshProUGUI stationTypeBadge;
    // 시작 역에서 몇 칸인지(뎁스). 안개를 없앤 대신 처음부터 공개하는 정보다(계획 6장).
    [SerializeField] TMPro.TextMeshProUGUI depthBadge;

    bool isCurrent;
    bool isTarget;
    // 진행 중 의뢰의 목적지. 줌과 관계없이 이름·의뢰 표식을 보인다.
    bool isQuestTarget;
    bool hasRumor;
    bool isConnected;
    // 런 육각 지도 노드면 참. 정사각 표식과 역 타입·뎁스 표식을 쓴다.
    bool runStyle;
    // 역 타입 표식과 뎁스 표식 문자. Show()가 이름 배치 전에 받아 두었다가 표식 줄에 섞는다.
    string stationTypeText;
    string depthText;
    bool layoutPrepared;
    Vector2 preferredLabelDirection;
    float nameOffsetY, badgeOffsetY;
    readonly Vector3[] corners = new Vector3[4];
    PuzzleMapView map;
    string regionId;
    int labelImportance, regionPriority;
    bool IsEmphasized => isCurrent || isTarget;
    internal Vector2 LabelSize { get; private set; }
    internal Vector2 PreferredLabelDirection => preferredLabelDirection;

    internal string CityId => cityId;
    internal string RegionId => regionId;
    bool IsMajor(int _majorThreshold) => labelImportance >= _majorThreshold;
    internal event Action<string> Hovered;
    internal event Action<string> Exited;
    internal event Action<string> Clicked;

    void Awake()
    {
        map = GetComponentInParent<PuzzleMapView>();
    }

    public bool IsRaycastLocationValid(Vector2 _screenPoint, Camera _camera)
    {
        if (!ContainsMarker(_screenPoint, _camera))
        {
            return false;
        }
        if (map)
        {
            float distance = (RectTransformUtility.WorldToScreenPoint(_camera, stationRing.transform.position) - _screenPoint).sqrMagnitude;
            foreach (var node in map.Nodes)
            {
                if (node == this || !node.isActiveAndEnabled || !node.ContainsMarker(_screenPoint, _camera))
                {
                    continue;
                }
                float other = (RectTransformUtility.WorldToScreenPoint(_camera, node.stationRing.transform.position) - _screenPoint).sqrMagnitude;
                if (other < distance || (Mathf.Approximately(other, distance) && string.CompareOrdinal(node.cityId, cityId) < 0))
                {
                    return false;
                }
            }
        }
        return true;
    }

    bool ContainsMarker(Vector2 _screenPoint, Camera _camera)
    {
        return RectTransformUtility.RectangleContainsScreenPoint(stationRing.rectTransform, _screenPoint, _camera);
    }

    internal long LabelPriority(string _selectedCityId, in PuzzleMapView.NodeLayoutSettings _settings)
    {
        int state = isCurrent ? _settings.labelPriorityCurrent
            : cityId == _selectedCityId ? _settings.labelPrioritySelected
            : isTarget || isQuestTarget ? _settings.labelPriorityTarget
            : isConnected ? _settings.labelPriorityConnected
            : interchange ? _settings.labelPriorityInterchange
            : _settings.labelPriorityOther;
        return (long)labelImportance + regionPriority + state;
    }

    // 주요 역·현재·목표·선택 역은 줌과 관계없이 이름을 표시해야 한다.
    internal bool IsLabelRequired(string _selectedCityId, in PuzzleMapView.NodeLayoutSettings _settings)
    {
        return IsEmphasized || isQuestTarget || cityId == _selectedCityId || IsMajor(_settings.majorStationThreshold);
    }

    // 지역명으로 바뀌는 축소 배율에서도 남기는 이름: 현재·목표·의뢰 목적지·선택 역.
    internal bool IsLabelEssential(string _selectedCityId)
    {
        return IsEmphasized || isQuestTarget || cityId == _selectedCityId;
    }

    internal bool ShouldShowLabel(float _zoom, string _selectedCityId, in PuzzleMapView.NodeLayoutSettings _settings)
    {
        return IsLabelRequired(_selectedCityId, _settings) || _zoom >= _settings.labelDetailMinZoom;
    }

    internal void PrepareLayout(float _zoom, in PuzzleMapView.NodeLayoutSettings _settings)
    {
        if (!layoutPrepared)
        {
            Vector2 authored = label.rectTransform.anchoredPosition;
            preferredLabelDirection = new Vector2(authored.x == 0f ? 0f : Mathf.Sign(authored.x),
                authored.y == 0f ? 0f : Mathf.Sign(authored.y));
            if (preferredLabelDirection == Vector2.zero)
            {
                preferredLabelDirection = Vector2.up;
            }
            layoutPrepared = true;
        }
        transform.localScale = Vector3.one / _zoom;
        ((RectTransform)transform).sizeDelta = Vector2.one * _settings.nodeSize;
        label.raycastTarget = false;
        label.alignment = TMPro.TextAlignmentOptions.Center;
        label.fontSize = _settings.CalculateStationFontSize(_zoom, IsEmphasized, IsMajor(_settings.majorStationThreshold));
        label.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        label.overflowMode = TMPro.TextOverflowModes.Overflow;
        label.enableAutoSizing = false;
        float width = Mathf.Ceil(label.preferredWidth) + _settings.stationLabelExtraWidth;
        CenterAnchor(label.rectTransform);
        label.rectTransform.sizeDelta = new Vector2(width, _settings.stationLabelHeight);
        float nameHeight = Mathf.Max(label.rectTransform.sizeDelta.y, Mathf.Ceil(label.preferredHeight));
        label.rectTransform.sizeDelta = new Vector2(width, nameHeight);
        CenterAnchor(labelPlate.rectTransform);
        labelPlate.rectTransform.sizeDelta = label.rectTransform.sizeDelta;
        labelPlate.raycastTarget = false;
        currentHalo.rectTransform.sizeDelta = Vector2.one * _settings.stationHaloSize;
        currentBadge.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        currentBadge.overflowMode = TMPro.TextOverflowModes.Overflow;
        currentBadge.fontSize = _settings.stationBadgeFontSize;
        currentBadge.alignment = TMPro.TextAlignmentOptions.Center;
        currentBadge.raycastTarget = false;
        currentBadge.enableAutoSizing = false;
        CenterAnchor(currentBadge.rectTransform);
        float badgeWidth = Mathf.Ceil(currentBadge.preferredWidth) + _settings.stationBadgeExtraWidth;
        currentBadge.rectTransform.sizeDelta = new Vector2(Mathf.Max(badgeWidth, _settings.stationBadgeMinWidth), _settings.stationBadgeHeight);
        float badgeHeight = Mathf.Max(currentBadge.rectTransform.sizeDelta.y, Mathf.Ceil(currentBadge.preferredHeight));
        currentBadge.rectTransform.sizeDelta = new Vector2(currentBadge.rectTransform.sizeDelta.x, badgeHeight);
        float gap = _settings.labelGap;
        nameOffsetY = IsEmphasized ? -(badgeHeight + gap) * 0.5f : 0f;
        badgeOffsetY = (nameHeight + gap) * 0.5f;
        LabelSize = new Vector2(IsEmphasized ? Mathf.Max(width, currentBadge.rectTransform.sizeDelta.x) : width,
            IsEmphasized ? nameHeight + badgeHeight + gap : nameHeight);
        CenterAnchor(labelConnector.rectTransform);
        labelConnector.raycastTarget = false;
    }

    static void CenterAnchor(RectTransform _rect)
    {
        _rect.anchorMin = _rect.anchorMax = _rect.pivot = Vector2.one * 0.5f;
        _rect.localScale = Vector3.one;
    }

    internal Vector2 MarkerPosition(RectTransform _viewport)
    {
        return _viewport.InverseTransformPoint(stationRing.transform.position);
    }

    internal Rect MarkerBounds(RectTransform _viewport)
    {
        Rect bounds = RectInViewport(stationRing.rectTransform, _viewport);
        if (IsEmphasized)
        {
            Rect halo = RectInViewport(currentHalo.rectTransform, _viewport);
            bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, halo.xMin), Mathf.Min(bounds.yMin, halo.yMin),
                Mathf.Max(bounds.xMax, halo.xMax), Mathf.Max(bounds.yMax, halo.yMax));
        }
        return bounds;
    }

    Rect RectInViewport(RectTransform _rect, RectTransform _viewport)
    {
        _rect.GetWorldCorners(corners);
        Vector2 min = _viewport.InverseTransformPoint(corners[0]);
        Vector2 max = min;
        for (int i = 1; i < corners.Length; i++)
        {
            Vector2 point = _viewport.InverseTransformPoint(corners[i]);
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    internal void HideLabel()
    {
        label.gameObject.SetActive(false);
        labelPlate.gameObject.SetActive(false);
        currentBadge.gameObject.SetActive(false);
        labelConnector.gameObject.SetActive(false);
        if (rumorBadge) rumorBadge.gameObject.SetActive(false);
        if (questBadge) questBadge.gameObject.SetActive(false);
        if (stationTypeBadge) stationTypeBadge.gameObject.SetActive(false);
        if (depthBadge) depthBadge.gameObject.SetActive(false);
    }

    internal void PlaceLabel(Rect _footprint, Vector2 _start, Vector2 _end, RectTransform _viewport, Vector2 _direction, float _connectorThickness)
    {
        preferredLabelDirection = _direction;
        Vector2 center = transform.InverseTransformPoint(_viewport.TransformPoint(_footprint.center));
        label.rectTransform.anchoredPosition = center + Vector2.up * nameOffsetY;
        labelPlate.rectTransform.anchoredPosition = label.rectTransform.anchoredPosition;
        currentBadge.rectTransform.anchoredPosition = center + Vector2.up * badgeOffsetY;
        Vector2 start = transform.InverseTransformPoint(_viewport.TransformPoint(_start));
        Vector2 end = transform.InverseTransformPoint(_viewport.TransformPoint(_end));
        Vector2 delta = end - start;
        var connector = labelConnector.rectTransform;
        connector.anchoredPosition = (start + end) * 0.5f;
        connector.sizeDelta = new Vector2(delta.magnitude, _connectorThickness);
        connector.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        labelConnector.gameObject.SetActive(true);
        label.gameObject.SetActive(true);
        labelPlate.gameObject.SetActive(true);
        LayoutBadges(center);
    }

    void LayoutBadges(Vector2 center)
    {
        var activeBadges = new System.Collections.Generic.List<TMPro.TextMeshProUGUI>();
        if (IsEmphasized && currentBadge) activeBadges.Add(currentBadge);
        if (hasRumor && rumorBadge) activeBadges.Add(rumorBadge);
        if (isQuestTarget && questBadge) activeBadges.Add(questBadge);
        if (runStyle && stationTypeBadge && !string.IsNullOrEmpty(stationTypeText)) activeBadges.Add(stationTypeBadge);
        if (runStyle && depthBadge && !string.IsNullOrEmpty(depthText)) activeBadges.Add(depthBadge);

        float totalW = 0f;
        for (int i = 0; i < activeBadges.Count; i++)
        {
            totalW += activeBadges[i].rectTransform.sizeDelta.x + (i > 0 ? 4f : 0f);
        }

        float curX = center.x - totalW * 0.5f;
        foreach (var b in activeBadges)
        {
            b.gameObject.SetActive(true);
            float bw = b.rectTransform.sizeDelta.x;
            b.rectTransform.anchoredPosition = new Vector2(curX + bw * 0.5f, center.y + badgeOffsetY);
            curX += bw + 4f;
        }

        if (!IsEmphasized && currentBadge) currentBadge.gameObject.SetActive(false);
        if (!hasRumor && rumorBadge) rumorBadge.gameObject.SetActive(false);
        if (!isQuestTarget && questBadge) questBadge.gameObject.SetActive(false);
        if (stationTypeBadge && !(runStyle && !string.IsNullOrEmpty(stationTypeText))) stationTypeBadge.gameObject.SetActive(false);
        if (depthBadge && !(runStyle && !string.IsNullOrEmpty(depthText))) depthBadge.gameObject.SetActive(false);
    }

    internal void Show(PuzzleCityData _city, bool _visited, bool _current, bool _connected, bool _canAfford, bool _planningTarget, bool _hasRumor,
        string _questBadge = null)
    {
        var settings = map ? map.GetNodeLayoutSettings() : default;
        Show(_city, _visited, _current, _connected, _canAfford, _planningTarget, _hasRumor, settings, _questBadge);
    }

    // _questBadge: 이 역이 목적지인 진행 중 의뢰의 표식(남은 시간 포함). 없으면 null.
    internal void Show(PuzzleCityData _city, bool _visited, bool _current, bool _connected, bool _canAfford, bool _planningTarget, bool _hasRumor, in PuzzleMapView.NodeLayoutSettings _settings,
        string _questBadge = null)
    {
        if (!string.Equals(cityId, _city.id, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"지도 노드 ID와 도시가 다릅니다: {cityId} / {_city.id}");
        }
        isCurrent = _current;
        regionId = _city.regionId;
        labelImportance = _city.mapLabelImportance;
        regionPriority = TableManager.Instance.Region(regionId).mapLabelPriority;
        isTarget = _planningTarget;
        isConnected = _connected;
        hasRumor = _hasRumor;
        isQuestTarget = !string.IsNullOrEmpty(_questBadge);
        bool emphasized = IsEmphasized;
        Color highlight = _current ? Presentation.PuzzleMapCurrent : Presentation.PuzzleMapTarget;
        label.richText = true;
        label.text = Presentation.QuestMapStation(
            Presentation.PuzzleMapStationName(_city.displayName, _planningTarget, !_visited && _hasRumor), _questBadge);
        label.color = emphasized ? highlight : Presentation.PuzzleHeading;
        labelPlate.color = Presentation.MapLabelPlate;
        labelConnector.color = emphasized ? highlight : Presentation.PuzzleMapLineColor(_city.regionId);
        label.fontStyle = emphasized || IsMajor(_settings.majorStationThreshold) ? TMPro.FontStyles.Bold : TMPro.FontStyles.Normal;
        currentHalo.gameObject.SetActive(emphasized);
        currentHalo.color = _current ? Presentation.PuzzleMapCurrentHalo : Presentation.PuzzleMapTargetHalo;
        currentBadge.gameObject.SetActive(emphasized);
        currentBadge.text = Presentation.PuzzleMapBadgeText(_current, _planningTarget);
        currentBadge.color = highlight;

        if (rumorBadge)
        {
            rumorBadge.text = Presentation.MapRumorBadge;
            rumorBadge.color = Presentation.PuzzleMapCurrent;
            rumorBadge.gameObject.SetActive(_hasRumor);
        }

        if (questBadge)
        {
            questBadge.text = "의뢰 목적지";
            questBadge.color = Presentation.QuestMapMarker;
            questBadge.gameObject.SetActive(isQuestTarget);
        }

        if (emphasized)
        {
            transform.SetAsLastSibling();
        }
        stationRing.rectTransform.localScale = Vector3.one * (emphasized ? _settings.nodeEmphasizedScale : 1f);
        stationRing.color = emphasized ? highlight :
            isQuestTarget ? Presentation.QuestMapMarker :
            Presentation.PuzzleMapLineColor(_city.regionId);
        marker.color = Presentation.PuzzleMapNodeMarkerColor(_current, _visited, _connected, _canAfford);
    }

    // 런 육각 지도용 노드 배정(계획 6장). 프리팹 역 노드를 복제해 다른 역.id를 입히고
    // 원형 역 아이콘 대신 정사각 표식으로 바꾼다. 지역 색은 stationRing, 상태 색은 marker가 그대로 담당한다.
    internal void RebindRunCity(string _cityId, Vector2 _anchoredPosition)
    {
        cityId = _cityId;
        runStyle = true;
        layoutPrepared = false;   // 라벨 배치 방향은 복제 원본 값이라 새로 계산한다
        var rect = (RectTransform)transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = _anchoredPosition;
        name = "HexStation_" + _cityId;
        if (marker) marker.sprite = null;             // 정사각 표식
        if (stationRing) stationRing.sprite = null;   // 지역 색을 입히는 정사각 테두리
        if (marker) marker.rectTransform.sizeDelta = Vector2.one * 16f;
        if (stationRing) stationRing.rectTransform.sizeDelta = Vector2.one * 30f;
        // 옛 지도의 역 건물 그림은 육각 지도와 맞지 않는다.
        var face = transform.Find("StationFace");
        if (face && face.TryGetComponent<Image>(out var faceImage))
        {
            faceImage.enabled = false;
        }
        EnsureRunBadges();
    }

    // 역 이름 아래 붙는 역 타입·뎁스 표식을 만든다. 소문 표식을 복제해 글꼴과 크기를 맞춘다.
    void EnsureRunBadges()
    {
        if (stationTypeBadge && depthBadge || !rumorBadge)
        {
            return;
        }
        if (!stationTypeBadge)
        {
            var typeObject = Instantiate(rumorBadge.gameObject, transform);
            typeObject.name = "StationTypeBadge";
            stationTypeBadge = typeObject.GetComponent<TMPro.TextMeshProUGUI>();
            // 소문 표식을 복제해 글꼴을 맞추고, 글자 하나 폭으로 좁힌다.
            stationTypeBadge.rectTransform.sizeDelta = new Vector2(30f, rumorBadge.rectTransform.sizeDelta.y);
        }
        if (!depthBadge)
        {
            var depthObject = Instantiate(rumorBadge.gameObject, transform);
            depthObject.name = "DepthBadge";
            depthBadge = depthObject.GetComponent<TMPro.TextMeshProUGUI>();
            depthBadge.rectTransform.sizeDelta = new Vector2(38f, rumorBadge.rectTransform.sizeDelta.y);
            depthBadge.color = Presentation.PuzzleHeading;
        }
    }

    // 역 타입 표식(미공개는 ?)과 뎁스 표식을 갈아쓴다. 표식 줄 배치는 PlaceLabel이 정리한다.
    internal void ShowRunInfo(string _stationTypeText, Color _stationTypeColor, string _depthText)
    {
        runStyle = true;
        stationTypeText = _stationTypeText;
        depthText = _depthText;
        if (stationTypeBadge)
        {
            stationTypeBadge.text = _stationTypeText ?? string.Empty;
            stationTypeBadge.color = _stationTypeColor;
        }
        if (depthBadge)
        {
            depthBadge.text = _depthText ?? string.Empty;
        }
    }

    public void OnPointerEnter(PointerEventData _eventData)
    {
        Hovered?.Invoke(cityId);
    }

    public void OnPointerExit(PointerEventData _eventData)
    {
        Exited?.Invoke(cityId);
    }

    public void OnPointerClick(PointerEventData _eventData)
    {
        if (_eventData.button == PointerEventData.InputButton.Left)
        {
            Clicked?.Invoke(cityId);
        }
    }
}
