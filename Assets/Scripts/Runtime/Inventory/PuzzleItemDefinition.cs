using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed class PuzzleItemDefinition
{
    public const string BABY_TAG = "Baby";

    public string Id { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public int BaseValue { get; }
    public string VisualKey { get; }
    public int Durability { get; }
    public int ShelfLifeHours { get; }
    // 아이콘 표시 크기(칸 단위). 미지정이면 Vector2.zero로, 렌더 시 외접 사각형 크기를 쓴다.
    public Vector2 IconSize { get; }
    // 외접 사각형 중심에서 아이콘 중심을 옮기는 오프셋(칸 단위).
    public Vector2 IconOffset { get; }
    public IReadOnlyList<string> Tags { get; }
    public IReadOnlyList<Vector2Int> Cells { get; }
    readonly HashSet<string> targetSynergies;
    readonly HashSet<string> sourceSynergies;
    public bool HasPreservationEffect { get; }
    public int PreservationReductionPercent { get; }

    public bool ReceivesSynergy(string _ruleId)
    {
        return targetSynergies.Contains(_ruleId);
    }

    public bool EmitsSynergy(string _ruleId)
    {
        return sourceSynergies.Contains(_ruleId);
    }
    internal bool IsBaby { get; }
    internal bool ExcludeFromMarket { get; }
    internal string AdultPieceId { get; }
    internal string GrowthDescription { get; }
    internal long GrowthHours { get; }
    internal long GrowthBlockedHours { get; }
    // 성체 자리를 확인하기 시작하는 진행. 이 시각 이후 자리가 없으면 성장은 여기에서 대기한다.
    internal long GrowthFreezeHours => GrowthHours - GrowthBlockedHours;

    // 방법 1(단위 타일 반복 + 묶음 외곽선): true이면 모든 칸에 1×1 단위 아이콘을 반복하고 폴리오미노 외곽선으로 묶어 그린다.
    public bool TiledUnitVisual { get; }

    // Food 태그 아이템만 신선도를 표시·관리 대상으로 본다.
    public bool HasDurability { get; }

    internal PuzzleItemDefinition(PuzzlePieceData _item)
    {
        Id = _item.id;
        DisplayName = _item.displayName;
        Description = _item.description;
        BaseValue = _item.baseValue;
        VisualKey = _item.visualKey;
        Durability = _item.durability;
        ShelfLifeHours = _item.shelfLifeHours;
        IconSize = _item.iconWidth > 0f && _item.iconHeight > 0f
            ? new Vector2(_item.iconWidth, _item.iconHeight)
            : Vector2.zero;
        IconOffset = new Vector2(_item.iconOffsetX, _item.iconOffsetY);
        Tags = Array.AsReadOnly(_item.tags.OrderBy(_tag => _tag, StringComparer.Ordinal).ToArray());
        targetSynergies = new HashSet<string>(_item.synergyEffects.Where(_effect => _effect.target)
            .Select(_effect => _effect.ruleId), StringComparer.Ordinal);
        sourceSynergies = new HashSet<string>(_item.synergyEffects.Where(_effect => _effect.source)
            .Select(_effect => _effect.ruleId), StringComparer.Ordinal);
        HasPreservationEffect = _item.preservationEffect.enabled;
        PreservationReductionPercent = _item.preservationEffect.reductionPercent;
        IsBaby = Tags.Contains(BABY_TAG);
        ExcludeFromMarket = _item.excludeFromMarket;
        AdultPieceId = _item.adultPieceId;
        GrowthDescription = _item.growthDescription;
        GrowthHours = (long)_item.growthHours;
        GrowthBlockedHours = (long)_item.growthBlockedHours;
        HasDurability = Tags.Contains(BasicData.Text("rules.items.durabilityTag"));
        TiledUnitVisual = false;
        Cells = Array.AsReadOnly(_item.cells.OrderBy(_cell => _cell.y).ThenBy(_cell => _cell.x)
            .Select(_cell => new Vector2Int(_cell.x, _cell.y)).ToArray());
    }

    PuzzleItemDefinition(PuzzleItemDefinition _source, string _displayName, IReadOnlyList<Vector2Int> _cells, int _baseValue)
    {
        Id = _source.Id;
        DisplayName = string.IsNullOrEmpty(_displayName) ? _source.DisplayName : _displayName;
        Description = _source.Description;
        BaseValue = _baseValue;
        VisualKey = _source.VisualKey;
        Durability = _source.Durability;
        ShelfLifeHours = _source.ShelfLifeHours;
        IconSize = Vector2.one;
        IconOffset = Vector2.zero;
        Tags = _source.Tags;
        targetSynergies = _source.targetSynergies;
        sourceSynergies = _source.sourceSynergies;
        HasPreservationEffect = _source.HasPreservationEffect;
        PreservationReductionPercent = _source.PreservationReductionPercent;
        IsBaby = _source.IsBaby;
        ExcludeFromMarket = _source.ExcludeFromMarket;
        AdultPieceId = _source.AdultPieceId;
        GrowthDescription = _source.GrowthDescription;
        GrowthHours = _source.GrowthHours;
        GrowthBlockedHours = _source.GrowthBlockedHours;
        HasDurability = _source.HasDurability;
        TiledUnitVisual = true;
        Cells = Array.AsReadOnly(_cells.OrderBy(_cell => _cell.y).ThenBy(_cell => _cell.x).ToArray());
    }

    internal PuzzleItemDefinition WithPolyominoVariant(string _displayName, IReadOnlyList<Vector2Int> _cells, int _baseValue)
    {
        return new PuzzleItemDefinition(this, _displayName, _cells, _baseValue);
    }
}
