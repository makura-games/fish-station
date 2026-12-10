using Content.Server._Fish.Silicons.Borgs.Components;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Mind.Components;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server.Silicons.Borgs;

/// <summary>
/// Fish: гостевая роль мозга, вставленного в ММИ.
/// </summary>
public sealed partial class BorgSystem
{
    [Dependency] private GhostRoleSystem _ghostRole = default!;

    /// <inheritdoc/>
    protected override void OnMmiRoleReset(Entity<MMIComponent> ent)
    {
        // Гостевая роль не должна висеть на самом ММИ.
        RemoveGhostRole(ent.Owner);
    }

    /// <inheritdoc/>
    protected override void OnMmiBrainInserted(Entity<MMIComponent> ent, EntityUid brain, bool brainHadMind)
    {
        // Занятый до переноса мозг гостевой ролью не становится.
        if (brainHadMind)
            return;

        if (TryComp<MindContainerComponent>(brain, out var mindContainer) && mindContainer.HasMind)
            return;

        if (HasComp<GhostRoleComponent>(brain))
            return;

        var ghostRole = EnsureComp<GhostRoleComponent>(brain);
        EnsureComp<GhostTakeoverAvailableComponent>(brain);

        ghostRole.RoleName = Loc.GetString("mmi-reset-role-name");
        ghostRole.RoleDescription = Loc.GetString("mmi-reset-role-description");
        ghostRole.RoleRules = Loc.GetString("mmi-reset-role-rules");
        ghostRole.JobProto = BorgJobId;
        ghostRole.MindRoles = new List<EntProtoId> { "MindRoleGhostRoleSilicon" };

        _ghostRole.RegisterGhostRole((brain, ghostRole));

        // Fish-edit: помечаем роль как созданную ММИ, чтобы при извлечении не снять чужую роль
        EnsureComp<MmiGhostRoleComponent>(brain);
    }

    /// <inheritdoc/>
    protected override void OnMmiBrainRemoved(Entity<MMIComponent> ent, EntityUid brain)
    {
        // Fish-start: удаляем только роль, созданную ММИ
        if (!HasComp<MmiGhostRoleComponent>(brain))
            return;

        RemComp<MmiGhostRoleComponent>(brain);
        RemoveGhostRole(brain);
        // Fish-end
    }

    private void RemoveGhostRole(EntityUid uid)
    {
        if (HasComp<GhostRoleComponent>(uid))
            RemComp<GhostRoleComponent>(uid);

        if (HasComp<GhostTakeoverAvailableComponent>(uid))
            RemComp<GhostTakeoverAvailableComponent>(uid);
    }
}
