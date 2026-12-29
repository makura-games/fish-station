using Content.Server.Lightning;
using Content.Server.Lightning.Components;
using Content.Shared._Fish.Zeus;
using Content.Shared.Interaction;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Spawners;

namespace Content.Server._Fish.Zeus;

/// <summary>
/// Серверные действия имплантов Зевса: разряд, удар по точке и выстрел молнией.
/// </summary>
public sealed partial class ZeusLightningSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private LightningSystem _lightning = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly EntProtoId LightningPrototype = "FishLightningZeus";
    private static readonly EntProtoId AnchorPrototype = "FishLightningZeusAnchor";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ZeusLightningBurstActionEvent>(OnBurst);
        SubscribeLocalEvent<ZeusLightningStrikeActionEvent>(OnStrike);
        SubscribeLocalEvent<ZeusLightningBoltActionEvent>(OnBolt);
    }

    private void OnBurst(ZeusLightningBurstActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryBurst(args.Performer))
            return;

        args.Handled = true;
    }

    private void OnStrike(ZeusLightningStrikeActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryStrikeAt(args.Performer, args.Target, args.Entity, range: 12f))
            return;

        args.Handled = true;
    }

    private void OnBolt(ZeusLightningBoltActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryStrikeAt(args.Performer, args.Target, args.Entity, range: 8f))
            return;

        args.Handled = true;
    }

    /// <summary>
    /// Бьёт молниями по целям вокруг пользователя в радиусе 5 тайлов, как шар Теслы.
    /// </summary>
    public bool TryBurst(EntityUid user)
    {
        if (!CanStrike(user))
            return false;

        var coords = _transform.GetMapCoordinates(user);
        var targets = new List<Entity<LightningTargetComponent>>();
        foreach (var target in _lookup.GetEntitiesInRange<LightningTargetComponent>(coords, 5f))
        {
            if (target.Owner == user)
                continue;

            targets.Add(target);
        }

        _random.Shuffle(targets);

        var shot = false;
        foreach (var target in targets)
        {
            _lightning.ShootLightning(user, target.Owner, LightningPrototype);
            shot = true;
        }

        return shot || targets.Count == 0;
    }

    /// <summary>
    /// Бьёт молнией по сущности или по точке мира.
    /// </summary>
    public bool TryStrikeAt(EntityUid user, EntityCoordinates coordinates, EntityUid? entity, float range)
    {
        if (!CanStrike(user))
            return false;

        if (!_interaction.InRangeUnobstructed(user, coordinates, range))
            return false;

        if (entity is { } target && target != user && Exists(target))
        {
            _lightning.ShootLightning(user, target, LightningPrototype);
            return true;
        }

        var anchor = Spawn(AnchorPrototype, coordinates);
        EnsureComp<TimedDespawnComponent>(anchor).Lifetime = 3.5f;
        _lightning.ShootLightning(user, anchor, LightningPrototype);
        return true;
    }

    /// <summary>
    /// Действие доступно, пока пользователь существует.
    /// </summary>
    public bool CanStrike(EntityUid user)
    {
        return Exists(user) && !TerminatingOrDeleted(user);
    }
}
