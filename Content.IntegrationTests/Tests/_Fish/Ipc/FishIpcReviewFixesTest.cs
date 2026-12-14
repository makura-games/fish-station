#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server.Chat.Systems;
using Content.Server.Suicide;
using Content.Shared._Fish.Ipc;
using Content.Shared._Fish.Ipc.Modules;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Overlays;
using Content.Shared.Speech.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Fish.Ipc;

/// <summary>
/// Пункты ревью: ремонт лечит, при нуле заряда модули молчат, в крите нет цикла жужжания.
/// </summary>
[TestFixture]
public sealed class FishIpcReviewFixesTest : FishIpcGameTest
{
    private static readonly string[] CritEmotes = ["Buzz-Two", "Ping", "SevereCough"];
    private static readonly ProtoId<EmoteSoundsPrototype> IpcVoice = "UnisexIpc";

    [Test]
    public async Task NanoRepair_HealsBlunt_NotHeat()
    {
        EntityUid ipc = default;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawn("MobIpc");
            InstallModule(ipc, "FishIpcModuleNanoRepair");
            Hurt(ipc, "Blunt", 20);
            Hurt(ipc, "Cold", 20);
            Hurt(ipc, "Heat", 20);
        });

        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                // 0.15/с, применение раз в секунду. За 5 с успевает около 0.6–0.75.
                Assert.That(Damage(ipc, "Blunt"), Is.EqualTo(19.4f).Within(0.4f));
                Assert.That(Damage(ipc, "Cold"), Is.EqualTo(19.4f).Within(0.4f));
                Assert.That(Damage(ipc, "Heat"), Is.EqualTo(20f));
            });
        });
    }

    [Test]
    public async Task ReactiveRepair_HealsHeatAndShock_NotBlunt()
    {
        EntityUid ipc = default;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawn("MobIpc");
            InstallModule(ipc, "FishIpcModuleReactiveRepair");
            Hurt(ipc, "Blunt", 20);
            Hurt(ipc, "Heat", 20);
            Hurt(ipc, "Shock", 20);
        });

        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Damage(ipc, "Heat"), Is.LessThan(18.5f));
                Assert.That(Damage(ipc, "Shock"), Is.LessThan(18.5f));
                Assert.That(Damage(ipc, "Blunt"), Is.EqualTo(20f));
            });
        });
    }

    [Test]
    public async Task RepairAndVision_StopAtZeroCharge_ThenResume()
    {
        EntityUid ipc = default;
        float bluntAtZero = 0;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawn("MobIpc");
            InstallModule(ipc, "FishIpcModuleNanoRepair");
            InstallModule(ipc, "FishIpcModuleMedHud");
            Hurt(ipc, "Blunt", 30);
            Assert.That(SEntMan.HasComponent<ShowHealthBarsComponent>(ipc), Is.True);
            SetCellCharge(ipc, 0f);
        });

        await RunSeconds(1);

        await Server.WaitPost(() =>
        {
            Assert.That(SComp<FishIpcComponent>(ipc).PowerDown, Is.True);
            Assert.That(SEntMan.HasComponent<ShowHealthBarsComponent>(ipc), Is.False);
            bluntAtZero = Damage(ipc, "Blunt");
        });

        await RunSeconds(3);

        await Server.WaitPost(() =>
        {
            Assert.That(Damage(ipc, "Blunt"), Is.EqualTo(bluntAtZero));
            SetCellCharge(ipc, 720f);
        });

        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<FishIpcComponent>(ipc).PowerDown, Is.False);
            Assert.That(SEntMan.HasComponent<ShowHealthBarsComponent>(ipc), Is.True);
        });

        await RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Damage(ipc, "Blunt"), Is.LessThan(bluntAtZero - 0.4f));
        });
    }

    [Test]
    public async Task Crit_BuzzIsOnHit_EmoteIsOneOfFourEveryThirtyToFiftySeconds()
    {
        EntityUid ipc = default;
        var seen = new HashSet<string>();

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawn("MobIpc");
            Hurt(ipc, "Blunt", 30);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<FishEmitBuzzWhileDamagedComponent>(ipc).BuzzCount, Is.EqualTo(1));
        });

        await Server.WaitPost(() => Hurt(ipc, "Blunt", 10));

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<FishEmitBuzzWhileDamagedComponent>(ipc).BuzzCount, Is.EqualTo(1), "кулдаун не даёт второму удару пищать сразу");
        });

        await Server.WaitPost(() =>
        {
            var buzz = SComp<FishEmitBuzzWhileDamagedComponent>(ipc);
            buzz.NextBuzz = TimeSpan.Zero;
            Hurt(ipc, "Blunt", 80);
        });

        await RunSeconds(8);

        await Server.WaitAssertion(() =>
        {
            var buzz = SComp<FishEmitBuzzWhileDamagedComponent>(ipc);
            Assert.Multiple(() =>
            {
                Assert.That(SComp<MobStateComponent>(ipc).CurrentState, Is.EqualTo(MobState.Critical));
                Assert.That(buzz.BuzzCount, Is.EqualTo(2), "крит сам по себе не крутит жужжание");
                Assert.That(buzz.CritEmoteScheduled, Is.True);
                Assert.That(buzz.LastCritEmote, Is.Null);
                Assert.That(buzz.LastCritEmoteDelay, Is.InRange(30f, 50f));
                Assert.That(buzz.CritEmotes.Select(id => id.Id), Is.EquivalentTo(CritEmotes));
                Assert.That(buzz.CritEmotes.Select(id => id.Id), Does.Not.Contain("DefaultDeathgasp"));
            });
        });

        await Server.WaitPost(() =>
        {
            var buzz = SComp<FishEmitBuzzWhileDamagedComponent>(ipc);
            buzz.CritEmoteMinDelay = 0f;
            buzz.CritEmoteMaxDelay = 0f;
            buzz.NextCritEmote = SGameTiming.CurTime;
        });

        for (var i = 0; i < 40 && seen.Count < CritEmotes.Length; i++)
        {
            await RunTicksSync(1);
            await Server.WaitAssertion(() =>
            {
                var id = SComp<FishEmitBuzzWhileDamagedComponent>(ipc).LastCritEmote;
                if (id != null)
                    seen.Add(id);
            });
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(seen, Is.EquivalentTo(CritEmotes));
        });
    }

    [Test]
    public async Task CritEmotes_AreAllowedAndHaveSounds()
    {
        EntityUid ipc = default;

        await Server.WaitPost(() => ipc = SSpawn("MobIpc"));

        await Server.WaitAssertion(() =>
        {
            var vocal = SComp<VocalComponent>(ipc);
            Assert.That(vocal.EmoteSounds, Is.EqualTo(IpcVoice));

            var sounds = SProtoMan.Index(vocal.EmoteSounds!.Value);
            var chat = Server.System<ChatSystem>();
            var audio = Server.System<SharedAudioSystem>();
            var resources = Server.ResolveDependency<IResourceManager>();

            Assert.Multiple(() =>
            {
                foreach (var id in CritEmotes)
                {
                    Assert.That(SProtoMan.TryIndex<EmotePrototype>(id, out var emote), Is.True, id);
                    Assert.That(chat.AllowedToUseEmote(ipc, emote!), Is.True, id);
                    Assert.That(sounds.Sounds.TryGetValue(id, out var spec), Is.True, id);
                    var path = audio.GetAudioPath(audio.ResolveSound(spec!));
                    Assert.That(path, Is.Not.Null.And.Not.Empty, id);
                    Assert.That(resources.ContentFileExists(new ResPath(path!)), Is.True, path);
                    Assert.That(chat.TryPlayEmoteSound(ipc, sounds, id), Is.True, id);
                }
            });
        });
    }

    [Test]
    public async Task SuicideEvent_KillsIpc_ReachingDeadThreshold()
    {
        EntityUid ipc = default;
        EntityUid damagedIpc = default;

        await Server.WaitPost(() =>
        {
            ipc = SSpawn("MobIpc");
            damagedIpc = SSpawn("MobIpc");

            // Проверяем оба сценария SuicideCommandTests: целый КПБ и уже раненый КПБ.
            Server.System<DamageableSystem>().TryChangeDamage(
                damagedIpc,
                new() { DamageDict = { ["Slash"] = FixedPoint2.New(46.5) } },
                ignoreResistances: true,
                ignoreVariance: true);

            // Гарантируем инициализацию подписок SuicideSystem до Raising SuicideEvent.
            Server.System<SuicideSystem>();
            Server.EntMan.EventBus.RaiseLocalEvent(ipc, new SuicideEvent(ipc));
            Server.EntMan.EventBus.RaiseLocalEvent(damagedIpc, new SuicideEvent(damagedIpc));
        });

        await Server.WaitAssertion(() =>
        {
            var mobState = Server.System<MobStateSystem>();
            var dmg = Server.System<DamageableSystem>();

            Assert.Multiple(() =>
            {
                Assert.That(mobState.IsDead(ipc), Is.True, "Uninjured IPC must die from default suicide.");
                Assert.That(mobState.IsDead(damagedIpc), Is.True, "Injured IPC must die from default suicide.");
                Assert.That(dmg.GetTotalDamage(ipc), Is.EqualTo(FixedPoint2.New(200)));
                Assert.That(dmg.GetTotalDamage(damagedIpc), Is.EqualTo(FixedPoint2.New(200)));
            });
        });
    }

    [Test]
    public async Task CritBrute_OnlyCountsTimeSinceCriticalEntry()
    {
        EntityUid baselineIpc = default;
        EntityUid lateIpc = default;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            baselineIpc = SSpawn("MobIpc");
            lateIpc = SSpawn("MobIpc");
            Hurt(baselineIpc, "Blunt", 110);
            Assert.That(SComp<MobStateComponent>(baselineIpc).CurrentState, Is.EqualTo(MobState.Critical));
        });

        await RunSeconds(0.85f);

        await Server.WaitPost(() =>
        {
            Hurt(lateIpc, "Blunt", 110);
            Assert.That(SComp<MobStateComponent>(lateIpc).CurrentState, Is.EqualTo(MobState.Critical));
        });

        // Гарантируем минимум один 1-секундный тик независимо от фазы _accumulator.
        await RunSeconds(1.1f);

        await Server.WaitAssertion(() =>
        {
            var baselineRem = SComp<FishIpcComponent>(baselineIpc).CritBruteRemainder;
            var lateRem = SComp<FishIpcComponent>(lateIpc).CritBruteRemainder;
            Assert.Multiple(() =>
            {
                Assert.That(lateRem, Is.GreaterThan(0f));
                Assert.That(baselineRem - lateRem, Is.EqualTo(0.85f * 0.4f).Within(0.08f));
            });
        });
    }

    [Test]
    public async Task ModulePassiveDrain_PreservesPreDeathDrain_AndExcludesMapPause()
    {
        var map = await Pair.CreateTestMap();
        EntityUid ipc = default;
        EntityUid module = default;
        float rate = 0f;
        double elapsedAfterUnpause = 0d;
        float pendingBeforeDeath = 0f;
        float pendingAfterDeath = 0f;
        float expectedPreDeathDelta = 0f;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
            module = InstallModule(ipc, "FishIpcModuleMedHud");
            rate = SComp<FishIpcModuleComponent>(module).PassiveDrainPerSecond;
        });

        await RunSeconds(0.5f);

        await Server.WaitPost(() =>
        {
            Server.System<SharedMapSystem>().SetPaused(map.MapId, true);
        });

        await RunSeconds(2f);

        await Server.WaitPost(() =>
        {
            Server.System<SharedMapSystem>().SetPaused(map.MapId, false);
            var host = SComp<FishIpcModuleHostComponent>(ipc);
            elapsedAfterUnpause = (SGameTiming.CurTime - host.LastPassiveDrainTime!.Value).TotalSeconds;
        });

        // Гарантируем ненулевой незафиксированный интервал перед смертью независимо от фазы Update.
        for (var i = 0; i < 2; i++)
        {
            await RunTicksSync(5);
            var ready = false;
            await Server.WaitPost(() =>
            {
                var dtCheck = (SGameTiming.CurTime - SComp<FishIpcModuleHostComponent>(ipc).LastPassiveDrainTime!.Value).TotalSeconds;
                ready = dtCheck >= 0.05d;
            });
            if (ready)
                break;
        }

        await Server.WaitPost(() =>
        {
            var host = SComp<FishIpcModuleHostComponent>(ipc);
            var dt = (float) (SGameTiming.CurTime - host.LastPassiveDrainTime!.Value).TotalSeconds;
            Assert.That(dt, Is.GreaterThan(0.05f));

            pendingBeforeDeath = host.PassiveDrainPending;
            expectedPreDeathDelta = rate * dt;

            Hurt(ipc, "Blunt", 220);
            Assert.That(SComp<MobStateComponent>(ipc).CurrentState, Is.EqualTo(MobState.Dead));

            pendingAfterDeath = host.PassiveDrainPending;
        });

        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            var host = SComp<FishIpcModuleHostComponent>(ipc);
            Assert.Multiple(() =>
            {
                // Автопауза сдвинула метку на 2 с: интервал после снятия паузы не включает время паузы.
                Assert.That(elapsedAfterUnpause, Is.LessThan(0.65d));
                Assert.That(expectedPreDeathDelta, Is.GreaterThan(0f));
                Assert.That(pendingAfterDeath, Is.EqualTo(pendingBeforeDeath + expectedPreDeathDelta).Within(0.001f));
                // В Dead пассивный расход не начисляется.
                Assert.That(host.PassiveDrainPending, Is.EqualTo(pendingAfterDeath).Within(0.001f));
            });
        });
    }

    [Test]
    public async Task PassiveHeal_SyncedToggleIntervals_CountTowardApplyTimer()
    {
        EntityUid ipc = default;
        EntityUid module = default;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawn("MobIpc");
            module = InstallModule(ipc, "FishIpcModuleNanoRepair");
            Hurt(ipc, "Blunt", 20);
        });

        await RunSeconds(0.6f);

        await Server.WaitPost(() =>
        {
            var action = SComp<FishIpcPassiveHealModuleComponent>(module).ToggleActionEntity!.Value;
            SEntMan.EventBus.RaiseLocalEvent(ipc, new FishIpcModuleToggleActionEvent { Action = (action, SComp<Content.Shared.Actions.Components.ActionComponent>(action)) });
            Assert.That(SComp<FishIpcPassiveHealModuleComponent>(module).Enabled, Is.False);
        });

        await RunSeconds(0.5f);

        await Server.WaitPost(() =>
        {
            var action = SComp<FishIpcPassiveHealModuleComponent>(module).ToggleActionEntity!.Value;
            SEntMan.EventBus.RaiseLocalEvent(ipc, new FishIpcModuleToggleActionEvent { Action = (action, SComp<Content.Shared.Actions.Components.ActionComponent>(action)) });
            Assert.That(SComp<FishIpcPassiveHealModuleComponent>(module).Enabled, Is.True);
        });

        await RunSeconds(0.5f);

        await Server.WaitPost(() =>
        {
            var action = SComp<FishIpcPassiveHealModuleComponent>(module).ToggleActionEntity!.Value;
            SEntMan.EventBus.RaiseLocalEvent(ipc, new FishIpcModuleToggleActionEvent { Action = (action, SComp<Content.Shared.Actions.Components.ActionComponent>(action)) });
            Assert.That(SComp<FishIpcPassiveHealModuleComponent>(module).Enabled, Is.False);
        });

        // Ждём следующий секундный тик уже при выключенном модуле: 0.6 + 0.5 с должны примениться.
        await RunSeconds(1.1f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Damage(ipc, "Blunt"), Is.LessThan(20f));
        });
    }

    [Test]
    public async Task PassiveHeal_PreservesPreDeathAccumulation_WithoutHealingDeadHost()
    {
        EntityUid ipc = default;
        EntityUid module = default;
        var dt = 0f;
        var applyBeforeDeath = 0f;
        var accBeforeDeath = 0f;
        var applyAfterDeath = 0f;
        var accAfterDeath = 0f;
        var damageAtDeath = 0f;
        var bluntRate = 0f;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawn("MobIpc");
            module = InstallModule(ipc, "FishIpcModuleNanoRepair");
            bluntRate = SComp<FishIpcPassiveHealModuleComponent>(module).HealPerSecond.DamageDict["Blunt"].Float();
            Hurt(ipc, "Blunt", 20);
        });

        for (var i = 0; i < 2; i++)
        {
            await RunTicksSync(5);
            var ready = false;
            await Server.WaitPost(() =>
            {
                var dtCheck = (SGameTiming.CurTime - SComp<FishIpcPassiveHealModuleComponent>(module).LastAccumulateTime!.Value).TotalSeconds;
                ready = dtCheck >= 0.05d;
            });
            if (ready)
                break;
        }

        await Server.WaitPost(() =>
        {
            var healComp = SComp<FishIpcPassiveHealModuleComponent>(module);
            dt = (float) (SGameTiming.CurTime - healComp.LastAccumulateTime!.Value).TotalSeconds;
            Assert.That(dt, Is.GreaterThan(0.05f));

            applyBeforeDeath = healComp.ApplyTimer;
            accBeforeDeath = healComp.Accumulator.GetValueOrDefault("Blunt");

            Hurt(ipc, "Blunt", 200);
            Assert.That(SComp<MobStateComponent>(ipc).CurrentState, Is.EqualTo(MobState.Dead));

            applyAfterDeath = healComp.ApplyTimer;
            accAfterDeath = healComp.Accumulator.GetValueOrDefault("Blunt");
            damageAtDeath = Damage(ipc, "Blunt");
        });

        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            var healComp = SComp<FishIpcPassiveHealModuleComponent>(module);
            Assert.Multiple(() =>
            {
                Assert.That(applyAfterDeath, Is.EqualTo(applyBeforeDeath + dt).Within(0.001f));
                Assert.That(accAfterDeath, Is.EqualTo(accBeforeDeath + bluntRate * dt).Within(0.001f));
                // Во время смерти лечение не копится и не применяется.
                Assert.That(Damage(ipc, "Blunt"), Is.EqualTo(damageAtDeath));
                Assert.That(healComp.Accumulator.GetValueOrDefault("Blunt"), Is.EqualTo(accAfterDeath).Within(0.001f));
            });
        });
    }
}
