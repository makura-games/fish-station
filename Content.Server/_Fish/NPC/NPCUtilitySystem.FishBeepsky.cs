// Необходимо поскольку этот partial класс расширяет ванильный тип и должен сохранять исходный namespace несмотря на расположение файла в _Fish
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
    [Dependency] private SharedStationSystem _stationSystem = default!;
    [Dependency] private MindShieldSystem _mindShield = default!;
    [Dependency] private EmagSystem _emag = default!;

    /// <summary>
    /// Fish: допустимая цель Бипски. В обычном режиме — враждебные фракции мобов
    /// и люди в розыске СБ (Wanted); после EMAG дополнительно — люди с МШ
    /// (работающий имплант защиты разума, не фейковый).
    /// </summary>
        /// <summary>
    /// Fish: допустимая цель Бипски. В обычном режиме — враждебные фракции мобов
    /// и люди в розыске СБ (Wanted); после EMAG дополнительно — люди с МШ
    /// (работающий имплант защиты разума, не фейковый).
    /// </summary>
    private bool IsFishBeepskyTarget(EntityUid owner, EntityUid target)
    {
        if (!HasComp<FishBeepskyComponent>(owner) || target == owner)
            return false;

        // Fish: Режим ЭМАГ: допустимы только люди с действующим имплантом защиты разума (МШ).
        if (_emag.CheckFlag(owner, EmagType.Interaction))
        {
            _mindShield.GetMindshieldStatus(target, out var isMindshielded, out _);
            return isMindshielded;
        }

        // Fish: Враждебные станции мобы: фракция цели враждебна владельцу, но своих не трогаем.
        if (TryComp<NpcFactionMemberComponent>(target, out var targetFaction) &&
            !_npcFaction.IsEntityFriendly(owner, target))
        {
            foreach (var faction in targetFaction.Factions)
            {
                if (_npcFaction.IsFactionHostile(faction, owner))
                    return true;
            }
        }

        // Fish: Люди в розыске СБ / помеченные как враждебные через консоль криминальных записей.
        if (IsFishBeepskyCriminalTarget(target))
            return true;

        return false;
    }

    /// <summary>
    /// Fish: поиск криминальной записи по имени — тот же путь, что и у иконки розыска
    /// (SharedCriminalRecordsConsoleSystem.CheckNewIdentity): ключ записи хранится на ID/PDA,
    /// а не на самой сущности, поэтому сверяемся по имени в записях станции.
    /// </summary>
    private bool IsFishBeepskyCriminalTarget(EntityUid target)
    {
        var name = Identity.Name(target, EntityManager);
        if (string.IsNullOrEmpty(name))
            return false;

        var station = _stationSystem.GetStationInMap(Transform(target).MapID);
        if (station == null)
            return false;

        if (_stationRecords.GetRecordByName(station.Value, name) is not { } id)
            return false;

        return _stationRecords.TryGetRecord<CriminalRecord>(new StationRecordKey(id, station.Value), out var record)
            && record.Status is SecurityStatus.Wanted or SecurityStatus.Hostile;
    }
}
