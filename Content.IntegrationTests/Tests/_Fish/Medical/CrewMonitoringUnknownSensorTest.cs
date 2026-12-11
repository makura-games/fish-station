using System.Reflection;
using Content.Server.Medical.CrewMonitoring;
using Content.Shared.Medical.CrewMonitoring;
using Content.Shared.Medical.SuitSensors;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Fish.Medical;

[TestFixture]
public sealed class CrewMonitoringUnknownSensorTest
{
    private static readonly MethodInfo ShouldSkipMethod = typeof(CrewMonitoringConsoleSystem).GetMethod(
        "ShouldSkipUnknownSensorForAlert",
        BindingFlags.Instance | BindingFlags.NonPublic)!;

    [Test]
    public async Task UnknownNameUsesKnownNameFlagInsteadOfLocalizedText()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var console = server.System<CrewMonitoringConsoleSystem>();
        var owner = NetEntity.Invalid;

        await server.WaitPost(() =>
        {
            var uid = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
            owner = entMan.GetNetEntity(uid);
        });

        var alert = new CrewMonitoringCorpseAlertComponent { IgnoreUnknownSensors = true };

        bool ShouldSkip(string name, bool hasKnownName)
        {
            var sensor = new SuitSensorStatus(owner, NetEntity.Invalid, name, string.Empty, string.Empty, [], null)
            {
                HasKnownName = hasKnownName,
            };

            return (bool)ShouldSkipMethod.Invoke(console, [sensor, alert])!;
        }

        try
        {
            Assert.Multiple(() =>
            {
                Assert.That(ShouldSkip("Unknown", true), Is.False, "Known owner named Unknown must be processed.");
                Assert.That(ShouldSkip("Unknown", false), Is.True, "Fallback Unknown name must be skipped.");
                Assert.That(ShouldSkip(string.Empty, true), Is.True, "Missing name must be skipped.");
                Assert.That(ShouldSkip("Known", true), Is.False, "Known name must be processed.");
                Assert.That(ShouldSkip("Known", false), Is.True, "Unknown name must be skipped.");
            });
        }
        finally
        {
            await pair.CleanReturnAsync();
        }
    }
}
