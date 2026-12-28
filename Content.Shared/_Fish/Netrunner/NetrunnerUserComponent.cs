using Robust.Shared.GameStates;

namespace Content.Shared._Fish.Netrunner;

/// <summary>Private resource and remote-view state of the currently implanted player.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class NetrunnerUserComponent : Component
{
    public override bool SendOnlyToOwner => true;
    /// <summary>Installed netrunner implant entity bound to this operator.</summary>
    [AutoNetworkedField] public EntityUid? Implant;
    /// <summary>Netrunner chair entity the operator is currently connected to.</summary>
    [AutoNetworkedField] public EntityUid? Chair;
    /// <summary>Surveillance camera entity currently selected by the operator.</summary>
    [AutoNetworkedField] public EntityUid? Camera;
    /// <summary>Mobile camera-limited view, present only during a chair connection.</summary>
    [AutoNetworkedField] public EntityUid? RemoteEye;
    /// <summary>Current available RAM mirrored for client UI and prediction.</summary>
    [AutoNetworkedField] public float Ram;
    /// <summary>Maximum RAM capacity mirrored for client UI.</summary>
    [AutoNetworkedField] public float MaxRam;
    /// <summary>Current network trace percentage mirrored for client UI.</summary>
    [AutoNetworkedField] public float Trace;
    /// <summary>Global cooldown expiration timestamp mirrored for client UI.</summary>
    [AutoNetworkedField] public TimeSpan ReadyAt;
    /// <summary>Whether a netrunner script is currently casting, used to predict cancel input cleanly.</summary>
    [AutoNetworkedField] public bool IsCasting;
    /// <summary>Console currently accessed remotely via the RemoteConsole program.</summary>
    [AutoNetworkedField] public EntityUid? RemoteUiTarget;
    /// <summary>Expiration time of the current remote console session.</summary>
    [AutoNetworkedField] public TimeSpan RemoteUiEndsAt;
}
