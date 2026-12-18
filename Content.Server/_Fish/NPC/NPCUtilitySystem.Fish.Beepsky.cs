#pragma warning disable IDE0130 // Namespace does not match folder structure
using Content.Shared._Fish.Silicons.Bots.Components;
using Content.Shared.CriminalRecords;
using Content.Shared.Emag.Systems;
using Content.Shared.IdentityManagement;
using Content.Shared.Mindshield;
using Content.Shared.NPC.Components;
using Content.Shared.Security;
using Content.Shared.Station;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Systems;

namespace Content.Server.NPC.Systems;

public sealed partial class NPCUtilitySystem
{
    [Dependency] private StationRecordsSystem _stationRecords = default!;
    [Dependency] private SharedStationSystem _station = default!;
    [Dependency] private MindShieldSystem _mindShield = default!;
    [Dependency] private EmagSystem _emag = default!;

    private EntityQuery<FishBeepskyComponent> _beepskyQuery;
    private EntityQuery<NpcFactionMemberComponent> _factionMemberQuery;
    private bool _fishBeepskyQueriesInitialized;

    private void EnsureFishBeepskyQueries()
    {
        if (_fishBeepskyQueriesInitialized)
            return;

        _beepskyQuery = GetEntityQuery<FishBeepskyComponent>();
        _factionMemberQuery = GetEntityQuery<NpcFactionMemberComponent>();
        _fishBeepskyQueriesInitialized = true;
    }

    /// <summary>
    /// Fish: Проверяет цель для Бипски. В обычном режиме — враждебные фракции NanoTrasen или люди с розыском Wanted/Hostile;
    /// после EMAG преследует только людей с майндшилдом (не).
    /// </summary>
    private bool IsFishBeepskyTarget(EntityUid owner, EntityUid target)
    {
        EnsureFishBeepskyQueries();

        if (!_beepskyQuery.HasComp(owner) || target == owner)
            return false;

        // Fish-edit: После EMAG цель только с имплантом защиты разума.
        if (_emag.CheckFlag(owner, EmagType.Interaction))
        {
            _mindShield.GetMindshieldStatus(target, out var isMindshielded, out _);
            return isMindshielded;
        }

        // Fish-edit: Враждебные станции мобы по фракции NanoTrasen.
        if (_factionMemberQuery.TryComp(target, out var npcFactionMember) &&
            !_npcFaction.IsEntityFriendly(owner, target))
        {
            foreach (var faction in npcFactionMember.Factions)
            {
                if (_npcFaction.IsFactionHostile(faction, owner))
                    return true;
            }
        }

        // Fish-edit: Розыск Wanted/Hostile по криминальной записи.
        if (IsFishBeepskyCriminalTarget(target))
            return true;

        return false;
    }

    /// <summary>
    /// Fish: Ищет криминальную запись цели по той же логике, что и консоль розыска
    /// (SharedCriminalRecordsConsoleSystem.CheckNewIdentity): сначала запись найдена по ID/PDA,
    /// а при его отсутствии — по имени сущности, которое нужно получить через Identity.
    /// </summary>
    private bool IsFishBeepskyCriminalTarget(EntityUid target)
    {
        var name = Identity.Name(target, EntityManager);
        if (string.IsNullOrEmpty(name))
            return false;

        var station = _station.GetStationInMap(Transform(target).MapID);
        if (station == null)
            return false;

        if (_stationRecords.GetRecordByName(station.Value, name) is not { } id)
            return false;

        return _stationRecords.TryGetRecord<CriminalRecord>(new StationRecordKey(id, station.Value), out var record)
            && record.Status is SecurityStatus.Wanted or SecurityStatus.Hostile;
    }
}
