using Content.Server.NPC.HTN;
using Content.Shared._Fish.Mimic;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;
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
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private MobStateSystem _mobState = default!;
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

        SubscribeLocalEvent<MimicComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MimicComponent, ComponentShutdown>(OnShutdown);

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

        if (!IsJumpOnCooldown(ent))
        {
            PounceTowards(ent, _transform.GetMapCoordinates(target).Position);
            _actions.StartUseDelay(ent.Comp.JumpActionEntity);
        }
    }

    private void WakeUp(Entity<MimicComponent> ent)
    {
        if (!ent.Comp.IsDormant)
            return;

        ent.Comp.IsDormant = false;
        Dirty(ent);

        if (!HasComp<ActorComponent>(ent) && TryComp<HTNComponent>(ent, out var htn))
        {
            htn.RootTask = new HTNCompoundTask { Task = HostileTask };
            htn.Plan = null;
        }
    }

    private bool IsJumpOnCooldown(Entity<MimicComponent> ent)
    {
        if (ent.Comp.JumpActionEntity is not { } actionUid)
            return false;

        if (!TryComp<ActionComponent>(actionUid, out var action))
            return false;

        return action.Cooldown is { } cooldown && _timing.CurTime < cooldown.End;
    }

    private void PounceTowards(Entity<MimicComponent> ent, System.Numerics.Vector2 targetMapPos)
    {
        var origin = _transform.GetMapCoordinates(ent).Position;
        var direction = targetMapPos - origin;
        if (direction.LengthSquared() < 0.0001f)
            return;

        if (direction.Length() > ent.Comp.MaxJumpDistance)
            direction = direction.Normalized() * ent.Comp.MaxJumpDistance;

        _throwing.TryThrow(ent, direction, ent.Comp.JumpThrowSpeed, ent, 10f);

        if (ent.Comp.AmbushSound != null)
            _audio.PlayPvs(ent.Comp.AmbushSound, ent);
    }

    private void OnJump(Entity<MimicComponent> ent, ref MimicJumpActionEvent args)
    {
        if (args.Handled || _mobState.IsDead(ent))
            return;

        WakeUp(ent);

        var targetPos = _transform.ToMapCoordinates(args.Target).Position;
        PounceTowards(ent, targetPos);
        args.Handled = true;
    }

    private void OnThrowDoHit(Entity<MimicComponent> ent, ref ThrowDoHitEvent args)
    {
        if (_mobState.IsDead(ent)
            || args.Target == ent.Owner
            || HasComp<MimicComponent>(args.Target)
            || !_mobState.IsAlive(args.Target))
        {
            return;
        }

        _stun.TryAddParalyzeDuration(args.Target, ent.Comp.ParalyzeTime);
        _damageable.TryChangeDamage(args.Target, ent.Comp.ThrowDamage, origin: args.Thrown);
    }

    private void OnDisguise(Entity<MimicComponent> ent, ref MimicDisguiseActionEvent args)
    {
        if (args.Handled || !ent.Comp.IsPrime)
            return;

        var target = args.Target;
        if (!IsValidMimicTarget(target))
        {
            _popup.PopupEntity(Loc.GetString("mimic-disguise-invalid-target"), ent, ent, PopupType.SmallCaution);
            return;
        }

        var meta = MetaData(target);
        if (meta.EntityPrototype is not { } proto)
            return;

        ApplyDisguise(ent, proto.ID, meta.EntityName, meta.EntityDescription);
        ent.Comp.IsDormant = true;
        Dirty(ent);

        _popup.PopupEntity(Loc.GetString("mimic-disguise-success", ("target", meta.EntityName)), ent, ent);
        args.Handled = true;
    }

    private void OnReproduce(Entity<MimicComponent> ent, ref MimicReproduceActionEvent args)
    {
        if (args.Handled || !ent.Comp.IsPrime)
            return;

        if (ent.Comp.ReproduceSpawnedCount >= ent.Comp.MaxReproduceCount)
        {
            _popup.PopupEntity(Loc.GetString("mimic-reproduce-limit-reached"), ent, ent, PopupType.SmallCaution);
            return;
        }

        var coords = Transform(ent).Coordinates;
        var candidates = new List<EntityUid>();
        foreach (var candidate in _lookup.GetEntitiesInRange(coords, ent.Comp.ReproduceRadius))
        {
            if (candidate == ent.Owner)
                continue;

            if (IsValidMimicTarget(candidate))
                candidates.Add(candidate);
        }

        if (candidates.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("mimic-reproduce-no-targets"), ent, ent, PopupType.SmallCaution);
            return;
        }

        var chosen = _random.Pick(candidates);
        var chosenMeta = MetaData(chosen);
        var chosenCoords = Transform(chosen).Coordinates;
        var chosenProtoId = chosenMeta.EntityPrototype?.ID;
        var chosenName = chosenMeta.EntityName;
        var chosenDesc = chosenMeta.EntityDescription;

        Del(chosen);

        var child = Spawn(ent.Comp.SpawnedChildProto, chosenCoords);
        if (chosenProtoId != null && TryComp<MimicComponent>(child, out var childMimic))
            ApplyDisguise((child, childMimic), chosenProtoId, chosenName, chosenDesc);

        ent.Comp.ReproduceSpawnedCount++;
        _popup.PopupEntity(Loc.GetString("mimic-reproduce-success", ("target", chosenName)), ent, ent);
        args.Handled = true;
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
