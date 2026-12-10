using Content.Server.Administration.Managers;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.Ghost.Roles; // Fish-edit: гост роль ММИ
using Content.Server.Ghost.Roles.Components; // Fish-edit: гост роль ММИ
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage.Systems;
using Content.Shared.Emag.Systems;
using Content.Shared.Mind.Components; // Fish-edit: проверка разума мозга
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components; // Fish-edit: MMIComponent
using Content.Shared.Trigger.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Silicons.Borgs;

/// <inheritdoc/>
public sealed partial class BorgSystem : SharedBorgSystem
{
    [Dependency] private IBanManager _banManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DeviceNetworkSystem _deviceNetwork = default!;
    [Dependency] private TriggerSystem _trigger = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private MobThresholdSystem _mobThresholdSystem = default!;
    [Dependency] private ItemSlotsSystem _itemSlotsSystem = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private PowerCellSystem _powerCell = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private GhostRoleSystem _ghostRole = default!; // Fish-edit: гостевая роль ММИ

    public static readonly ProtoId<JobPrototype> BorgJobId = "Borg";

    public override bool CanPlayerBeBorged(ICommonSession session)
    {
        if (_banManager.GetJobBans(session.UserId)?.Contains(BorgJobId) == true)
            return false;

        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        UpdateTransponder(frameTime);
    }

    // Fish-start: гостевая роль мозга в ММИ
    /// <inheritdoc/>
    protected override void OnMmiRoleReset(Entity<MMIComponent> ent)
    {
        // Гостевая роль не должна висеть на самом ММИ.
        RemoveGhostRole(ent.Owner);
    }

    /// <inheritdoc/>
    protected override void OnMmiBrainInserted(Entity<MMIComponent> ent, EntityUid brain)
    {
        // Если у мозга уже есть разум, гостевая роль не нужна.
        if (TryComp<MindContainerComponent>(brain, out var mindContainer) && mindContainer.HasMind)
            return;

        if (HasComp<GhostRoleComponent>(brain))
            return;

        // Делаем гостевой ролью именно мозг, чтобы призрак, заняв её, стал носителем мозга.
        var ghostRole = EnsureComp<GhostRoleComponent>(brain);
        EnsureComp<GhostTakeoverAvailableComponent>(brain);

        ghostRole.RoleName = Loc.GetString("mmi-reset-role-name");
        ghostRole.RoleDescription = Loc.GetString("mmi-reset-role-description");
        ghostRole.RoleRules = Loc.GetString("mmi-reset-role-rules");
        ghostRole.JobProto = BorgJobId;
        ghostRole.MindRoles = new List<EntProtoId> { "MindRoleGhostRoleSilicon" };

        _ghostRole.RegisterGhostRole((brain, ghostRole));
    }

    /// <inheritdoc/>
    protected override void OnMmiBrainRemoved(Entity<MMIComponent> ent, EntityUid brain)
    {
        // Мозг извлечён из ММИ — убираем гостевую роль с мозга.
        RemoveGhostRole(brain);
    }

    private void RemoveGhostRole(EntityUid uid)
    {
        if (HasComp<GhostRoleComponent>(uid))
            RemComp<GhostRoleComponent>(uid);

        if (HasComp<GhostTakeoverAvailableComponent>(uid))
            RemComp<GhostTakeoverAvailableComponent>(uid);
    }
    // Fish-end
}
