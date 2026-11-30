using Content.Shared._Fish.Ipc.Modules;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;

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

    private const float UpdateInterval = 1f;

    private readonly DamageSpecifier _toApply = new();
    private float _accumulator;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _accumulator += frameTime;
        if (_accumulator < UpdateInterval)
            return;

        var elapsed = _accumulator;
        _accumulator = 0f;

        TickHeal(elapsed);
    }

    private void TickHeal(float elapsed)
    {
        var query = EntityQueryEnumerator<FishIpcPassiveHealModuleComponent, FishIpcModuleComponent>();
        while (query.MoveNext(out _, out var healComp, out var module))
        {
            if (!module.Installed || module.InstalledEntity is not { } host)
                continue;

            if (!healComp.Enabled)
                continue;

            if (TerminatingOrDeleted(host) || _mobState.IsDead(host))
                continue;

            if (!_modules.IsChassisPowered(host))
                continue;

            if (_damageable.GetTotalDamage(host) <= 0)
                continue;

            var fraction = _modules.GetHostChargeFraction(host);
            if (fraction < module.MinChargeFraction)
                continue;

            Accumulate(healComp, elapsed);
            healComp.ApplyTimer += elapsed;
            if (healComp.ApplyTimer < 1f)
                continue;

            healComp.ApplyTimer -= MathF.Floor(healComp.ApplyTimer);
            Flush(healComp, host);
        }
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
