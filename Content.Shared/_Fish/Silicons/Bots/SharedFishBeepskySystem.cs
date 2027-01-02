using Content.Shared._Fish.Silicons.Bots.Components;
using Content.Shared.Emag.Systems;

namespace Content.Shared._Fish.Silicons.Bots;

/// <summary>
/// Fish: общая обработка EMAG для Бипски. Клиент и сервер одинаково помечают событие обработанным,
/// чтобы списание заряда и EmaggedComponent предсказывались клиентом.
/// </summary>
public abstract partial class SharedFishBeepskySystem : EntitySystem
{
    [Dependency] private EmagSystem _emag = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishBeepskyComponent, GotEmaggedEvent>(OnEmagged);
    }

    protected virtual void OnEmagged(Entity<FishBeepskyComponent> ent, ref GotEmaggedEvent args)
    {
        if (!CanEmag(ent, args.Type))
            return;

        args.Handled = true;
    }

    protected bool CanEmag(Entity<FishBeepskyComponent> ent, EmagType type)
    {
        return _emag.CompareFlag(type, EmagType.Interaction) &&
               !_emag.CheckFlag(ent, EmagType.Interaction);
    }
}
