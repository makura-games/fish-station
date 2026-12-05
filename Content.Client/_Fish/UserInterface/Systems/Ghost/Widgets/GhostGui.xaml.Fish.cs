using Robust.Shared.Timing;

// ReSharper disable once CheckNamespace
namespace Content.Client.UserInterface.Systems.Ghost.Widgets;

public sealed partial class GhostGui
{
    [Dependency] private IGameTiming _timing = default!;

    private TimeSpan? _dmArenaOpensAt;
    private bool _dmArenaEnabled;
    private int _lastDmArenaTimerSeconds = -1;

    private void InitializeDmArenaTimer()
    {
        IoCManager.InjectDependencies(this);
    }

    /// <summary>
    /// Обновляет текст и состояние кнопки ДМ арены, включая обратный отсчёт до открытия.
    /// </summary>
    public void UpdateDmArena(int playerCount, bool enabled, TimeSpan? opensAt = null)
    {
        _dmArenaEnabled = enabled;
        _dmArenaOpensAt = enabled ? null : opensAt;
        _lastDmArenaTimerSeconds = -1;

        DmArenaButton.Disabled = !enabled;
        if (!enabled && _dmArenaOpensAt != null)
        {
            UpdateDmArenaCountdown();
            return;
        }

        DmArenaButton.Text = Loc.GetString(enabled ? "dm-arena-ghost-button" : "dm-arena-ghost-button-disabled", ("count", playerCount));
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (Visible && !_dmArenaEnabled && _dmArenaOpensAt != null)
            UpdateDmArenaCountdown();
    }

    private void UpdateDmArenaCountdown()
    {
        if (_dmArenaOpensAt is not { } opensAt)
            return;

        var remainingSeconds = Math.Max(0, (int) Math.Ceiling((opensAt - _timing.CurTime).TotalSeconds));
        if (remainingSeconds == _lastDmArenaTimerSeconds)
            return;

        _lastDmArenaTimerSeconds = remainingSeconds;
        var timeText = $"{remainingSeconds / 60}:{remainingSeconds % 60:00}";
        DmArenaButton.Text = Loc.GetString("dm-arena-ghost-button-timer", ("time", timeText));
    }
}
