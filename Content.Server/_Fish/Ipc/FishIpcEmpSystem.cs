using Content.Shared._Fish.Ipc;
using Content.Shared._Fish.Ipc.Modules;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;

namespace Content.Server._Fish.Ipc;

/// <summary>EMP: burn + shock (Paradise EMP на IPC), либо полный иммунитет с экраном за счёт половины заряда батареи.</summary>
public sealed partial class FishIpcEmpSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private PowerCellSystem _powerCell = default!;
    [Dependency] private SharedBatterySystem _battery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishIpcComponent, EmpPulseEvent>(OnEmp);
    }

    private void OnEmp(Entity<FishIpcComponent> ent, ref EmpPulseEvent args)
    {
        var uid = ent.Owner;
        args.Affected = true;

        var mult = 1f;
        var screened = false;
        if (TryComp<FishIpcEmpScreenHostComponent>(uid, out var screen))
        {
            screened = true;
            mult = screen.DamageMultiplier;
            if (!screen.BlockDisable)
                args.Disabled = true;

            if (screen.BatteryDrainFraction > 0f && _powerCell.TryGetBatteryFromSlot(uid, out var batteryEnt))
            {
                var (charge, _) = _battery.GetCharge(batteryEnt.Value.Owner);
                if (charge > 0f)
                    _powerCell.TryUseCharge(uid, charge * screen.BatteryDrainFraction);
            }
        }
        else
        {
            args.Disabled = true;
        }

        if (mult > 0f)
        {
            var energy = Math.Clamp(args.EnergyConsumption / 1000f, 5f, 60f) * mult;
            _damageable.TryChangeDamage(uid, new DamageSpecifier
            {
                DamageDict =
                {
                    ["Heat"] = energy * 0.6f,
                    ["Shock"] = energy * 0.4f,
                }
            }, true, false, origin: args.User);
        }

        _popup.PopupEntity(
            Loc.GetString(screened ? "fish-ipc-emp-hit-screened" : "fish-ipc-emp-hit"),
            uid,
            uid,
            PopupType.LargeCaution);
    }
}
