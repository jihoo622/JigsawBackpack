using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// v5.3 우중단 화차 인벤토리 우측의 깔끔한 세로 딥틸-황동 화차 콘솔.
// 적재율·유물 배율(50/75/100%), 이번 이동 정산, 4대 핵심 지표 칩, 화차 유물 설명,
// 호버/드래그 중 적재율·배수 실시간 프리뷰, 노선도(M)·출발 CTA 버튼을 한 곳에 담는다.
[DisallowMultipleComponent]
public sealed class WagonConsolePanelView : MonoBehaviour
{
    [SerializeField] TextMeshProUGUI loadPercentMultText;
    [SerializeField] TextMeshProUGUI turnYieldText;
    [SerializeField] RectTransform loadGaugeFill;
    [SerializeField] Image loadGaugeFillImage;
    [SerializeField] TextMeshProUGUI cargoValueChipText;
    [SerializeField] TextMeshProUGUI freeCellsChipText;
    [SerializeField] TextMeshProUGUI occupiedChipText;
    [SerializeField] TextMeshProUGUI cargoCountChipText;
    [SerializeField] TextMeshProUGUI relicTitleText;
    [SerializeField] TextMeshProUGUI relicDescText;
    [SerializeField] TextMeshProUGUI previewBannerText;
    [SerializeField] Button openMapButton;
    [SerializeField] Button departButton;

    PuzzleInventory boundWagon;
    PuzzleInventoryService boundSession;

    public event Action MapRequested;
    public event Action DepartRequested;

    void OnEnable()
    {
        if (openMapButton) openMapButton.onClick.AddListener(OnOpenMapClicked);
        if (departButton) departButton.onClick.AddListener(OnDepartClicked);
    }

    void OnDisable()
    {
        if (openMapButton) openMapButton.onClick.RemoveListener(OnOpenMapClicked);
        if (departButton) departButton.onClick.RemoveListener(OnDepartClicked);
    }

    public void Refresh(PuzzleInventory _wagon, PuzzleInventoryService _session)
    {
        boundWagon = _wagon;
        boundSession = _session;
        if (_wagon == null)
        {
            return;
        }

        int occ = _wagon.OccupiedCells;
        int cap = Math.Max(1, _wagon.UsableCellCount);
        float ratio = Mathf.Clamp01((float)occ / cap);
        int pct = Mathf.RoundToInt(ratio * 100f);
        int loadBonus = _wagon.LoadBonusPercent;
        string multStr = loadBonus >= 200 ? "×2.0"
            : loadBonus >= 150 ? "×1.5"
            : loadBonus >= 125 ? "×1.25"
            : "×1.0";
        long gain = Decimal.ToInt64(Decimal.Round(_wagon.SettlementGain, 0, MidpointRounding.AwayFromZero));
        decimal rawVal = _wagon.Placements.Sum(_p => _p.FreshnessAdjustedValue);
        long totalVal = Decimal.ToInt64(Decimal.Round(rawVal, 0, MidpointRounding.AwayFromZero));

        if (loadPercentMultText)
        {
            loadPercentMultText.text = $"{pct}% · {multStr}";
        }
        if (turnYieldText)
        {
            turnYieldText.text = gain >= 0 ? $"+{gain:N0}$" : $"{gain:N0}$";
        }
        if (loadGaugeFill)
        {
            loadGaugeFill.anchorMin = Vector2.zero;
            loadGaugeFill.anchorMax = new Vector2(ratio, 1f);
            loadGaugeFill.offsetMin = Vector2.zero;
            loadGaugeFill.offsetMax = Vector2.zero;
        }
        if (loadGaugeFillImage)
        {
            loadGaugeFillImage.color = loadBonus >= 200
                ? new Color(0.42f, 0.91f, 0.64f, 1f)
                : loadBonus >= 150
                    ? new Color(0.95f, 0.79f, 0.40f, 1f)
                    : new Color(0.79f, 0.59f, 0.25f, 1f);
        }

        if (cargoValueChipText) cargoValueChipText.text = $"{totalVal:N0}$";
        if (freeCellsChipText) freeCellsChipText.text = $"{Math.Max(0, cap - occ)}칸";
        if (occupiedChipText) occupiedChipText.text = $"{occ} / {cap}";
        if (cargoCountChipText) cargoCountChipText.text = $"{_wagon.Placements.Count}묶음";

        string wagonName = _wagon.WagonProduct?.displayName ?? _wagon.DisplayName ?? "기본 화차";
        if (relicTitleText)
        {
            relicTitleText.text = $"{wagonName} 유물";
        }
        if (relicDescText)
        {
            relicDescText.text = BuildRelicDescription(_wagon, _session);
        }

        if (departButton)
        {
            bool blocked = _session != null && (_session.IsBillDue || _session.RunStatus != PuzzleRunStatus.InProgress);
            departButton.interactable = !blocked && !PuzzleMapPresenter.IsAnyTravelAnimating;
        }
    }

    public void SetPreviewCargo(PuzzleItemDefinition _candidate)
    {
        if (!previewBannerText)
        {
            return;
        }
        if (boundWagon == null || _candidate == null)
        {
            previewBannerText.text = "화물을 호버하거나 드래그하면 적재율과 배율 변화가 실시간 표시됩니다.";
            return;
        }

        int occ = boundWagon.OccupiedCells;
        int cap = Math.Max(1, boundWagon.UsableCellCount);
        int curPct = Mathf.RoundToInt(Mathf.Clamp01((float)occ / cap) * 100f);
        int curBonus = boundWagon.LoadBonusPercent;
        string curMult = MultLabel(curBonus);

        int addCells = _candidate.Cells != null ? _candidate.Cells.Count : 1;
        int nextOcc = Math.Min(cap, occ + addCells);
        int nextPct = Mathf.RoundToInt(Mathf.Clamp01((float)nextOcc / cap) * 100f);
        int nextBonus = nextOcc >= cap ? 200 : (nextOcc * 4 >= cap * 3 ? 150 : (nextOcc * 2 >= cap ? 125 : 100));
        string nextMult = MultLabel(nextBonus);

        var fit = boundWagon.Fit;
        bool fits = fit != null && PuzzleInventoryValuation.Fits(fit, _candidate);
        string fitTag = fits && fit.valuePercentPerTurn > 0
            ? $"★ 적합 (+{fit.valuePercentPerTurn}%/턴)"
            : (fits ? "적합" : "비적합");

        previewBannerText.text = $"<b>{_candidate.DisplayName}</b> 적재 시: {curPct}% → <b>{nextPct}%</b>\n배율 {curMult} → <b>{nextMult}</b> · {fitTag}";
    }

    static string MultLabel(int _bonusPercent)
    {
        if (_bonusPercent >= 200) return "×2.0";
        if (_bonusPercent >= 150) return "×1.5";
        if (_bonusPercent >= 125) return "×1.25";
        return "×1.0";
    }

    static string BuildRelicDescription(PuzzleInventory _wagon, PuzzleInventoryService _session)
    {
        var lines = new List<string>();
        var fit = _wagon.Fit;
        if (fit != null)
        {
            string scope = fit.allCargo
                ? "모든 화물"
                : (fit.tags != null && fit.tags.Length > 0
                    ? string.Join("·", fit.tags.Select(Presentation.PuzzleTagLabel))
                    : "지정 화물");
            if (fit.valuePercentPerTurn > 0)
            {
                lines.Add($"{scope} 적합 (+{fit.valuePercentPerTurn}%/턴 · 최대 +{fit.valueCapPercent}%)");
            }
            else
            {
                lines.Add($"{scope} 적재 특화");
            }
        }
        foreach (var mod in _wagon.WagonModifications)
        {
            if (!string.IsNullOrEmpty(mod.ActiveEffectLabel))
            {
                lines.Add(mod.ActiveEffectLabel);
            }
        }
        if (_session != null)
        {
            var process = _session.WagonProcessOf(_wagon);
            if (process != null)
            {
                lines.Add(Presentation.WagonProcessStatus(process, _session.CurrentWagonProcess(_wagon),
                    _session.LiveWagonProcesses(_wagon).Count));
            }
        }
        lines.Add("50% ×1.25 · 75% ×1.5 · 100% ×2.0 적재 구간 정산 증폭");
        return string.Join("\n", lines);
    }

    void OnOpenMapClicked()
    {
        MapRequested?.Invoke();
        GameEvents.RaiseMapToggleRequested(gameObject.scene.handle);
    }

    void OnDepartClicked()
    {
        DepartRequested?.Invoke();
        GameEvents.RaiseMapRequested(gameObject.scene.handle);
    }
}
