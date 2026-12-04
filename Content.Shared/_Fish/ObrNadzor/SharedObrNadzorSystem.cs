using Content.Shared.Access;
using Content.Shared.Access.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.ObrNadzor;

/// <summary>
/// Shared logic for DSO surveillance console operators.
/// </summary>
public sealed class SharedObrNadzorSystem : EntitySystem
{
    private static readonly ProtoId<AccessGroupPrototype> AllAccessGroup = "AllAccess";
    private static readonly ProtoId<AccessGroupPrototype> SiliconAccessGroup = "Silicon";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ObrNadzorOperatorComponent, GetAccessTagsEvent>(OnGetOperatorAccessTags);
    }

    private void OnGetOperatorAccessTags(Entity<ObrNadzorOperatorComponent> ent, ref GetAccessTagsEvent args)
    {
        args.AddGroup(AllAccessGroup);
        args.AddGroup(SiliconAccessGroup);
    }
}
