using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface.Controls;

#pragma warning disable IDE0130 // Файл физически в _Fish, но использует существующее пространство имён
namespace Content.Client.Medical.CrewMonitoring;

// Fish-start - дополнение: переключатель игнорирования неизвестных датчиков при формировании тревоги
public sealed partial class CrewMonitoringWindow
{
    /// <summary>
    /// Raised with the requested state when the user toggles the "ignore unknown sensors" checkbox.
    /// </summary>
    public event Action<bool>? OnIgnoreUnknownSensorsPressed;

    /// <summary>
    /// Subscribes the checkbox added in XAML.
    /// </summary>
    public void InitializeIgnoreUnknownSensors()
    {
        IgnoreUnknownSensorsToggle.OnToggled += OnIgnoreUnknownSensorsTogglePressed;
        UpdateIgnoreUnknownSensorsToggle(false);
    }

    /// <summary>
    /// Sets the checkbox state from server data without raising <see cref="OnIgnoreUnknownSensorsPressed"/>.
    /// </summary>
    public void UpdateIgnoreUnknownSensorsToggle(bool enabled)
    {
        IgnoreUnknownSensorsToggle.Pressed = enabled;
    }

    private void OnIgnoreUnknownSensorsTogglePressed(BaseButton.ButtonToggledEventArgs args)
    {
        // Отправляем явно выбранное состояние флажка, а не команду инверсии.
        IgnoreUnknownSensorsToggle.Pressed = args.Pressed;
        OnIgnoreUnknownSensorsPressed?.Invoke(args.Pressed);
    }
}
// Fish-end
