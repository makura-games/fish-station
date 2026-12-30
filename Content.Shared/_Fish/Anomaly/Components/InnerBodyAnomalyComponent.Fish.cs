namespace Content.Shared.Anomaly.Components;

// Fish-start: служебное состояние инъекции аномалии, не параметры прототипа
public sealed partial class InnerBodyAnomalyComponent
{
    /// <summary>
    /// Действие аномального импульса, выданное носителю на время заражения.
    /// DataField нужен, чтобы после сохранения карты снятие аномалии нашло это действие.
    /// </summary>
    [DataField]
    public EntityUid? PulseAction;

    /// <summary>
    /// Компоненты инъекции, которых не было на носителе и которые аномалия добавила сама.
    /// DataField нужен, чтобы после сохранения карты снятие аномалии убрало только их.
    /// </summary>
    [DataField]
    public List<string> AddedComponents = new();
}
// Fish-end
