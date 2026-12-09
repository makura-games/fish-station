ent-FishComputerObrNadzor = консоль надзора ДСО
    .desc = Консоль Департамента специальных операций для наблюдения за станцией и удалённого управления её системами.
    .suffix = Fish

ent-FishObrNadzorComputerCircuitboard = плата консоли ДСО
    .desc = Печатная плата консоли надзора Департамента специальных операций.
    .suffix = Fish

ent-FishObrNadzorConsoleEye = глаз надзора ДСО
    .desc = Удалённый глаз наблюдения Департамента специальных операций.
    .suffix = Fish, DO NOT MAP

obr-nadzor-window-title = Консоль надзора ДСО
obr-nadzor-window-station = Надзор: {$station}
obr-nadzor-window-control = Управление надзором

obr-nadzor-ui-stations = Станции
obr-nadzor-ui-beacons = Маяки
obr-nadzor-ui-control = Контроль
obr-nadzor-ui-takeover = Взять удалённый контроль
obr-nadzor-ui-stop-observe = Сбросить выбор маяка
obr-nadzor-ui-release = Снять контроль
obr-nadzor-ui-unnamed-beacon = Безымянный маяк

obr-nadzor-status-idle = Выберите станцию и маяк. Обзор станции откроется только после удалённого контроля.
obr-nadzor-status-observing = Маяк выбран. Подтвердите удалённый контроль, чтобы вывести глаз на станцию.
obr-nadzor-status-session = Активен удалённый контроль станции.

obr-nadzor-confirm-title = Подтверждение надзора
obr-nadzor-confirm-text = Вы уверены, что хотите взять удалённый контроль системами станции? Если код «Надзор» ещё не введён, сразу включится тревожный сигнал и 15-секундный блэкаут, а через 5 секунд после возвращения питания будет активирован дополнительный код «Надзор».
obr-nadzor-confirm-ok = Подтвердить
obr-nadzor-confirm-cancel = Отмена

obr-nadzor-console-occupied = Консоль уже используется.
obr-nadzor-session-active = Сессия удалённого контроля уже активна.
obr-nadzor-need-observe = Сначала выберите маяк на станции.
obr-nadzor-no-station = Целевая станция не найдена.
obr-nadzor-operator-busy = Вы уже используете другой удалённый обзор или управление.
obr-nadzor-beacon-station-changed = Станция маяка изменилась. Выберите маяк заново.

ent-FishActionObrNadzorRelease = завершить удалённый контроль
    .desc = Выйти из глаза надзора и вернуться к обзору тела у консоли.
    .suffix = Fish
