using Content.Shared._Fish.Ipc.Modules;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Timing;

namespace Content.Server._Fish.Ipc.Modules;

/// <summary>
/// Пассивный хил установленных модулей (наноремонт / реактивный).
/// Накапливает дробный heal, иначе FixedPoint2 округляет крохи за кадр в ноль.
/// </summary>
public sealed partial class FishIpcPassiveHealSystem : EntitySystem
{
    [Dependency] private FishIpcModuleSystem _modules = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IGameTiming _timing = default!;

    [Dependency] private EntityQuery<FishIpcPassiveHealModuleComponent> _healQuery = default!;
    [Dependency] private EntityQuery<FishIpcModuleComponent> _moduleQuery = default!;

    private const float UpdateInterval = 1f;

    private readonly DamageSpecifier _toApply = new();
    private float _accumulator;

    /// <summary>
    /// Обновляет время старта накопления при установке модуля.
    /// </summary>
    public void ResetAccumulateTimer(EntityUid moduleUid)
    {
        if (_healQuery.TryComp(moduleUid, out var healComp))
            healComp.LastAccumulateTime = _timing.CurTime;
    }

    /// <summary>
    /// Фиксирует накопленное лечение для всех установленных модулей ремонта хоста.
    /// </summary>
    public void SyncHostHealTimers(Entity<FishIpcModuleHostComponent> host, bool ignoreDead = false)
    {
        if (host.Comp.ModuleContainer is not { } container)
            return;

        foreach (var moduleUid in container.ContainedEntities)
        {
            if (_healQuery.HasComp(moduleUid))
                SyncAccumulatedHeal(moduleUid, ignoreDead: ignoreDead);
        }
    }

    /// <summary>
    /// Обновляет точку отсчёта для всех модулей ремонта хоста (при переходе в/из Dead).
    /// </summary>
    public void ResetHostHealTimers(Entity<FishIpcModuleHostComponent> host)
    {
        if (host.Comp.ModuleContainer is not { } container)
            return;

        var now = _timing.CurTime;
        foreach (var moduleUid in container.ContainedEntities)
        {
            if (_healQuery.TryComp(moduleUid, out var healComp))
                healComp.LastAccumulateTime = now;
        }
    }

    /// <summary>
    /// Фиксирует накопленное лечение за время с прошлого замера (до смены состояния модуля/шасси).
    /// </summary>
    public void SyncAccumulatedHeal(
        EntityUid moduleUid,
        EntityUid? hostOverride = null,
        bool checkInstalled = true,
        bool ignoreDead = false)
    {
        if (!_healQuery.TryComp(moduleUid, out var healComp) || !_moduleQuery.TryComp(moduleUid, out var module))
            return;

        var healedSeconds = AccumulateFromLastSample(healComp, module, _timing.CurTime, hostOverride, checkInstalled, ignoreDead);
        if (healedSeconds > 0f)
            healComp.ApplyTimer += healedSeconds;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _accumulator += frameTime;
        if (_accumulator < UpdateInterval)
            return;

        _accumulator = 0f;
        TickHeal(_timing.CurTime);
    }

    private void TickHeal(TimeSpan now)
    {
        var query = EntityQueryEnumerator<FishIpcPassiveHealModuleComponent, FishIpcModuleComponent>();
        while (query.MoveNext(out _, out var healComp, out var module))
        {
            if (!module.Installed || module.InstalledEntity is not { } host)
                continue;

            var healedSeconds = AccumulateFromLastSample(healComp, module, now);
            if (healedSeconds > 0f)
                healComp.ApplyTimer += healedSeconds;

            if (healComp.ApplyTimer < 1f)
                continue;

            if (TerminatingOrDeleted(host) || Paused(host) || _mobState.IsDead(host) || !_modules.IsChassisPowered(host))
                continue;

            healComp.ApplyTimer -= MathF.Floor(healComp.ApplyTimer);
            Flush(healComp, host);
        }
    }

    private float AccumulateFromLastSample(
        FishIpcPassiveHealModuleComponent healComp,
        FishIpcModuleComponent module,
        TimeSpan now,
        EntityUid? hostOverride = null,
        bool checkInstalled = true,
        bool ignoreDead = false)
    {
        if (healComp.LastAccumulateTime is not { } lastSample || now <= lastSample)
        {
            healComp.LastAccumulateTime = now;
            return 0f;
        }

        var dt = (float) (now - lastSample).TotalSeconds;
        healComp.LastAccumulateTime = now;

        var host = hostOverride ?? module.InstalledEntity;
        if (host is not { } hostUid)
            return 0f;

        if (checkInstalled && !module.Installed)
            return 0f;

        if (!healComp.Enabled
            || TerminatingOrDeleted(hostUid)
            || Paused(hostUid)
            || (!ignoreDead && _mobState.IsDead(hostUid))
            || !_modules.IsChassisPowered(hostUid)
            || _damageable.GetTotalDamage(hostUid) <= 0
            || _modules.GetHostChargeFraction(hostUid) < module.MinChargeFraction)
            return 0f;

        Accumulate(healComp, dt);
        return dt;
    }

    private static void Accumulate(FishIpcPassiveHealModuleComponent healComp, float frameTime)
    {
        foreach (var (key, perSecond) in healComp.HealPerSecond.DamageDict)
        {
            healComp.Accumulator.TryGetValue(key, out var acc);
            healComp.Accumulator[key] = acc + perSecond.Float() * frameTime;
        }
    }

    private void Flush(FishIpcPassiveHealModuleComponent healComp, EntityUid host)
    {
        _toApply.DamageDict.Clear();

        foreach (var (key, acc) in healComp.Accumulator)
        {
            var cents = (int) MathF.Truncate(acc * 100f);
            if (cents == 0)
                continue;

            var apply = cents / 100f;
            healComp.Accumulator[key] = acc - apply;
            _toApply.DamageDict[key] = FixedPoint2.New(apply);
        }

        if (_toApply.Empty)
            return;

        // Разброс урона (до −30%) съедает порцию 0.01. Ремонт — ровный поток раз в секунду.
        _damageable.TryChangeDamage(
            host,
            _toApply,
            ignoreResistances: true,
            interruptsDoAfters: false,
            ignoreVariance: true);
    }
}
