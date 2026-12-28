using Robust.Shared.Configuration;

namespace Content.Shared._Fish.DmArena;

[CVarDefs]
public sealed class DmArenaConfigVars
{
    public static readonly CVarDef<bool> DmArenaEnabled =
        CVarDef.Create("dmarena.enabled", true, CVar.SERVERONLY);

    public static readonly CVarDef<int> DmArenaOpenDelay =
        CVarDef.Create("dmarena.open_delay", 4, CVar.SERVERONLY);

    public static readonly CVarDef<int> DmArenaPlayerOpenDelay =
        CVarDef.Create("dmarena.player_open_delay", 5, CVar.SERVERONLY);

    public static readonly CVarDef<float> DmArenaOpenCheckInterval =
        CVarDef.Create("dmarena.open_check_interval", 1f, CVar.SERVERONLY);

    public static readonly CVarDef<float> DmArenaCountSyncInterval =
        CVarDef.Create("dmarena.count_sync_interval", 5f, CVar.SERVERONLY);

    public static readonly CVarDef<bool> DmArenaRefill =
        CVarDef.Create("dmarena.refill", true, CVar.SERVERONLY);
}
