using System.Numerics;
using Content.Shared._Fish.Netrunner;
using Content.Shared.Silicons.StationAi;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Fish.Netrunner;

/// <summary>Draws a red laser beam between a locally hacking netrunner and their target.</summary>
public sealed partial class NetrunnerHackBeamOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> UnshadedShader = "unshaded";
    private static readonly SpriteSpecifier.Rsi BeamSprite = new(new ResPath("_Fish/Effects/netrunner_hack_beam.rsi"), "hack_beam");

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly ShaderInstance _unshaded;
    private RSI.State? _beamState;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public NetrunnerHackBeamOverlay()
    {
        IoCManager.InjectDependencies(this);
        _unshaded = _proto.Index(UnshadedShader).Instance();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } localViewer)
            return;

        // Fish-start: Луч виден владельцу, станционному ИИ и глазу нетраннера; остальным (кроме других нетраннеров) — только боевые скрипты.
        var isStationAi = _entities.HasComponent<StationAiHeldComponent>(localViewer);
        var isOtherNetrunner = _entities.TryGetComponent(localViewer, out NetrunnerUserComponent? localUser);
        var isRemoteEye = _entities.HasComponent<NetrunnerRemoteEyeComponent>(localViewer)
            || localUser?.RemoteEye != null;
        // Fish-end

        _beamState ??= _entities.System<SpriteSystem>().GetState(BeamSprite);
        // Fish-edit: Циклим первые 3 насыщенных кадра текстуры laser_pointer, чтобы луч мерцал и не исчезал.
        var frameCount = Math.Min(3, _beamState.DelayCount);
        var frameIndex = frameCount > 0 ? (int)(_timing.CurTime.TotalSeconds / 0.08) % frameCount : 0;
        var texture = _beamState.GetFrame(RsiDirection.South, frameIndex);

        var transforms = _entities.System<SharedTransformSystem>();
        var handle = args.WorldHandle;
        var drewAny = false;

        var query = _entities.EntityQueryEnumerator<NetrunnerHackBeamComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var beam, out var xform))
        {
            var canSee = uid == localViewer
                || isStationAi
                || isRemoteEye
                || (beam.IsCombat && !isOtherNetrunner);
            if (!canSee)
                continue;

            if (_entities.TryGetComponent(uid, out NetrunnerUserComponent? user)
                && (user.Chair != null || user.RemoteEye != null))
                continue;

            var start = transforms.GetMapCoordinates(uid, xform);
            if (start.MapId != args.MapId)
                continue;

            Robust.Shared.Map.MapCoordinates end;
            if (beam.Target is { } target && _entities.TryGetComponent(target, out TransformComponent? targetXform))
                end = transforms.GetMapCoordinates(target, targetXform);
            else if (beam.TargetCoordinates is { } coords && transforms.IsValid(coords))
                end = transforms.ToMapCoordinates(coords);
            else
                continue;

            if (end.MapId != args.MapId)
                continue;

            var delta = end.Position - start.Position;
            var length = delta.Length();
            if (length < 0.05f)
                continue;

            if (!drewAny)
            {
                handle.UseShader(_unshaded);
                drewAny = true;
            }

            var mid = (start.Position + end.Position) * 0.5f;
            var rotation = (float)delta.ToAngle().Theta;
            handle.SetTransform(Matrix3x2.CreateRotation(rotation) * Matrix3x2.CreateTranslation(mid));
            handle.DrawTextureRect(texture, new Box2(-length * 0.5f, -0.5f, length * 0.5f, 0.5f));
        }

        if (drewAny)
        {
            handle.SetTransform(Matrix3x2.Identity);
            handle.UseShader(null);
        }
    }
}
