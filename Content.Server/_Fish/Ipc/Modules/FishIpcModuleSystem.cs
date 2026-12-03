using Content.Shared._Fish.Ipc;
using Content.Shared._Fish.Ipc.Modules;
using Content.Shared.Mobs.Systems;
using Content.Shared.PowerCell;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Timing;

namespace Content.Server._Fish.Ipc.Modules;

/// <summary>
/// Сервер: пассивный расход модулей и API разового списания заряда.
/// </summary>
public sealed partial class FishIpcModuleSystem : SharedFishIpcModuleSystem
{
    [Dependency] private PowerCellSystem _powerCell = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IGameTiming _timing = default!;

    [Dependency] private EntityQuery<FishIpcComponent> _ipcQuery = default!;
    [Dependency] private EntityQuery<FishIpcModuleComponent> _moduleQuery = default!;
    [Dependency] private EntityQuery<FishIpcPassiveHealModuleComponent> _healModuleQuery = default!;
    [Dependency] private EntityQuery<FishIpcVisionModuleComponent> _visionModuleQuery = default!;
    [Dependency] private EntityQuery<FishIpcModulePowerToggleComponent> _powerToggleQuery = default!;

    private const float UpdateInterval = 1f;
    private float _accumulator;

    /// <summary>
    /// Сбрасывает точку отсчёта пассивного расхода (при переходе в/из Dead).
    /// </summary>
    public void ResetPassiveDrainTimer(EntityUid hostUid)
    {
        if (TryComp<FishIpcModuleHostComponent>(hostUid, out var host))
            host.LastPassiveDrainTime = _timing.CurTime;
    }

    protected override void BeforeModuleStateChange(Entity<FishIpcModuleHostComponent> host)
    {
        if (_ipcQuery.TryComp(host.Owner, out var ipc))
            AccumulatePassiveDrain(host, ipc, _timing.CurTime);
    }

    /// <summary>
    /// Фиксирует пассивный расход за время с прошлого замера (до смены состояния модуля/шасси).
    /// </summary>
    public void FlushPassiveDrain(EntityUid hostUid, bool ignoreDead = false)
    {
        if (!TryComp<FishIpcModuleHostComponent>(hostUid, out var host) || !_ipcQuery.TryComp(hostUid, out var ipc))
            return;

        AccumulatePassiveDrain((hostUid, host), ipc, _timing.CurTime, ignoreDead);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _accumulator += frameTime;
        if (_accumulator < UpdateInterval)
            return;

        var elapsed = _accumulator;
        _accumulator = 0f;
        var now = _timing.CurTime;

        var query = EntityQueryEnumerator<FishIpcModuleHostComponent, FishIpcComponent>();
        while (query.MoveNext(out var hostUid, out var host, out var ipc))
        {
            if (TerminatingOrDeleted(hostUid))
                continue;

            AccumulatePassiveDrain((hostUid, host), ipc, now);

            if (ipc.PowerDown || _mobState.IsDead(hostUid))
                continue;

            // Контейнер мог ещё не инициализироваться на первом тике.
            if (host.ModuleContainer is not { Owner: var owner } || owner != hostUid)
                continue;

            if (host.ModuleContainer.ContainedEntities.Count == 0 && host.PassiveDrainPending <= 0f)
                continue;

            host.PassiveDrainTimer += elapsed;
            if (host.PassiveDrainTimer < 1f)
                continue;

            host.PassiveDrainTimer -= MathF.Floor(host.PassiveDrainTimer);
            var pending = host.PassiveDrainPending;
            host.PassiveDrainPending = 0f;
            if (pending > 0f)
                _powerCell.TryUseCharge(hostUid, pending);
        }
    }

    private void AccumulatePassiveDrain(
        Entity<FishIpcModuleHostComponent> ent,
        FishIpcComponent ipc,
        TimeSpan now,
        bool ignoreDead = false)
    {
        var host = ent.Comp;
        if (host.LastPassiveDrainTime is not { } lastSample || now <= lastSample)
        {
            host.LastPassiveDrainTime = now;
            return;
        }

        var dt = (float) (now - lastSample).TotalSeconds;
        host.LastPassiveDrainTime = now;

        var drain = GetCurrentPassiveDrainRate(ent.Owner, host, ipc, ignoreDead);
        if (drain > 0f)
            host.PassiveDrainPending += drain * dt;
    }

    private float GetCurrentPassiveDrainRate(
        EntityUid hostUid,
        FishIpcModuleHostComponent host,
        FishIpcComponent ipc,
        bool ignoreDead = false)
    {
        if (TerminatingOrDeleted(hostUid) || Paused(hostUid) || ipc.PowerDown || (!ignoreDead && _mobState.IsDead(hostUid)))
            return 0f;

        if (host.ModuleContainer is not { Owner: var owner } || owner != hostUid || host.ModuleContainer.ContainedEntities.Count == 0)
            return 0f;

        var chargeFraction = GetHostChargeFraction(hostUid);
        var drain = 0f;
        foreach (var moduleUid in host.ModuleContainer.ContainedEntities)
        {
            if (!_moduleQuery.TryComp(moduleUid, out var module) || !module.Installed)
                continue;

            if (module.PassiveDrainPerSecond <= 0f)
                continue;

            // Ниже порога пассивный расход и эффекты модулей останавливаются.
            if (chargeFraction < module.MinChargeFraction)
                continue;

            // Выключенный toggle не должен жрать батарею.
            if (!IsModuleDrawingPower(moduleUid))
                continue;

            drain += module.PassiveDrainPerSecond;
        }

        return drain;
    }

    /// <summary>
    /// Шасси запитано: не power-down и в батарее есть заряд.
    /// При нуле модули не дают эффект и не активируются.
    /// </summary>
    public bool IsChassisPowered(EntityUid host)
    {
        if (TerminatingOrDeleted(host) || !_ipcQuery.TryComp(host, out var ipc) || ipc.PowerDown)
            return false;

        return GetHostChargeFraction(host) > 0f;
    }

    /// <summary>
    /// Списать заряд с батареи хоста для активного эффекта модуля.
    /// </summary>
    public bool TryConsumeModuleCharge(EntityUid host, float joules, float minChargeFraction = 0f)
    {
        if (TerminatingOrDeleted(host) || joules <= 0f || !IsChassisPowered(host))
            return false;

        if (!_powerCell.TryGetBatteryFromSlot(host, out var battery))
            return false;

        var (charge, max) = _battery.GetCharge(battery.Value.Owner);
        if (max <= 0f)
            return false;

        if (minChargeFraction > 0f && charge / max < minChargeFraction)
            return false;

        if (charge < joules)
            return false;

        return _powerCell.TryUseCharge(host, joules);
    }

    /// <summary>
    /// Доля заряда батареи хоста (0–1), либо 0 если батареи нет.
    /// </summary>
    public float GetHostChargeFraction(EntityUid host)
    {
        if (!_powerCell.TryGetBatteryFromSlot(host, out var battery))
            return 0f;

        var (charge, max) = _battery.GetCharge(battery.Value.Owner);
        return max <= 0f ? 0f : charge / max;
    }

    /// <summary>Максимальный заряд батареи хоста в Дж, либо 0.</summary>
    public float GetHostMaxCharge(EntityUid host)
    {
        if (!_powerCell.TryGetBatteryFromSlot(host, out var battery))
            return 0f;

        var (_, max) = _battery.GetCharge(battery.Value.Owner);
        return max;
    }

    /// <summary>
    /// Выключенный тумблер не тратит заряд. Модуль без тумблера всегда включён.
    /// </summary>
    private bool IsModuleDrawingPower(EntityUid moduleUid)
    {
        if (_healModuleQuery.TryComp(moduleUid, out var heal))
            return heal.Enabled;

        if (_visionModuleQuery.TryComp(moduleUid, out var vision))
            return vision.Enabled;

        if (_powerToggleQuery.TryComp(moduleUid, out var power))
            return power.Enabled;

        return true;
    }
}
