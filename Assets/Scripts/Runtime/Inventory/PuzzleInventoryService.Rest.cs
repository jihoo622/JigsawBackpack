// 대기. 옛 1~4턴 휴식을 대신하는 단일 행동으로 1턴(게임 6시간)을 흘린다.
// 그동안의 시너지 정산·유통기한·동물 사건은 이동과 같은 시간 진행 경로로 처리한다.
// 대기로는 시장을 재입고하지 않는다. 재입고는 역에 도착할 때만 일어난다(계획 6장).
public sealed partial class PuzzleInventoryService
{
    // 대기 1턴. UI는 턴 선택 없이 항상 이 값만 쓴다.
    internal static int WaitTurns => 1;
    // 하위 호환: 과거 휴식 API(테스트·분석 도구)가 쓰는 상한. UI는 대기 1턴만 제공한다.
    internal static int MaxRestTurns => PuzzleTimeManager.TURNS_PER_DAY;

    // 기한을 넘기는 대기는 막는다. 청구 미납 중에는 대기 자체가 막힌다(로그라이크 피벗 7단계·계획 3장).
    // 화차 3택 1 선택이 남아 있는 동안에도 대기가 막힌다(8단계·계획 9장: 선택은 다음 행동 전에 끝낸다).
    internal bool CanRest(int _turns)
    {
        return Time != null && RunStatus == PuzzleRunStatus.InProgress && !IsBillDue &&
            !HasPendingWagonRewardChoice &&
            _turns > 0 && _turns <= MaxRestTurns &&
            Time.CanArriveBeforeDeadline(PuzzleTimeManager.HoursOf(_turns));
    }

    // 대기 1턴이 가능한지(마감 이내인지).
    internal bool CanWait => CanRest(WaitTurns);

    // _turns 뒤의 시간대(0 새벽, 1 오전, 2 오후, 3 저녁).
    internal int TurnSlotAfter(int _turns)
    {
        return Time.TurnSlotAt(Time.ElapsedHours + PuzzleTimeManager.HoursOf(_turns));
    }

    // 대기 1턴 실행.
    internal bool Wait()
    {
        return Rest(WaitTurns);
    }

    internal bool Rest(int _turns)
    {
        if (!CanRest(_turns))
        {
            RecordAction(PuzzleActionKind.Rest, "unavailable", _requestedHours: PuzzleTimeManager.HoursOf(_turns));
            return false;
        }
        return AdvanceHours(PuzzleTimeManager.HoursOf(_turns), PuzzleActionKind.Rest);
    }
}
