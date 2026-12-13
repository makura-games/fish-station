using Content.Shared._Fish.Netrunner;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Mech.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Vehicle.Components;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;

namespace Content.Client._Fish.Netrunner;

/// <summary>Blacks out vision for cyborgs without <see cref="BlindableComponent"/> and pilots inside disrupted mechs during an optical glitch.</summary>
public sealed partial class NetrunnerOpticalGlitchOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public NetrunnerOpticalGlitchOverlay()
    {
        IoCManager.InjectDependencies(this);
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } local
            || !_entities.TryGetComponent(local, out EyeComponent? eye)
            || args.Viewport.Eye != eye.Eye)
            return false;

        if (_entities.HasComponent<BorgChassisComponent>(local)
            && !_entities.HasComponent<BlindableComponent>(local)
            && HasActiveOpticalGlitch(local))
            return true;

        return _entities.TryGetComponent(local, out VehicleOperatorComponent? vehicleOperator)
            && vehicleOperator.Vehicle is { } vehicle
            && _entities.HasComponent<MechComponent>(vehicle)
            && HasActiveOpticalGlitch(vehicle);
    }

    private bool HasActiveOpticalGlitch(EntityUid target)
    {
        return _entities.TryGetComponent(target, out NetrunnerDisruptionComponent? disruption)
            && disruption.LifeStage < ComponentLifeStage.Stopping
            && disruption.Kind == NetrunnerHackKind.OpticalGlitch;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        args.WorldHandle.DrawRect(args.WorldBounds, Color.Black);
    }
}
