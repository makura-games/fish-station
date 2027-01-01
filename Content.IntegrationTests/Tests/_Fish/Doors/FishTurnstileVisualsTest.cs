#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Doors.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;

namespace Content.IntegrationTests.Tests._Fish.Doors;

/// <summary>
/// Проверяет, что обычные турникеты используют откаченный спрайт <c>_Fish/Structures/Doors/turnstile.rsi</c>
/// без <see cref="PointLightComponent"/>, а герметичные энерговорота сохраняют собственные спрайты и свет.
/// </summary>
[TestFixture]
[TestOf(typeof(TurnstileComponent))]
public sealed class FishTurnstileVisualsTest : GameTest
{
    private static readonly string[] ExpectedTurnstileStates =
    [
        "turnstile",
        "turnstile_map",
        "operate",
        "operate_unshaded",
        "deny",
        "deny_unshaded",
    ];

    [TestCase("EnergyGate")]
    [TestCase("EnergyGateGenpopEnter")]
    [TestCase("EnergyGateGenpopLeave")]
    public async Task TurnstilePrototypes_UseOldSpritesWithoutPointLight(string prototypeId)
    {
        var appearance = Client.System<AppearanceSystem>();
        var spriteSystem = Client.System<SpriteSystem>();

        EntityUid ent = default;

        try
        {
            await Client.WaitPost(() =>
            {
                ent = CEntMan.Spawn(prototypeId);
                CEntMan.RunMapInit(ent, Client.MetaData(ent));
            });

            await Client.WaitAssertion(() =>
            {
                Assert.That(CEntMan.HasComponent<PointLightComponent>(ent), Is.False,
                    $"Механический турникет {prototypeId} не должен иметь PointLightComponent");

                var sprite = CEntMan.GetComponent<SpriteComponent>(ent);
                Assert.That(sprite.BaseRSI, Is.Not.Null);
                Assert.That(sprite.BaseRSI!.Path.ToString(), Is.EqualTo("/Textures/_Fish/Structures/Doors/turnstile.rsi"));

                foreach (var stateName in ExpectedTurnstileStates)
                {
                    Assert.That(sprite.BaseRSI.TryGetState(stateName, out var state), Is.True,
                        $"В RSI турникета отсутствует состояние {stateName}");
                    Assert.That(state!.RsiDirections, Is.EqualTo(RsiDirectionType.Dir4),
                        $"Состояние {stateName} должно иметь 4 направления");
                }

                var baseLayer = spriteSystem.LayerMapGet((ent, sprite), TurnstileVisualLayers.Base);
                var unshadedLayer = spriteSystem.LayerMapGet((ent, sprite), "unshaded");

                Assert.That(sprite[baseLayer].RsiState.Name, Is.EqualTo("turnstile"));
                Assert.That(sprite[unshadedLayer].Visible, Is.False);
            });

            await Client.WaitPost(() => appearance.SetData(ent, TurnstileVisualLayers.Base, TurnstileStates.Spin));
            await Client.WaitRunTicks(1);

            await Client.WaitAssertion(() =>
            {
                var sprite = CEntMan.GetComponent<SpriteComponent>(ent);
                var baseLayer = spriteSystem.LayerMapGet((ent, sprite), TurnstileVisualLayers.Base);
                var unshadedLayer = spriteSystem.LayerMapGet((ent, sprite), "unshaded");

                Assert.That(sprite[baseLayer].RsiState.Name, Is.EqualTo("operate"));
                Assert.That(sprite[unshadedLayer].Visible, Is.True);
                Assert.That(sprite[unshadedLayer].RsiState.Name, Is.EqualTo("operate_unshaded"));
            });

            await Client.WaitPost(() => appearance.SetData(ent, TurnstileVisualLayers.Base, TurnstileStates.Deny));
            await Client.WaitRunTicks(1);

            await Client.WaitAssertion(() =>
            {
                var sprite = CEntMan.GetComponent<SpriteComponent>(ent);
                var baseLayer = spriteSystem.LayerMapGet((ent, sprite), TurnstileVisualLayers.Base);
                var unshadedLayer = spriteSystem.LayerMapGet((ent, sprite), "unshaded");

                Assert.That(sprite[baseLayer].RsiState.Name, Is.EqualTo("deny"));
                Assert.That(sprite[unshadedLayer].Visible, Is.True);
                Assert.That(sprite[unshadedLayer].RsiState.Name, Is.EqualTo("deny_unshaded"));
            });

            await Client.WaitPost(() => appearance.SetData(ent, TurnstileVisualLayers.Base, TurnstileStates.Idle));
            await Client.WaitRunTicks(1);

            await Client.WaitAssertion(() =>
            {
                var sprite = CEntMan.GetComponent<SpriteComponent>(ent);
                var baseLayer = spriteSystem.LayerMapGet((ent, sprite), TurnstileVisualLayers.Base);
                var unshadedLayer = spriteSystem.LayerMapGet((ent, sprite), "unshaded");

                Assert.That(sprite[baseLayer].RsiState.Name, Is.EqualTo("turnstile"));
                Assert.That(sprite[unshadedLayer].Visible, Is.False);
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                if (CEntMan.EntityExists(ent))
                    CEntMan.DeleteEntity(ent);
            });
        }
    }

    [Test]
    public async Task EnergyGateAirtight_KeepsEnergyGateVisualsAndPointLight()
    {
        var appearance = Client.System<AppearanceSystem>();
        var spriteSystem = Client.System<SpriteSystem>();

        EntityUid ent = default;

        try
        {
            await Client.WaitPost(() =>
            {
                ent = CEntMan.Spawn("EnergyGateAirtight");
                CEntMan.RunMapInit(ent, Client.MetaData(ent));
            });

            await Client.WaitAssertion(() =>
            {
                Assert.That(CEntMan.HasComponent<PointLightComponent>(ent), Is.True,
                    "Герметичные энерговорота должны сохранять PointLightComponent");

                var sprite = CEntMan.GetComponent<SpriteComponent>(ent);
                Assert.That(sprite.BaseRSI, Is.Not.Null);
                Assert.That(sprite.BaseRSI!.Path.ToString(), Is.EqualTo("/Textures/Structures/Doors/Misc/energy-gate.rsi"));

                var barrierLayer = spriteSystem.LayerMapGet((ent, sprite), "barrier");
                Assert.That(sprite[barrierLayer].RsiState.Name, Is.EqualTo("idle"));
            });

            await Client.WaitPost(() => appearance.SetData(ent, TurnstileVisualLayers.Base, TurnstileStates.Spin));
            await Client.WaitRunTicks(1);

            await Client.WaitAssertion(() =>
            {
                var sprite = CEntMan.GetComponent<SpriteComponent>(ent);
                var barrierLayer = spriteSystem.LayerMapGet((ent, sprite), "barrier");
                Assert.That(sprite[barrierLayer].RsiState.Name, Is.EqualTo("operate"));
            });

            await Client.WaitPost(() => appearance.SetData(ent, TurnstileVisualLayers.Base, TurnstileStates.Deny));
            await Client.WaitRunTicks(1);

            await Client.WaitAssertion(() =>
            {
                var sprite = CEntMan.GetComponent<SpriteComponent>(ent);
                var barrierLayer = spriteSystem.LayerMapGet((ent, sprite), "barrier");
                Assert.That(sprite[barrierLayer].RsiState.Name, Is.EqualTo("deny"));
            });

            await Client.WaitPost(() => appearance.SetData(ent, TurnstileVisualLayers.Base, TurnstileStates.Idle));
            await Client.WaitRunTicks(1);

            await Client.WaitAssertion(() =>
            {
                var sprite = CEntMan.GetComponent<SpriteComponent>(ent);
                var barrierLayer = spriteSystem.LayerMapGet((ent, sprite), "barrier");
                Assert.That(sprite[barrierLayer].RsiState.Name, Is.EqualTo("idle"));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                if (CEntMan.EntityExists(ent))
                    CEntMan.DeleteEntity(ent);
            });
        }
    }
}
