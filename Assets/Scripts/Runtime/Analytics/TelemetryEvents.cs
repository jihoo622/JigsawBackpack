using System;
using UnityEngine;

// 분석 파일에 남기는 이벤트 이름의 원본. 분석 서버·문서(Docs/Management/PLAY_LOG.md)와 같은 이름을 쓴다.
// 이름을 바꾸려면 서버와 문서를 함께 고친다. 개별 시스템에 문자열 리터럴로 퍼뜨리지 않는다.
public static class TelemetryEvents
{
    // TelemetryLog가 기둥으로 쓰는 이벤트(세션 시작·종료·요약)와 함께 유지한다.
    public const string RUN_START = "run_start";
    public const string RUN_END = "run_end";
    public const string SCENE_CHANGE = "scene_change";
    public const string UPGRADE_GRANTED = "upgrade_granted";
    public const string PANEL_VISIBILITY = "panel_visibility";
    public const string WORKBENCH_READY = "workbench_ready";
    public const string PUZZLE_ACTION = "puzzle_action";
    public const string RUMOR_LEARNED = "rumor_learned";
    public const string QUEST_UPDATED = "quest_updated";
    public const string PROFICIENCY_GAINED = "proficiency_gained";
    public const string WAGON_FIT_SETTLED = "wagon_fit_settled";
    public const string ENTITY_LINK_CLICKED = "entity_link_clicked";
    public const string RULES_CHUNK = "rules_chunk";
    public const string ROUTE_PLANNED = "route_planned";
    public const string ROUTE_ENDED = "route_ended";
    public const string AUTO_TRAVEL_STOPPED = "auto_travel_stopped";
    public const string ROUTE_STOP_CHANGED = "route_stop_changed";
    public const string STATION_SCREEN = "station_screen";
}

// LogKit 전송용 분할 원본. Base64를 조각별 디코딩한 바이트를 chunkIndex 순서로 이어 붙인다.
[Serializable]
public sealed class TelemetryRulesChunk
{
    public string sessionId, rulesHash;
    public int chunkIndex, chunkCount;
    public string contentBase64;
}

// payload는 [Serializable] 자료형으로 둔다. 계약 변경은 session_start.schemaVersion으로 구분한다.
[Serializable]
public struct SessionPayload
{
    public int schemaVersion;
    public string reason;
    public string appVersion;
    public string unityVersion;
    public string platform;
    public bool isEditor;
    public string scene;
}

[Serializable]
public struct SessionEndPayload
{
    public string reason;
}

[Serializable]
public struct ScenePayload
{
    public string scene;
    public bool loaded;
}

[Serializable]
public struct UpgradePayload
{
    public string id;
}

[Serializable]
public struct PanelPayload
{
    public string panel;
    public bool open;
}

[Serializable]
public struct WorkbenchReadyPayload
{
    public string actionId, cityId;
    public int outputCount;
    public long elapsedHours;
}

[Serializable]
public struct RouteStopChangedPayload
{
    public string city;
    public bool stop;
    public string to;
}

[Serializable]
public struct StationScreenPayload
{
    public string screen;
}

[Serializable]
public struct EntityLinkClickedPayload
{
    public string kind;
    public string id;
    public string action;
}

[Serializable]
public struct RoutePlannedPayload
{
    public string from;
    public string to;
    public int legs;
    public long totalTurns;
    public int stops;
}

[Serializable]
public struct RouteEndedPayload
{
    public string reason;
    public string to;
}

[Serializable]
public struct AutoTravelStoppedPayload
{
    public string reason;
    public string city;
}

// 좌표는 히트맵에 충분한 1cm 단위로 줄여 행 크기를 낮춘다.
[Serializable]
public struct TelemetryPosition
{
    public float x;
    public float y;
    public float z;
}

// payload 생성의 단일 창. GameEvents 페이로드 → 분석 필드 대응을 여기 모아 이름 흩어지는 것을 막는다.
public static partial class TelemetryPayload
{
    const float CENTIMETERS_PER_METER = 100f;

    public static SessionPayload Session(string _reason)
    {
        var payload = new SessionPayload();
        // 6부터 작업대·화차 개조·화차 순서 행동, 작업대 보드 관측, transformed를 기록한다.
        payload.schemaVersion = 9;
        payload.reason = _reason ?? string.Empty;
        payload.appVersion = Application.version;
        payload.unityVersion = Application.unityVersion;
        payload.platform = Application.platform.ToString();
        payload.isEditor = Application.isEditor;
        payload.scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        return payload;
    }

    public static ScenePayload Scene(GameEvents.SceneInfo _info)
    {
        var payload = new ScenePayload();
        payload.scene = _info.scene;
        payload.loaded = _info.loaded;
        return payload;
    }

    public static UpgradePayload Upgrade(GameEvents.UpgradeInfo _info)
    {
        var payload = new UpgradePayload();
        payload.id = _info.id;
        return payload;
    }

    public static PanelPayload Panel(GameEvents.PanelInfo _info)
    {
        var payload = new PanelPayload();
        payload.panel = _info.panel;
        payload.open = _info.open;
        return payload;
    }

    public static WorkbenchReadyPayload WorkbenchReady(GameEvents.WorkbenchReadyInfo _info)
    {
        return new WorkbenchReadyPayload
        {
            actionId = _info.actionId,
            cityId = _info.cityId,
            outputCount = _info.outputCount,
            elapsedHours = _info.elapsedHours
        };
    }

    public static RouteStopChangedPayload RouteStopChanged(GameEvents.RouteStopChangedInfo _info)
    {
        return new RouteStopChangedPayload
        {
            city = _info.cityId,
            stop = _info.stop,
            to = _info.toCityId
        };
    }

    public static StationScreenPayload StationScreen(GameEvents.StationScreenInfo _info)
    {
        return new StationScreenPayload
        {
            screen = _info.screen ?? string.Empty
        };
    }

    public static PuzzleRumorPayload Rumor(GameEvents.TavernRumorInfo _info)
    {
        return new PuzzleRumorPayload
        {
            kind = _info.kind switch
            {
                PuzzleRumorKind.Specialty => "specialty",
                PuzzleRumorKind.RareDemand => "rare",
                PuzzleRumorKind.Action => "action",
                PuzzleRumorKind.Preference => "preference",
                PuzzleRumorKind.Wagon => "wagon",
                PuzzleRumorKind.StationType => "stationType",
                PuzzleRumorKind.Price => "price",
                _ => throw new ArgumentOutOfRangeException(nameof(_info), _info.kind, "알 수 없는 소문 종류입니다.")
            },
            targetCityId = _info.targetCityId,
            tag = _info.tag,
            itemId = _info.itemId,
            actionId = _info.actionId,
            wagonProductId = _info.wagonProductId,
            elapsedHours = _info.recordedHours
        };
    }

    public static EntityLinkClickedPayload EntityLink(GameEvents.EntityLinkInfo _info, string _action)
    {
        return new EntityLinkClickedPayload
        {
            kind = EntityLinkKindString(_info.kind),
            id = _info.id ?? string.Empty,
            action = _action ?? string.Empty
        };
    }

    public static RoutePlannedPayload RoutePlanned(GameEvents.RoutePlannedInfo _info)
    {
        return new RoutePlannedPayload
        {
            from = _info.fromCityId,
            to = _info.toCityId,
            legs = _info.legs,
            totalTurns = _info.totalTurns,
            stops = _info.stops
        };
    }

    public static RouteEndedPayload RouteEnded(GameEvents.RouteEndedInfo _info)
    {
        return new RouteEndedPayload
        {
            reason = _info.reason,
            to = _info.toCityId
        };
    }

    public static AutoTravelStoppedPayload AutoTravelStopped(GameEvents.AutoTravelStoppedInfo _info)
    {
        return new AutoTravelStoppedPayload
        {
            reason = _info.reason,
            city = _info.cityId
        };
    }

    static string EntityLinkKindString(EntityLinkKind _kind)
    {
        switch (_kind)
        {
            case EntityLinkKind.City:
                return "city";
            case EntityLinkKind.Item:
                return "item";
            case EntityLinkKind.Tag:
                return "tag";
            case EntityLinkKind.Quest:
                return "quest";
            case EntityLinkKind.Region:
                return "region";
            default:
                return _kind.ToString().ToLowerInvariant();
        }
    }

    public static TelemetryPosition Position(Vector3 _value)
    {
        var position = new TelemetryPosition();
        position.x = Quantize(_value.x);
        position.y = Quantize(_value.y);
        position.z = Quantize(_value.z);
        return position;
    }

    static float Quantize(float _value)
    {
        return Mathf.Round(_value * CENTIMETERS_PER_METER) / CENTIMETERS_PER_METER;
    }
}

// 한 줄의 형태. 분석 파일을 읽는 쪽은 이 필드만으로 해석한다(dataJson은 안쪽에 payload JSON 문자열).
[Serializable]
public sealed class TelemetryLine
{
    public string sessionId = string.Empty;
    public long sequence;
    public double time;
    public string timestampUtc = string.Empty;
    public string eventName = string.Empty;
    public string summaryId = string.Empty;
    public int revision;
    public string dataJson = string.Empty;
}
