namespace Content.Shared._Fish.Trigger;

/// <summary>
/// Заставляет сущность произнести фразу при приземлении после броска.
/// </summary>
[RegisterComponent]
public sealed partial class SpeakOnLandComponent : Component
{
    /// <summary>
    /// Ключ локализации фразы, произносимой при приземлении.
    /// </summary>
    [DataField(required: true)]
    public LocId Text;
}
