// Fish-start: импорты для AlertLevelPrototype
using Content.Shared.AlertLevel;
using Robust.Shared.Prototypes;
// Fish-end
using Content.Shared.Communications;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

#pragma warning disable IDE0130 // Пространство имён соответствует расширяемому upstream-интерфейсу.
namespace Content.Client.Communications.UI;

public sealed partial class CommunicationsConsoleMenu
{
    /*
     * Controls for additional alert levels and remote station selection.
     */

    // Fish-start: внедрение зависимостей локализации и прототипов + кэш контролов доп. кодов и станций
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private IPrototypeManager _protoManager = default!;
    private readonly List<(ProtoId<AlertLevelPrototype> Level, CheckBox Control)> _additionalAlertControls = new();
    private readonly List<(NetEntity Station, string Name)> _cachedAlertStations = new();
    private bool _updatingAdditionalAlertControls;
    // Fish-end

    /// <summary>
    /// Raised when an additional alert level is toggled.
    /// </summary>
    // Fish-start: типизированный ProtoId<AlertLevelPrototype> вместо string
    // public event Action<string, bool>? OnAdditionalAlertLevel;
    public event Action<ProtoId<AlertLevelPrototype>, bool>? OnAdditionalAlertLevel;
    // Fish-end

    /// <summary>
    /// Raised when another target station is selected.
    /// </summary>
    public event Action<NetEntity>? OnAlertStation;

    private void InitializeAdditionalAlertLevelControls()
    {
        AlertStationButton.OnItemSelected += args =>
        {
            if (AlertStationButton.GetItemMetadata(args.Id) is not NetEntity station)
                return;

            AlertStationButton.Select(args.Id);
            OnAlertStation?.Invoke(station);
        };
    }

    // Fish-start: метод обновления состояния дополнительных кодов и станций с управлением видимостью панели тревоги
    public void UpdateAdditionalAlertLevelState(
        CommunicationsConsoleInterfaceState commsState,
        bool hasAccess)
    {
        UpdateAlertStations(
            commsState.AlertStations,
            commsState.SelectedAlertStation,
            hasAccess);
        UpdateAdditionalAlertLevels(commsState.AdditionalAlertLevels, hasAccess);

        var hasAlertUi = AlertStationSelectorContainer.Visible
            || AlertLevelControls.Visible
            || AdditionalAlertLevelsSection.Visible;
        AlertPanel.Visible = hasAlertUi;
        AlertSpacer.Visible = hasAlertUi;
    }
    // Fish-end

    /// <summary>
    /// Rebuilds the independently selectable additional alert-level controls.
    /// </summary>
    public void UpdateAdditionalAlertLevels(
        List<CommunicationsConsoleAdditionalAlertLevelState> alerts,
        bool hasAccess)
    {
        // Fish-start: обновляем чекбоксы на месте, если список дополнительных кодов не изменился
        if (_additionalAlertControls.Count == alerts.Count)
        {
            var sameOrder = true;
            for (var i = 0; i < alerts.Count; i++)
            {
                if (_additionalAlertControls[i].Level != alerts[i].Level)
                {
                    sameOrder = false;
                    break;
                }
            }

            if (sameOrder)
            {
                _updatingAdditionalAlertControls = true;
                try
                {
                    for (var i = 0; i < alerts.Count; i++)
                    {
                        var alert = alerts[i];
                        var checkBox = _additionalAlertControls[i].Control;
                        if (checkBox.Pressed != alert.Enabled)
                            checkBox.Pressed = alert.Enabled;
                        checkBox.Disabled = !hasAccess || !alert.Selectable;
                    }
                }
                finally
                {
                    _updatingAdditionalAlertControls = false;
                }

                AdditionalAlertLevelsSection.Visible = alerts.Count > 0;
                return;
            }
        }

        AdditionalAlertLevelsContainer.RemoveAllChildren();
        _additionalAlertControls.Clear();
        // Fish-end
        foreach (var alert in alerts)
        {
            // Fish-start: получение локализованного названия кода тревоги
            var name = alert.Level.Id;
            if (_protoManager.TryIndex(alert.Level, out var proto))
                name = proto.LocalizedName;
            else if (_loc.TryGetString($"alert-level-{alert.Level.Id.ToLowerInvariant()}", out var localizedName))
                name = localizedName;
            // Fish-end

            var checkBox = new CheckBox
            {
                Text = name,
                ToggleMode = true,
                Pressed = alert.Enabled,
                Disabled = !hasAccess || !alert.Selectable,
                HorizontalExpand = true,
                Margin = new Thickness(2),
            };

            checkBox.OnToggled += args =>
            {
                if (_updatingAdditionalAlertControls) // Fish-edit: пропускаем программное обновление чекбокса
                    return;

                checkBox.Disabled = true;
                OnAdditionalAlertLevel?.Invoke(alert.Level, args.Pressed);
            };
            AdditionalAlertLevelsContainer.AddChild(checkBox);
            _additionalAlertControls.Add((alert.Level, checkBox)); // Fish-edit: сохраняем контрол в кэш для точечного обновления
        }

        AdditionalAlertLevelsSection.Visible = alerts.Count > 0;
    }

    /// <summary>
    /// Rebuilds the list of stations available as alert-level targets.
    /// </summary>
    public void UpdateAlertStations(
        List<CommunicationsConsoleAlertStationState> stations,
        NetEntity? selectedStation,
        bool hasAccess)
    {
        // Fish-start: не пересоздаём список станций, если состав и имена не изменились
        var sameStations = _cachedAlertStations.Count == stations.Count && AlertStationButton.ItemCount == stations.Count;
        if (sameStations)
        {
            for (var i = 0; i < stations.Count; i++)
            {
                if (_cachedAlertStations[i].Station != stations[i].Station
                    || !string.Equals(_cachedAlertStations[i].Name, stations[i].Name, StringComparison.Ordinal))
                {
                    sameStations = false;
                    break;
                }
            }
        }

        if (!sameStations)
        {
            _cachedAlertStations.Clear();
            AlertStationButton.Clear();
            foreach (var station in stations)
            {
                _cachedAlertStations.Add((station.Station, station.Name));
                AlertStationButton.AddItem(station.Name);
                AlertStationButton.SetItemMetadata(AlertStationButton.ItemCount - 1, station.Station);

                if (station.Station == selectedStation)
                    AlertStationButton.Select(AlertStationButton.ItemCount - 1);
            }
        }
        else if (selectedStation != null)
        {
            for (var i = 0; i < stations.Count; i++)
            {
                if (stations[i].Station == selectedStation && AlertStationButton.SelectedId != i)
                {
                    AlertStationButton.Select(i);
                    break;
                }
            }
        }
        // Fish-end

        AlertStationSelectorContainer.Visible = stations.Count > 0;
        AlertStationButton.Disabled = !hasAccess || stations.Count < 2;
    }

    /// <summary>
    /// Disables alert-level controls while a server-confirmed state is pending.
    /// </summary>
    public void DisableAlertLevelControls()
    {
        // Fish-start: отключение элементов управления в обновлённом AlertLevelControls
        // AlertLevelButton.Disabled = true;
        AlertLevelControls.AlertLevelSelector.Disabled = true;
        AlertLevelControls.ConfirmAlertLevelButton.Disabled = true;
        // Fish-end
        foreach (var child in AdditionalAlertLevelsContainer.Children)
        {
            if (child is CheckBox checkBox)
                checkBox.Disabled = true;
        }
    }
}
