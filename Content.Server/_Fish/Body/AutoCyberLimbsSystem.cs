using Content.Server._Starlight.Medical.Limbs;
using Content.Shared._Fish.Body;
using Content.Shared.Body;
using Content.Shared.Clothing;
using Content.Shared.Starlight.Medical.Surgery;

namespace Content.Server._Fish.Body;

/// <summary>
/// Replaces default limbs with configured cyberlimbs on entity map initialization.
/// </summary>
public sealed partial class AutoCyberLimbsSystem : EntitySystem
{
    [Dependency] private LimbSystem _limb = default!;
    [Dependency] private EntityQuery<BodyComponent> _bodyQuery = default!;
    [Dependency] private EntityQuery<OrganComponent> _organQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AutoCyberLimbsComponent, MapInitEvent>(
            OnMapInit,
            after: [typeof(InitialBodySystem)],
            before: [typeof(LoadoutSystem)]);
    }

    private void OnMapInit(Entity<AutoCyberLimbsComponent> ent, ref MapInitEvent args)
    {
        if (!_bodyQuery.TryComp(ent, out var body) || body.Organs == null)
            return;

        var coords = Transform(ent).Coordinates;

        foreach (var (slot, limbProto) in ent.Comp.Limbs)
        {
            if (SharedSurgerySystem.GetSlotCategory(slot) is not { } category)
            {
                Log.Warning($"Unknown cyberlimb slot '{slot}' for entity {ToPrettyString(ent)} (prototype '{limbProto}').");
                continue;
            }

            var childCategory = GetChildCategory(category);
            EntityUid? existingLimb = null;
            EntityUid? existingChild = null;

            foreach (var contained in body.Organs.ContainedEntities)
            {
                if (!_organQuery.TryComp(contained, out var organComp))
                    continue;

                if (organComp.Category?.Id == category)
                    existingLimb = contained;
                else if (childCategory != null && organComp.Category?.Id == childCategory)
                    existingChild = contained;
            }

            if (existingLimb != null)
            {
                if (!_limb.Amputate((ent, body), existingLimb.Value))
                {
                    Log.Warning($"Failed to amputate existing limb {ToPrettyString(existingLimb.Value)} in slot '{slot}' for entity {ToPrettyString(ent)}.");
                    continue;
                }

                QueueDel(existingLimb.Value);
                if (existingChild != null)
                    QueueDel(existingChild.Value);
            }

            var newLimb = Spawn(limbProto, coords);
            if (!_organQuery.TryComp(newLimb, out var newOrgan) ||
                !_limb.AttachLimb((ent, body), slot, (newLimb, newOrgan)))
            {
                Log.Warning($"Failed to attach cyberlimb '{limbProto}' to slot '{slot}' for entity {ToPrettyString(ent)}.");
                QueueDel(newLimb);
            }
        }
    }

    private static string? GetChildCategory(string category)
    {
        return category switch
        {
            "ArmLeft" => "HandLeft",
            "ArmRight" => "HandRight",
            "LegLeft" => "FootLeft",
            "LegRight" => "FootRight",
            _ => null,
        };
    }
}
