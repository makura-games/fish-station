using Robust.Shared.GameStates;

namespace Content.Shared._Fish.Silicons.Components;

/// <summary>
/// Маркер мозга, MMI или ПИИ, которым Fish выдаёт выбор TTS-голоса без правок апстрим-прототипов.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FishSiliconVoiceComponent : Component
{
    /// <summary>
    /// Действие смены голоса, выданное этой механикой. Не сериализуется: это runtime-ссылка на сущность действия.
    /// </summary>
    [ViewVariables]
    public EntityUid? Action;
}
