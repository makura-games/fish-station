using System.Collections.Generic;
using System.Linq;
using Content.Client.CharacterInfo;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Systems.Ghost.Controls.Roles;
using Content.Shared._Fish.Antag;
using Content.Shared.Mind;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Fish.Antag;

public sealed partial class FishAntagRulesClientSystem : SharedFishAntagRulesSystem
{
    [Dependency] private CharacterInfoSystem _characterInfo = default!;
    [Dependency] private SharedMindSystem _mind = default!;

    private GhostRoleRulesWindow? _window;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<FishAntagRulesEvent>(OnAntagRulesReceived);
        SubscribeLocalEvent<CharacterInfoSystem.GetCharacterInfoControlsEvent>(OnGetCharacterInfoControls);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
        _window = null;
    }

    private void OnAntagRulesReceived(FishAntagRulesEvent ev)
    {
        var rules = string.Join("\n\n", ev.Rules.Select(Loc.GetString));
        _window?.Close();
        _window = new GhostRoleRulesWindow(rules);
        _window.OnClose += () => _window = null;
        _window.OpenCentered();

        _characterInfo.RequestCharacterInfo();
    }

    private void OnGetCharacterInfoControls(ref CharacterInfoSystem.GetCharacterInfoControlsEvent ev)
    {
        if (!_mind.TryGetMind(ev.Entity, out _, out var mind))
            return;

        var ruleIds = GetMindRuleIds(mind);
        if (ruleIds.Count == 0)
            return;

        var rulesTexts = new List<string>();
        foreach (var ruleId in ruleIds)
        {
            var text = Loc.GetString(ruleId);
            if (!string.IsNullOrWhiteSpace(text))
                rulesTexts.Add(text);
        }

        if (rulesTexts.Count == 0)
            return;

        var container = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(0, 8, 0, 4),
            SeparationOverride = 4,
        };

        var header = new Label
        {
            Text = Loc.GetString("fish-antag-rules-character-header"),
            HorizontalAlignment = Control.HAlignment.Center,
            StyleClasses = { StyleClass.LabelHeading },
            FontColorOverride = Color.Orange,
        };

        var body = new RichTextLabel
        {
            SetWidth = 350,
            HorizontalAlignment = Control.HAlignment.Left,
        };
        body.SetMessage(FormattedMessage.FromMarkupPermissive(string.Join("\n\n", rulesTexts)));

        container.AddChild(header);
        container.AddChild(body);
        ev.Controls.Add(container);
    }
}
