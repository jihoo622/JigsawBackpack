using System;
using System.Collections.Generic;
using System.Linq;

// 화차 3택 1 보상(로그라이크 피벗 8단계·계획 9장). 시작 보너스와 청구 보상이 같은 선택 창을 쓴다.
// 특수·가공 화차 풀(PuzzleTradeTableData.rewardWagonProductIds)에서 중복 없이 3종을 뽑아 선택을 기다리고,
// 선택한 화차는 비용을 받지 않고 객차에 추가한다. 선택이 남아 있는 동안 출발·대기가 막힌다.
public sealed partial class PuzzleInventoryService
{
    // 선택 창을 연 계기.
    internal enum WagonRewardSource
    {
        RunStart,
        DebtBillPaid,
    }

    readonly List<PuzzleWagonProductData> pendingWagonRewardChoices = new List<PuzzleWagonProductData>();
    WagonRewardSource pendingWagonRewardSource;
    System.Random wagonRewardRandom = new System.Random();

    // 선택 대기 중인 카드. 비어 있으면 선택 창이 없다.
    internal IReadOnlyList<PuzzleWagonProductData> PendingWagonRewardChoices => pendingWagonRewardChoices;
    internal bool HasPendingWagonRewardChoice => pendingWagonRewardChoices.Count > 0;
    internal WagonRewardSource? PendingWagonRewardSource =>
        HasPendingWagonRewardChoice ? pendingWagonRewardSource : (WagonRewardSource?)null;

    // 화차 3택 1 보상 선택 창 비활성화(사용자 확정: 화차는 화차고 구매로만 획득).
    internal static bool WagonRewardChoicesEnabled => false;

    // 선택 카드를 3장 뽑아 연다. 비활성 상태이거나 풀이 없거나 이미 선택이 남아 있으면 아무것도 하지 않는다.
    void OpenWagonRewardChoices(WagonRewardSource _source)
    {
        if (!WagonRewardChoicesEnabled || RunStatus != PuzzleRunStatus.InProgress || HasPendingWagonRewardChoice)
        {
            return;
        }
        var pool = RewardWagonProducts();
        if (pool.Count == 0)
        {
            return;
        }
        // 아직 객차에 없는 화차를 우선으로 뽑고, 모자라면 이미 가진 화차로 채운다(계획 9장: 선택지가 반복될 수 있다).
        var owned = new HashSet<string>(trainWagons.Where(_wagon => _wagon.WagonProduct != null)
            .Select(_wagon => _wagon.WagonProduct.id), StringComparer.Ordinal);
        var fresh = pool.Where(_product => !owned.Contains(_product.id)).ToList();
        var repeat = pool.Where(_product => owned.Contains(_product.id)).ToList();
        Shuffle(fresh);
        Shuffle(repeat);
        var choices = fresh.Concat(repeat).Take(Math.Min(3, pool.Count)).ToList();
        if (choices.Count == 0)
        {
            return;
        }
        pendingWagonRewardChoices.Clear();
        pendingWagonRewardChoices.AddRange(choices);
        pendingWagonRewardSource = _source;
        GameEvents.RaiseWagonRewardChoicesOpened(this, (int)_source, pendingWagonRewardChoices);
    }

    // 선택 가능한 화차 풀. 상품 테이블에서 풀 id 순서대로 거른다(규칙 검증이 참조·중복을 먼저 검사한다).
    List<PuzzleWagonProductData> RewardWagonProducts()
    {
        var ids = tables.PuzzleTrade.rewardWagonProductIds ?? Array.Empty<string>();
        var products = new List<PuzzleWagonProductData>();
        foreach (var productId in ids)
        {
            var product = (tables.PuzzleTrade.wagonProducts ?? Array.Empty<PuzzleWagonProductData>())
                .FirstOrDefault(_item => _item != null && string.Equals(_item.id, productId, StringComparison.Ordinal));
            if (product != null && !products.Contains(product))
            {
                products.Add(product);
            }
        }
        return products;
    }

    void Shuffle<T>(List<T> _items)
    {
        for (int i = _items.Count - 1; i > 0; i--)
        {
            int swap = wagonRewardRandom.Next(i + 1);
            (_items[i], _items[swap]) = (_items[swap], _items[i]);
        }
    }

    // 카드를 골라 무료로 증차한다. 객차 한도가 가득 차면 선택을 열어 두고 실패 이유만 돌려준다.
    internal bool TryChooseWagonReward(int _index, out string _failure)
    {
        if (!HasPendingWagonRewardChoice)
        {
            _failure = BasicData.Text("rules.wagonReward.alreadyResolved");
            RecordAction(PuzzleActionKind.AddWagon, _failure);
            return false;
        }
        var product = _index >= 0 && _index < pendingWagonRewardChoices.Count ? pendingWagonRewardChoices[_index] : null;
        if (product == null)
        {
            _failure = BasicData.Text("rules.wagonReward.invalidChoice");
            RecordAction(PuzzleActionKind.AddWagon, _failure);
            return false;
        }
        // 비용 0원 구매. 객차 한도·런 진행 상태 거부는 일반 화차 구매와 같은 문구를 쓴다.
        if (!TryPurchaseWagon(0, product, out _failure))
        {
            return false;
        }
        ResolveWagonReward();
        return true;
    }

    internal void SkipWagonReward()
    {
        if (!HasPendingWagonRewardChoice)
        {
            return;
        }
        RecordAction(PuzzleActionKind.AddWagon, "skipped_reward");
        ResolveWagonReward();
    }

    void ResolveWagonReward()
    {
        pendingWagonRewardChoices.Clear();
    }
}
