using System.Numerics;
using Content.Server.Construction.Components;
using Content.Server.NameIdentifier;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Power.Components;
using Content.Server.Storage.Components;
using Content.Shared._Fish.Mimic;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Burial.Components;
using Content.Shared.CardboardBox.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DeviceLinking;
using Content.Shared.Doors.Components;
using Content.Shared.Electrocution;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Lock;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Morgue.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.NameIdentifier;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Tools.Systems;
using Content.Shared.Vehicle.Components;
using Content.Shared.VendingMachines.Components;
using Content.Shared.Wall;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Xenoarchaeology.Equipment.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Fish.Mimic;

/// <summary>
/// Серверная логика мимиков: спящая засада, прыжок с оглушением, маскировка и размножение Прайм-мимика.
/// </summary>
public sealed partial class MimicSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private ThrownItemSystem _thrown = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WeldableSystem _weldable = default!;
    [Dependency] private EntityQuery<ActionComponent> _actionQuery = default!;
    [Dependency] private EntityQuery<ActorComponent> _actorQuery = default!;
    [Dependency] private EntityQuery<AirlockComponent> _airlockQuery = default!;
    [Dependency] private EntityQuery<ApcPowerReceiverComponent> _apcPowerQuery = default!;
    [Dependency] private EntityQuery<BluespaceLockerComponent> _bluespaceLockerQuery = default!;
    [Dependency] private EntityQuery<CardboardBoxComponent> _cardboardBoxQuery = default!;
    [Dependency] private EntityQuery<CrematoriumComponent> _crematoriumQuery = default!;
    [Dependency] private EntityQuery<CursedEntityStorageComponent> _cursedEntityStorageQuery = default!;
    [Dependency] private EntityQuery<DeviceLinkSinkComponent> _deviceLinkSinkQuery = default!;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;
    [Dependency] private EntityQuery<ElectrifiedComponent> _electrifiedQuery = default!;
    [Dependency] private EntityQuery<EntityStorageComponent> _entityStorageQuery = default!;
    [Dependency] private EntityQuery<GraveComponent> _graveQuery = default!;
    [Dependency] private EntityQuery<HTNComponent> _htnQuery = default!;
    [Dependency] private EntityQuery<ItemComponent> _itemQuery = default!;
    [Dependency] private EntityQuery<MachineComponent> _machineQuery = default!;
    [Dependency] private EntityQuery<MimicComponent> _mimicQuery = default!;
    [Dependency] private EntityQuery<MindContainerComponent> _mindContainerQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<MorgueComponent> _morgueQuery = default!;
    [Dependency] private EntityQuery<PullableComponent> _pullableQuery = default!;
    [Dependency] private EntityQuery<SuppressArtifactContainerComponent> _suppressArtifactQuery = default!;
    [Dependency] private EntityQuery<ThrownItemComponent> _thrownItemQuery = default!;
    [Dependency] private EntityQuery<VehicleComponent> _vehicleQuery = default!;
    [Dependency] private EntityQuery<VendingMachineComponent> _vendingQuery = default!;
    [Dependency] private EntityQuery<WallMountComponent> _wallMountQuery = default!;

    private const float DisguiseRange = 3f;
    private static readonly ProtoId<HTNCompoundPrototype> HostileTask = "SimpleHostileCompound";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MimicComponent, MapInitEvent>(OnMapInit, after: [typeof(NPCSystem), typeof(HTNSystem), typeof(NameIdentifierSystem)]);
        SubscribeLocalEvent<MimicComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MimicComponent, PlayerDetachedEvent>(OnPlayerDetached, after: [typeof(NPCSystem), typeof(HTNSystem)]);
        SubscribeLocalEvent<MimicComponent, MobStateChangedEvent>(OnMobStateChanged, after: [typeof(NPCSystem), typeof(HTNSystem)]);

        SubscribeLocalEvent<MimicComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<MimicComponent, ActivateInWorldEvent>(OnActivateInWorld);
        SubscribeLocalEvent<MimicComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<MimicComponent, AttackedEvent>(OnAttacked);
        SubscribeLocalEvent<MimicComponent, DamageDealtEvent>(OnDamageDealt);
        SubscribeLocalEvent<MimicComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<MimicComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<MimicComponent, PullStartedMessage>(OnPullStarted);

        SubscribeLocalEvent<MimicComponent, MimicJumpActionEvent>(OnJump);
        SubscribeLocalEvent<MimicComponent, MimicDisguiseActionEvent>(OnDisguise);
        SubscribeLocalEvent<MimicComponent, MimicReproduceActionEvent>(OnReproduce);
        SubscribeLocalEvent<MimicComponent, ThrowDoHitEvent>(OnThrowDoHit);
        SubscribeLocalEvent<MimicComponent, StopThrowEvent>(OnStopThrow);
    }

    private void OnMapInit(Entity<MimicComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.JumpAction != null)
            _actions.AddAction(ent, ref ent.Comp.JumpActionEntity, ent.Comp.JumpAction);

        if (ent.Comp.DisguiseAction != null)
            _actions.AddAction(ent, ref ent.Comp.DisguiseActionEntity, ent.Comp.DisguiseAction);

        if (ent.Comp.ReproduceAction != null)
            _actions.AddAction(ent, ref ent.Comp.ReproduceActionEntity, ent.Comp.ReproduceAction);

        if (ent.Comp.DisguiseProto is { } protoId)
            ApplyDisguise(ent, protoId);

        if (ent.Comp.IsDormant)
            SleepMimicAi(ent);

        Dirty(ent);
    }

    private void OnShutdown(Entity<MimicComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.JumpActionEntity);
        _actions.RemoveAction(ent.Owner, ent.Comp.DisguiseActionEntity);
        _actions.RemoveAction(ent.Owner, ent.Comp.ReproduceActionEntity);
    }

    private void OnPlayerDetached(Entity<MimicComponent> ent, ref PlayerDetachedEvent args)
    {
        if (ent.Comp.IsDormant || _mobState.IsIncapacitated(ent))
        {
            SleepMimicAi(ent);
            return;
        }

        if (_mindContainerQuery.TryComp(ent, out var mind) && mind.HasMind)
            return;

        WakeMimicAi(ent);
    }

    private void OnMobStateChanged(Entity<MimicComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            return;

        if (_actorQuery.HasComp(ent))
            return;

        // NPCSystem.OnMobStateChange уже отработал до нас и мог включить ActiveNPCComponent.
        if (ent.Comp.IsDormant || (_mindContainerQuery.TryComp(ent, out var mind) && mind.HasMind))
        {
            SleepMimicAi(ent);
            return;
        }

        WakeMimicAi(ent);
    }

    private void OnInteractHand(Entity<MimicComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryAmbush(ent.AsNullable(), args.User))
            args.Handled = true;
    }

    private void OnActivateInWorld(Entity<MimicComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled)
            return;

        if (TryAmbush(ent.AsNullable(), args.User))
            args.Handled = true;
    }

    private void OnInteractUsing(Entity<MimicComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryAmbush(ent.AsNullable(), args.User))
            args.Handled = true;
    }

    private void OnAttacked(Entity<MimicComponent> ent, ref AttackedEvent args)
    {
        TryAmbush(ent.AsNullable(), args.User);
    }

    private void OnDamageDealt(Entity<MimicComponent> ent, ref DamageDealtEvent args)
    {
        if (!ent.Comp.IsDormant || !args.Damage.AnyPositive() || _mobState.IsIncapacitated(ent))
            return;

        if (args.Origin is not { } origin || origin == ent.Owner)
        {
            WakeUp(ent);
            return;
        }

        TryAmbush(ent.AsNullable(), origin, requireJumpInRange: true);
    }

    private void OnMeleeHit(Entity<MimicComponent> ent, ref MeleeHitEvent args)
    {
        if (!ent.Comp.IsDormant || !args.IsHit || args.HitEntities.Count == 0)
            return;

        WakeUp(ent);
    }

    private void OnMove(Entity<MimicComponent> ent, ref MoveEvent args)
    {
        if (!ent.Comp.IsDormant
            || !_actorQuery.HasComp(ent)
            || _mobState.IsIncapacitated(ent)
            || _thrownItemQuery.HasComp(ent)
            || _container.IsEntityInContainer(ent))
        {
            return;
        }

        if (args.OldPosition.EntityId != args.NewPosition.EntityId)
            return;

        if ((args.NewPosition.Position - args.OldPosition.Position).LengthSquared() <= 0.0001f)
            return;

        if (_pullableQuery.TryComp(ent, out var pullable) && pullable.BeingPulled)
            return;

        // Игрок на мимике сам сдвинулся с места — снимаем режим засады, чтобы не перехватывать чужие взаимодействия на бегу.
        WakeUp(ent);
    }

    private void OnPullStarted(Entity<MimicComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid != ent.Owner || !CanAmbush(ent.AsNullable(), args.PullerUid))
            return;

        if (_pullableQuery.TryComp(ent, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(ent, pullable);

        TryAmbush(ent.AsNullable(), args.PullerUid);
    }

    private void OnJump(Entity<MimicComponent> ent, ref MimicJumpActionEvent args)
    {
        if (args.Handled)
            return;

        var targetCoords = _transform.ToMapCoordinates(args.Target);
        if (TryJump(ent.AsNullable(), targetCoords))
            args.Handled = true;
    }

    private void OnDisguise(Entity<MimicComponent> ent, ref MimicDisguiseActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryDisguise(ent.AsNullable(), args.Target, args.Performer))
            args.Handled = true;
    }

    private void OnReproduce(Entity<MimicComponent> ent, ref MimicReproduceActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryReproduce(ent.AsNullable(), args.Performer))
            args.Handled = true;
    }

    private void OnThrowDoHit(Entity<MimicComponent> ent, ref ThrowDoHitEvent args)
    {
        if (ent.Comp.PounceHitConsumed
            || _mobState.IsIncapacitated(ent)
            || args.Target == ent.Owner
            || _mimicQuery.HasComp(args.Target)
            || !_mobState.IsAlive(args.Target))
        {
            return;
        }

        ent.Comp.PounceHitConsumed = true;
        _stun.TryAddParalyzeDuration(args.Target, ent.Comp.ParalyzeTime);
        _damageable.TryChangeDamage(args.Target, ent.Comp.ThrowDamage, origin: args.Thrown);
        _thrown.StopThrow(ent, args.Component);
        _physics.SetLinearVelocity(ent, Vector2.Zero);
    }

    private void OnStopThrow(Entity<MimicComponent> ent, ref StopThrowEvent args)
    {
        ent.Comp.PounceHitConsumed = true;
    }

    /// <summary>
    /// Пробуждает спящего мимика и переводит его ИИ на агрессивную задачу.
    /// </summary>
    public void WakeUp(Entity<MimicComponent> ent)
    {
        if (!ent.Comp.IsDormant)
            return;

        ent.Comp.IsDormant = false;
        Dirty(ent);

        WakeMimicAi(ent);
    }

    /// <summary>
    /// Пытается запустить засаду спящего мимика против указанной цели.
    /// </summary>
    public bool TryAmbush(Entity<MimicComponent?> ent, EntityUid target, bool requireJumpInRange = false)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (!CanAmbush(ent, target))
            return false;

        DoAmbush((ent.Owner, ent.Comp), target, requireJumpInRange);
        return true;
    }

    /// <summary>
    /// Проверяет, может ли спящий мимик сработать в засаде против указанной цели.
    /// </summary>
    public bool CanAmbush(Entity<MimicComponent?> ent, EntityUid target)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        return ent.Comp.IsDormant && target != ent.Owner && !_mobState.IsIncapacitated(ent);
    }

    /// <summary>
    /// Пробуждает мимика и при доступности совершает засадный прыжок на цель.
    /// </summary>
    public void DoAmbush(Entity<MimicComponent> ent, EntityUid target, bool requireJumpInRange = false)
    {
        WakeUp(ent);

        if (TerminatingOrDeleted(target))
            return;

        if (requireJumpInRange
            && !_interaction.InRangeUnobstructed(ent.Owner, target, range: ent.Comp.MaxJumpDistance))
        {
            return;
        }

        if (!IsJumpOnCooldown(ent) && TryJump(ent.AsNullable(), _transform.GetMapCoordinates(target)))
            _actions.StartUseDelay(ent.Comp.JumpActionEntity);
    }

    /// <summary>
    /// Пытается совершить прыжок мимика к указанным мировым координатам.
    /// </summary>
    public bool TryJump(Entity<MimicComponent?> ent, MapCoordinates targetCoords)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (!CanJump(ent, targetCoords, out var direction))
            return false;

        if (!DoJump((ent.Owner, ent.Comp), direction))
            return false;

        WakeUp((ent.Owner, ent.Comp));
        return true;
    }

    /// <summary>
    /// Проверяет, может ли мимик совершить прыжок к указанным мировым координатам.
    /// </summary>
    public bool CanJump(Entity<MimicComponent?> ent, MapCoordinates targetCoords, out Vector2 direction, bool quiet = false)
    {
        direction = Vector2.Zero;
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (_mobState.IsIncapacitated(ent) || _container.IsEntityInContainer(ent))
            return false;

        var origin = _transform.GetMapCoordinates(ent);
        if (targetCoords.MapId != origin.MapId)
            return false;

        direction = targetCoords.Position - origin.Position;
        if (direction.LengthSquared() < 0.0001f)
            return false;

        if (direction.Length() > ent.Comp.MaxJumpDistance)
            direction = direction.Normalized() * ent.Comp.MaxJumpDistance;

        return true;
    }

    /// <summary>
    /// Выполняет прыжок мимика вдоль заданного вектора направления.
    /// </summary>
    public bool DoJump(Entity<MimicComponent> ent, Vector2 direction)
    {
        ent.Comp.PounceHitConsumed = false;
        if (!_throwing.TryThrow(ent, direction, ent.Comp.JumpThrowSpeed, ent, pushbackRatio: 0f, doSpin: false))
        {
            ent.Comp.PounceHitConsumed = true;
            return false;
        }

        if (ent.Comp.AmbushSound != null)
            _audio.PlayPvs(ent.Comp.AmbushSound, ent);

        return true;
    }

    /// <summary>
    /// Пытается замаскировать Прайм-мимика под целевую сущность и перевести его в режим засады.
    /// </summary>
    public bool TryDisguise(Entity<MimicComponent?> ent, EntityUid target, EntityUid? popupTarget = null)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (!CanDisguise(ent, target, popupTarget))
            return false;

        DoDisguise((ent.Owner, ent.Comp), target, popupTarget);
        return true;
    }

    /// <summary>
    /// Проверяет, может ли Прайм-мимик замаскироваться под указанную сущность.
    /// </summary>
    public bool CanDisguise(Entity<MimicComponent?> ent, EntityUid target, EntityUid? popupTarget = null, bool quiet = false)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (!ent.Comp.IsPrime || _mobState.IsIncapacitated(ent) || _container.IsEntityInContainer(ent))
            return false;

        if (!IsValidMimicTarget(target)
            || MetaData(target).EntityPrototype == null
            || !_interaction.InRangeUnobstructed(ent.Owner, target, range: DisguiseRange))
        {
            if (!quiet && popupTarget != null)
                _popup.PopupEntity(Loc.GetString("mimic-disguise-invalid-target"), ent, popupTarget.Value, PopupType.SmallCaution);

            return false;
        }

        return true;
    }

    /// <summary>
    /// Применяет внешний вид цели к мимику и переводит его в спящий режим засады.
    /// </summary>
    public void DoDisguise(Entity<MimicComponent> ent, EntityUid target, EntityUid? popupTarget = null)
    {
        var meta = MetaData(target);
        if (meta.EntityPrototype is not { } proto)
            return;

        ApplyDisguise(ent, proto.ID, meta.EntityName, meta.EntityDescription);
        ent.Comp.IsDormant = true;
        Dirty(ent);
        SleepMimicAi(ent);

        if (popupTarget != null)
            _popup.PopupEntity(Loc.GetString("mimic-disguise-success", ("target", meta.EntityName)), ent, popupTarget.Value);
    }

    /// <summary>
    /// Пытается превратить ближайшее подходящее хранилище или торговый автомат в обычного мимика.
    /// </summary>
    public bool TryReproduce(Entity<MimicComponent?> ent, EntityUid? popupTarget = null)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (!CanReproduce(ent, out var candidates, popupTarget))
            return false;

        var chosen = _random.Pick(candidates);
        return DoReproduce((ent.Owner, ent.Comp), chosen, popupTarget);
    }

    /// <summary>
    /// Проверяет, может ли Прайм-мимик размножаться, и собирает список подходящих целей поблизости.
    /// </summary>
    public bool CanReproduce(Entity<MimicComponent?> ent, out List<EntityUid> candidates, EntityUid? popupTarget = null, bool quiet = false)
    {
        candidates = new List<EntityUid>();
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (!ent.Comp.IsPrime || _mobState.IsIncapacitated(ent) || _container.IsEntityInContainer(ent))
            return false;

        if (ent.Comp.ReproduceSpawnedCount >= ent.Comp.MaxReproduceCount)
        {
            if (!quiet && popupTarget != null)
                _popup.PopupEntity(Loc.GetString("mimic-reproduce-limit-reached"), ent, popupTarget.Value, PopupType.SmallCaution);

            return false;
        }

        var coords = Transform(ent).Coordinates;
        foreach (var candidate in _lookup.GetEntitiesInRange(coords, ent.Comp.ReproduceRadius))
        {
            if (candidate == ent.Owner)
                continue;

            if (!IsValidMimicTarget(candidate))
                continue;

            if (!CanEmptyStorageForReplacement(candidate))
                continue;

            if (!_interaction.InRangeUnobstructed(ent.Owner, candidate, range: ent.Comp.ReproduceRadius))
                continue;

            candidates.Add(candidate);
        }

        if (candidates.Count == 0)
        {
            if (!quiet && popupTarget != null)
                _popup.PopupEntity(Loc.GetString("mimic-reproduce-no-targets"), ent, popupTarget.Value, PopupType.SmallCaution);

            return false;
        }

        return true;
    }

    /// <summary>
    /// Заменяет выбранную сущность на обычного мимика под её видом, предварительно безопасно выгружая содержимое.
    /// </summary>
    public bool DoReproduce(Entity<MimicComponent> ent, EntityUid chosen, EntityUid? popupTarget = null)
    {
        if (!ent.Comp.IsPrime
            || _mobState.IsIncapacitated(ent)
            || _container.IsEntityInContainer(ent)
            || ent.Comp.ReproduceSpawnedCount >= ent.Comp.MaxReproduceCount)
        {
            return false;
        }

        if (!IsValidMimicTarget(chosen)
            || !_interaction.InRangeUnobstructed(ent.Owner, chosen, range: ent.Comp.ReproduceRadius))
        {
            return false;
        }

        var chosenMeta = MetaData(chosen);
        var chosenXform = Transform(chosen);
        var chosenCoords = chosenXform.Coordinates;
        var chosenRotation = chosenXform.LocalRotation;
        var chosenProtoId = chosenMeta.EntityPrototype?.ID;
        var chosenName = chosenMeta.EntityName;
        var chosenDesc = chosenMeta.EntityDescription;

        if (!TryEmptyStorageForReplacement(chosen))
            return false;

        Del(chosen);

        var child = Spawn(ent.Comp.SpawnedChildProto, chosenCoords);
        _transform.SetLocalRotation(child, chosenRotation);
        if (chosenProtoId != null && _mimicQuery.TryComp(child, out var childMimic))
            ApplyDisguise((child, childMimic), chosenProtoId, chosenName, chosenDesc);

        ent.Comp.ReproduceSpawnedCount++;
        if (popupTarget != null)
            _popup.PopupEntity(Loc.GetString("mimic-reproduce-success", ("target", chosenName)), ent, popupTarget.Value);

        return true;
    }

    /// <summary>
    /// Проверяет, можно ли полностью извлечь всё содержимое хранилища цели без побочных эффектов.
    /// </summary>
    public bool CanEmptyStorageForReplacement(EntityUid target)
    {
        if (!_entityStorageQuery.TryComp(target, out var storage))
            return true;

        foreach (var contained in storage.Contents.ContainedEntities)
        {
            if (!_container.CanRemove(contained, storage.Contents))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Проверяет, можно ли полностью освободить хранилище цели, и выгружает его содержимое перед заменой на мимика.
    /// Не трогает содержимое, если хотя бы один предмет невозможно извлечь.
    /// </summary>
    public bool TryEmptyStorageForReplacement(EntityUid target)
    {
        if (!_entityStorageQuery.TryComp(target, out var storage))
            return true;

        if (!CanEmptyStorageForReplacement(target))
            return false;

        _entityStorage.EmptyContents(target, storage);
        return storage.Contents.ContainedEntities.Count == 0;
    }

    /// <summary>
    /// Проверяет, является ли сущность подходящим хранилищем или торговым автоматом для копирования или замены мимиком.
    /// </summary>
    public bool IsValidMimicTarget(EntityUid target)
    {
        if (TerminatingOrDeleted(target) || _container.IsEntityInContainer(target))
            return false;

        if (_mimicQuery.HasComp(target)
            || _mobStateQuery.HasComp(target)
            || _itemQuery.HasComp(target)
            || _doorQuery.HasComp(target)
            || _airlockQuery.HasComp(target)
            || _wallMountQuery.HasComp(target)
            || _lock.IsLocked(target)
            || _weldable.IsWelded(target))
        {
            return false;
        }

        if (_vendingQuery.HasComp(target))
            return true;

        if (_entityStorageQuery.TryComp(target, out var storage))
        {
            if (storage.Open)
                return false;

            if (_apcPowerQuery.HasComp(target)
                || _machineQuery.HasComp(target)
                || _electrifiedQuery.HasComp(target)
                || _bluespaceLockerQuery.HasComp(target)
                || _morgueQuery.HasComp(target)
                || _crematoriumQuery.HasComp(target)
                || _deviceLinkSinkQuery.HasComp(target)
                || _suppressArtifactQuery.HasComp(target)
                || _graveQuery.HasComp(target)
                || _vehicleQuery.HasComp(target)
                || _cardboardBoxQuery.HasComp(target)
                || _cursedEntityStorageQuery.HasComp(target))
            {
                return false;
            }

            foreach (var contained in storage.Contents.ContainedEntities)
            {
                if (_mobStateQuery.HasComp(contained))
                    return false;
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Применяет прототип внешнего вида, название и описание маскируемого объекта к мимику.
    /// </summary>
    public void ApplyDisguise(Entity<MimicComponent> mimic, EntProtoId protoId, string? name = null, string? description = null)
    {
        // Снимаем NameIdentifier до смены имени, чтобы суффикс (GN-...) не раскрывал замаскированного мимика.
        RemComp<NameIdentifierComponent>(mimic);

        mimic.Comp.DisguiseProto = protoId;
        Dirty(mimic);

        if (_proto.TryIndex(protoId, out var proto))
        {
            _metaData.SetEntityName(mimic, name ?? proto.Name);
            _metaData.SetEntityDescription(mimic, description ?? proto.Description);
        }
        else if (name != null || description != null)
        {
            if (name != null)
                _metaData.SetEntityName(mimic, name);
            if (description != null)
                _metaData.SetEntityDescription(mimic, description);
        }
    }

    private void WakeMimicAi(Entity<MimicComponent> ent)
    {
        if (_actorQuery.HasComp(ent) || !_htnQuery.TryComp(ent, out var htn))
            return;

        _htn.SetHTNEnabled((ent.Owner, htn), false);
        htn.PlanningJob = null;
        htn.RootTask = new HTNCompoundTask { Task = HostileTask };
        _npc.WakeNPC(ent, htn);
        _htn.SetHTNEnabled((ent.Owner, htn), true);
        _htn.Replan(htn);
    }

    private void SleepMimicAi(Entity<MimicComponent> ent)
    {
        if (_actorQuery.HasComp(ent) || !_htnQuery.TryComp(ent, out var htn))
            return;

        _htn.SetHTNEnabled((ent.Owner, htn), false);
        htn.PlanningJob = null;
        _npc.SleepNPC(ent, htn);
    }

    private bool IsJumpOnCooldown(Entity<MimicComponent> ent)
    {
        if (ent.Comp.JumpActionEntity is not { } actionUid)
            return false;

        if (!_actionQuery.TryComp(actionUid, out var action))
            return false;

        return _actions.IsCooldownActive(action);
    }
}
