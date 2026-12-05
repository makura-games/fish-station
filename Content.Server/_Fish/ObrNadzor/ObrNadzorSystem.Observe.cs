using System.Diagnostics.CodeAnalysis;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Electrocution;
using Content.Shared.Interaction.Components;
using Content.Shared.Overlays;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.ObrNadzor;

public sealed partial class ObrNadzorSystem
{
    private static readonly List<ProtoId<DamageContainerPrototype>> AiHealthBarContainers =
    [
        "Biological",
        "Inorganic",
        "Silicon",
        "Mech",
    ];

    private void OnBeaconChosen(Entity<ObrNadzorConsoleComponent> ent, ref ObrNadzorBeaconChosenBuiMsg args)
    {
        TrySelectBeacon(ent, args.Actor, args.Beacon.NetEnt);
    }

    private void OnStopObserveMsg(Entity<ObrNadzorConsoleComponent> ent, ref ObrNadzorStopObserveBuiMsg args)
    {
        TryStopObserve(ent, args.Actor);
    }

    public bool CanSelectBeacon(
        Entity<ObrNadzorConsoleComponent> ent,
        EntityUid actor,
        EntityUid beacon,
        [NotNullWhen(true)] out EntityUid? station,
        bool quiet = false)
    {
        station = null;

        if (ent.Comp.RemoteEntity != null)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("obr-nadzor-session-active"), actor, actor);
            return false;
        }

        if (!HasConsoleAccess(ent, actor))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("lock-comp-has-user-access-fail"), ent, actor);
            return false;
        }

        return TryValidateBeacon(ent, beacon, out station);
    }

    public bool TrySelectBeacon(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor, NetEntity beaconNetEnt)
    {
        var beacon = GetEntity(beaconNetEnt);
        if (!CanSelectBeacon(ent, actor, beacon, out var station))
            return false;

        // Сбросить выбор на другой консоли у того же актёра.
        if (TryGetConsoleForOpener(actor, out var previous) && previous.Owner != ent.Owner)
            ClearTargeting(previous);

        CloseOtherUsers(ent, actor);

        ent.Comp.Opener = actor;
        ent.Comp.TargetBeacon = beacon;
        ent.Comp.TargetStation = station;
        Dirty(ent);
        RefreshUiState(ent);
        return true;
    }

    public bool CanStopObserve(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (ent.Comp.Opener != actor)
            return false;

        // Сессию глаза снимает только Release — StopObserve чистит только выбор маяка.
        return ent.Comp.RemoteEntity == null;
    }

    public bool TryStopObserve(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (!CanStopObserve(ent, actor))
            return false;

        ClearTargeting(ent);
        RefreshUiState(ent);
        return true;
    }

    private bool TryGetConsoleForOpener(EntityUid actor, out Entity<ObrNadzorConsoleComponent> console)
    {
        var query = EntityQueryEnumerator<ObrNadzorConsoleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Opener != actor)
                continue;

            console = (uid, comp);
            return true;
        }

        console = default;
        return false;
    }

    private void ClearTargeting(Entity<ObrNadzorConsoleComponent> ent)
    {
        ent.Comp.Opener = null;
        ent.Comp.TargetBeacon = null;
        ent.Comp.TargetStation = null;
        Dirty(ent);
    }

    private void SetEye(EntityUid uid, EntityUid eye, Entity<ObrNadzorConsoleComponent> console)
    {
        if (_eyeQuery.TryComp(uid, out var eyeComp))
        {
            var overlay = EnsureComp<StationAiOverlayComponent>(uid);
            overlay.AllowCrossGrid = true;
            Dirty(uid, overlay);

            _eye.RefreshVisibilityMask(uid);
            _eye.SetTarget(uid, eye, eyeComp);
            _eye.SetDrawFov(uid, false, eyeComp);
            _mover.SetRelay(uid, eye);
        }

        GrantAiCapabilitiesAndRadio(uid, eye, console);
    }

    private void RemoveEye(EntityUid uid)
    {
        RevokeAiCapabilitiesAndRadio(uid);

        if (!_eyeQuery.TryComp(uid, out var eyeComp))
            return;

        _mover.RemoveRelay(uid);
        RemCompDeferred<StationAiOverlayComponent>(uid);
        _eye.SetTarget(uid, null, eyeComp);
        _eye.SetDrawFov(uid, true, eyeComp);
    }

    private void GrantAiCapabilitiesAndRadio(EntityUid uid, EntityUid eye, Entity<ObrNadzorConsoleComponent> console)
    {
        var op = EnsureComp<ObrNadzorOperatorComponent>(uid);
        op.Console = console;
        op.Eye = eye;

        // Даём возможности глаза ИИ (радиальное меню, взаимодействие с техникой и обзор), сохраняя речь от своего лица.
        op.AddedStationAiHeld = !_stationAiHeldQuery.HasComp(uid);
        if (op.AddedStationAiHeld)
            EnsureComp<StationAiHeldComponent>(uid);

        op.AddedIgnoreUiRange = !_ignoreUiRangeQuery.HasComp(uid);
        if (op.AddedIgnoreUiRange)
            EnsureComp<IgnoreUIRangeComponent>(uid);

        op.AddedShowElectrocutionHud = !_electrocutionHudQuery.HasComp(uid);
        if (op.AddedShowElectrocutionHud)
            EnsureComp<ShowElectrocutionHUDComponent>(uid);

        op.AddedShowJobIcons = !_jobIconsQuery.HasComp(uid);
        if (op.AddedShowJobIcons)
            EnsureComp<ShowJobIconsComponent>(uid);

        op.AddedShowCrewIcons = !_crewIconsQuery.HasComp(uid);
        if (op.AddedShowCrewIcons)
            EnsureComp<ShowCrewIconsComponent>(uid);

        op.AddedShowSatiationIcons = !_satiationIconsQuery.HasComp(uid);
        if (op.AddedShowSatiationIcons)
            EnsureComp<ShowSatiationIconsComponent>(uid);

        op.AddedShowHealthIcons = !_healthIconsQuery.HasComp(uid);
        if (op.AddedShowHealthIcons)
        {
            var healthIcons = EnsureComp<ShowHealthIconsComponent>(uid);
            healthIcons.DamageContainers = [.. AiHealthBarContainers];
            Dirty(uid, healthIcons);
        }

        op.AddedShowHealthBars = !_healthBarsQuery.HasComp(uid);
        if (op.AddedShowHealthBars)
        {
            var healthBars = EnsureComp<ShowHealthBarsComponent>(uid);
            healthBars.DamageContainers = [.. AiHealthBarContainers];
            Dirty(uid, healthBars);
        }

        // Прослушивание только станционных каналов как у ИИ без добавления IntrinsicRadioTransmitterComponent.
        op.HadIntrinsicRadioReceiver = _intrinsicRadioReceiverQuery.HasComp(uid);
        if (!op.HadIntrinsicRadioReceiver)
            EnsureComp<IntrinsicRadioReceiverComponent>(uid);

        op.ObservedChannels = new HashSet<ProtoId<RadioChannelPrototype>>(console.Comp.ObservedRadioChannels);

        op.HadActiveRadio = _activeRadioQuery.TryComp(uid, out var activeRadio);
        if (activeRadio != null)
        {
            op.PreviousChannels = new HashSet<ProtoId<RadioChannelPrototype>>(activeRadio.Channels);
            op.PreviousReceiveAllChannels = activeRadio.ReceiveAllChannels;
            op.PreviousGlobalReceive = activeRadio.GlobalReceive;
        }
        else
        {
            op.PreviousChannels.Clear();
            op.PreviousReceiveAllChannels = false;
            op.PreviousGlobalReceive = false;
            activeRadio = EnsureComp<ActiveRadioComponent>(uid);
        }

        activeRadio.Channels.UnionWith(op.ObservedChannels);
        activeRadio.GlobalReceive = true;
        Dirty(uid, activeRadio);
        Dirty(uid, op);
    }

    private void RevokeAiCapabilitiesAndRadio(EntityUid uid)
    {
        if (!_operatorQuery.TryComp(uid, out var op))
            return;

        if (op.AddedStationAiHeld)
            RemCompDeferred<StationAiHeldComponent>(uid);

        if (op.AddedIgnoreUiRange)
            RemCompDeferred<IgnoreUIRangeComponent>(uid);

        if (op.AddedShowElectrocutionHud)
            RemCompDeferred<ShowElectrocutionHUDComponent>(uid);

        if (op.AddedShowJobIcons)
            RemCompDeferred<ShowJobIconsComponent>(uid);

        if (op.AddedShowCrewIcons)
            RemCompDeferred<ShowCrewIconsComponent>(uid);

        if (op.AddedShowSatiationIcons)
            RemCompDeferred<ShowSatiationIconsComponent>(uid);

        if (op.AddedShowHealthIcons)
            RemCompDeferred<ShowHealthIconsComponent>(uid);

        if (op.AddedShowHealthBars)
            RemCompDeferred<ShowHealthBarsComponent>(uid);

        if (!op.HadActiveRadio)
        {
            RemCompDeferred<ActiveRadioComponent>(uid);
        }
        else if (_activeRadioQuery.TryComp(uid, out var activeRadio))
        {
            activeRadio.Channels.Clear();
            activeRadio.Channels.UnionWith(op.PreviousChannels);
            activeRadio.ReceiveAllChannels = op.PreviousReceiveAllChannels;
            activeRadio.GlobalReceive = op.PreviousGlobalReceive;
            Dirty(uid, activeRadio);
        }

        if (!op.HadIntrinsicRadioReceiver)
            RemCompDeferred<IntrinsicRadioReceiverComponent>(uid);

        RemCompDeferred<ObrNadzorOperatorComponent>(uid);
    }

    private void AddVirtualItems(EntityUid uid, EntityUid console)
    {
        if (!_handsQuery.TryComp(uid, out var hands))
            return;

        foreach (var hand in _hands.EnumerateHands((uid, hands)))
        {
            var heldItem = _hands.GetHeldItem((uid, hands), hand);
            if (HasComp<UnremoveableComponent>(heldItem))
                continue;

            _hands.DoDrop(uid, hand);
        }

        if (_virtualItem.TrySpawnVirtualItemInHand(console, uid, out var virtItem1))
            EnsureComp<UnremoveableComponent>(virtItem1.Value);

        if (_virtualItem.TrySpawnVirtualItemInHand(console, uid, out var virtItem2))
            EnsureComp<UnremoveableComponent>(virtItem2.Value);
    }
}
