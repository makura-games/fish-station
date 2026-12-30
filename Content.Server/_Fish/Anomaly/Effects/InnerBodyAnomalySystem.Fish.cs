using Content.Shared.Actions;
using Content.Shared.Anomaly.Components;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Namespace does not match folder structure
namespace Content.Server.Anomaly.Effects;

public sealed partial class InnerBodyAnomalySystem
{
    // Fish-start: отдельная выдача импульса, чтобы не затирать чужой ActionGrant
    [Dependency] private SharedActionsSystem _actions = default!;

    private static readonly EntProtoId PulseAction = "ActionAnomalyPulse";

    /// <summary>
    /// Добавляет компоненты прототипа инъекции, только если такого компонента на носителе ещё нет.
    /// ActionGrant не добавляется и не перезаписывается: импульс выдаётся отдельно.
    /// </summary>
    private void ApplyInjectionComponents(Entity<InnerBodyAnomalyComponent> ent, EntityPrototype injectedAnom)
    {
        ent.Comp.AddedComponents.Clear();
        var actionGrantName = Factory.GetComponentName<ActionGrantComponent>();
        var toAdd = new ComponentRegistry();

        foreach (var (name, entry) in injectedAnom.Components)
        {
            if (name == actionGrantName)
                continue;

            if (!Factory.TryGetRegistration(name, out var registration))
                continue;

            if (HasComp(ent.Owner, registration.Type))
                continue;

            toAdd.Add(name, entry);
            ent.Comp.AddedComponents.Add(name);
        }

        if (toAdd.Count > 0)
            EntityManager.AddComponents(ent.Owner, toAdd, removeExisting: false);
    }

    /// <summary>
    /// Выдаёт действие аномального импульса и запоминает его сущность.
    /// </summary>
    private void GrantPulseAction(Entity<InnerBodyAnomalyComponent> ent)
    {
        if (ent.Comp.PulseAction is { } existing && Exists(existing))
            return;

        EntityUid? action = null;
        _actions.AddAction(ent.Owner, ref action, PulseAction);
        ent.Comp.PulseAction = action;
    }

    /// <summary>
    /// Снимает только действие импульса, выданное этой аномалией, и удаляет его сущность.
    /// </summary>
    private void RemovePulseAction(Entity<InnerBodyAnomalyComponent> ent)
    {
        if (ent.Comp.PulseAction is not { } action)
            return;

        _actions.RemoveAction(ent.Owner, action);
        // RemoveAction не удаляет ActionAnomalyPulse: у прототипа нет temporary.
        if (Exists(action))
            QueueDel(action);

        ent.Comp.PulseAction = null;
    }

    /// <summary>
    /// Снимает только компоненты, которые аномалия добавила носителю.
    /// </summary>
    private void RemoveAddedComponents(Entity<InnerBodyAnomalyComponent> ent)
    {
        foreach (var name in ent.Comp.AddedComponents)
        {
            if (!Factory.TryGetRegistration(name, out var registration))
                continue;

            RemComp(ent.Owner, registration.Type);
        }

        ent.Comp.AddedComponents.Clear();
    }
    // Fish-end
}
