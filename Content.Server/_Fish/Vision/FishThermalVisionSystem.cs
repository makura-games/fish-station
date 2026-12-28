using Content.Shared._Fish.Vision;
using Content.Shared.Temperature.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Fish.Vision;

/// <summary>Samples nearby entity temperatures without sending contacts or expanding visibility.</summary>
public sealed partial class FishThermalVisionSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityQuery<FishThermalVisionComponent> _visionQuery = default!;
    [Dependency] private EntityQuery<FishThermalSignatureComponent> _signatureQuery = default!;

    private static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(0.4);
    private const float MaxRange = 24f;

    private readonly HashSet<Entity<TemperatureComponent>> _candidates = new();
    private readonly HashSet<EntityUid> _sampled = new();
    private readonly HashSet<EntityUid> _dirtiedThisPass = new();
    private readonly HashSet<EntityUid> _activeViewers = new();
    private readonly List<EntityUid> _staleViewers = new();
    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _viewerTargets = new();
    private HashSet<EntityUid> _currentViewerTargets = new();
    private TimeSpan _nextSample;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TemperatureComponent, ComponentShutdown>(OnTemperatureShutdown);
        SubscribeLocalEvent<FishThermalVisionComponent, ComponentShutdown>(OnVisionShutdown);
        SubscribeLocalEvent<FishThermalVisionComponent, PlayerAttachedEvent>(OnViewerAttached);
        SubscribeLocalEvent<FishThermalVisionComponent, PlayerDetachedEvent>(OnViewerDetached);
        SubscribeLocalEvent<FishThermalSignatureComponent, ComponentGetStateAttemptEvent>(OnGetStateAttempt);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _candidates.Clear();
        _sampled.Clear();
        _dirtiedThisPass.Clear();
        _activeViewers.Clear();
        _staleViewers.Clear();
        _viewerTargets.Clear();
        _currentViewerTargets.Clear();
    }

    private void OnTemperatureShutdown(Entity<TemperatureComponent> ent, ref ComponentShutdown args)
    {
        RemCompDeferred<FishThermalSignatureComponent>(ent);
    }

    private void OnVisionShutdown(Entity<FishThermalVisionComponent> ent, ref ComponentShutdown args)
    {
        _viewerTargets.Remove(ent.Owner);
    }

    private void OnViewerAttached(Entity<FishThermalVisionComponent> ent, ref PlayerAttachedEvent args)
    {
        _viewerTargets.Remove(ent.Owner);
    }

    private void OnViewerDetached(Entity<FishThermalVisionComponent> ent, ref PlayerDetachedEvent args)
    {
        _viewerTargets.Remove(ent.Owner);
    }

    private void OnGetStateAttempt(Entity<FishThermalSignatureComponent> ent, ref ComponentGetStateAttemptEvent args)
    {
        if (args.Player != null && !CanReceiveTemperature(ent, args.Player))
            args.Cancelled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextSample)
            return;

        _nextSample = _timing.CurTime + SampleInterval;
        _sampled.Clear();
        _dirtiedThisPass.Clear();
        _activeViewers.Clear();

        var viewers = EntityQueryEnumerator<FishThermalVisionComponent, ActorComponent>();
        while (viewers.MoveNext(out var uid, out var vision, out var actor))
        {
            if (actor.PlayerSession.AttachedEntity != uid ||
                !float.IsFinite(vision.Range) || vision.Range <= 0f)
                continue;

            _activeViewers.Add(uid);
            if (!_viewerTargets.TryGetValue(uid, out var previousTargets))
            {
                previousTargets = new HashSet<EntityUid>();
                _viewerTargets[uid] = previousTargets;
            }

            _currentViewerTargets.Clear();
            _candidates.Clear();
            _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(uid), Math.Min(vision.Range, MaxRange),
                _candidates, LookupFlags.Uncontained);

            foreach (var candidate in _candidates)
            {
                if (_container.IsEntityInContainer(candidate) || TerminatingOrDeleted(candidate))
                    continue;

                var rawTemp = candidate.Comp.Temperature;
                if (!float.IsFinite(rawTemp) || rawTemp < 0f)
                {
                    if (_signatureQuery.HasComp(candidate))
                        RemCompDeferred<FishThermalSignatureComponent>(candidate);
                    continue;
                }

                _currentViewerTargets.Add(candidate);
                var newlyVisible = !previousTargets.Contains(candidate);

                if (_sampled.Add(candidate))
                {
                    // PVS ограничивает видимость сущности; право получать температуру проверяется отдельно.
                    var value = MathF.Round(rawTemp);
                    var isNew = !_signatureQuery.TryComp(candidate, out var signature);
                    if (isNew)
                        signature = AddComp<FishThermalSignatureComponent>(candidate);

                    var tempChanged = isNew || signature!.Temperature != value;
                    signature!.Temperature = value;

                    if ((tempChanged || newlyVisible) && _dirtiedThisPass.Add(candidate))
                        Dirty(candidate, signature);
                }
                else if (newlyVisible && _dirtiedThisPass.Add(candidate) && _signatureQuery.TryComp(candidate, out var signature))
                {
                    // Новый зритель включил термалы или вошёл в радиус — ему нужна даже неизменная температура.
                    Dirty(candidate, signature);
                }
            }

            _viewerTargets[uid] = _currentViewerTargets;
            _currentViewerTargets = previousTargets;
        }

        _staleViewers.Clear();
        foreach (var viewer in _viewerTargets.Keys)
        {
            if (!_activeViewers.Contains(viewer))
                _staleViewers.Add(viewer);
        }

        foreach (var viewer in _staleViewers)
        {
            _viewerTargets.Remove(viewer);
        }

        var signatures = EntityQueryEnumerator<FishThermalSignatureComponent>();
        while (signatures.MoveNext(out var uid, out _))
        {
            if (!_sampled.Contains(uid))
                RemCompDeferred<FishThermalSignatureComponent>(uid);
        }
    }

    /// <summary>Checks live recipient eligibility independently of the target's PVS visibility.</summary>
    private bool CanReceiveTemperature(EntityUid target, ICommonSession session)
    {
        if (session.AttachedEntity is not { } viewer || TerminatingOrDeleted(viewer) ||
            !_visionQuery.TryComp(viewer, out var vision) ||
            !float.IsFinite(vision.Range) || vision.Range <= 0f || _container.IsEntityInContainer(target))
            return false;

        var origin = _transform.GetMapCoordinates(viewer);
        var contact = _transform.GetMapCoordinates(target);
        var range = Math.Min(vision.Range, MaxRange);
        return origin.MapId == contact.MapId && (origin.Position - contact.Position).LengthSquared() <= range * range;
    }
}
