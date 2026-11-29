ent-FishComputerObrNadzor = консоль надзора ДСО
    .desc = Консоль Департамента специальных операций для наблюдения за станцией и удалённого управления её системами.
    .suffix = Fish

ent-FishObrNadzorComputerCircuitboard = плата консоли надзора ДСО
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
obr-nadzor-confirm-text = Вы уверены, что хотите взять удалённый контроль системами станции? Если локдаун ещё не активен, это вызовет блэкаут, объявление Департамента специальных операций и ввод локдауна через 30 секунд.
obr-nadzor-confirm-ok = Подтвердить
obr-nadzor-confirm-cancel = Отмена

obr-nadzor-console-occupied = Консоль уже используется.
obr-nadzor-session-active = Сессия удалённого контроля уже активна.
obr-nadzor-need-observe = Сначала выберите маяк на станции.
obr-nadzor-no-station = Целевая станция не найдена.

obr-nadzor-announcement-sender = Департамент Специальных Операций
# Дословный текст из озвучки НАДЗОР.ogg (уточнить при расхождении с записью).
obr-nadzor-announcement = Внимание. Департамент специальных операций объявляет режим удалённого надзора. Все системы станции переходят под внешний контроль. Сохраняйте спокойствие и следуйте указаниям Центрального Командования.

ent-FishActionObrNadzorRelease = Завершить удалённый контроль
    .desc = Выйти из глаза надзора и вернуться к обзору тела у консоли.
    .suffix = Fish
