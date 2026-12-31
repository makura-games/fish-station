using Content.Server.GameTicking;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Station.Systems;
using Content.Shared._Fish.GhostRoles.Components;
using Content.Shared.Ghost;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.GhostRoles;

/// <summary>
/// Спавнит персонажа игрока из профиля при взятии ghost role через <see cref="GhostRoleProfileSpawnerComponent"/>.
/// </summary>
public sealed partial class GhostRoleProfileSpawnerSystem : EntitySystem
{
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private GhostRoleSystem _ghostRole = default!;
    [Dependency] private SharedMindSystem _mindSystem = default!;
    [Dependency] private NpcFactionSystem _npcFaction = default!;
    [Dependency] private StationSpawningSystem _stationSpawning = default!;
    [Dependency] private StationSystem _stations = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GhostRoleProfileSpawnerComponent, TakeGhostRoleEvent>(OnTakeRole);
    }

    private void OnTakeRole(Entity<GhostRoleProfileSpawnerComponent> ent, ref TakeGhostRoleEvent args)
    {
        if (args.TookRole)
            return;

        if (!TryComp(ent, out GhostRoleComponent? ghostRole) || !CanTakeGhost(ent, ghostRole))
        {
            args.TookRole = false;
            return;
        }

        var profile = _gameTicker.GetPlayerProfile(args.Player);
        var coords = Transform(ent).Coordinates;
        var station = _stations.GetOwningStation(ent);

        EntityUid mob;
        if (ent.Comp.Prototype is { } customProto)
        {
            if (profile is HumanoidCharacterProfile humanoidProfile)
            {
                profile = humanoidProfile.WithSpecies("Human");
            }
            mob = Spawn(customProto, coords);
            _stationSpawning.SpawnPlayerMob(coords, null, profile, station, mob);
        }
        else
        {
            // КПБ и прочие расы с ExcludeFromRandomSpecies не должны появляться на ролях призраков.
            if (profile is HumanoidCharacterProfile humanoidProfile &&
                _prototypes.TryIndex<SpeciesPrototype>(humanoidProfile.Species, out var speciesProto) &&
                speciesProto.ExcludeFromRandomSpecies)
            {
                profile = HumanoidCharacterProfile.Random();
            }

            mob = _stationSpawning.SpawnPlayerMob(coords, null, profile, station);
        }

        // Fish: экипировка через startingGear (Sunrise), а не Loadout MapInit на мобе
        if (ent.Comp.StartingGear is { } gearId &&
            _prototypes.TryIndex(gearId, out StartingGearPrototype? gear))
        {
            _stationSpawning.EquipStartingGear(mob, gear, raiseEvent: true);
        }

        _transform.AttachToGridOrMap(mob);

        // Префикс роли нужен PlanetWar («Ополченец Имя»); ивентовый спавнер оставляет имя профиля.
        if (ent.Comp.PrependRoleName)
        {
            var roleName = Loc.GetString(ghostRole.RoleName);
            var oldName = Name(mob);
            var newName = $"{roleName} {oldName}";
            _metaData.SetEntityName(mob, newName);
        }

        if (ent.Comp.Factions.Count > 0)
            _npcFaction.AddFactions((mob, null), ent.Comp.Factions);

        var spawnedEvent = new GhostRoleSpawnerUsedEvent(ent, mob);
        RaiseLocalEvent(mob, ref spawnedEvent);

        if (ghostRole.MakeSentient)
            _mindSystem.MakeSentient(mob, ghostRole.AllowMovement, ghostRole.AllowSpeech);

        EnsureComp<MindContainerComponent>(mob);

        _ghostRole.GhostRoleInternalCreateMindAndTransfer(args.Player, ent, mob, ghostRole);
        _ghostRole.UnregisterGhostRole((ent, ghostRole));
        QueueDel(ent);

        args.TookRole = true;
    }

    private bool CanTakeGhost(EntityUid uid, GhostRoleComponent component)
    {
        return !component.Taken && !MetaData(uid).EntityPaused;
    }
}
