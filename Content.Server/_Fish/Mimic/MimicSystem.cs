using System.Numerics;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._Fish.Mimic;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.VendingMachines.Components;
using Content.Shared.Wall;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Fish.Mimic;

/// <summary>
/// Server-side logic for mimics: dormant ambush, pounce attack, disguising, and Prime reproduction.
/// </summary>
public sealed partial class MimicSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly ProtoId<HTNCompoundPrototype> HostileTask = "SimpleHostileCompound";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MimicComponent, MapInitEvent>(OnMapInit, after: new[] { typeof(NPCSystem), typeof(HTNSystem) });
        SubscribeLocalEvent<MimicComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MimicComponent, PlayerDetachedEvent>(OnPlayerDetached, after: new[] { typeof(NPCSystem), typeof(HTNSystem) });
        SubscribeLocalEvent<MimicComponent, MobStateChangedEvent>(OnMobStateChanged, after: new[] { typeof(NPCSystem), typeof(HTNSystem) });

        SubscribeLocalEvent<MimicComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<MimicComponent, ActivateInWorldEvent>(OnActivateInWorld);
        SubscribeLocalEvent<MimicComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<MimicComponent, AttackedEvent>(OnAttacked);

        SubscribeLocalEvent<MimicComponent, MimicJumpActionEvent>(OnJump);
        SubscribeLocalEvent<MimicComponent, MimicDisguiseActionEvent>(OnDisguise);
        SubscribeLocalEvent<MimicComponent, MimicReproduceActionEvent>(OnReproduce);
        SubscribeLocalEvent<MimicComponent, ThrowDoHitEvent>(OnThrowDoHit);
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
    }

    private void OnShutdown(Entity<MimicComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.JumpActionEntity);
        _actions.RemoveAction(ent.Owner, ent.Comp.DisguiseActionEntity);
        _actions.RemoveAction(ent.Owner, ent.Comp.ReproduceActionEntity);
    }

    private void OnInteractHand(Entity<MimicComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !ent.Comp.IsDormant || args.User == ent.Owner)
            return;

        args.Handled = true;
        TriggerAmbush(ent, args.User);
    }

    private void OnActivateInWorld(Entity<MimicComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !ent.Comp.IsDormant || args.User == ent.Owner)
            return;

        args.Handled = true;
        TriggerAmbush(ent, args.User);
    }

    private void OnInteractUsing(Entity<MimicComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !ent.Comp.IsDormant || args.User == ent.Owner)
            return;

        args.Handled = true;
        TriggerAmbush(ent, args.User);
    }

    private void OnAttacked(Entity<MimicComponent> ent, ref AttackedEvent args)
    {
        if (!ent.Comp.IsDormant || args.User == ent.Owner)
            return;

        TriggerAmbush(ent, args.User);
    }

    private void TriggerAmbush(Entity<MimicComponent> ent, EntityUid target)
    {
        if (_mobState.IsDead(ent))
            return;

        WakeUp(ent);

        if (!IsJumpOnCooldown(ent) && TryJump(ent, _transform.GetMapCoordinates(target).Position))
            _actions.StartUseDelay(ent.Comp.JumpActionEntity);
    }

    /// <summary>
    /// Wakes a dormant mimic and switches its NPC AI to the hostile compound task.
    /// </summary>
    public void WakeUp(Entity<MimicComponent> ent)
    {
        if (!ent.Comp.IsDormant)
            return;

        ent.Comp.IsDormant = false;
        Dirty(ent);

        WakeMimicAi(ent);
    }

    private void OnPlayerDetached(Entity<MimicComponent> ent, ref PlayerDetachedEvent args)
    {
        if (ent.Comp.IsDormant || _mobState.IsDead(ent))
        {
            SleepMimicAi(ent);
            return;
        }

        if (TryComp<MindContainerComponent>(ent, out var mind) && mind.HasMind)
            return;

        WakeMimicAi(ent);
    }

    private void OnMobStateChanged(Entity<MimicComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            return;

        if (ent.Comp.IsDormant || HasComp<ActorComponent>(ent))
            return;

        if (TryComp<MindContainerComponent>(ent, out var mind) && mind.HasMind)
            return;

        WakeMimicAi(ent);
    }

    private void WakeMimicAi(Entity<MimicComponent> ent)
    {
        if (HasComp<ActorComponent>(ent) || !TryComp<HTNComponent>(ent, out var htn))
            return;

        htn.PlanningToken?.Cancel();
        htn.PlanningToken = null;
        htn.PlanningJob = null;

        if (htn.Plan != null)
        {
            _htn.ShutdownTask(htn.Plan.CurrentOperator, htn.Blackboard, HTNOperatorStatus.Failed);
            _htn.ShutdownPlan(htn);
        }

        htn.RootTask = new HTNCompoundTask { Task = HostileTask };
        htn.Enabled = true;
        _npc.WakeNPC(ent, htn);
    }

    private void SleepMimicAi(Entity<MimicComponent> ent)
    {
        if (HasComp<ActorComponent>(ent) || !TryComp<HTNComponent>(ent, out var htn))
            return;

        htn.PlanningToken?.Cancel();
        htn.PlanningToken = null;
        htn.PlanningJob = null;
        htn.Enabled = false;
        _npc.SleepNPC(ent, htn);
    }

    private bool IsJumpOnCooldown(Entity<MimicComponent> ent)
    {
        if (ent.Comp.JumpActionEntity is not { } actionUid)
            return false;

        if (!TryComp<ActionComponent>(actionUid, out var action))
            return false;

        return action.Cooldown is { } cooldown && _timing.CurTime < cooldown.End;
    }

    private void OnJump(Entity<MimicComponent> ent, ref MimicJumpActionEvent args)
    {
        if (args.Handled)
            return;

        var targetPos = _transform.ToMapCoordinates(args.Target).Position;
        if (TryJump(ent, targetPos))
            args.Handled = true;
    }

    /// <summary>
    /// Attempts to pounce toward the given map coordinates.
    /// </summary>
    public bool TryJump(Entity<MimicComponent> ent, Vector2 targetMapPos)
    {
        if (!CanJump(ent, targetMapPos, out var direction))
            return false;

        WakeUp(ent);
        return DoJump(ent, direction);
    }

    /// <summary>
    /// Checks whether the mimic can pounce toward the given map coordinates.
    /// </summary>
    public bool CanJump(Entity<MimicComponent> ent, Vector2 targetMapPos, out Vector2 direction)
    {
        direction = Vector2.Zero;
        if (_mobState.IsDead(ent))
            return false;

        var origin = _transform.GetMapCoordinates(ent).Position;
        direction = targetMapPos - origin;
        if (direction.LengthSquared() < 0.0001f)
            return false;

        if (direction.Length() > ent.Comp.MaxJumpDistance)
            direction = direction.Normalized() * ent.Comp.MaxJumpDistance;

        return true;
    }

    /// <summary>
    /// Executes a mimic pounce along the given direction vector.
    /// </summary>
    public bool DoJump(Entity<MimicComponent> ent, Vector2 direction)
    {
        ent.Comp.PounceHitConsumed = false;
        if (!_throwing.TryThrow(ent, direction, ent.Comp.JumpThrowSpeed, ent, 10f))
            return false;

        if (ent.Comp.AmbushSound != null)
            _audio.PlayPvs(ent.Comp.AmbushSound, ent);

        return true;
    }

    private void OnThrowDoHit(Entity<MimicComponent> ent, ref ThrowDoHitEvent args)
    {
        if (ent.Comp.PounceHitConsumed
            || _mobState.IsDead(ent)
            || args.Target == ent.Owner
            || HasComp<MimicComponent>(args.Target)
            || !_mobState.IsAlive(args.Target))
        {
            return;
        }

        ent.Comp.PounceHitConsumed = true;
        _stun.TryAddParalyzeDuration(args.Target, ent.Comp.ParalyzeTime);
        _damageable.TryChangeDamage(args.Target, ent.Comp.ThrowDamage, origin: args.Thrown);
    }

    private void OnDisguise(Entity<MimicComponent> ent, ref MimicDisguiseActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryDisguise(ent, args.Target, args.Performer))
            args.Handled = true;
    }

    /// <summary>
    /// Attempts to disguise a Prime mimic as the target entity and enter dormant ambush mode.
    /// </summary>
    public bool TryDisguise(Entity<MimicComponent> ent, EntityUid target, EntityUid? popupTarget = null)
    {
        if (!CanDisguise(ent, target, popupTarget))
            return false;

        DoDisguise(ent, target, popupTarget);
        return true;
    }

    /// <summary>
    /// Checks whether a mimic can disguise itself as the given target entity.
    /// </summary>
    public bool CanDisguise(Entity<MimicComponent> ent, EntityUid target, EntityUid? popupTarget = null)
    {
        if (!ent.Comp.IsPrime)
            return false;

        if (!IsValidMimicTarget(target))
        {
            if (popupTarget != null)
                _popup.PopupEntity(Loc.GetString("mimic-disguise-invalid-target"), ent, popupTarget.Value, PopupType.SmallCaution);

            return false;
        }

        return MetaData(target).EntityPrototype != null;
    }

    /// <summary>
    /// Applies the target entity's appearance to the mimic and puts it into dormant state.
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

    private void OnReproduce(Entity<MimicComponent> ent, ref MimicReproduceActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryReproduce(ent, args.Performer))
            args.Handled = true;
    }

    /// <summary>
    /// Attempts to convert a nearby structure or storage into a lesser mimic.
    /// </summary>
    public bool TryReproduce(Entity<MimicComponent> ent, EntityUid? popupTarget = null)
    {
        if (!CanReproduce(ent, out var candidates, popupTarget))
            return false;

        var chosen = _random.Pick(candidates);
        return DoReproduce(ent, chosen, popupTarget);
    }

    /// <summary>
    /// Checks whether a Prime mimic can reproduce and collects valid nearby targets.
    /// </summary>
    public bool CanReproduce(Entity<MimicComponent> ent, out List<EntityUid> candidates, EntityUid? popupTarget = null)
    {
        candidates = new List<EntityUid>();
        if (!ent.Comp.IsPrime)
            return false;

        if (ent.Comp.ReproduceSpawnedCount >= ent.Comp.MaxReproduceCount)
        {
            if (popupTarget != null)
                _popup.PopupEntity(Loc.GetString("mimic-reproduce-limit-reached"), ent, popupTarget.Value, PopupType.SmallCaution);

            return false;
        }

        var coords = Transform(ent).Coordinates;
        foreach (var candidate in _lookup.GetEntitiesInRange(coords, ent.Comp.ReproduceRadius))
        {
            if (candidate == ent.Owner)
                continue;

            if (IsValidMimicTarget(candidate))
                candidates.Add(candidate);
        }

        if (candidates.Count == 0)
        {
            if (popupTarget != null)
                _popup.PopupEntity(Loc.GetString("mimic-reproduce-no-targets"), ent, popupTarget.Value, PopupType.SmallCaution);

            return false;
        }

        return true;
    }

    /// <summary>
    /// Replaces the chosen entity with a lesser mimic disguised as it, ejecting any stored contents first.
    /// </summary>
    public bool DoReproduce(Entity<MimicComponent> ent, EntityUid chosen, EntityUid? popupTarget = null)
    {
        var chosenMeta = MetaData(chosen);
        var chosenCoords = Transform(chosen).Coordinates;
        var chosenProtoId = chosenMeta.EntityPrototype?.ID;
        var chosenName = chosenMeta.EntityName;
        var chosenDesc = chosenMeta.EntityDescription;

        if (TryComp<EntityStorageComponent>(chosen, out var storage))
        {
            _entityStorage.EmptyContents(chosen, storage);
            if (storage.Contents.ContainedEntities.Count > 0)
                return false;
        }

        Del(chosen);

        var child = Spawn(ent.Comp.SpawnedChildProto, chosenCoords);
        if (chosenProtoId != null && TryComp<MimicComponent>(child, out var childMimic))
            ApplyDisguise((child, childMimic), chosenProtoId, chosenName, chosenDesc);

        ent.Comp.ReproduceSpawnedCount++;
        if (popupTarget != null)
            _popup.PopupEntity(Loc.GetString("mimic-reproduce-success", ("target", chosenName)), ent, popupTarget.Value);

        return true;
    }

    /// <summary>
    /// Checks whether an entity is a valid structure, storage, or vending machine for a mimic to copy or replace.
    /// </summary>
    public bool IsValidMimicTarget(EntityUid target)
    {
        if (TerminatingOrDeleted(target))
            return false;

        if (HasComp<MimicComponent>(target)
            || HasComp<MobStateComponent>(target)
            || HasComp<ItemComponent>(target)
            || HasComp<DoorComponent>(target)
            || HasComp<AirlockComponent>(target))
        {
            return false;
        }

        if (HasComp<VendingMachineComponent>(target) || HasComp<EntityStorageComponent>(target))
            return true;

        return TryComp<PhysicsComponent>(target, out var physics)
               && physics.BodyType == BodyType.Static
               && !HasComp<OccluderComponent>(target)
               && !HasComp<WallMountComponent>(target);
    }

    /// <summary>
    /// Applies the visual prototype, name, and description of a mimicked entity onto the mimic.
    /// </summary>
    public void ApplyDisguise(Entity<MimicComponent> mimic, EntProtoId protoId, string? name = null, string? description = null)
    {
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
}
