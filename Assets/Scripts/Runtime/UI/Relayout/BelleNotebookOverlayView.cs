using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// v5.3 가죽 양피지 2쪽 펼침 상인 수첩 오버레이 (단축키 N).
// 왼쪽 페이지: 수집한 소문 기록 + 진행 중인 의뢰 / 오른쪽 페이지: 10개 태그 거래 숙련도 + 평판·최대 편성 한도.
[DisallowMultipleComponent]
public sealed class BelleNotebookOverlayView : MonoBehaviour
{
    [SerializeField] GameObject root;
    [SerializeField] Button backdropButton;
    [SerializeField] Button closeButton;
    [SerializeField] TextMeshProUGUI rumorsBodyText;
    [SerializeField] TextMeshProUGUI questsBodyText;
    [SerializeField] TextMeshProUGUI reputationSummaryText;
    [SerializeField] RectTransform proficiencyGridRoot;
    [SerializeField] TextMeshProUGUI templateLabel;

    readonly List<GameObject> spawnedProfRows = new();

    public bool IsOpen => root ? root.activeSelf : gameObject.activeSelf;

    void OnEnable()
    {
        if (backdropButton) backdropButton.onClick.AddListener(Close);
        if (closeButton) closeButton.onClick.AddListener(Close);
        GameEvents.TavernRumorRecorded += OnRumorChanged;
        GameEvents.QuestChanged += OnQuestChanged;
        GameEvents.ProficiencyChanged += OnProficiencyChanged;
        GameEvents.CityArrived += OnCityArrived;
    }

    void OnDisable()
    {
        if (backdropButton) backdropButton.onClick.RemoveListener(Close);
        if (closeButton) closeButton.onClick.RemoveListener(Close);
        GameEvents.TavernRumorRecorded -= OnRumorChanged;
        GameEvents.QuestChanged -= OnQuestChanged;
        GameEvents.ProficiencyChanged -= OnProficiencyChanged;
        GameEvents.CityArrived -= OnCityArrived;
    }

    void OnRumorChanged(GameEvents.TavernRumorInfo _info) { if (IsOpen) Refresh(); }
    void OnQuestChanged(GameEvents.QuestInfo _info) { if (IsOpen) Refresh(); }
    void OnProficiencyChanged(GameEvents.ProficiencyInfo _info) { if (IsOpen) Refresh(); }
    void OnCityArrived(GameEvents.CityArrivalInfo _info) { if (IsOpen) Refresh(); }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public void Open()
    {
        var target = root ? root : gameObject;
        if (!target.activeSelf)
        {
            target.SetActive(true);
        }
        target.transform.SetAsLastSibling();
        Refresh();
    }

    public void Close()
    {
        var target = root ? root : gameObject;
        if (target.activeSelf)
        {
            target.SetActive(false);
        }
    }

    public void Refresh()
    {
        var session = SceneServices.For<PuzzleInventoryService>(gameObject.scene);
        if (session == null)
        {
            return;
        }

        // 왼쪽 페이지 상단: 수집한 소문 기록
        if (rumorsBodyText)
        {
            var rumors = session.TavernRumors;
            if (rumors == null || rumors.Count == 0)
            {
                rumorsBodyText.text = "아직 수집한 소문이 없습니다.\n새로운 역에 도착하면 역무원의 귀띔이 자동으로 기록됩니다.";
            }
            else
            {
                var lines = new List<string>(rumors.Count);
                for (int i = rumors.Count - 1; i >= 0; i--)
                {
                    var r = rumors[i];
                    string sourceName = TableManager.Instance != null && TableManager.Instance.HasCity(r.SourceCityId)
                        ? TableManager.Instance.CityPrice(r.SourceCityId).displayName
                        : r.SourceCityId;
                    lines.Add($"<b>[{sourceName}]</b> {r.Message}");
                }
                rumorsBodyText.text = string.Join("\n\n", lines);
            }
        }

        // 왼쪽 페이지 하단: 진행 중인 의뢰
        if (questsBodyText)
        {
            var quests = session.Quests;
            if (quests == null || quests.Count == 0)
            {
                questsBodyText.text = "진행 중인 의뢰가 없습니다.\n좌측 [2 의뢰] 게시판에서 운송 의뢰를 수락해 평판을 올리세요.";
            }
            else
            {
                var active = quests.Where(_q => _q.State == TrainventoryQuestState.Active).ToList();
                var done = quests.Where(_q => _q.State == TrainventoryQuestState.Completed).ToList();
                var lines = new List<string>();
                foreach (var q in active)
                {
                    string targetCity = TableManager.Instance != null && TableManager.Instance.HasCity(q.TargetCityId)
                        ? TableManager.Instance.CityPrice(q.TargetCityId).displayName
                        : q.TargetCityId;
                    lines.Add($"<b>[진행] {targetCity}</b> · 보수 +{q.Reward:N0}$");
                }
                foreach (var q in done.TakeLast(4))
                {
                    string targetCity = TableManager.Instance != null && TableManager.Instance.HasCity(q.TargetCityId)
                        ? TableManager.Instance.CityPrice(q.TargetCityId).displayName
                        : q.TargetCityId;
                    lines.Add($"<color=#2B6958>[완료] {targetCity} (+{q.Reward:N0}$)</color>");
                }
                questsBodyText.text = lines.Count > 0 ? string.Join("\n", lines) : "진행 중인 의뢰가 없습니다.";
            }
        }

        // 오른쪽 페이지 상단: 총 평판 · 최대 편성 요약
        if (reputationSummaryText)
        {
            reputationSummaryText.text = $"현재 총 평판 <b><color=#2B6958>{session.Reputation}</color></b>  ·  화차 편성 <b>{session.WagonCount} / {session.MaxWagonCount}량</b>  ·  동시 의뢰 상한 <b>{session.MaxActiveQuests}건</b>";
        }

        // 오른쪽 페이지 하단: 10태그 거래 숙련도 카드 그리드
        RebuildProficiencyGrid(session);
    }

    void RebuildProficiencyGrid(PuzzleInventoryService _session)
    {
        if (!proficiencyGridRoot)
        {
            return;
        }
        for (int i = 0; i < spawnedProfRows.Count; i++)
        {
            if (spawnedProfRows[i]) Destroy(spawnedProfRows[i]);
        }
        spawnedProfRows.Clear();

        var tags = _session.RankedProficiencyTags;
        if (tags == null || tags.Count == 0)
        {
            return;
        }

        TMP_FontAsset font = templateLabel ? templateLabel.font : (reputationSummaryText ? reputationSummaryText.font : null);
        for (int i = 0; i < tags.Count; i++)
        {
            var standing = _session.ProficiencyStanding(tags[i]);
            float progress = standing.Progress;
            string tagName = Presentation.PuzzleTagLabel(standing.Tag);

            var card = new GameObject($"Prof_{standing.Tag}", typeof(RectTransform), typeof(Image));
            card.layer = gameObject.layer;
            card.transform.SetParent(proficiencyGridRoot, false);
            var cardImg = card.GetComponent<Image>();
            cardImg.color = new Color(0.99f, 0.96f, 0.88f, 0.92f);
            cardImg.raycastTarget = false;
            var outline = card.AddComponent<Outline>();
            outline.effectColor = new Color(0.54f, 0.38f, 0.22f, 0.95f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            var topTxtGo = new GameObject("Top", typeof(RectTransform), typeof(TextMeshProUGUI));
            topTxtGo.layer = gameObject.layer;
            var topRt = (RectTransform)topTxtGo.transform;
            topRt.SetParent(card.transform, false);
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = new Vector2(0f, -6f);
            topRt.sizeDelta = new Vector2(-16f, 24f);
            var topTxt = topTxtGo.GetComponent<TextMeshProUGUI>();
            if (font) topTxt.font = font;
            topTxt.fontSize = 13f;
            topTxt.fontStyle = FontStyles.Bold;
            topTxt.color = new Color(0.14f, 0.08f, 0.04f, 1f);
            topTxt.richText = true;
            topTxt.text = $"{tagName}  <color=#0F5C3B>Lv.{standing.Level}</color>  <size=11><color=#4F3019>매입-{standing.BonusPercent:0.#}%/매각+{standing.BonusPercent:0.#}%</color></size>";
            topTxt.raycastTarget = false;

            var trackGo = new GameObject("Track", typeof(RectTransform), typeof(Image));
            trackGo.layer = gameObject.layer;
            var trackRt = (RectTransform)trackGo.transform;
            trackRt.SetParent(card.transform, false);
            trackRt.anchorMin = new Vector2(0f, 0f);
            trackRt.anchorMax = new Vector2(1f, 0f);
            trackRt.pivot = new Vector2(0.5f, 0f);
            trackRt.anchoredPosition = new Vector2(0f, 8f);
            trackRt.sizeDelta = new Vector2(-16f, 10f);
            trackGo.GetComponent<Image>().color = new Color(0.74f, 0.63f, 0.44f, 1f);
            trackGo.GetComponent<Image>().raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.layer = gameObject.layer;
            var fillRt = (RectTransform)fillGo.transform;
            fillRt.SetParent(trackRt, false);
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = new Vector2(progress, 1f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            fillGo.GetComponent<Image>().color = new Color(0.16f, 0.56f, 0.34f, 1f);
            fillGo.GetComponent<Image>().raycastTarget = false;

            spawnedProfRows.Add(card);
        }
    }
}
