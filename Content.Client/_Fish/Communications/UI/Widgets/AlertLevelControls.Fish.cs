using Content.Shared.AlertLevel;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён соответствует расширяемому upstream-интерфейсу.
namespace Content.Client.Communications.UI.Widgets;

public sealed partial class AlertLevelControls
{
    private List<ProtoId<AlertLevelPrototype>>? _lastSelectableAlertLevels;

    private void UpdateAlertLevelsFish(
        List<ProtoId<AlertLevelPrototype>>? selectableAlertLevels,
        ProtoId<AlertLevelPrototype>? currentAlertLevel,
        bool alertLevelSelectable)
    {
        _alertLevelSelectable = alertLevelSelectable;
        _currentAlertLevel = currentAlertLevel;

        if (currentAlertLevel is { } activeAlert && !string.IsNullOrEmpty(activeAlert.Id))
        {
            CurrentAlertLevelLabel.Text = GetLocalizedAlertName(activeAlert);
            CurrentAlertLevelLabel.ModulateSelfOverride = _protoman.TryIndex(activeAlert, out var alertData)
                ? alertData.Color
                : Color.White;
        }
        else
        {
            CurrentAlertLevelLabel.Text = string.Empty;
            CurrentAlertLevelLabel.ModulateSelfOverride = Color.White;
        }

        AlertLevelSelector.Disabled = selectableAlertLevels == null || !_alertLevelSelectable;

        if (AlertLevelSelector.ItemCount == 0 || !AreSelectableListsEqual(_lastSelectableAlertLevels, selectableAlertLevels))
        {
            _lastSelectableAlertLevels = selectableAlertLevels != null ? [.. selectableAlertLevels] : null;

            ProtoId<AlertLevelPrototype>? previousSelection = null;
            if (AlertLevelSelector.ItemCount > 1)
            {
                var metadata = AlertLevelSelector.GetItemMetadata(AlertLevelSelector.SelectedId);
                if (metadata is ProtoId<AlertLevelPrototype> cast)
                {
                    previousSelection = cast;
                }
            }

            AlertLevelSelector.Clear();
            AlertLevelSelector.AddItem(Loc.GetString("comms-console-change-alert-level-button"));
            AlertLevelSelector.Select(0);

            if (selectableAlertLevels != null)
            {
                foreach (var alert in selectableAlertLevels)
                {
                    AlertLevelSelector.AddItem(GetLocalizedAlertName(alert));
                    AlertLevelSelector.SetItemMetadata(AlertLevelSelector.ItemCount - 1, alert);

                    if (alert == previousSelection)
                    {
                        AlertLevelSelector.Select(AlertLevelSelector.ItemCount - 1);
                    }
                }
            }
        }

        if (currentAlertLevel is { } flavourAlert
            && !string.IsNullOrEmpty(flavourAlert.Id)
            && _loc.TryGetString($"comms-console-level-{flavourAlert}-flavour-label", out var flavour))
        {
            CurrentAlertLevelFlavorLabel.Text = flavour;
        }
        else
        {
            CurrentAlertLevelFlavorLabel.Text = string.Empty;
        }

        EnableDisableConfirmLevelChangeButton();
    }

    private static bool AreSelectableListsEqual(
        List<ProtoId<AlertLevelPrototype>>? first,
        List<ProtoId<AlertLevelPrototype>>? second)
    {
        if (ReferenceEquals(first, second))
            return true;

        if (first == null || second == null || first.Count != second.Count)
            return false;

        for (var i = 0; i < first.Count; i++)
        {
            if (first[i] != second[i])
                return false;
        }

        return true;
    }
}
