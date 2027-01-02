using Content.Server.Electrocution;
using Content.Server.Lightning;
using Content.Server.Lightning.Components;
using Content.Shared._Fish.Zeus;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Electrocution;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Robust.Shared.Map;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Spawners;

namespace Content.Server._Fish.Zeus;

/// <summary>
/// Серверные действия имплантов Зевса: разряд, удар по точке и выстрел молнией.
/// </summary>
public sealed partial class ZeusLightningSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private LightningSystem _lightning = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly EntProtoId LightningPrototype = "FishLightningZeus";
    private static readonly EntProtoId AnchorPrototype = "FishLightningZeusAnchor";

    /// <summary>
    /// Базовый урон молнии, как у ванильного Electrified.
    /// </summary>
    private const float DefaultShockDamage = 7.5f;

    /// <summary>
    /// Длительность шока молнии в секундах, как у ванильного Electrified.
    /// </summary>
    private const float DefaultShockTime = 5f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ZeusLightningBurstActionEvent>(OnBurst);
        SubscribeLocalEvent<ZeusLightningStrikeActionEvent>(OnStrike);
        SubscribeLocalEvent<ZeusLightningBoltActionEvent>(OnBolt);
        SubscribeLocalEvent<ZeusLightningBoltComponent, StartCollideEvent>(OnBoltCollide);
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

    private void OnBoltCollide(Entity<ZeusLightningBoltComponent> bolt, ref StartCollideEvent args)
    {
        ApplyZeusShock(bolt.Owner, args.OtherEntity);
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
            if (!HasBeamDistance(user, target.Owner))
            {
                ApplyDirectLightningHit(user, target.Owner);
                shot = true;
                continue;
            }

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

        if (entity is { } target && target != user && Exists(target))
        {
            // Видимость проверяется по текущим координатам цели, сама цель не считается препятствием.
            var targetCoords = Transform(target).Coordinates;
            if (!_interaction.InRangeUnobstructed(user, targetCoords, range, predicate: uid => uid == target))
                return false;

            if (!HasBeamDistance(user, target))
            {
                ApplyDirectLightningHit(user, target);
                return true;
            }

            _lightning.ShootLightning(user, target, LightningPrototype);
            return true;
        }

        if (!_interaction.InRangeUnobstructed(user, coordinates, range))
            return false;

        if (!HasBeamDistance(user, coordinates))
            return false;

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

    /// <summary>
    /// Применяет удар молнии без луча, если цель стоит в той же точке, что и источник.
    /// </summary>
    private void ApplyDirectLightningHit(EntityUid user, EntityUid target)
    {
        ApplyZeusShock(user, target);

        var ev = new HitByLightningEvent(user, target);
        RaiseLocalEvent(target, ref ev);
    }

    /// <summary>
    /// Бьёт цель током с обходом изоляции и добивает урон, срезанный бронёй.
    /// </summary>
    private void ApplyZeusShock(EntityUid source, EntityUid target)
    {
        if (source == target || !Exists(target))
            return;

        var shockDamage = DefaultShockDamage;
        var shockTime = DefaultShockTime;
        if (TryComp<ElectrifiedComponent>(source, out var electrified))
        {
            shockDamage = electrified.ShockDamage;
            shockTime = electrified.ShockTime;
        }

        var damage = (int) shockDamage;
        var before = GetShockDamage(target);
        if (!_electrocution.TryDoElectrocution(
                target,
                source,
                damage,
                TimeSpan.FromSeconds(shockTime),
                true,
                ignoreInsulation: true))
        {
            return;
        }

        var applied = GetShockDamage(target) - before;
        var missing = damage - applied;
        if (missing <= 0f)
            return;

        var topUp = new DamageSpecifier();
        topUp.DamageDict["Shock"] = missing;
        _damageable.TryChangeDamage(
            target,
            topUp,
            ignoreResistances: true,
            origin: source,
            ignoreVariance: true);
    }

    /// <summary>
    /// Возвращает текущий урон Shock у цели.
    /// </summary>
    private float GetShockDamage(EntityUid target)
    {
        if (!TryComp<DamageableComponent>(target, out var damageable))
            return 0f;

        var damage = _damageable.GetPositiveDamage((target, damageable));
        return damage.DamageDict.TryGetValue("Shock", out var shock) ? shock.Float() : 0f;
    }

    /// <summary>
    /// Луч не создаётся при нулевом расстоянии между источником и целью.
    /// </summary>
    private bool HasBeamDistance(EntityUid user, EntityUid target)
    {
        var userPos = _transform.GetMapCoordinates(user);
        var targetPos = _transform.GetMapCoordinates(target);
        return userPos.MapId == targetPos.MapId &&
               (targetPos.Position - userPos.Position).LengthSquared() > 0f;
    }

    /// <summary>
    /// Луч не создаётся при нулевом расстоянии между источником и точкой.
    /// </summary>
    private bool HasBeamDistance(EntityUid user, EntityCoordinates coordinates)
    {
        var userPos = _transform.GetMapCoordinates(user);
        var targetPos = _transform.ToMapCoordinates(coordinates);
        return userPos.MapId == targetPos.MapId &&
               (targetPos.Position - userPos.Position).LengthSquared() > 0f;
    }
}
