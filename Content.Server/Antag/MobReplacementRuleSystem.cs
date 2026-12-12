using Content.Server._Fish.Mimic;
using Content.Server.Antag.Mimic;
using Content.Server.GameTicking.Rules;
using Content.Server.Station.Systems;
using Content.Shared._Fish.Mimic;
using Content.Shared.GameTicking.Components;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.VendingMachines.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Antag;

public sealed partial class MobReplacementRuleSystem : GameRuleSystem<MobReplacementRuleComponent>
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private MimicSystem _mimic = default!;
    [Dependency] private StationSystem _station = default!;

    protected override void Started(EntityUid uid, MobReplacementRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);

        var candidates = new List<(EntityUid Entity, EntityCoordinates Coordinates, EntProtoId? ProtoId, string Name, string Desc)>();

        CollectCandidates<VendingMachineComponent>(candidates);
        CollectCandidates<EntityStorageComponent>(candidates);

        if (candidates.Count == 0)
            return;

        _random.Shuffle(candidates);

        var targetCount = Math.Min(candidates.Count, _random.Next(component.MinSpawns, component.MaxSpawns + 1));

        var spawnedCount = 0;
        for (var i = 0; i < candidates.Count && spawnedCount < targetCount; i++)
        {
            var candidate = candidates[i];
            if (TerminatingOrDeleted(candidate.Entity))
                continue;

            if (TryComp<EntityStorageComponent>(candidate.Entity, out var storage))
            {
                _entityStorage.EmptyContents(candidate.Entity, storage);
                if (storage.Contents.ContainedEntities.Count > 0)
                    continue;
            }

            var spawnCoords = Transform(candidate.Entity).Coordinates;
            Del(candidate.Entity);

            var spawnProto = (spawnedCount == 0 && component.SpawnPrime) ? component.PrimeProto : component.Proto;
            var spawned = Spawn(spawnProto, spawnCoords);

            if (candidate.ProtoId != null && TryComp<MimicComponent>(spawned, out var mimic))
                _mimic.ApplyDisguise((spawned, mimic), candidate.ProtoId.Value, candidate.Name, candidate.Desc);

            spawnedCount++;
        }
    }

    private void CollectCandidates<TComp>(
        List<(EntityUid Entity, EntityCoordinates Coordinates, EntProtoId? ProtoId, string Name, string Desc)> candidates)
        where TComp : IComponent
    {
        var query = AllEntityQuery<TComp, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var ent, out _, out var xform, out var meta))
        {
            if (xform.GridUid == null || _station.GetOwningStation(ent, xform) == null)
                continue;

            if (!_mimic.IsValidMimicTarget(ent))
                continue;

            candidates.Add((ent, xform.Coordinates, meta.EntityPrototype?.ID, meta.EntityName, meta.EntityDescription));
        }
    }
}
