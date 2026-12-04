using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Actions;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Radio;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.AlertLevel;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Electrocution;
using Content.Shared.Eye;
using Content.Shared.GameTicking;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Overlays;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station;
using Content.Shared.Station.Components;
using Content.Shared.Tag;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Fish.ObrNadzor;

public sealed partial class ObrNadzorSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private AlertLevelSystem _alertLevel = default!;
    [Dependency] private ApcSystem _apc = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedStationSystem _station = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedVirtualItemSystem _virtualItem = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    [Dependency] private EntityQuery<AccessReaderComponent> _accessReaderQuery = default!;
    [Dependency] private EntityQuery<ActiveRadioComponent> _activeRadioQuery = default!;
    [Dependency] private EntityQuery<ApcComponent> _apcQuery = default!;
    [Dependency] private EntityQuery<EyeComponent> _eyeQuery = default!;
    [Dependency] private EntityQuery<HandsComponent> _handsQuery = default!;
    [Dependency] private EntityQuery<HeadsetComponent> _headsetQuery = default!;
    [Dependency] private EntityQuery<IgnoreUIRangeComponent> _ignoreUiRangeQuery = default!;
    [Dependency] private EntityQuery<IntrinsicRadioReceiverComponent> _intrinsicRadioReceiverQuery = default!;
    [Dependency] private EntityQuery<NavMapBeaconComponent> _navMapBeaconQuery = default!;
    [Dependency] private EntityQuery<NavMapComponent> _navMapQuery = default!;
    [Dependency] private EntityQuery<ObrNadzorConsoleComponent> _consoleQuery = default!;
    [Dependency] private EntityQuery<ObrNadzorOperatorComponent> _operatorQuery = default!;
    [Dependency] private EntityQuery<ObrNadzorSessionComponent> _sessionQuery = default!;
    [Dependency] private EntityQuery<RelayInputMoverComponent> _relayQuery = default!;
    [Dependency] private EntityQuery<ShowCrewIconsComponent> _crewIconsQuery = default!;
    [Dependency] private EntityQuery<ShowElectrocutionHUDComponent> _electrocutionHudQuery = default!;
    [Dependency] private EntityQuery<ShowHealthBarsComponent> _healthBarsQuery = default!;
    [Dependency] private EntityQuery<ShowHealthIconsComponent> _healthIconsQuery = default!;
    [Dependency] private EntityQuery<ShowJobIconsComponent> _jobIconsQuery = default!;
    [Dependency] private EntityQuery<ShowSatiationIconsComponent> _satiationIconsQuery = default!;
    [Dependency] private EntityQuery<StationAiHeldComponent> _stationAiHeldQuery = default!;
    [Dependency] private EntityQuery<StationAiOverlayComponent> _stationAiOverlayQuery = default!;
    [Dependency] private EntityQuery<StationMemberComponent> _stationMemberQuery = default!;

    private static readonly EntProtoId ReleaseAction = "FishActionObrNadzorRelease";
    private static readonly ProtoId<TagPrototype> PreventAccessLoggingTag = "PreventAccessLogging";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ObrNadzorConsoleComponent, BeforeActivatableUIOpenEvent>(OnBeforeUiOpen);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, ActivatableUIOpenAttemptEvent>(OnUiOpenAttempt);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, BoundUIClosedEvent>(OnUiClosed);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, PowerChangedEvent>(OnConsolePowerChanged);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, ComponentShutdown>(OnConsoleShutdown);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, EntityTerminatingEvent>(OnConsoleTerminating);

        Subs.BuiEvents<ObrNadzorConsoleComponent>(ObrNadzorUiKey.Key, subs =>
        {
            subs.Event<ObrNadzorBeaconChosenBuiMsg>(OnBeaconChosen);
            subs.Event<ObrNadzorTakeoverBuiMsg>(OnTakeoverMsg);
            subs.Event<ObrNadzorStopObserveBuiMsg>(OnStopObserveMsg);
            subs.Event<ObrNadzorReleaseSessionBuiMsg>(OnReleaseMsg);
        });

        SubscribeLocalEvent<ObrNadzorReleaseSessionEvent>(OnReleaseAction);

        SubscribeLocalEvent<ObrNadzorSessionComponent, ComponentShutdown>(OnSessionShutdown);
        SubscribeLocalEvent<ObrNadzorSessionComponent, EntityTerminatingEvent>(OnSessionTerminating);
        SubscribeLocalEvent<ObrNadzorOperatorComponent, MobStateChangedEvent>(OnOperatorMobStateChanged);

        SubscribeLocalEvent<ObrNadzorEyeComponent, EntityTerminatingEvent>(OnEyeTerminating);

        SubscribeLocalEvent<PlayerDetachedEvent>(OnAnyPlayerDetached);
        SubscribeLocalEvent<RadioReceiveAttemptEvent>(OnRadioReceiveAttempt);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CancelPendingBlackouts();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        CancelPendingBlackouts();
    }

    private void OnAnyPlayerDetached(PlayerDetachedEvent ev)
    {
        var query = EntityQueryEnumerator<ObrNadzorConsoleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.OperatorBody == ev.Entity)
            {
                EndSession((uid, comp));
                continue;
            }

            if (comp.Opener == ev.Entity && comp.RemoteEntity == null)
            {
                ClearTargeting((uid, comp));
                RefreshUiState((uid, comp));
            }
        }
    }

    private void OnRadioReceiveAttempt(ref RadioReceiveAttemptEvent ev)
    {
        // Если у оператора надета гарнитура, глушим на ней каналы, которые уже принимает сам оператор (без дубликатов).
        if (_headsetQuery.TryComp(ev.RadioReceiver, out var headset) && headset.IsEquipped)
        {
            var wearer = Transform(ev.RadioReceiver).ParentUid;
            if (_operatorQuery.TryComp(wearer, out var wearerOp) && wearerOp.ObservedChannels.Contains(ev.Channel.ID))
                ev.Cancelled = true;

            return;
        }

        // Для перехваченных станцией каналов проверяем карту целевого глаза (если это не личный канал и не LongRange).
        if (!_operatorQuery.TryComp(ev.RadioReceiver, out var op))
            return;

        if (!op.ObservedChannels.Contains(ev.Channel.ID))
            return;

        if (op.PreviousReceiveAllChannels || op.PreviousChannels.Contains(ev.Channel.ID))
            return;

        if (ev.Channel.LongRange)
            return;

        if (op.Eye is not { } eye || !Exists(eye))
        {
            ev.Cancelled = true;
            return;
        }

        var sourceMap = Transform(ev.RadioSource).MapID;
        var eyeMap = Transform(eye).MapID;
        if (sourceMap != eyeMap && !op.PreviousGlobalReceive && sourceMap != Transform(ev.RadioReceiver).MapID)
            ev.Cancelled = true;
    }

    private void OnUiOpenAttempt(Entity<ObrNadzorConsoleComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!_access.IsAllowed(args.User, ent))
        {
            args.Cancel();
            return;
        }

        // Занято только на этапе выбора маяка (ещё без сессии глаза).
        if (ent.Comp.Opener != null && ent.Comp.Opener != args.User && ent.Comp.RemoteEntity == null)
        {
            _popup.PopupEntity(Loc.GetString("obr-nadzor-console-occupied"), args.User, args.User);
            args.Cancel();
        }
    }

    private void OnBeforeUiOpen(Entity<ObrNadzorConsoleComponent> ent, ref BeforeActivatableUIOpenEvent args)
    {
        RefreshUiState(ent);
    }

    private void OnUiClosed(Entity<ObrNadzorConsoleComponent> ent, ref BoundUIClosedEvent args)
    {
        // Оператор закрыл UI до takeover — освобождаем выбор маяка.
        if (ent.Comp.RemoteEntity != null)
            return;

        if (ent.Comp.Opener != args.Actor)
            return;

        ClearTargeting(ent);
        RefreshUiState(ent);
    }

    private void OnConsolePowerChanged(Entity<ObrNadzorConsoleComponent> ent, ref PowerChangedEvent args)
    {
        if (args.Powered)
            return;

        ForceCleanupConsole(ent);
        _ui.CloseUi(ent.Owner, ObrNadzorUiKey.Key);
    }

    private void OnConsoleShutdown(Entity<ObrNadzorConsoleComponent> ent, ref ComponentShutdown args)
    {
        ForceCleanupConsole(ent);
    }

    private void OnConsoleTerminating(Entity<ObrNadzorConsoleComponent> ent, ref EntityTerminatingEvent args)
    {
        ForceCleanupConsole(ent);
    }

    private void ForceCleanupConsole(Entity<ObrNadzorConsoleComponent> ent)
    {
        if (ent.Comp.RemoteEntity != null || ent.Comp.OperatorBody != null)
        {
            EndSession(ent);
            return;
        }

        if (ent.Comp.Opener != null || ent.Comp.TargetBeacon != null || ent.Comp.TargetStation != null)
        {
            ClearTargeting(ent);
            if (Exists(ent.Owner) && !Terminating(ent.Owner))
                RefreshUiState(ent);
        }
    }

    private void RefreshUiState(Entity<ObrNadzorConsoleComponent> ent)
    {
        var stations = _station.GetStations();
        var result = new Dictionary<int, ObrNadzorStationBeacons>();

        foreach (var station in stations)
        {
            if (!TryComp(station, out MetaDataComponent? meta) || meta.EntityPrototype == null)
                continue;

            if (!ent.Comp.StationWhitelist.Contains(meta.EntityPrototype.ID))
                continue;

            if (_station.GetLargestGrid(station) is not { } grid)
                continue;

            if (!_navMapQuery.TryComp(grid, out var navMap))
                continue;

            result.Add(station.Id, new ObrNadzorStationBeacons
            {
                Name = meta.EntityName,
                StationId = station.Id,
                Beacons = [.. navMap.Beacons.Values],
            });
        }

        _ui.SetUiState(ent.Owner, ObrNadzorUiKey.Key, new ObrNadzorBuiState
        {
            Stations = result,
            Observing = ent.Comp.Opener != null && ent.Comp.RemoteEntity == null,
            SessionActive = ent.Comp.RemoteEntity != null,
        });
    }

    private void CloseOtherUsers(EntityUid console, EntityUid actor)
    {
        // Снимок: CloseUi мутирует Actors во время перебора.
        var actors = _ui.GetActors(console, ObrNadzorUiKey.Key).ToArray();
        foreach (var uid in actors)
        {
            if (uid == actor)
                continue;

            _ui.CloseUi(console, ObrNadzorUiKey.Key, uid);
        }
    }

    private bool TryValidateBeacon(Entity<ObrNadzorConsoleComponent> ent, EntityUid beacon, [NotNullWhen(true)] out EntityUid? station)
    {
        station = null;

        if (!Exists(beacon) || !_navMapBeaconQuery.HasComp(beacon))
            return false;

        station = _station.GetOwningStation(beacon);
        if (station == null || !Exists(station.Value))
            return false;

        if (!TryComp(station.Value, out MetaDataComponent? meta) || meta.EntityPrototype == null)
            return false;

        return ent.Comp.StationWhitelist.Contains(meta.EntityPrototype.ID);
    }

    private bool HasConsoleAccess(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (!_accessReaderQuery.TryComp(ent.Owner, out var reader) || !reader.Enabled)
            return true;

        var accessSources = _access.FindPotentialAccessItems(actor);
        var access = _access.FindAccessTags(actor, accessSources);
        _access.FindStationRecordKeys(actor, out var stationKeys, accessSources);
        return _access.IsAllowed(access, stationKeys, ent.Owner, reader);
    }
}
