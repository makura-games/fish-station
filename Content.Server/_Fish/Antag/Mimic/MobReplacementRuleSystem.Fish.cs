using Content.Server._Fish.Mimic;
using Content.Server._Fish.StationCentcomm;
using Content.Server.Antag.Mimic;
using Content.Server.Station.Systems;
using Content.Shared._Fish.Mimic;
using Content.Shared.Lock;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.VendingMachines.Components;
using Robust.Shared.Prototypes;

// Подавляем предупреждение, так как файл физически находится в другой папке
// ReSharper disable once CheckNamespace
namespace Content.Server.Antag;

public sealed partial class MobReplacementRuleSystem
{
    [Dependency] private FishCentcommCheckSystem _centcommCheck = default!;
    [Dependency] private SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private MimicSystem _mimic = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private EntityQuery<EntityStorageComponent> _entityStorageQuery = default!;
    [Dependency] private EntityQuery<MimicComponent> _mimicQuery = default!;

    /// <summary>
    /// Выбирает подходящие объекты на станциях (торговые автоматы и незапертые хранилища) и заменяет их на мимиков.
    /// </summary>
    private void StartedFish(MobReplacementRuleComponent component)
    {
        var candidates = new List<(EntityUid Entity, EntProtoId? ProtoId, string Name, string Desc)>();
        var seen = new HashSet<EntityUid>();

        CollectCandidates<VendingMachineComponent>(candidates, seen);
        CollectCandidates<EntityStorageComponent>(candidates, seen);

        if (candidates.Count == 0)
            return;

        _random.Shuffle(candidates);

        var minSpawns = Math.Max(0, component.MinSpawns);
        var maxSpawns = Math.Max(minSpawns, component.MaxSpawns);
        var targetCount = Math.Min(candidates.Count, _random.Next(minSpawns, maxSpawns + 1));

        var spawnedCount = 0;
        for (var i = 0; i < candidates.Count && spawnedCount < targetCount; i++)
        {
            var candidate = candidates[i];
            if (TerminatingOrDeleted(candidate.Entity)
                || _lock.IsLocked(candidate.Entity)
                || !_mimic.IsValidMimicTarget(candidate.Entity))
            {
                continue;
            }

            if (_entityStorageQuery.TryComp(candidate.Entity, out var storage))
            {
                _entityStorage.EmptyContents(candidate.Entity, storage);
                if (storage.Contents.ContainedEntities.Count > 0)
                    continue;
            }

            var spawnCoords = Transform(candidate.Entity).Coordinates;
            Del(candidate.Entity);

            var spawnProto = (spawnedCount == 0 && component.SpawnPrime) ? component.PrimeProto : component.Proto;
            var spawned = Spawn(spawnProto, spawnCoords);

            if (candidate.ProtoId != null && _mimicQuery.TryComp(spawned, out var mimic))
                _mimic.ApplyDisguise((spawned, mimic), candidate.ProtoId.Value, candidate.Name, candidate.Desc);

            spawnedCount++;
        }
    }

    /// <summary>
    /// Собирает подходящие цели заданного типа на активных станциях, исключая Центком.
    /// </summary>
    private void CollectCandidates<TComp>(
        List<(EntityUid Entity, EntProtoId? ProtoId, string Name, string Desc)> candidates,
        HashSet<EntityUid> seen)
        where TComp : IComponent
    {
        var query = AllEntityQuery<TComp, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var ent, out _, out var xform, out var meta))
        {
            if (xform.GridUid == null || _station.GetOwningStation(ent, xform) == null)
                continue;

            if (_centcommCheck.IsOnCentcomm(ent))
                continue;

            if (!_mimic.IsValidMimicTarget(ent))
                continue;

            if (!seen.Add(ent))
                continue;

            candidates.Add((ent, meta.EntityPrototype?.ID, meta.EntityName, meta.EntityDescription));
        }
    }
}
