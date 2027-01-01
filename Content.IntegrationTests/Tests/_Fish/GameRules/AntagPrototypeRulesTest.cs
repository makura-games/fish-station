using System;
using System.Collections.Generic;
using System.Linq;
using Content.Client.CharacterInfo;
using Content.Client.UserInterface.Systems.Character.Windows;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Fixtures;
using Content.Server.Chat.Managers;
using Content.Server.Mind;
using Content.Server.Roles;
using Content.Shared._Fish.Antag;
using Content.Shared.Chat;
using Content.Shared.Input;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Roles;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Fish.GameRules;

[TestFixture]
public sealed partial class AntagPrototypeRulesTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false,
        Dirty = true,
    };

    private static readonly string[] _antagIds =
    [
        "AbductorVictim", "AssaultCommander", "AssaultOperative", "BloodCultist", "Changeling", "Dragon", "FishMimic",
        "FleshCultist", "FleshCultistLeader", "Fugitive", "GenericAntagonist", "GenericFreeAgent",
        "GenericSiliconAntagonist", "GenericTeamAntagonist", "HeadRev", "InitialInfected", "LoneAbductorAntag",
        "MothershipCore", "Nukeops", "NukeopsCommander", "NukeopsMedic", "ParadoxClone", "PlanetPrisoner", "Rev",
        "SELFAgent", "SpaceNinja", "SubvertedSilicon", "Survivor", "Thief", "Traitor", "TraitorSleeper", "Wizard",
        "Xenoborg", "Zombie"
    ];

    private static readonly Dictionary<string, string> _antagRulesFromWiki = new()
    {
        ["BloodCultist"] = "fish-antag-rules-blood-cultist",
        ["Changeling"] = "fish-antag-rules-changeling",
        ["Dragon"] = "fish-antag-rules-cosmic-dragon",
        ["InitialInfected"] = "fish-antag-rules-zombie",
        ["LoneAbductorAntag"] = "fish-antag-rules-abductor",
        ["Nukeops"] = "fish-antag-rules-nukeops",
        ["NukeopsCommander"] = "fish-antag-rules-nukeops",
        ["NukeopsMedic"] = "fish-antag-rules-nukeops",
        ["Thief"] = "fish-antag-rules-thief",
        ["Traitor"] = "fish-antag-rules-traitor",
        ["TraitorSleeper"] = "fish-antag-rules-traitor",
        ["Zombie"] = "fish-antag-rules-zombie",
    };

    /// <summary>
    /// Проверяет, что ключи правил антагонистов совпадают с подтверждёнными источниками Fish Wiki.
    /// </summary>
    [Test]
    public async Task AntagonistPrototypeRulesMatchVerifiedWikiSources()
    {
        await Pair.Server.WaitAssertion(() =>
        {
            var antags = Pair.Server.ProtoMan
                .EnumeratePrototypes<AntagPrototype>()
                .ToDictionary(prototype => prototype.ID);

            // В пуле могут оставаться тестовые прототипы из других фикстур.
            Assert.That(antags.Keys.Where(id => !id.StartsWith("AntagTagTest", StringComparison.Ordinal)), Is.EquivalentTo(_antagIds));

            foreach (var id in _antagIds)
            {
                Assert.That(antags.TryGetValue(id, out var antag), Is.True, id);
                var expectedRules = _antagRulesFromWiki.GetValueOrDefault(id, string.Empty);
                Assert.That(antag.Rules?.Id ?? string.Empty, Is.EqualTo(expectedRules), antag.ID);
            }
        });
    }

    /// <summary>
    /// Проверяет повторную отправку правил в окно и чат после переподключения к тому же разуму.
    /// </summary>
    [Test]
    public async Task AntagonistRulesAreShownAgainForANewSession()
    {
        var playerManager = Server.ResolveDependency<IPlayerManager>();
        var session = playerManager.Sessions.Single();
        var username = session.Name;
        var expectedTraitorChat = Server.ResolveDependency<ILocalizationManager>().GetString("fish-antag-rules-traitor");

        await Client.WaitPost(() =>
        {
            Client.System<AntagRulesListenerSystem>().ReceivedRules.Clear();
            Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History.Clear();
        });

        await Server.WaitPost(() =>
        {
            var mindId = session.ContentData()!.Mind!.Value;
            var mind = Server.EntMan.GetComponent<MindComponent>(mindId);
            Server.System<RoleSystem>().MindAddRole(mindId, "MindRoleTraitor", mind, silent: true);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var received = Client.System<AntagRulesListenerSystem>().ReceivedRules;
            Assert.That(received, Has.Count.EqualTo(1));
            Assert.That(received[0].Rules, Is.EqualTo(new[] { "fish-antag-rules-traitor" }));

            var serverMessages = GetAntagRulesChatMessages();
            Assert.That(serverMessages, Is.EqualTo(new[] { expectedTraitorChat }));
        });
        await Client.WaitPost(() =>
        {
            Client.System<AntagRulesListenerSystem>().ReceivedRules.Clear();
            Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History.Clear();
        });

        var netManager = Client.ResolveDependency<IClientNetManager>();
        await Client.WaitPost(() => netManager.ClientDisconnect("Antagonist rules reconnect test"));
        // Клиент отключён, поэтому RunUntilSynced() здесь неприменим.
        await RunTicksSync(5);

        Client.SetConnectTarget(Server);
        var baseClient = Client.ResolveDependency<Robust.Client.IBaseClient>();
        await Client.WaitPost(() =>
        {
            baseClient.PlayerNameOverride = username;
            baseClient.ConnectToServer(new System.Net.DnsEndPoint("localhost", 1212));
        });
        await RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var received = Client.System<AntagRulesListenerSystem>().ReceivedRules;
            Assert.That(received, Has.Count.EqualTo(1));
            Assert.That(received[0].Rules, Is.EqualTo(new[] { "fish-antag-rules-traitor" }));

            var serverMessages = GetAntagRulesChatMessages();
            Assert.That(serverMessages, Is.EqualTo(new[] { expectedTraitorChat }));
        });
    }

    /// <summary>
    /// Проверяет, что в чат отправляются только новые правила без повторов и пустых ролей.
    /// </summary>
    [Test]
    public async Task AntagonistRulesChatDeduplicatesAndSkipsRolesWithoutWikiRules()
    {
        var playerManager = Server.ResolveDependency<IPlayerManager>();
        var session = playerManager.Sessions.Single();
        var loc = Server.ResolveDependency<ILocalizationManager>();
        var expectedTraitorChat = loc.GetString("fish-antag-rules-traitor");
        var expectedThiefChat = loc.GetString("fish-antag-rules-thief");

        await Client.WaitPost(() =>
        {
            Client.System<AntagRulesListenerSystem>().ReceivedRules.Clear();
            Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History.Clear();
        });

        await Server.WaitPost(() =>
        {
            var mindId = session.ContentData()!.Mind!.Value;
            var mind = Server.EntMan.GetComponent<MindComponent>(mindId);
            var roles = Server.System<RoleSystem>();
            roles.MindAddRole(mindId, "MindRoleNinja", mind, silent: true);
            roles.MindAddRole(mindId, "MindRoleTraitor", mind, silent: true);
            roles.MindAddRole(mindId, "MindRoleTraitorSleeper", mind, silent: true);
        });
        await RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            var received = Client.System<AntagRulesListenerSystem>().ReceivedRules;
            Assert.That(received, Has.Count.EqualTo(1));
            Assert.That(received[0].Rules, Is.EqualTo(new[] { "fish-antag-rules-traitor" }));
            Assert.That(GetAntagRulesChatMessages(), Is.EqualTo(new[] { expectedTraitorChat }));
        });

        await Client.WaitPost(() =>
        {
            Client.System<AntagRulesListenerSystem>().ReceivedRules.Clear();
            Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History.Clear();
        });

        await Server.WaitPost(() =>
        {
            var mindId = session.ContentData()!.Mind!.Value;
            var mind = Server.EntMan.GetComponent<MindComponent>(mindId);
            Server.System<RoleSystem>().MindAddRole(mindId, "MindRoleThief", mind, silent: true);
        });
        await RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            var received = Client.System<AntagRulesListenerSystem>().ReceivedRules;
            Assert.That(received, Has.Count.EqualTo(1));
            Assert.That(received[0].Rules, Is.EqualTo(new[] { "fish-antag-rules-traitor", "fish-antag-rules-thief" }));
            Assert.That(GetAntagRulesChatMessages(), Is.EqualTo(new[] { expectedThiefChat }));
        });
    }

    /// <summary>
    /// Проверяет, что в чате сначала идут исходные сообщения роли/брифинга, а затем правила.
    /// </summary>
    [Test]
    public async Task AntagonistRulesAppearInChatAfterRoleAndBriefingMessages()
    {
        var playerManager = Server.ResolveDependency<IPlayerManager>();
        var session = playerManager.Sessions.Single();
        var loc = Server.ResolveDependency<ILocalizationManager>();
        var expectedTraitorChat = loc.GetString("fish-antag-rules-traitor");
        const string briefingMarker = "Test traitor briefing before rules";

        await Client.WaitPost(() =>
        {
            Client.System<AntagRulesListenerSystem>().ReceivedRules.Clear();
            Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History.Clear();
        });

        await Server.WaitPost(() =>
        {
            var mindId = session.ContentData()!.Mind!.Value;
            var mind = Server.EntMan.GetComponent<MindComponent>(mindId);
            Server.System<RoleSystem>().MindAddRole(mindId, "MindRoleTraitor", mind, silent: true);
            Server.ResolveDependency<IChatManager>().DispatchServerMessage(session, briefingMarker);
        });
        await RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            var history = Client.ResolveDependency<IUserInterfaceManager>()
                .GetUIController<ChatUIController>()
                .History
                .Where(entry => entry.Msg.Channel == ChatChannel.Server)
                .Select(entry => entry.Msg.Message)
                .ToList();

            var briefingIndex = history.IndexOf(briefingMarker);
            var roleUpdateIndex = history.FindIndex(msg => msg.StartsWith("Ваша роль:", StringComparison.Ordinal));
            var rulesIndex = history.IndexOf(expectedTraitorChat);

            Assert.That(briefingIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(roleUpdateIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(rulesIndex, Is.GreaterThan(briefingIndex));
            Assert.That(rulesIndex, Is.GreaterThan(roleUpdateIndex));
        });
    }

    /// <summary>
    /// Проверяет отображение правил антагониста внизу меню персонажа (на клавише U) после целей.
    /// </summary>
    [Test]
    public async Task CharacterInfoIncludesAntagonistRulesAfterObjectives()
    {
        var playerManager = Server.ResolveDependency<IPlayerManager>();
        var session = playerManager.Sessions.Single();
        var loc = Server.ResolveDependency<ILocalizationManager>();
        var expectedHeader = loc.GetString("fish-antag-rules-character-header");
        var expectedTraitorRules = loc.GetString("fish-antag-rules-traitor");

        await Server.WaitPost(() =>
        {
            var mindId = session.ContentData()!.Mind!.Value;
            var mind = Server.EntMan.GetComponent<MindComponent>(mindId);
            var roles = Server.System<RoleSystem>();
            roles.MindAddRole(mindId, "MindRoleNinja", mind, silent: true);
        });
        await RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            var entity = Client.ResolveDependency<Robust.Client.Player.IPlayerManager>().LocalEntity!.Value;
            var controls = Client.System<CharacterInfoSystem>().GetCharacterInfoControls(entity);
            Assert.That(controls.OfType<BoxContainer>().Any(box =>
                box.Children.OfType<Label>().Any(label => label.Text == expectedHeader)), Is.False);
        });

        await Server.WaitPost(() =>
        {
            var mindId = session.ContentData()!.Mind!.Value;
            var mind = Server.EntMan.GetComponent<MindComponent>(mindId);
            Server.System<RoleSystem>().MindAddRole(mindId, "MindRoleTraitor", mind, silent: true);
            Assert.That(Server.System<MindSystem>().TryAddObjective(mindId, mind, "EscapeShuttleObjective"), Is.True);
        });
        await RunUntilSynced();

        await Client.WaitPost(() =>
        {
            var inputMan = Client.ResolveDependency<IInputManager>();
            var inputSys = Client.System<InputSystem>();
            var timing = Client.ResolveDependency<IGameTiming>();
            var clientPlayer = Client.ResolveDependency<Robust.Client.Player.IPlayerManager>();
            var funcId = inputMan.NetworkBindMap.KeyFunctionID(ContentKeyFunctions.OpenCharacterMenu);
            var message = new ClientFullInputCmdMessage(timing.CurTick, timing.TickFraction, funcId)
            {
                State = BoundKeyState.Down,
            };
            inputSys.HandleInputCommand(clientPlayer.LocalSession, ContentKeyFunctions.OpenCharacterMenu, message);
        });
        await RunUntilSynced();

        var hasWindowRules = false;
        for (var i = 0; i < 20 && !hasWindowRules; i++)
        {
            await Client.WaitPost(() =>
            {
                var uiMan = Client.ResolveDependency<IUserInterfaceManager>();
                var window = uiMan.WindowRoot.Children.OfType<CharacterWindow>().FirstOrDefault(w => w.IsOpen);
                hasWindowRules = window != null && window.Objectives.Children
                    .OfType<BoxContainer>()
                    .Any(box => box.Children.OfType<Label>().Any(label => label.Text == expectedHeader));
            });

            if (!hasWindowRules)
                await RunTicksSync(1);
        }

        await Client.WaitAssertion(() =>
        {
            var uiMan = Client.ResolveDependency<IUserInterfaceManager>();
            var window = uiMan.WindowRoot.Children.OfType<CharacterWindow>().FirstOrDefault(w => w.IsOpen);
            var entity = Client.ResolveDependency<Robust.Client.Player.IPlayerManager>().LocalEntity!.Value;
            var controls = Client.System<CharacterInfoSystem>().GetCharacterInfoControls(entity);

            var rulesBoxes = controls.OfType<BoxContainer>()
                .Where(box => box.Children.OfType<Label>().Any(label => label.Text == expectedHeader))
                .ToList();
            Assert.That(rulesBoxes, Has.Count.EqualTo(1));

            var rulesText = rulesBoxes[0].Children.OfType<RichTextLabel>().Single().GetMessage();
            Assert.That(rulesText, Is.EqualTo(expectedTraitorRules));

            Assert.That(window, Is.Not.Null);
            var children = window!.Objectives.Children.ToList();
            var rulesWindowIndex = children.FindIndex(c => c is BoxContainer box
                && box.Children.OfType<Label>().Any(label => label.Text == expectedHeader));
            Assert.That(rulesWindowIndex, Is.GreaterThan(0));
            Assert.That(rulesWindowIndex, Is.EqualTo(children.Count - 1));
        });
    }

    private string[] GetAntagRulesChatMessages()
    {
        return Client.ResolveDependency<IUserInterfaceManager>()
            .GetUIController<ChatUIController>()
            .History
            .Where(entry => entry.Msg.Channel == ChatChannel.Server
                && entry.Msg.Message.StartsWith("OOC:", StringComparison.Ordinal))
            .Select(entry => entry.Msg.Message)
            .ToArray();
    }

    private sealed partial class AntagRulesListenerSystem : EntitySystem
    {
        [Dependency] private INetManager _net = default!;

        public readonly List<FishAntagRulesEvent> ReceivedRules = new();

        public override void Initialize()
        {
            base.Initialize();

            if (_net.IsClient)
                SubscribeNetworkEvent<FishAntagRulesEvent>(OnRulesReceived);
        }

        private void OnRulesReceived(FishAntagRulesEvent args)
        {
            ReceivedRules.Add(args);
        }
    }
}
