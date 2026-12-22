using System.Linq;
using Content.Shared._Fish.Qol;
using Content.Shared.Botany.Components;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Botany.Traits.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Random.Helpers;
using Content.Shared.Storage.Components;

namespace Content.Shared.Botany.Systems;

public sealed partial class SeedExtractorSystem
{
    [Dependency] private FishExperimentalQolSystem _fishQol = default!;

    [SubscribeLocalEvent]
    private void OnFishGetDumpableVerb(Entity<SeedExtractorComponent> ent, ref GetDumpableVerbEvent args)
    {
        if (!_fishQol.IsEnabled(args.User) || !_powerReceiver.IsPowered(ent.Owner))
            return;

        args.Verb = Loc.GetString("fish-dump-seed-verb", ("machine", ent.Owner));
    }

    [SubscribeLocalEvent]
    private void OnFishDump(Entity<SeedExtractorComponent> ent, ref DumpEvent args)
    {
        if (args.Handled || !_fishQol.IsEnabled(args.User))
            return;

        args.Handled = true;
        args.PlaySound = true;

        if (!_powerReceiver.IsPowered(ent.Owner))
        {
            _popup.PopupEntity(Loc.GetString("fish-dump-seed-nothing"), ent, args.User);
            return;
        }

        var moved = 0;
        var leftover = 0;
        var coords = Transform(ent).Coordinates;

        foreach (var item in args.DumpQueue.ToArray())
        {
            if (TerminatingOrDeleted(item)
                || HasComp<UnremoveableComponent>(item)
                || !_produceQuery.TryComp(item, out var produce)
                || produce.PlantProtoId == null)
            {
                leftover++;
                continue;
            }

            EntityUid? snapshot = produce.PlantData;
            if (_botany.TryGetPlantComponent<PlantTraitSeedlessComponent>(snapshot, produce.PlantProtoId, out _)
                || !_botany.TryGetPlantComponent<PlantDataComponent>(snapshot, produce.PlantProtoId, out var plantData))
            {
                leftover++;
                continue;
            }

            PredictedQueueDel(item);
            moved++;

            // Сид от плода, иначе все предметы в одной выгрузке получают одно и то же число семян.
            var random = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(item));
            var amount = ent.Comp.BaseSeeds.NextFloat(random);
            for (var i = 0; i < amount; i++)
                _botany.SpawnSeedPacket(plantData, produce.PlantProtoId.Value, snapshot, coords, args.User);
        }

        if (moved > 0)
        {
            _popup.PopupEntity(
                Loc.GetString("fish-dump-seed-result", ("moved", moved), ("left", leftover)),
                ent,
                args.User);
            return;
        }

        _popup.PopupEntity(Loc.GetString("fish-dump-seed-nothing"), ent, args.User);
    }
}
