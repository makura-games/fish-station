using Content.Shared._Fish.Netrunner;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;

namespace Content.Client._Fish.Netrunner;

/// <summary>Blacks out vision for cyborgs without <see cref="BlindableComponent"/> during an optical glitch.</summary>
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

        return _entities.HasComponent<BorgChassisComponent>(local)
            && !_entities.HasComponent<BlindableComponent>(local)
            && _entities.TryGetComponent(local, out NetrunnerDisruptionComponent? disruption)
            && disruption.LifeStage < ComponentLifeStage.Stopping
            && disruption.Kind == NetrunnerHackKind.OpticalGlitch;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        args.WorldHandle.DrawRect(args.WorldBounds, Color.Black);
    }
}
