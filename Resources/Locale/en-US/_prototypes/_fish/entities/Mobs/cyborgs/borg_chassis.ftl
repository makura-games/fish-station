## Borg Mk2: имена наследуются от обычных chassis с суффиксом Mk2,
## описание — как у селективного chassis (механически они идентичны).
ent-FishBorgChassisGenericMk2 = { ent-BorgChassisGeneric } Mk2
    .suffix = Fish
    .desc = { ent-BorgChassisSelectable.desc }

ent-FishBorgChassisEngineerMk2 = { ent-BorgChassisEngineer } Mk2
    .suffix = Fish
    .desc = { ent-BorgChassisSelectable.desc }

ent-FishBorgChassisMiningMk2 = { ent-BorgChassisMining } Mk2
    .suffix = Fish
    .desc = { ent-BorgChassisSelectable.desc }

ent-FishBorgChassisJanitorMk2 = { ent-BorgChassisJanitor } Mk2
    .suffix = Fish
    .desc = { ent-BorgChassisSelectable.desc }

ent-FishBorgChassisMedicalMk2 = { ent-BorgChassisMedical } Mk2
    .suffix = Fish
    .desc = { ent-BorgChassisSelectable.desc }

ent-FishBorgChassisServiceMk2 = { ent-BorgChassisService } Mk2
    .suffix = Fish
    .desc = { ent-BorgChassisSelectable.desc }

ent-FishBorgChassisPeaceMk2 = { ent-BorgChassisPeace } Mk2
    .suffix = Fish
    .desc = { ent-BorgChassisSelectable.desc }

ent-FishBorgChassisClownMk2 = { ent-BorgChassisClown } Mk2
    .suffix = Fish
    .desc = { ent-BorgChassisSelectable.desc }

ent-FishBorgChassisSecurityMk2 = { ent-BorgChassisSecurity } Mk2
    .suffix = Fish
    .desc = { ent-BorgChassisSelectable.desc }

## Battery-варианты: борг приходит с мозгом и полной ячейкой, имя наследуется от Mk2.
ent-FishBorgChassisMedicalMk2Battery = { ent-FishBorgChassisMedicalMk2 }
    .suffix = Fish, Battery
    .desc = { ent-FishBorgChassisMedicalMk2.desc }

ent-FishBorgChassisGenericMk2Battery = { ent-FishBorgChassisGenericMk2 }
    .suffix = Fish, Battery
    .desc = { ent-FishBorgChassisGenericMk2.desc }

ent-FishBorgChassisEngineerMk2Battery = { ent-FishBorgChassisEngineerMk2 }
    .suffix = Fish, Battery
    .desc = { ent-FishBorgChassisEngineerMk2.desc }

ent-FishBorgChassisMiningMk2Battery = { ent-FishBorgChassisMiningMk2 }
    .suffix = Fish, Battery
    .desc = { ent-FishBorgChassisMiningMk2.desc }

ent-FishBorgChassisJanitorMk2Battery = { ent-FishBorgChassisJanitorMk2 }
    .suffix = Fish, Battery
    .desc = { ent-FishBorgChassisJanitorMk2.desc }

ent-FishBorgChassisServiceMk2Battery = { ent-FishBorgChassisServiceMk2 }
    .suffix = Fish, Battery
    .desc = { ent-FishBorgChassisServiceMk2.desc }

ent-FishBorgChassisPeaceMk2Battery = { ent-FishBorgChassisPeaceMk2 }
    .suffix = Fish, Battery
    .desc = { ent-FishBorgChassisPeaceMk2.desc }

ent-FishBorgChassisClownMk2Battery = { ent-FishBorgChassisClownMk2 }
    .suffix = Fish, Battery
    .desc = { ent-FishBorgChassisClownMk2.desc }

ent-FishBorgChassisSecurityMk2Battery = { ent-FishBorgChassisSecurityMk2 }
    .suffix = Fish, Battery
    .desc = { ent-FishBorgChassisSecurityMk2.desc }

## Синди-риперы: Fish-вариант с постоянными chassis-руками. Шасси перенесено
## из _Sunrise в _Fish и больше не зависит от удалённых upstream-прототипов.
ent-FishBorgChassisSyndicateReaper = syndicate reaper cyborg
    .suffix = Fish
    .desc = A stealthy infiltration unit designed for sabotage and assassination.

ent-FishBorgChassisSyndicateReaperDerelict = derelict syndicate reaper cyborg
    .suffix = Fish
    .desc = A stealthy infiltration unit designed for sabotage and assassination. This one has seen better days.

ent-FishPlayerBorgSyndicateReaperBattery = { ent-FishBorgChassisSyndicateReaper }
    .suffix = Battery, Tools, Fish
    .desc = { ent-FishBorgChassisSyndicateReaper.desc }

ent-FishPlayerSyndicateReaperBorgDerelict = { ent-FishBorgChassisSyndicateReaperDerelict }
    .suffix = Battery, Module, Fish
    .desc = { ent-FishBorgChassisSyndicateReaperDerelict.desc }

ent-FishPlayerBorgSyndicateReaperDerelictGhostRole = { ent-FishPlayerSyndicateReaperBorgDerelict }
    .suffix = Ghost role, Fish
    .desc = { ent-FishPlayerSyndicateReaperBorgDerelict.desc }

ent-FishBorgChassisErtHeavy = ERT heavy combat cyborg
    .suffix = Fish, Battery, Tools
    .desc = { ent-BorgChassisERT.desc }
ent-FishBorgChassisMarsocReaper = MARSOC reaper cyborg
    .suffix = { ent-FishBorgChassisErtHeavy.suffix }
    .desc = An MARSOC reaper cyborg designed for special tasks where a human would be powerless.
