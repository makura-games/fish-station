using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Shared._Fish.Qol;

/// <summary>
/// Проверяет, включил ли игрок экспериментальные QoL-параметры Fish.
/// </summary>
public sealed partial class FishExperimentalQolSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedPlayerManager _players = default!;

    /// <summary>
    /// Возвращает true, только если у этого игрока галочка включена.
    /// Без сессии экспериментальные действия не выполняются.
    /// </summary>
    public bool IsEnabled(EntityUid user)
    {
        if (!_players.TryGetSessionByEntity(user, out var session))
            return false;

        if (session.Channel == null)
            return _net.IsClient && _cfg.GetCVar(FishCVars.ExperimentalQol);

        return _netCfg.GetClientCVar(session.Channel, FishCVars.ExperimentalQol);
    }
}
