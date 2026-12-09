# План публичного исходного снимка

## Выпуск 0.5.3 — 07.12.2026

- [x] O1: причина отказа StateStore.Load передаётся в диагностику восстановления окна и launch/live inventory (IO/доступ, JSON без значений, версия, backup). Сохранены блокировка записи до повторного чтения, уникальные backup и запрет prune при неполном inventory; адресные регрессии проверяют bytes и retry. Выпуск и установка не выполнялись.
- [x] O2: дополнены пояснения и примеры CLI по 38 discussion-блокам закреплённого agterm: повторное ожидание статуса, recent/JSON, существующие команды с учётом Windows. Поведение и парсинг сохранены; EN/RU-справочник и skill согласованы. Сборка и адресные проверки CLI/документации выполнены без GUI; выпуск и установка не выполнялись.
- [x] O3: добавлен префикс agshell: в stderr при занятом state directory и неудачной передаче второму запуску. Forward/активация, exit code и lifetime lock сохранены; локальная сборка и адресные headless process/claim/startup проверки, без выпуска и установки.

- [x] 07.12.2026: устранён выбор ILCompiler 10.0.13 при обычной сборке: существующий pin runtime/host/AOT/linker 10.0.14 применяется по умолчанию. NU1903 не подавляется; проверены обычные restore/build, Native AOT CLI/live и адресные headless tests. Выпуск и установка не выполнялись.

- [x] 07.12.2026: подготовлены версия 0.5.3, plugin manifests и EN/RU notes; сводный diff и конечные build/headless/AOT проверки сохранены для приёмки. На этапе подготовки commit/push и штатный GitHub release pipeline ещё не выполнялись.

- [x] 07.12.2026: после первого красного CI подготовлено исправление закрытия WebView2 во время инициализации; локально проверены 6 GUI cases / 8 сценариев, Protocol 59 и EventLog 13 тестов. Уточнены ограниченные ожидания тестов и завершение PowerShell при timeout. На этом этапе оставались новый exact-head CI и штатный release workflow; установка не выполнялась.

- [x] 07.12.2026: [0.5.3 опубликована](https://github.com/MelfisDrake/AgShell/releases/tag/v0.5.3) штатным release workflow из source `83ff817`; CI и release — по 1193 PASS. Анонимно скачанные ZIP/setup совпали с GitHub sizes/digests; проверены payload, 35 license texts, версии 0.5.3, встроенный runtime 10.0.14, Native AOT CLI/live и 5 headless smokes. Установка не выполнялась.

## Актуальный итог 0.5.2 — 04.12.2026

- [x] Подготовлен обычный пакет 0.5.2 с исправлениями Acrylic/native top и подложки floating overlay.
- [x] Завершены согласованные представительские current-host группы caption/appearance/panes и focus/text обеих тем с указанным reuse; полного 5.8/WCAG/G1–G7 PASS нет.
- [x] Выполнено реальное обновление 0.5.1→0.5.2: проверены payload, сохранение 22 пар daemon/Windows WSL PTY, ярлыков/profile launcher и Start Menu route. Физический taskbar pin click инструментально не записан.
- [x] Подготовлены public source patches, двуязычные документы, локальное описание релиза и привязка исходников к готовым assets без коммитов/публикации.
- [x] Опубликована [0.5.2](https://github.com/MelfisDrake/AgShell/releases/tag/v0.5.2) через существующий GitHub workflow release: public source commit `9f8fbb9`, CI и release по 1180 успешных тестов; новые ZIP/setup скачаны, digests/лицензии/версии/Native AOT/runtime 10.0.14 проверены. EN/RU описание релиза обновлено.

Windows 11 x64 / 96 DPI / один монитор — граница текущего покрытия. Другие среды,
Narrator/IME/HC/text scale остаются непроверенными. Пакеты unsigned; при первой
установке Defender удалил внутренний Inno Setup, повтор тем же setup прошёл;
причинность и false positive не доказаны. Журнал после замены DLL восстановлен
отдельной регистрацией с согласованным UAC. Новый GUI/установка не требуются для
завершённого scope. Ниже сохранены исторические этапы и действовавшие тогда gates;
они не заменяют этот актуальный итог.


В согласованном продуктовом опыте на Windows 11 build 26300 / primary 96 DPI
проверены normal/dark/empty-body alpha 0/0.5/1 без blur: единый tint заголовка,
трёх caption buttons, обычного body и нейтрального sidebar; непрозрачный glyph Max;
возврат blur→no-blur и alpha→1 восстановил исходные кадры побайтно. Это ограниченный
G5 PASS, не полные С125/С128, не terminal/overlay, G6 или Windows/DPI/accessibility matrix.
01.12.2026 исправлена и проверена инициализация Acrylic после обновления WindowChrome:
сброс legacy blur surface и повтор политики DWM 0→2 выполняются перед client extension
и material; после этого отключается native caption painting там, где заголовком владеет WPF.
GlassFrameThickness остаётся нулевым, текст и glyphs не получают opacity всего окна.
На Windows 11 build 26300 / primary 96 DPI в normal/dark/empty-body при opacity 0.5
пять согласованных снимков подтвердили реакцию blur на black/white (дельта 46 на канал),
сглаживание checker (std 0.108 против 63.499 без blur), общий tint header/menu/body,
отсутствие лишних native caption glyphs и побайтное восстановление no-blur checker.
17 адресных headless-проверок Core и сборка App прошли; свой стенд закрыт и проверен.
Это ограниченный blur PASS на указанной конфигурации. Getter DWM NC enabled=0 встречается
и при работающем Acrylic, поэтому сам по себе не служит критерием отказа.
Точный внутренний механизм DWM не установлен; последовательность lifecycle подтверждена
сравнением исходного плоского кадра и исправленного продукта, не только HRESULT.
Light/compact/Hidden/fullscreen, другие opacity, terminal/overlay, динамические системные
настройки, Windows/DPI/accessibility matrix этим опытом не проверены. После source fixes
прежний пакет 0.5.2 требует пересборки перед отдельной приёмкой; установка не выполнялась.
Остальные caption gates и допуск установки/релиза остаются открытыми.

01.12.2026 на обычной App с незакоммиченным blur-fix (blur=false, opacity=1)
проверены ручные системные Win+Z selections: левая половина 1280×1392 и верхняя левая
четверть 1280×696 при workarea 2560×1392 / Windows 11 build 26300 / primary 96 DPI.
Границы совпали точно; четыре собственных снимка подтвердили корректный caption без
лишних native glyphs. Native/UIA остались Normal, кнопка Max — «Развернуть окно»;
ручной drag-unsnap вернул свободное окно 1000×650 в выбранной пользователем позиции.
Системный путь подтверждён пользователем после опыта, автоматических клавиш/кликов не было.
Свои процессы закрыты и проверены. Это limited Snap half/quarter/unsnap PASS на указанной
конфигурации, не все layouts/мониторы/DPI/режимы, не повтор blur и не допуск к выпуску.

01.12.2026 на той же App с blur-fix, normal/dark/blur=false/opacity=1 проверена
отмена Max при реальном mouse down→move в тело окна→up: native/UIA Normal,
frame/restore bounds (40,40),1000×650, capture освобождён, неожиданного maximize нет.
Положительный mouse Max→Restore и четыре own PNG подтвердили работоспособность кнопки.
Случай деактивации при удержании остаётся UNKNOWN. После первой ошибки записи отказа
проведён один согласованный повтор только B: в том же временном тике после активации
своего helper указатель оставался на Max, ЛКМ удерживалась, capture ещё принадлежал Main.
Требование мгновенного capture0 было предположением сценария, не сроком из ADR0017;
Windows допускает асинхронную доставку [WM_ACTIVATE](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-activate)
между разными input queues.
Обработанная деактивация и последующее отпускание не проверены; баг продукта не доказан.
Обе попытки закрыли свои процессы, но очистка ввода отказала, во второй — на точном UIA
point guard helper; ручное освобождение мыши подтверждено пользователем. После второго
инструментального отказа автоматическая серия остановлена. Затем владелец отдельно
выбрал ручной B без инъекции мыши/клавиш. Первый manual и один отдельно согласованный
повтор с caption-only crop остановились до первого сигнала на baseline capture ownership
guard: в повторе записан HWND процесса explorer.exe вместо своего окна. Конкретная
поверхность оболочки не установлена; чужие пиксели не захватывались, PNG не сохранены,
planned press/deactivate/release не начинались. Процессы закрыты, ЛКМ после STOP наблюдалась
отпущенной; это NOTRUN B, не продуктовый FAIL. После второго manual отказа серия STOP,
нового стенда/сборки/ремонта нет. Для B нужно внешнее решение о начальных условиях показа
и съёмки до человеческого сигнала. После нового выбора владельца подготовлен ручной
повтор с одним начальным автоматическим перемещением в тело окна: первая попытка
не создала App из-за отсутствующего runtime manifest (ошибка подготовки); исправленный
и отдельно согласованный повтор остановился до Cue1, поскольку полный Read и проверки
заняли 204мс при прежнем пределе свежести автоматического ввода100мс. Движение не
отправлялось, PNG0, только STOP; это NOTRUN B и guard refusal, не баг продукта.
После отдельного выбора полностью ручного начального наведения проведён ещё один
согласованный опыт: указатель в середине тела не подтверждён за15с, поэтому до Cue1,
press/deactivate/release и снимков не дошли; ввод0, B NOTRUN, не продуктовый FAIL.
В отдельно согласованном опыте с видимой зелёной меткой правого helper наведение
и реальный manual Max press/hold подтверждены: actual native/UIA point,captureMain,
leftHeld,Main foreground/Normal. Единственный SetForegroundWindow(helper) вернул false;
raw post-call foreground/capture не записаны,точная причина не установлена. До
processed deactivation/Cue2/settled inactive release не дошли: B UNKNOWN,не продуктовый FAIL.
Исходный caption PNG просмотрен;после STOP физическое отпускание наблюдалось,input0.
Следующий отдельно согласованный manual AltTab опыт подтвердил начальную метку,
исходный caption и новую taskbar-visible owner0/APPWINDOW identity своего helper.
После Cue1 guard собственного foreground отказал ещё в ожидании press:qualifiedheldMax
не записан,до фазы ручного переключения не дошли. Последняя own sample былаleftup;
последовательность действий между samples неизвестна, B NOTRUN,не продуктовый FAIL.
После STOP отпускание наблюдалось;input0,сохранён и просмотрен1baselinePNG.
В согласованном упрощённом fixture двух пустых productокон одной AgShell реальный
Maxhold и штатный window.select второго окна подтвердили деактивацию whileheld:
helperforeground/GUIactive,capture0,MainNormal/exactgeometry/actualnative+UIAMax,
stable200мс≤3с. Снимок2 отказал на постороннем окне в нижней части captioncrop;
до Cue2/finalsettledrelease не дошли. B PARTIAL/UNKNOWN,не PASS и не продуктовый FAIL.
Один normalheldPNG просмотрен;послеSTOP физическое отпускание наблюдалось,input0.
В единственном согласованном повторе с исправленной полосой снимка наблюдались27
native samples удержания ЛКМ надMax приMainNormal/foreground,ноcapture0. За30с
qualifiedpress не подтверждён,переключение/снимки/Cue2 не запускались: B NOTRUN,
исправленная съёмкаruntime тожеNOTRUN. ПослеSTOP отпускание наблюдалось,input0.
Узкийsource-review условийPress/Cancel не установил точной runtimeпричины;
получениеdown/приобретениеилиотменуcapture текущие данные не различают,bugнеподтверждён.
Свои окна/процессы закрыты и проверены; серия окончательно остановлена по согласованному
лимиту,новой подготовки нет. Дляпродолжения нужно решение о прицельной диагностике
сообщений собственного окна;диагностическийвариант не заменитordinaryruntimePASS.
Pure capture-loss, прочие cancel states, весь G2 и допуск к выпуску остаются открытыми.

AgShell — экспериментальный Windows-терминал на WPF, WebView2, ConPTY и xterm.js.
Модель workspace/session/pane и команды развиваются по образцу закреплённого agterm.

Подготовлены исходники, тесты, сборочные скрипты, двуязычная пользовательская документация,
MIT собственных вкладов и лицензии upstream. Публичный исходный репозиторий:
https://github.com/MelfisDrake/AgShell; приватные сообщения об уязвимостях — через GitHub
согласно SECURITY.md. Подготовка исходного снимка завершена.

Этап 0.5.1 — первый публичный бинарный выпуск с MIT/полной атрибуцией и узким
HTML bridge guard: штатная сборка VT/AOT/installer, runtime provenance и проверка
конечных ZIP/setup и включённых Windows SDK projection/WinRT notices. Самостоятельные hooks сохраняют оба copyright в полном MIT;
skill/plugin включают собственный LICENSE и оригинальный LICENSE-agterm.
Закрытие HTML overlay останавливает дальнейшую инициализацию закрытого браузера;
адресные native regression cases проверяют реальные async-продолжения.
Fixture проверки stdin использует готовность потомка до выхода родителя;
exit/cancellation limits и продуктовый BackgroundCommand сохранены. Notes и процедура выпуска подготовлены в README и release.md.
Установка и проверка runtime upgrade/регистрации — следующий отдельный этап;
полная Windows/DPI/IME/accessibility/alpha матрица остаётся открытой.

Публичные пределы проверки: [sanitation-summary.md](sanitation-summary.md).
Архитектура: [decisions/](decisions/). Сборка: [release.md](release.md).

Отдельно подготовлен ограниченный оконный опыт `tools/prototypes/TransparencyProbe/run-caption.ps1`
для проверки общего tint под штатными DWM-кнопками. По умолчанию только сборка;
физический опыт не дал пригодных native glyphs при общей tint-заливке. Продукт
не менялся, alpha-матрица не закрыта; новые GUI-запуски требуют отдельного согласия.

Подготовлен и собран отдельный `tools/prototypes/CustomCaptionProbe`: WindowChrome,
child HWND WebView2, единый tint и собственные WPF caption buttons. Прототип не запускался;
окон, тестов и GUI-ввода не было. Zero-glass alpha и отключение native painting совместно
ещё не проверены. ADR0016 и продукт не меняются; P1a требует отдельного согласия,
Snap/input/UIA остаются для P1b.

Первый продуктовый срез собственных WPF caption buttons и общего background alpha реализован
по [ADR0017](decisions/0017-custom-caption-background-alpha.md): cluster, NC bridge,
пользовательский Close, единый root tint и согласованная DOM/xterm-проекция, headless tests/build.
Исправлены пять находок независимого headless review: доставка caption keys в общий matcher,
сохранение явной renderer opacity из config/includes, HC pressed/disabled contrast, обновление
снимка системной палитры и начальная effective theme HTML-страниц. Регрессии проверяются
без создания Window/WebView2 и без чтения системной appearance в тестах.
Дополнительно исправлен lifecycle caption Ctrl+Tab: отпускание Ctrl завершает общий switcher;
новый press после потерянного key-up заново проверяет focus/gates и обычную активацию кнопок.
Проверки adapter→matcher→настоящий switcher выполняются headless.
Это исходники без GUI/установки. 5.8, С125/С128 и полная приёмка остаются открыты:
реальный mouse maximize→restore, Snap/keyboard/UIA/Close, alpha/Hidden/F11/blur и Windows/DPI
ещё не проверены на новом продукте. Следующий отдельный gate после review — mouse maximize→restore
с новым полным согласием; автоматического GUI-продолжения нет.

Реализован явный процессный тестовый режим `AGSHELL_ISOLATED=1` с проверкой отдельного state/config,
без общей live maintenance/recovery, JumpList, toast integration и global hotkeys (ADR0018).
Обычный startup и custom state без флага сохраняют прежнюю семантику. Политика и маршруты
интеграций проверяются headless; GUI-подготовка, runtime-приёмка и gates 5.8/С125/С128 остаются открыты.

Реализован read-only `window.projection`: явный полный window ID, свежая синхронная
выборка всех registry rows, counts модели владельца, существующего HWND и frame flags,
без кэша window.list и без удержания модели. Добавлены CLI, двуязычная справка и bundled skill;
адресные headless-проверки и managed/WPF compile завершены без запуска приложения.
G1, 5.8, С125/С128 и полная матрица остаются открыты; GUI не запускался.

Исправлены очистка SearchAddon при удалении поиска скрытого работающего scratch и
согласование OscTerminators с закреплённым xterm (C1 restart/abort, числовые OSC ids,
C0/DEL, BOM и лимит payload). Регрессии используют настоящий xterm/SearchAddon без DOM.
Это исправления исходников, не установленная причина ранее наблюдавшегося runtime-лага.

Обновление сохраняет существующие Start Menu/desktop ярлыки и запускает приложение
после установки через сохранённый Start Menu маршрут; закреплённые ссылки не меняются.
Повторный запуск адресуется по state directory через существующий OpenPaths, включая
пустую активацию; выбор первого процесса по имени удалён. Headless-проверки используют
временные .lnk и настоящие message-only HWND/блокировку профиля.

В отдельном Windows-стенде проверены настоящая установка и обновление двух временных
версий одного source с test-only overrides для изоляции roots и общих интеграций.
Сохранены synthetic live-профиль, launcher и байты временных Start Menu/TaskBar/desktop
.lnk; ShellExecute обоих маршрутов активирует правильное уже работающее окно,
cold-start возвращается в выбранный профиль. PID daemon и shell, а также переменная
в памяти shell сохранились через обновление и повторный запуск GUI. Проверка относится
к controlled new→new upgrade; пользовательская установка f45→new, фактическое закрепление,
физический клик по настоящей панели задач и cache Explorer остаются непроверенными.

Подготовка обычного локального пакета 0.5.2 выполняется из полного source со всеми
вышеперечисленными изменениями. Это не выпуск/установка и не закрытие caption gates.
Двуязычные notes раскрывают входящий caption и предел controlled runtime проверки.
Production portable smoke и реальный переход с 0.5.1 требуют отдельного разрешения;
до решения о незавершённом caption пакет не считается принятым к публикации.
Для подготовки без GUI release-скрипт поддерживает явный `-HeadlessTests`,
исключающий шесть NativePagesBridgeTests с WPF/WebView2 окнами. Это не замена
полной runtime-приёмки и не закрытие перечисленных gates.

Ограниченный runtime mouse maximize→restore остановился до ввода: UIA попадала в
декоративный текст glyph внутри caption-кнопки. Отдельный опыт без ввода подтвердил,
что его родитель — та же кнопка. Caption automation peer теперь скрывает декоративных
детей, сохраняя ButtonAutomationPeer, имена, AutomationId и Invoke. Сборка и 36 адресных
headless caption-регрессий прошли. Ниже описаны последующие ограниченные runtime-проверки.
G1, 5.8, С125/С128 и остальные gates остаются открыты. Подготовленный ранее пакет 0.5.2
не включает это исправление и потребует пересборки.

На Windows 11 build 26300 / основном мониторе / 96 DPI проверен isolated mouse
maximize→restore для normal toolbar и opaque background с исправленным automation peer:
Win32/UIA/projection states и имена согласованы, frame и placement вернулись с delta0
при исходном допуске2. Glyph Max→Restore→Max осмотрен по cropped PNG в отдельном
согласованном API-опыте того же build. Native input admission100ms пройден в mouse-опыте;
визуальный API-опыт его не проверяет. Это только часть реального caption input G2;
capture-loss/deactivate cancel и остальной input, Snap, keyboard/UIA/Close, alpha/geometry и поддерживаемая матрица
остаются открытыми. Другие Windows/DPI этим результатом не покрываются.

В дополнительном согласованном опыте на том же build/Windows11/primary96/normal/opaque
проверены release-outside cancel и mouse minimize→API return. Native input допуски≤100ms
сохранены; после cancel окно осталось Normal, buttonsUP/captureZero/threadIdle, frame и
placement delta0. Minimized и returned Normal согласованы Win32/UIA/projection, Name
сохранилось. Whole-button PNG после cancel и24×24center PNG после return осмотрены:
обычный maximize glyph. После return при собственной WPF tooltip выполнялись только
readonly observation и capture, без нового input permission; raw count2/popup не скрывались.
Это ограниченный G2 результат, не полный G2/G6/matrix PASS. Capture-loss/deactivate,
другие input/keyboard/UIA/Close/Snap/alpha/modes/Windows/DPI gates остаются открыты;
exact native delivery/action counters не инструментированы. Подготовленные ранее
артефакты0.5.2 остаются устаревшими относительно source fix и требуют пересборки.

UIA Name/AutomationId/Invoke проверены у всех трёх кнопок в отдельном согласованном
опыте на том же Windows11/build26300/primary96/normal/opaque. Четыре Invoke дали
max→restore→min→Close empty, возврат из min — one explicit window.select; SendInput0.
Имена/ID и Win32/UIA/projection states согласованы, frame/placement восстановились delta0;
все Invoke admission≤100ms. Четыре исходных PNG осмотрены: max/restore/max и Close X.
Close пустого окна завершил собственный процесс за328ms; последующий API cleanup не
запускал helper, поскольку процесс уже вышел. Это частичный G4 PASS: не проверены
возврат фокуса в terminal/HTML/popover, полный focus/read order, Narrator/high contrast/text scale,
Close с ожидающими ask/pick и last-multiwindow drain ADR0014. Полная приёмка,
5.8, С125/С128, остальные G2–G7 и пересборка release artifacts остаются открытыми.

Occupied UIA Close cancel/confirm на App source79 / Windows11 build26300 / primary96
прошёл: «Отмена» сохранила то же окно, сессию и оба cmd-процесса; «Закрыть» завершила
их за422ms. Четыре Invoke прошли полный свежий поиск и guards за32–79ms при пределе100ms,
SendInput0; четыре исходных PNG осмотрены, frame/placement сохранились после отмены.
Harness проверяет попадание в ту же кнопку также через её непосредственный WPF Text:
PID/name/framework, RuntimeId родителя и точные bounds совпадают; raw PointUia=false
сохранён. Произвольные потомки и соседи не допускаются. Продуктовый код не менялся.
Это limited G4 PASS для одной cmd-сессии/restore none; не Close mouse/Alt+F4, ask/pick,
grace/hooks/state, last-/multiwindow drain ADR0014, полный focus/accessibility или G6.
Свой стенд и оба cmd-процесса закрыты; остальные обязательные gates открыты.

Close последнего окна с одновременно ожидающими terminal ask и pick проверен на том же
source79 / Windows11 26300 / primary96 / normal opaque: оба настоящих blocking CLI
получили JSON `cancelled` и exit2, stderr пуст. Два UIA Invoke CaptionClose→Confirm
прошли guards за47/32ms; завершение App, двух cmd и клиентов подтверждено спустя406ms
после Confirm. Три исходных PNG осмотрены; cleanup не закрывал уже завершившийся App.
В harness исправлены порядок warmup/снимков, UTF-8 stdin и точная привязка heading
к имени своего окна в descriptor/state/model; продукт не менялся. Это limited G4/
ADR0014 delivery PASS, не доказательство точного timer≤2с, no-reader expiry,
new-window callback, multiwindow owner scoping, GUI-style ask или полной matrix.
Свой стенд и клиенты закрыты; остальные обязательные gates остаются открытыми.
Отдельный no-reader опыт прошёл до самостоятельного выхода: два настоящих CLI
`--no-block` завершились0 с точными ID до Close, результатов форм не опрашивали.
Два Invoke CaptionClose→Confirm прошли guards за63/47ms; после исчезновения окна
получено120 ответов `window.list`, App/cmd/CLI завершились без API/force cleanup.
Три исходных PNG осмотрены. Строгий предел2с остаётся UNKNOWN: доказанный интервал
1944,7513–2354,1303ms пересекает2000ms, последний connect timeout не доказывает
момент исчезновения pipe. Ограниченное наблюдение expiry не является полным ADR0014
PASS; new-window/multiwindow/GUI-style ask и остальные caption gates открыты.

Нативный Alt+F4 с работающей cmd-сессией проверен на том же source79/Windows11/96DPI:
весь пакет Alt down/F4 down/F4 up/Alt up отправлен за один SendInput после guards78ms,
появилось правильное Close confirmation. Один UIA Confirm31ms завершил App и оба cmd;
выход подтверждён через390ms, force/API cleanup не понадобились. Два исходных PNG
осмотрены, pendingkeys0/recovery0/мышь0. Это limited G2 Alt+F4 PASS; реальная partial
insertion recovery проверена только pure tests, другие меню/Alt+Space/focus/matrix
и strict2s UNKNOWN остаются открытыми. Продуктовый код не менялся.

Alt+Space на том же source79/Windows11/96DPI открыл собственное native системное
меню: четыре события отправлены полностью, admission47ms; Win32 подтвердил HWND,
владельца, видимость, HMENU и включённый SC_MAXIMIZE. UIA-контейнер этого HWND
сообщил IsOffscreen=true, поэтому guard остановил опыт до Invoke. Maximize через
меню NOTRUN, причина расхождения UNKNOWN; критерий видимости не ослаблен.
Исходный PNG начального окна осмотрен, снимка меню нет. Свой App закрыт через API,
Get-Process/exact root подтвердили отсутствие; force0/сессии0/мышь0.
Это ограниченное наблюдение открытия меню, не полный G2 PASS. Подготовлена только
headless диагностика UIA. Последующий согласованный readonly опыт получил дважды
тот же root IsOffscreen=true при семи UIA children; Maximize в children/FromPoint
имеет одинаковые RuntimeId/rect, Enabled=true/IsOffscreen=false/Invoke=true.
Оба исходных PNG осмотрены: меню и включённый Maximize видны. Контейнер/потомки
сообщают противоречивую видимость; причина в provider не установлена, это не полный
accessibility PASS. UIAInvoke0/APIzoom0; свой стенд закрыт, Get-Process/exact root refs0.
По явному выбору пользователя 24.11 разрешено исключение только для raw IsOffscreen
контейнера Win32-меню; расхождение accessibility остаётся открытым. Опыт 25.11 на том
же source79/Windows11/96DPI проверил Alt+Space→UIA native Maximize→API restore:
4/4 keyboard events после guards62ms, один UIA Invoke после guards16ms; native/UIA/
projection согласованно подтвердили maximize и возврат frame/placement delta0.
Пункт Maximize Enabled=true/IsOffscreen=false/Invoke=true, точные native command rect,
FromPoint peer и непосредственный parent Menu проверены. Четыре исходных PNG осмотрены,
свой App закрыт через API, Get-Process/exact root refs0, force0/сессии0/мышь0.
Это limited G2 Alt+Space/menu Max PASS с согласованным root-only исключением;
не полный G2/G4/accessibility/matrix PASS. Продуктовый код не менялся.

В compact на том же source79/Windows11/primary96 проверены два UIA Invoke Maximize/
Restore (admission78/47ms) и API fullscreen on/off (47/47ms). Во всех обычных состояниях
UIA видит три собственные WPF caption-кнопки с Name/ID/Enabled/Invoke, в fullscreen0,
после выхода3. UIA-высота23px normal/29px max меньше normal-style41/47 того же build.
Native/UIA/model states согласованы, frame/normal placement вернулись delta0.
Пять исходных PNG осмотрены; inset-crop срезает верх compact caption, поэтому полного
визуального glyph/edge/clipping PASS нет. Свой App закрыт через API; retained PID и
exact root/pipe refs отсутствуют, force0/мышь0/клавиатура0/сессии0. Это limited compact
G4/G5 PASS; compact minimize/Close/mouse/keyboard/F11, alpha/Hidden и полная matrix
остаются открытыми. Исключение native menu root в compact не использовалось.

Первая Hidden opaque попытка на source79 остановилась до первого явного WM_NCHITTEST:
исходный snapshot устарел относительно неизменного admission-предела100ms. Начальное
чтение подтвердило0custom caption peers и native client origin на4px ниже frame;
API0/probe0/PNG0, переходы и верхняя полоса NOTRUN. Свой App закрыт через API,
Get-Process/exact root refs0/force0. Подтверждённого product bug нет. Исправлен только
harness: cache UIA-root, диагностический I/O/client вне admission, разогрев до первой
пробы; исходный timestamp и все guards сохранены. Compile-only PASS не runtime PASS;
новый GUI-опыт требует согласования и отдельного нового «готов».
Повтор Hidden остановился ещё до разогрева: единственный SetForegroundWindow вернул
отказ. Его own WPF root/normal state/0custom caption peers подтверждены, но API-
переходы/явные hit-test/PNG вновь NOTRUN. Foreground до/после вызова прежний harness
не сохранял, причина отказа UNKNOWN; это не доказанный product bug и не проверка
исправленного admission. Свой App закрыт, Get-Process/exact root refs0/force0.
Добавлена только диагностика активации перед отказом; Check(returned) и одна попытка
сохранены, без fake input/AttachThreadInput/изменения системных настроек. Compile-only
PASS не заменяет runtime; новая попытка требует отдельного согласования/готовности.
Следующая согласованная Hidden opaque попытка прошла функциональные переходы на
source79/Windows11/primary96: activationtrue1, API zoom max/restore и fullscreen on/off
(admission63/47/32/32ms), UIA customcaption0 всех5состояний, native/UIA/model совпали,
restore frame/normal placement delta0. Пять явных WM_NCHITTEST (62/47/47/47/47ms)
вернули HTCLIENT1, не HTMAXBUTTON; это только пять sampled points, не весь NC-map.
Пять исходных PNG осмотрены. В первых4строках native normal-frame есть visual finding:
initial содержит фрагменты штатного оформления, после restore/fullscreen полоса иная;
ниже4строк normal-crops byte-identical. Native client offset4px сохранён; полный
Hidden visual/G6 pixel/CSS PASS не заявляется, причина UNKNOWN. Принятый nativeTop+3DIP
не меняется, crop не уменьшается. Свой App закрыт, retained PID/exactroot refs0/force0,
мышь0/клавиатура0/UIAInvoke0/сессии0. Limited Hidden functional G5 PASS; native top visual
finding и Hiddenalpha/F11/normal→Hidden/fullmatrix остаются открытыми.
Согласованная native-paint диагностика на том же source/Windows11/96 завершена:
четыре исходных PNG осмотрены; A/B после дополнительного ожидания byte-identical.
Один RedrawWindow своего HWND (FRAME|INVALIDATE|NOCHILDREN, без UPDATENOW,
admission46ms) принят; на C первые4 native строки стали светлыми, после API
maximize→restore (47/47ms) на D тёмными. Ниже4строк все normal-crops byte-identical.
Принятый запрос не доказывает исполнение/число WM_NCPAINT; причина UNKNOWN,
Hidden visual/G6 остаются OPEN. DWM color getters вернули E_INVALIDARG, их значения
не интерпретируются; это не доказывает отказ setters. NativeTop+3DIP/style/region/
material не менялись. Свой App закрыт через API, Get-Process/root refs0/force0;
input0/UIAInvoke0/sessions0. Следующий шаг — точечная диагностика порядка frame/paint,
новый GUI требует отдельного согласования и свежего «готов».
Следующая согласованная диагностика повторила только существующий caption color
#282c34 через DwmSetWindowAttribute35: S_OK/admission47ms, но A/B PNG byte-identical,
фрагменты заголовка сохранились. RedrawWindow принят (31ms); после него C и после
maximize→restore (47/47ms) D показывают разные светлые native строки; все различия
ограничены первыми4строками. Гипотеза повторной установки цвета не подтвердилась,
причина UNKNOWN; sourcefix/Hidden visual/G6 PASS не заявляются. Свой App закрыт через
API, Get-Process/root refs0/force0; input/UIAInvoke/sessions0. Точечное metadata/IL-чтение
встроенной WPF10.0.14 без её загрузки подтвердило region-ветку при GlassFrameThickness0
и отсутствие WM_NCPAINT в таблице WindowChromeWorker. Это не runtime trace; per-window
DWM non-client rendering пока NOTRUN. NativeTop+3DIP и остальные gates не меняются.
Первая согласованная попытка read-only DWM остановилась до getter/PNG: новый список
команд harness ошибочно запрещал `tree`, используемый прежней проверкой пустоты своего
окна. Своё окно активировано/initial UIA root normal/customcaption0, затем STOP;
getter0/PNG0, per-window DWM NOTRUN, подтверждённого product bug нет. Свой App закрыт
через API, Get-Process/root refs0/force0. Исправлен только private harness: разрешено
прежнее чтение `tree` с target своего окна, сама проверка пустоты не удалена. Регрессия
на командах из реального пути guard воспроизводит отказ старой policy и проходит с
исправленной; команды изменения состояния запрещены. Headless PASS не runtime PASS;
новый GUI требует отдельного согласования и свежего «готов».
Повтор с восстановленным read-only `tree` дошёл до DWM getter: DWMWA_NCRENDERING_ENABLED
вернул S_OK/false на своём normal Hidden HWND (admission47ms, source79/Win11/96).
Это факт одного окна, не доказательство причины всей visual finding. Затем guard
immutable evidence остановил неверную смену имени стадии при записи client-данных;
снимок/client NOTRUN, полный опыт не PASS. Свой App закрыт через API, Get-Process/root
refs0/force0. Исправлена только метка caller для того же View; guard/timestamp/query
не меняются, source-derived статическая регрессия воспроизводит старую ошибку и
подтверждает новую привязку. Headless не runtime. Следующий диагностический вариант —
временно включить DWM NC только своему новому HWND и сравнить исходные PNG; код
продукта/принятый frame не меняются, новый GUI требует согласования и свежего «готов».
Согласованная диагностика одной policy Enabled завершена (source79/Win11/96):
getter1 трижды S_OK/false (47/47/63ms), setter2=Enabled S_OK (47ms), async parent-only
redraw принят (31ms), три исходных PNG осмотрены. Native frame/placement/client/style
B/C совпали с A точно; свой App закрыт, Get-Process/root refs0/force0, input/UIA/sessions0.
Фрагменты штатного заголовка исчезли уже после setter: первые4строки B/C byte-identical,
строки1–3 RGB40,44,52, строка0 — native border. На B дополнительно отличаются пиксели
текста меню y8..23; на C ниже4строк изображение byte-identical A. Getter остаётся false,
поэтому эффективное включение DWM NC не подтверждено; визуальный эффект одного окна
не production fix/Hidden visual/G6 PASS. Следующий вариант — контролируемое повторение
документированных политик Disabled/Enabled с одинаковым redraw, без изменения продукта;
новый GUI требует отдельного согласования и свежего «готов».
Контроль 1/2/1/2 завершён на том же source79/Win11/96: 4 setter/4 async redraw/5 getter/
5 исходных PNG; пары Disabled B/D и Enabled C/E byte-identical, все попарные различия
только в первых4native строках, ниже изображение одинаково. Frame/client/style не менялись,
getter всё время S_OK/false, свой App закрыт/ref0/force0. Это подтверждает воспроизводимый
эффект запроса policy на рисование полосы, не включение NCflag и не полную matrix.
На основании контроля внесён source-fix: retained nativeTop запрашивает Enabled и async
parent/frame redraw после geometry/theme; при исчезновении полосы — документированную
window-style policy, только если ранее сам запрашивал Enabled. Начальный normal/compact
не меняет native policy. Это не восстановление неизвестного прежнего значения. Geometry,
WPF caption/resize/input/Close/ADR0014/0017 сохранены. 72 проверки точного метода со stub API
без Window/PInvoke прошли; это source evidence.
Один согласованный GUI source2b02/Win11/96 завершён: Hidden API maximize→restore и
fullscreen→restore, 4 перехода (47/32/31/32ms), 5 getter1 S_OK/false и 5 исходных PNG.
Normal frame/placement/client/style после обоих возвратов совпали с исходными точно;
custom caption peers0, input/UIA/sessions0, свой App закрыт/Get-Process/root refs0/force0.
Обрывков штатного title/buttons нет, но начальные4native строки светлые (227/255/180/180),
после обоих возвратов — одинаковые тёмные: Hidden visual regression остаётся FAIL,
G6/cross-platform matrix не закрыты. Native max bounds −8 сохранены, не нормализованы.
Повтор sourcee96 с дополнительным paint после ContentRendered завершён на Win11/96:
4 API перехода (47/31/32/47ms), 5 DWM1 S_OK/false и 5 исходных PNG, точный возврат
frame/placement/client/style, peers0; свой App закрыт/Get-Process/root refs0/force0.
Начальные4native строки остались светлыми, после обоих возвратов — тёмными; обработчик
ContentRendered не устранил FAIL и удалён. Chrome source точно возвращён к2b02;
Geometry/WindowChrome/Close/input не менялись. Причина UNKNOWN; нужны фактические
порядок/результаты native paint вызовов, а не новая недоказанная перестановка событий.
Согласованная временная диагностическая сборка дала полную выбранную трассу258записей/
71пар native вызовов, без потерь: до первого PNG11Enabled2 S_OK, включая3после ContentRendered,
но полоса светлая; после maximize→restore были0/2/2/2 и тёмная полоса. Только свои managed
вызовы/сообщения hook, не полный framework/DWM trace и не ordinary-product PASS.
Затем обычная свежая сборка sourcefcbd проверена без изменения размера: policy2→0→2,
3setter/3asyncRedraw/4getter/4PNG, input/APIzoom/full/UIA/sessions0. A/B/C byte-identical;
после последнего Enabled D отличается только первыми4native строками — они тёмные.
Все frame/placement/client/style точны; свой App закрыт/Get-Process/root refs0/force0.
Это подтверждает эффект перехода через window-style на данном Win11/96 HWND, не effective
NCflag (все getterfalse) или cross-platform matrix. Новый source-кандидат перед Enabled
повторно выбирает window-style только при retained nativeTop; normal/compact начально
не затрагиваются, выход остаётся policy0, geometry/WPFcaption/Close/input сохранены.
Обычная сборка sourcefe0680d проверена на Win11/96 dark opaque: API maximize→restore и
fullscreen→restore,4 перехода (63/31/47/31ms),5getter1 S_OK/false и5исходных PNG. При старте
и после обоих возвратов native4 строки одинаковые тёмные; A/E PNG byte-identical полностью,
A/C иC/E отличаются только menutext y12..23, это сохранено как ограничение. Normal
frame/placement/client/style возвратились точно; собственный App закрыт/Get-Process/root
refs0/force0, input/UIA/sessions0. Начальная светлая полоса устранена в этой ограниченной
конфигурации (обычная сборка, не instrumented); G5 целиком/G6/CSS/cross-platform matrix
не закрыты, maxraw−8 сохранён без нормализации.
На той же обычной App sourcefe0680d выполнена отдельная согласованная регрессия normal
и compact последовательно на Win11build26300/primary96/dark/opaque/empty: всего8UIA Invoke
(Max/Restore/Min/Close в каждом),2адресных window.select из minimized и8исходных full-top
PNG, осмотренных целиком. Admission normal94/63/47/62ms, compact62/47/47/47ms; возврат
через API0/16ms. Native/UIA/projection minimized согласованы; при Min нет Invoke/input,
после возвратов frame/placement/client/style точны. Все три Name/ID/Invoke доступны,
значки целиком видны, maximize/restore соответствуют состоянию. Высоты кнопок при normal
41/compact23px, при maximize47/29px; полный CSS/visible-pixel G6 этим не принимается.
Оба UIA Close завершили свои App, Get-Process/exactrootpipe refs0/force0; первое окно
закрыто и проверено до запуска второго, весь сценарий27.308s. Это limited current-source
UIA/mode/glyph PASS, не mouse G1, полный G2/G4, Snap/Narrator/HC/textscale/IME/Windows/DPI
matrix. Полоса PNG имеет horizontal inset12 и не доказывает весь край hit area. Остальные
обязательные gates открыты; новый GUI требует полного согласования и свежего «готов».
Следующий согласованный G2 native drag/resize/double-click на той же App остановлен
до первого SendInput: свежий полный snapshot109ms, запись отказа141ms при лимите100ms.
Native input0/attempt0, собственный read-only HTCAPTION2 найден; App закрыт через API,
Get-Process/exactrootpipe refs0/force0. G2 действия NOTRUN, продуктовый FAIL не установлен.
После пакетного свежего UIA-чтения и переноса чистой подготовки пакета до полного
свежего snapshot согласованный повтор прошёл на том же ordinary sourcefe0680d:
реальный title drag(+80,+40), bottomright resize(−80,−50), два title doubleclicks
maximize→restore.18native events/4balancedpackets, own-hit2/17/2/2, admission62/47/47/62ms;
UIAClose94ms завершил свой App. Таймер100ms и поля/identity/fore/native/UIA/lease guards
сохранены; перед вводом повторно проверяется точное совпадение подготовленной геометрии
и virtual-desktop metrics с новым чтением. Частичных отправок/recovery/force0.
Фактические frame: (40,40,1000,650)→(120,80,1000,650)→(120,80,920,600)→max→(120,80,920,600);
финальные frame/normalplacement/client/style точно равны состоянию после resize.
Пять оригинальных top0/inset12 PNG осмотрены; A/B и C/E byte-identical, glyphs соответствуют
состояниям. Свои процессы отсутствуют по Get-Process/exactrootpipe. Это limited G2
native system-operation PASS на Win11build26300/primary96/dark/opaque/empty; capture-loss/
deactivate, текущий mouse-caption G1, Snap/Win+Z/zone, accessibility/Windows/DPI и G6
visiblepixel/CSS/clipping matrix этим не закрываются. Продуктовый код не менялся.
Исходный пакет устарел/требует пересборки; install/release admission отсутствует.
Отдельный согласованный hover-опыт на той же ordinary App sourcefe0680d подтвердил
появление системной Snap-разметки над Max на Win11build26300/primary96/dark/opaque/empty.
Два guarded own MOVE (на Max и обратно в заголовок), native hit9/2, admission78/62ms;
buttons/keys/OSinput0, original identity/UIA/native/foreground/point/100ms/lease сохранены.
После появления подписанного retained Explorer-окна выполнена пауза не менее350ms
(фактически421ms), затем повторная проверка identity/frame/cursor. Исходный233×240 PNG
с видимыми вариантами Snap-разметки осмотрен; crop ограничен пересечением панели с
внутренней областью своего native client и не выходит на подложку чата. Два исходных
46×41 PNG Max до/после byte-identical. Read-only display affinity успешно прочитан0;
это отдельное наблюдение, не доказательство качества захвата. UIA панели возвратил
иной PID: прочие поля не читались, её UIA остаётся NOTRUN. Own API Close завершил App,
Get-Process/exactrootpipe refs0/force0; системные процессы не закрывались. Это limited
G3 hover-visual PASS текущей конфигурации; Win+Z/выбор зоны, UIA системной панели,
полный G3 и Windows/DPI/accessibility matrix остаются открыты. Продуктовый код и пакет
не менялись; прежний пакет устарел, install/release admission отсутствует.
Отдельный согласованный Win+Z-опыт на том же ordinary sourcefe0680d / Win11build26300 /
primary96 / normal-dark-opaque-empty подтвердил появление Snap-панели с вариантами1–9.
Один balanced own-foreground Win+Z packet/4events, admission78ms при исходном лимите100ms;
mouse/OSpanelinput/recovery0. После не менее350ms settle (фактически469ms) получен и
осмотрен исходный330×240 PNG строго внутри panel-inset12 ∩ own-client-inset12.
Для этого опыта пользователь явно заменил ограничение двух HWND с прямым owner на
проверенную capture-only группу до12: отдельно retained visible signed owner, native
panel и малые popup-окна. Фактически11HWND; каждый проверен по native PID/TID/точному
FILETIME/image/SHA/известному классу, owner-связи и геометрии. Одного общего PID или
owner недостаточно; все1672пространственные пробы разрешены только точным членам группы,
остальные HWND запрещают снимок. Первоначальные grid/first8rows/edges/corners,
foreground/input/identity/100ms/lease/deadline guards сохранены; UIA системной панели
не читалась. После Win+Z152read-only samples подтвердили own-frame/keys-up без права
ввода; выбран первый из максимум4crop-кандидатов, всего2PNG включая own Max до ввода.
Свой App закрыт через API, Get-Process/exactrootpipe refs0/force0; чужие процессы не
закрывались. Это limited G3 Win+Z-visual PASS текущей конфигурации, не выбор зоны,
OSUIA/fullG3/Windows-DPI-accessibility matrix. Код продукта/пакет не менялись;
пакет устарел/требует пересборки, install/release admission отсутствует.
Текущий mouse G1 на той же ordinary App/sourcefe0680d выполнил Max→Restore: одна
активация, два MOVE и две balanced down/up пары, 6events, partial/recovery0.
Один заранее согласованный полный read-only прогрев94ms не давал input authority;
ссылки/lease очищены, исходный Engine затем читал все поля заново с прежними100ms,
normal5/max8/restored8 и native/UIA/projection/foreground/point/identity guards.
Зафиксированные после SendInput интервалы от полного Read62/63/47/47ms ограничивают
сверху возраст до отправки; отдельные beforeSend timestamps этих четырёх batch не
экспортированы. Frame/normalplacement/client/style вернулись точно, свой App закрыт,
Get-Process/exactrootpipe refs0/force0. Это limited current-host mouse/state/geometry PASS.
Три исходных PNG осмотрены: normal-square, ранний max-overlap и ранний restored без glyph.
Последние два захвачены через140/125ms после пары; завершение анимации этим не доказано.
Причина пустого кадра не установлена; нужен отдельный согласованный захват в конце
фаз, ранняя находка сохраняется. Glyph-visual/current fullG1, точный NC-counter,
transient rendering и остальные обязательные Windows/DPI/accessibility/G1–G7 gates
не закрыты; package/install/release admission не меняется.
Следующий согласованный опыт на том же sourcefe0680d сохранил исходные full Read/100ms,
Count1, input/ownership/foreground/point/UIA/projection guards и budget35/visible45.
Перед каждой transition-выборкой задана read-only пауза350ms внутри прежних1000ms;
неудачный Read не повторяется. Три cropped PNG снимаются в конце исходных фаз5/8/8
по новому полному Read. Mouse Max→Restore, корректные settled square→overlap→square и
exact frame/placement/client/style roundtrip прошли на текущем normal/dark/opaque/empty
Win11build26300/primary96. Initial/restored PNG byte-identical; partial/recovery0,
2MOVE+2пары/6events, postSend age upper bounds47ms для четырёх batch. Свои процессы
закрыты и проверены по Get-Process/exactrootpipe; source/productcode не менялся.
Это limited current-host settled mouse/state/geometry/glyph PASS. Причина раннего
пустого кадра, transient rendering, exact-one NC counter и остальные обязательные
matrix/capture-loss/accessibility/alpha-blur/clip/Close gates остаются открытыми.

29.11 отдельная диагностическая сборка того же исходника с ограниченным журналом
прошла полный mouse Max→Restore на этой же normal/dark/opaque/empty Windows11/96DPI:
две пары NC down/captured client-up, освобождение NC press перед каждым действием, два успешных MaxRestore,
WPF Click0/переполнение0. Прежние fullRead/UIA/native/foreground/point/identity/cursor/
100ms guards и350ms внутри1000ms сохранены. Три settled PNG — square→overlap→square,
initial/restored byte-identical; frame/placement/client/style exactreturn. Свои App и
watchdog завершились штатно без fallback/force, отсутствие проверено. Это limited
DIAGNOSTIC mouse/state/geometry/glyph/NC-action-counter PASS, не ordinary-package PASS
и не весь G1/G2. Предыдущий отказ по позднему cursor guard не отменяется; его причина
UNKNOWN. Transient rendering, capture-loss/deactivate, полный keyboard/accessibility/
Close/alpha-blur/clip и Windows/DPI matrix остаются открытыми; install/release admission
не меняется.






Отдельный согласованный клавиатурный опыт на том же source/build/Windows11/96 DPI
проверил Tab: Max→Close, Shift+Tab: Close→Max, Space: maximize/minimize/Close empty,
Enter: restore. Начальный фокус Max/Min/Close задан тремя UIA SetFocus; UIA Invoke0,
mouse0, шесть полных keyboard packets/14 events, admission47–63ms, partial/cleanup0.
В узком согласованном keyboard guard допускается только точно типизированный tooltip
собственного caption; raw popup/count сохраняются, strict mouse/UIA guard не менялся.
Четыре center24×24 PNG осмотрены: square/overlap/square/X; focus outline/швы не проверялись.
Empty Close завершил own process, отсутствие проверено по retained identity/root/pipe.
Это ограниченный G4 PASS, не полный focus/accessibility/Close-drain и не закрытие G1–G7.

Отдельный согласованный API-опыт на том же f08 build/Windows11/96DPI/normal/opaque
проверил normal→fullscreen→normal и max→fullscreen→max с финальным normal.
Четыре window.fullscreen и два window.zoom, SendInput/UIAInvoke0. UIA нашёл
0caption elements в обоих fullscreen и3видимых после каждого выхода;
Win32/UIA/projection states согласованы. Native frame/placement вернулись delta0.
Семь inset-header PNG осмотрены; пары/тройки соответствующих состояний byte-identical.
Свой стенд закрыт, retained PID и exact root/pipe refs отсутствуют. Это limited G5
API-transitions PASS, не keyboard F11, не alpha/blur/Hidden/Settings и не G6 pixel
geometry/clipping. Остальные обязательные caption5.8/С125/С128/G1–G7 gates открыты.

Отдельный согласованный опыт на App source 79f062c / Windows11 build26300 / primary96
проверил реальную F11: normal→fullscreen→normal и max→fullscreen→max, затем normal.
Четыре пары F11 / 8 events, два window.zoom, window.fullscreen не вызывался.
Все native/UIA/API и foreground/focus проверки прошли, admission46–62ms, partial0.
В fullscreen UIA caption0, после выхода3; исходные normal/max frame и placement
восстановились delta0. Семь исходных header PNG осмотрены; соответствующие кадры
побайтно одинаковы. Свои процессы закрыты. Это limited F11 G5 PASS на opaque/normal;
не alpha/blur/Hidden, G6/clipping и не полная Windows/DPI/accessibility matrix.

Согласованная read-only диагностика Settings прошла на том же f08 build: один Ctrl+,
из собственного main HWND, полный пакет4events/admission79ms, затем UIA read63controls
и2own screenshots. Параметры не менялись, свои процессы закрылись; это не alpha/blur
или caption-specific focus PASS. Navigation «Оформление» поддерживает UIA Invoke;
hosted provider PID отличается от AppPID, поэтому для следующих действий нужна
явная привязка к собственному WebView HWND/process. Отдельная находка:12контролов
General Settings имеют пустой UIA Name при видимых соседних label Text; общий ремонт
Settings accessibility находится вне caption-диагностики.
Исправлены source-stale bilingual CLI notes: текущие WPF caption buttons и shared
background alpha/no-blur без Mica по ADR0017; runtime-gates этим не закрываются.

В пункте7 на обычном неопубликованном0.5.2 source-кандидате с native alpha paint
проверены startup Hidden/dark/primary96DPI/empty на Windows11build26300:
alpha.5 с blur и без blur, alpha1/no-blur — limited pixel PASS. Приalpha.5
native4строки совпадают с первой client строкой во всех976столбцах; black→white
delta46/канал сblur и127 безblur, checker std0.1102 и63.499 соответственно.
Лишних native glyphs/white band нет. Приalpha1 native первые4строки совпали
с прежним opaque видом, включая тонкую native border. Geometry native4+client3
и background-only alpha сохранены; opaque исключение для прозрачной полосы
не понадобилось. Проверка32bit memory DIB подтвердила копирование alpha без
записи в следующую строку;1174headless PASS включают27релевантных случаев,
6GUI NativePagesBridge cases исключены. Это не full caption/release admission.
Текущие max/fullscreen/mode transitions, content/page/WPFpopover, actualG6partial/
narrow640 и ownrestart/settings ещё открыты. Narrator/HC/textscale/IME/динамикаОС,
Windows10/fallback, DPI125/150/200/mixed/negative/GPU matrix остаютсяNOTRUN.
Пакет ZIP/setup подготовлен с точным dirty-source/compiled-input provenance,
не устанавливался и не публиковался; старые пакеты сохранены.

На той же обычной сборке B1 Hidden/dark/.5/blurtrue:4адресных API перехода
max/restore/fullscreen/restore63/62/93/187ms,5PNG; native/UIA/projection и
frame/client/placement/style restore PASS limited, fullscreenopaque и blur
return подтверждены. Но послеmax→restore текст меню исчезает: отличие
толькоy12..23; послеfullscreen→restore исходный PNG вернулся точно. Это
visual FAIL с неизвестным внутренним механизмом; новизна относительно
прежнего menu-text-only ограничения не доказана. Добавлен source-кандидат
coalesced WPF menu repaint после frame/backdrop, build/runtime NOTRUN.
Предыдущий пакет сохранён иSTALEпосленовогоsourcefix. Полного допуска
квыпуску нет; B2/G6/G7/matrix не закрыты.

Повтор B1 на обычном неопубликованном0.5.2 с coalesced menu repaint: limited PASS.
Пять originalPNG, четыре targeted API перехода94/109/125/250мс при1000мс;
оба restored PNG совпали с initial пиксель в пиксель, текст меню сохранён.
Native/UIA/projection/geometry и blur→fullscreen opaque→blur прошли этот
ограниченный опыт; native/UIA input не выполнялся.1174headless PASS/6GUI
excluded, новый ZIP/setup построен. B2/content/narrow/settings/restart,
live normal/compact/Hidden и fullG6/G7/external matrix ещё открыты;
допуска к установке/выпуску нет.

B2 на том же обычном кандидате: terminalforeground иCSS→screen
цветовые маркеры собственнойlocalHTML при1000/640px limitedPASS
по3originalPNG/native/UIAcoordinates. FullG6/clipping не закрыт:
собственныйCSSlabel narrow перекрываетчастьborder. ЗатемUIAtoolbar
acquisitionCount≠1: fixture не включалcustomCommands, скрытуюпо
умолчаниюкнопку. Это ошибка сценария, не подтверждённый багпродукта;
WPFpopover/Settings/livemodes/restartNOTRUN. Пакет не изменён,
допуска к установке/выпуску нет.

Пункт7: подготовка обычного0.5.2 кандидата и конечная согласованная
приёмка завершены с ограничениями. На текущемApp WPFpopover, opaque
Settings, live normal→compact→Hidden→normal и один собственный restart
получили limitedPASS по6originalPNG. Savedsettings послеrestart
byte-identical; native4px Hidden совпали с первойclientстрокой на976
колонках; peers3/0/3.12keyevents/9UIA,100мсguards сохранены.
B1 APIlifecycle/menu restore иB2 terminal/page1000/640 limitedPASS;
1174headlessPASS/6GUIexcluded, ordinaryZIP/setup готовы, безустановки
ипубликации. Полные5.8/С125/С128/G1–G7 НЕприняты: fullG6/G7,
непроверенныеfinalApp colour/alpha/blur combinations, Narrator/HC/
textscale/IME/OSdynamics,Windows10/DPI/mixed/negative/GPU matrixOPEN.
Допуск к обновлению/выпуску требует отдельного явного решения владельца.

Продолжение остатка пункта7 (02.12): решением владельца внешние среды
исключены из обязательной приёмки: NOTTESTED/OUT_OF_SCOPE_BY_OWNER,
не PASS и не обещание поддержки; они больше не являются блокером.
На текущем Win11/96DPI финальном App проверяются две конечные группы:
темы/alpha/blur/светлая Hidden-полоса и main/split/scratch/overlay
geometry/clipping/foreground. Обе пока NOTRUN; bounded readiness
проверила текущий ordinary App и7sourcefix hashes, GUI scope предложен.
Системные переключения доступности вне этих опытов, не условие запуска.
Пакет сохраняется без формальной пересборки; product source не менялся.

- Остаток пункта 7, текущий ПК, 03.12.2026: на финальном ordinary App `2667dace…` проверены vertical/horizontal split при ширине 1000, vertical split при 640, scratch и возврат к split; рамки/текст/курсор в своих границах, возврат scratch сохраняет кадр и состояние. Это пять конкретных состояний, не полный G6. Темы не начались из-за отказа admission автоматики; три состояния program overlay/возврата/закрытия split не проверены из-за timeout helper. Новых дефектов продукта не подтверждено, пакет не менялся; дальнейшая автоматизация остановлена до решения владельца.

- 03.12.2026, текущий ПК: на том же ordinary App проверены9 согласованных appearance-состояний light/dark/opacity0/.5/1/blur/noBlur/compact/Hidden. Header/body tint согласован, цветнойforeground непрозрачен, светлая Hidden безwhiteband/nativeglyph; на двухкраевыхстолбцах native rows0..2 отмечено отличие1RGBlevel отclientrow, полногоbyte-exactравенства не заявлено. Фактический контрольныйрисунок далполосы, отдельный2DcheckerPASS не заявлен. После снимков/восстановленияsettings сценарий отказал поforegroundпослеSettingsClose; это инструментальноеограничение, причина неустановлена. Стенд закрыт/проверен; последнийB3 панелей ещёожидаетсвежего«готов».

- 03.12.2026: B3 выявил подтверждённый дефект default floating program overlay: при opaque background через пустые клетки overlay видны нижние терминалы. В исходниках восстановлена opaque backing floatingpanel как в agterm; full/paneoverlay и explicitcolorprecedence сохранены. Actualproductionpaint regression: доfix FAIL, после8PASS/1CorefixtureSKIP, TSnoEmitPASS. GUIfix ещё NOTRUN, возвратoverlay/закрытиеsplitNOTRUN из-за отдельного aggregate lifecycle guard. Новый пакет после frontendfix ещё не собран; прежний сохранить какobsolete. До новой GUI-подготовки требуется согласие владельца на проверкуфикса.
