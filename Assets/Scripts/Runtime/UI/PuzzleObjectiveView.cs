using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PuzzleObjectiveView : PanelBase
{
    [SerializeField] Image background;
    [SerializeField] Image backdrop;
    [SerializeField] Image costPlate;
    [SerializeField] Button confirmButton;
    [SerializeField] TextMeshProUGUI costLabel;
    [SerializeField] TextMeshProUGUI objectiveLabel;
    [SerializeField] TextMeshProUGUI confirmLabel;

    // 시작 안내(로그라이크 피벗 7단계): 목표 잔액·마감 대신 시작 빚과 청구 규칙을 벨 에포크 양피지 통지서로 보인다.
    internal void ShowDebtObjective(long _startingPrincipal)
    {
        background.color = new Color(0.95f, 0.88f, 0.71f, 1f);
        var bgOutline = background.GetComponent<Outline>();
        if (!bgOutline) bgOutline = background.gameObject.AddComponent<Outline>();
        bgOutline.effectColor = new Color(0.56f, 0.35f, 0.21f, 1f);
        bgOutline.effectDistance = new Vector2(4f, -4f);

        backdrop.color = new Color(0.08f, 0.05f, 0.04f, 0.74f);
        costPlate.color = new Color(0.14f, 0.28f, 0.28f, 1f);
        confirmButton.image.color = new Color(0.18f, 0.35f, 0.33f, 1f);
        var btnOutline = confirmButton.GetComponent<Outline>();
        if (!btnOutline) btnOutline = confirmButton.gameObject.AddComponent<Outline>();
        btnOutline.effectColor = new Color(0.82f, 0.63f, 0.29f, 1f);
        btnOutline.effectDistance = new Vector2(2f, -2f);

        costLabel.text = Presentation.PuzzleClearButton(_startingPrincipal);
        costLabel.color = new Color(1f, 0.91f, 0.66f, 1f);
        if (objectiveLabel)
        {
            objectiveLabel.textWrappingMode = TextWrappingModes.Normal;
            objectiveLabel.overflowMode = TextOverflowModes.Overflow;
            objectiveLabel.color = new Color(0.24f, 0.16f, 0.10f, 1f);
            objectiveLabel.text = Presentation.PuzzleObjectiveHint(_startingPrincipal);
            // 두 줄 안내문이 잘리지 않도록 라벨 높이를 글자 높이에 맞춘다(최소 72).
            var rt = objectiveLabel.rectTransform;
            float height = Mathf.Max(72f, objectiveLabel.preferredHeight + 12f);
            if (!Mathf.Approximately(rt.sizeDelta.y, height))
            {
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
            }
        }
        // 구형 '상환 목표' 지도 미리보기 이미지를 숨긴다. 지도는 RawImage라 Image 검사에 걸리지 않으므로 따로 숨긴다.
        var imgs = GetComponentsInChildren<Image>(true);
        for (int i = 0; i < imgs.Length; i++)
        {
            var img = imgs[i];
            if (img && img != background && img != backdrop && img != costPlate &&
                (!confirmButton || img != confirmButton.image) && img.sprite != null)
            {
                img.gameObject.SetActive(false);
            }
        }
        var rawImgs = GetComponentsInChildren<RawImage>(true);
        for (int i = 0; i < rawImgs.Length; i++)
        {
            if (rawImgs[i])
            {
                rawImgs[i].gameObject.SetActive(false);
            }
        }
        confirmLabel.text = Presentation.PuzzleObjectiveConfirm;
        confirmLabel.color = new Color(0.98f, 0.94f, 0.83f, 1f);
        Open();
    }

    protected override void OnShow()
    {
        confirmButton.Select();
    }

    protected override void OnHide()
    {
        var eventSystem = EventSystem.current;
        if (eventSystem && eventSystem.currentSelectedGameObject == confirmButton.gameObject)
        {
            eventSystem.SetSelectedGameObject(null);
        }
    }
}
