#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Fish.GhostRoles.Components;
using Content.Shared.Ghost.Roles;
using Content.Shared.IdentityManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.Ghost;

/// <summary>
/// Имя персонажа после Ghost Character Spawner не должно содержать подпись маркера,
/// а спавнеры PlanetWar должны сохранять префикс роли.
/// </summary>
[TestFixture]
public sealed class GhostRoleProfileSpawnerNameTest : GameTest
{
    private const string EventSpawner = "SpawnPointFishGhostCharacterSpawner";
    private const string EventSpawnerSyndicate = "SpawnPointFishGhostCharacterSpawnerSyndicate";
    private const string EventSpawnerPirate = "SpawnPointFishGhostCharacterSpawnerPirate";
    private const string PlanetWarSpawner = "1ReinforcementArmWM";
    private const string EventRoleNameKey = "ghost-role-information-fish-ghost-character-spawner-name";

    private static readonly string[] EventSpawners =
    [
        EventSpawner,
        EventSpawnerSyndicate,
        EventSpawnerPirate,
    ];

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
    };

    /// <summary>
    /// Ивентовые спавнеры оставляют чистое имя профиля в MetaData и Identity.
    /// </summary>
    [Test]
    [TestCase(EventSpawner)]
    [TestCase(EventSpawnerSyndicate)]
    [TestCase(EventSpawnerPirate)]
    public async Task EventSpawner_KeepsProfileNameWithoutSpawnerLabel(string spawnerProto)
    {
        var spawned = await TakeProfileGhostRole(spawnerProto);

        await Server.WaitAssertion(() =>
        {
            var profileName = Server.System<GameTicker>().GetPlayerProfile(ServerSession!).Name;
            var metaName = SEntMan.GetComponent<MetaDataComponent>(spawned).EntityName;
            var identityName = Identity.Name(spawned, SEntMan);

            Assert.Multiple(() =>
            {
                Assert.That(metaName, Is.EqualTo(profileName));
                Assert.That(identityName, Is.EqualTo(profileName));
                Assert.That(metaName, Does.Not.Contain("Ghost Character Spawner"));
                Assert.That(identityName, Does.Not.Contain("Ghost Character Spawner"));
            });
        });
    }

    /// <summary>
    /// Спавнер PlanetWar по-прежнему ставит локализованное имя роли перед именем профиля.
    /// </summary>
    [Test]
    public async Task PlanetWarSpawner_PrependsLocalizedRoleName()
    {
        var spawned = await TakeProfileGhostRole(PlanetWarSpawner);

        await Server.WaitAssertion(() =>
        {
            var profileName = Server.System<GameTicker>().GetPlayerProfile(ServerSession!).Name;
            var roleName = Loc.GetString("pw-construction-rebels-mobhumanarmp0-name");
            var metaName = SEntMan.GetComponent<MetaDataComponent>(spawned).EntityName;
            var identityName = Identity.Name(spawned, SEntMan);

            Assert.Multiple(() =>
            {
                Assert.That(metaName, Does.StartWith(roleName));
                Assert.That(metaName, Does.Contain(profileName));
                Assert.That(identityName, Does.StartWith(roleName));
                Assert.That(identityName, Does.Contain(profileName));
            });
        });
    }

    /// <summary>
    /// До взятия роли список ghost role показывает имя спавнера, а не имя персонажа.
    /// </summary>
    [Test]
    public async Task GhostRoleList_ShowsSpawnerRoleNameBeforeTakeover()
    {
        var map = await Pair.CreateTestMap();
        EntityUid spawner = default;

        await Server.WaitPost(() =>
        {
            spawner = SEntMan.SpawnEntity(EventSpawner, map.GridCoords);
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var loc = Server.ResolveDependency<ILocalizationManager>();
            var expectedName = loc.GetString(EventRoleNameKey);
            var identifier = SEntMan.GetComponent<GhostRoleComponent>(spawner).Identifier;
            var roles = Server.System<GhostRoleSystem>().GetGhostRolesInfo(ServerSession);
            var matches = roles.Where(role => role.Identifier == identifier).ToArray();

            Assert.That(matches, Has.Length.EqualTo(1), "Спавнер должен быть в списке ghost role.");
            Assert.That(matches[0].Name, Is.EqualTo(expectedName));
            Assert.That(matches[0].PrototypeId, Is.EqualTo(EventSpawner));
        });
    }

    /// <summary>
    /// Флаг prependRoleName выключен у ивентовых спавнеров и включён у всех спавнеров PlanetWar,
    /// включая наследников базовых прототипов.
    /// </summary>
    [Test]
    public async Task ProfileSpawnerPrototypes_HaveExpectedPrependRoleNameFlag()
    {
        await Server.WaitAssertion(() =>
        {
            var factory = Server.ResolveDependency<IComponentFactory>();
            var found = new Dictionary<string, bool>();

            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract)
                    continue;

                if (!proto.TryComp<GhostRoleProfileSpawnerComponent>(out var spawner, factory))
                    continue;

                found[proto.ID] = spawner.PrependRoleName;
            }

            Assert.That(found, Is.Not.Empty);

            foreach (var eventId in EventSpawners)
            {
                Assert.That(found.ContainsKey(eventId), Is.True, $"{eventId} должен иметь GhostRoleProfileSpawner.");
                Assert.That(found[eventId], Is.False, $"{eventId} не должен префиксить имя роли.");
            }

            foreach (var (id, prepend) in found)
            {
                if (EventSpawners.Contains(id))
                    continue;

                Assert.That(prepend, Is.True, $"{id} должен сохранять префикс имени роли PlanetWar.");
            }

            Assert.That(found.ContainsKey(PlanetWarSpawner), Is.True);
            Assert.That(found.ContainsKey("LongTime1ReinforcementArmWM"), Is.True);
            Assert.That(found["LongTime1ReinforcementArmWM"], Is.True,
                "Наследник PlanetWar должен унаследовать prependRoleName.");
            Assert.That(found.ContainsKey("1ReinforcementCoreWM"), Is.True);
            Assert.That(found["1ReinforcementCoreWM"], Is.True);
            Assert.That(found.ContainsKey("LongTime1ReinforcementCoreWM"), Is.True);
            Assert.That(found["LongTime1ReinforcementCoreWM"], Is.True);
        });
    }

    private async Task<EntityUid> TakeProfileGhostRole(string spawnerProto)
    {
        var map = await Pair.CreateTestMap();
        EntityUid spawner = default;
        uint identifier = default;

        await Server.WaitPost(() =>
        {
            spawner = SEntMan.SpawnEntity(spawnerProto, map.GridCoords);
            identifier = SEntMan.GetComponent<GhostRoleComponent>(spawner).Identifier;
        });

        var taken = false;
        await Server.WaitPost(() =>
        {
            taken = Server.System<GhostRoleSystem>().Takeover(ServerSession!, identifier);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(taken, Is.True, $"Не удалось взять ghost role {spawnerProto}.");
        });

        // Identity обновляется на следующем тике после смены имени.
        await Pair.RunTicksSync(10);

        EntityUid spawned = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.AttachedEntity, Is.Not.Null);
            spawned = ServerSession.AttachedEntity!.Value;
            Assert.That(SEntMan.EntityExists(spawned), Is.True);
            Assert.That(SEntMan.Deleted(spawner), Is.True, "Спавнер должен удалиться после взятия роли.");
        });

        return spawned;
    }
}
