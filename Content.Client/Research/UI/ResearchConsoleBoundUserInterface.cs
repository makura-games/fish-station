using Content.Client._Fish.Research.UI; // Fish-edit: окно консоли исследований
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client.Research.UI;

[UsedImplicitly]
public sealed class ResearchConsoleBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    // Fish-start: тип окна консоли РНД
    /*
    private ResearchConsoleMenu? _consoleMenu;
    */
    private FishResearchWindow? _consoleMenu;
    // Fish-end

    public ResearchConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Fish-start: открываем окно исследований Fish
        /*
        var owner = Owner;

        _consoleMenu = this.CreateWindow<ResearchConsoleMenu>();
        _consoleMenu.SetEntity(owner);
        */
        _consoleMenu = this.CreateWindow<FishResearchWindow>();
        // Fish-end

        _consoleMenu.OnTechnologyCardPressed += id =>
        {
            SendMessage(new ConsoleUnlockTechnologyMessage(id));
        };

        _consoleMenu.OnServerButtonPressed += () =>
        {
            SendMessage(new ConsoleServerSelectionMessage());
        };
    }

    public override void OnProtoReload(PrototypesReloadedEventArgs args)
    {
        base.OnProtoReload(args);

        // Fish-start: окно использует рецепты, дисциплины и названия предметов
        /*
        if (!args.WasModified<TechnologyPrototype>())
        */
        if (!args.WasModified<TechnologyPrototype>() && !args.WasModified<LatheRecipePrototype>() &&
            !args.WasModified<TechDisciplinePrototype>() && !args.WasModified<EntityPrototype>())
            return;
        // Fish-end

        if (State is not ResearchConsoleBoundInterfaceState rState)
            return;

        // Fish-start: перестраиваем каталог после перезагрузки
        /*
        _consoleMenu?.UpdatePanels(rState);
        _consoleMenu?.UpdateInformationPanel(rState);
        */
        _consoleMenu?.Refresh(Owner, rState, force: true);
        // Fish-end
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not ResearchConsoleBoundInterfaceState castState)
            return;
        // Fish-start: обновляем окно по состоянию консоли
        /*
        _consoleMenu?.UpdatePanels(castState);
        _consoleMenu?.UpdateInformationPanel(castState);
        */
        _consoleMenu?.Refresh(Owner, castState);
        // Fish-end
    }
}
