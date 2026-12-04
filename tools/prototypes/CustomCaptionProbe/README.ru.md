# CustomCaptionProbe

Изолированный стенд вне solution, продукта, установщика и release payload. Предыдущий no-input показ получил предварительную приёмку только внешнего вида. Ревизия Snap/состояний **не запускалась**: окон, тестов, исполнения EXE, ввода и UIA не было. Сборка не доказывает Snap, взаимодействие или доступность. ADR0016/0014, installed приложение и C125/C128 не меняются. Продуктовая замена captions не утверждена.

## Сборка

Используются существующие Windows .NET 10 SDK и локальный NuGet cache; WebView2 остаётся 1.0.4258.31. Обе команды только собирают:

```powershell
.\run.ps1 -WorkspaceDirectory C:\temp\CustomCaptionProbe -BuildOnly
.\run.ps1 -WorkspaceDirectory C:\temp\CustomCaptionProbe
```

Artifacts, profiles и evidence — снаружи. По умолчанию runner работает как BuildOnly и возвращается до создания процесса, пока явно не выбран `-Show` либо `-Interactive`. Эти взаимоисключающие флаги требуют отдельного разрешения и явно согласованных `Left`/`Top`; сам флаг согласия не даёт. `-BuildOnly` несовместим с обоими. В проверках сборки нельзя вызывать EXE даже для help. `-CaptureOwnRect` допустим только с отдельно согласованным Show, никогда Interactive. Доступ к продуктовым shell/state/pipe/settings не добавлен.

Внешний отдельно согласованный автоматический драйвер может использовать только EXE-режим `--auto`: те же восемь аргументов, что у `--interactive`, без capture, deadline приложения 40–170 секунд. Лимиты `run.ps1`, BuildOnly по умолчанию, Show и Interactive не расширяются. Драйвер обязан ограничить запуск одной попыткой, обеспечить независимый watchdog в пределах согласованного общего времени вместе с очисткой, точную идентификацию процесса/окна и проверки foreground/точки перед каждым вводом. Флаг не даёт разрешения. Trace также содержит текущие Name и геометрию glyph кнопок для assertions состояния; trace и завершение lifecycle сами по себе не доказывают успех теста. Ни fixture, ни runner автоматически драйвер не запускают.

## Композиция

Сохраняются header 34 DIP, три настоящие WPF Button 46 × 34 DIP и обычный child HWND WebView2. Один root tint brush задаёт alpha фона; glyph strokes/text независимо непрозрачны. Собственные Geometry прежние. WindowChrome сохраняет CaptionHeight 34, zero glass, UseAeroCaptionButtons=false, resize border 6 DIP, minimum width 640, без layered window. Native glyph painting не включается обратно. Существующие прозрачные фоны, DWM alpha-init и dark/light visual sequence сохранены. Замены рендера, материала или технологии нет.

Прежние PNG собственного GetDC содержали WPF client без desktop witness/child content и **не доказывают реальную alpha**. Эта ревизия не чинит capture и не повторяет alpha-опыт. Приёмка вида — предварительное человеческое наблюдение, не полное доказательство pixels/взаимодействия.

## Rect и владение NC

CaptionBridge ставит SetWindowSubclass в своём потоке снаружи WPF HwndSource procedure. Результат maximize hit-test не зависит от взаимного порядка HwndSource hooks. Остальные сообщения идут через DefSubclassProc в существующую цепочку WPF/WindowChrome/default. Нет второго NCCALCSIZE, прямого DefWindowProc или synthetic messages. Проверен source текущего установленного SDK/runtime: SDK 10.0.402, WindowsDesktop 10.0.13, [WindowChromeWorker v10.0.13](https://github.com/dotnet/wpf/blob/v10.0.13/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Shell/WindowChromeWorker.cs), адресно _HandleNCHitTest, _HandleNCCalcSize, _HandleNCActivate, _UpdateFrameState. Его client-button hit-test предшествует DWM-ветке; zero glass и UseAeroCaptionButtons=false остаются настройками композиции, не runtime-доказательствами.

Реальные arranged углы maximize Button проходят PointToScreen (DIP→physical screen, signed coordinates); текущий CompositionTarget.TransformToDevice масштабирует исключаемую resize border WindowChrome. Нет угаданной ширины заголовка или rect только от mouse move. Refresh: layout, size, location, state, DPI/window-position messages, visibility/enabled и реальный hit-test. Invalid arrangement, hidden/disabled/minimized/detached или dispose очищают rect и отменяют press. Смена rect отменяет жест. HTMAXBUTTON возвращается только внутри enabled visible target вне resize border; прочие hit-test, caption drag и frame geometry передаются WindowChrome. Границы/DPI ещё требуют наблюдения.

NC maximize down поглощается и захватывает мышь только для своего активного fixture HWND. Команды на down нет. Captured client move/up разбираются прямо в bridge с переводом release coordinates в screen; WPF mouse events не синтезируются. Release inside один раз вызывает общий guarded action после очистки ownership/release capture. Release outside, cancel-mode, capture loss, deactivation, hide, geometry/state change и dispose отменяют без операции. NC leave очищает visuals; tracking возобновляется при входе. NC double-click maximize отменяет второй press без дополнительной операции. Double-click заголовка остаётся у WindowChrome.

Minimize/close сохраняют стандартные WPF Click/capture/release. WPF Click maximize (включая keyboard/Invoke) блокируется во время NC press; NC-owned mouse sequence не доходит до WPF/default NC activation. Все кнопочные действия fixture используют SystemCommands.MinimizeWindow/MaximizeWindow/RestoreWindow/CloseWindow; DestroyWindow нет. Max/restore читает actual WindowState, StateChanged обновляет name/glyph. Default WM_SYSCOMMAND, неизвестные сообщения, NC move/hover и Win+Z передаются дальше; global key binding или своего Snap flyout нет. Модель подготовлена, её работа не доказана.

## Состояния и временный focus contract

Normal, hover, pressed, keyboard-focused и disabled остаются в WPF template; attached hover/pressed отражают NC maximize. Close hover красный/белый, disabled strokes непрозрачны. Cancel очищает attached visuals. Сохранены настоящие Button и стандартные ButtonAutomationPeers/Invoke, без automation overrides/инъекции. Automation IDs: CaptionMinimize, CaptionMaximizeRestore, CaptionClose; локализованные EN/RU names/tooltips следуют state. Focusable Buttons сохраняют обычные Tab order и Button keyboard semantics. Focus/UIA, high contrast и keyboard **не проверены**, для их проверки нужно отдельное согласие.

## Подготовленный Interactive

`-Show` / `--show` сохраняет no-input visual path: ShowActivated=false, WS_EX_NOACTIVATE, без taskbar entry и с прежней автоматической visual sequence. `-Interactive` / `--interactive` — новый **будущий opt-in**, здесь не выполнялся. ShowActivated=false сохраняется (автоматического activation/focus нет), только у probe не выставляется NOACTIVATE, чтобы пользователь мог активировать его; появляется отдельная test taskbar entry. Witness остаётся неактивируемым без taskbar entry. Interactive probe не принадлежит witness через Owner, чтобы работал minimize/возврат через taskbar. Interactive имеет стабильный dark tint, без автоматической смены theme/alpha и capture.

Один процесс, ровно два своих окна: исходно probe 660 × 340 DIP и witness 684 × 364 с inset 12; bounds 640–800 × 260–440, явные coordinates, WindowCount=2. Внешний свежий profile/run directory; deadline 40–45 секунд от старта, в том числе minimized; watchdog runner 47 секунд завершает только своё дерево. Без повторов/fullscreen/Topmost/скрытого ввода. Ошибка startup — incomplete; достижение Interactive deadline или close после готовности означает только завершение lifecycle, не приёмку критериев. Оба окна/WebView убираются, profiles/evidence сохраняются снаружи.

Будущий частный caption-trace.jsonl ограничен 2048 записями: sequence/reason, actual physical max rect, actual WindowState/active, Button states, счётчики вызовов общего operation path и отдельно наблюдаемые WM_SYSCOMMAND codes. Counts отражают вызовы, не успешность ОС. Нет raw env, paths, чужих PID и выдуманных hit-test; metadata timer не шлёт сообщения. Trace появится только в будущем явно разрешённом запуске.

## Будущий ручной план: требуется отдельное согласие

PM сначала полностью описывает точные coordinates, monitor/work area, время, возврат, действия и stop conditions, затем ждёт явного согласия до любого GUI/взаимодействия. Чат виден рядом с обычным bounded стендом; чужие окна не двигать. Нет места — остановка. Лучше короткие отдельно согласованные срезы, каждый — свежий процесс/два окна, максимум 45 секунд и watchdog 47, close последним:

1. Hover/press в обычном размере: пользователь активирует fixture кликом пустого header, наводит на три кнопки, нажимает maximize и отпускает снаружи, снова нажимает и отменяет Escape либо уходом к другому окну, как заранее согласовано. Ожидаются ноль команд при отмене и отсутствие залипания. Если нужны отмены minimize/close, описать эти нажатия до согласия. Терминального ввода нет.
2. Max/restore: пользователь один раз нажимает maximize, затем один раз restore; ожидаются по одному вызову и правильные actual state/name/glyph. **Настоящий OS maximize временно занимает work area и может закрыть чат**; обещать одновременно bounded footprint нельзя. PM обязан раскрыть это краткое исключение и получить согласие либо отложить срез. Возврат той же restore-кнопкой, запасной выход — auto-close. Fullscreen нет.
3. Snap в обычном размере: пользователь держит указатель над maximize до OS flyout, закрывает его согласованным способом, затем нажимает Win+Z при активном fixture. Ожидаются OS flyout и отсутствие случайного max/restore. Выбор Snap zone — дополнительное описанное действие с согласием; иначе зону не выбирать. Windows 11, OS Snap settings, размер экрана и minimum width 640 ограничивают поддержку/layouts. HTMAXBUTTON сам по себе ничего не доказывает. Flyout вызывает только человек, без автоклика и ввода чужому PID.
4. Minimize/return/close: пользователь один раз нажимает minimize, возвращает fixture через его test taskbar entry, затем close последним. Ожидаются по одному minimize/close, actual state changes, закрытие двух окон и процесса. Deadline/watchdog действуют и minimized; отсутствующая entry/неудачный возврат — отказ, а не разрешение автоматизировать recovery.

Документ не разрешает запуск. UIA/Narrator/Invoke, Tab/Space/Enter, focus return, DPI/high contrast/OS/GPU matrix и продуктовый close/ADR0014 требуют отдельных границ; не требовать их постфактум. Неожиданное состояние/OS-unsupported фиксируется, срез прекращается; без молчаливых повторов, замены рендера или расширения действий. Прежнее no-input согласие этих срезов не разрешает.

## Источники и происхождение

[Microsoft Snap](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/ui/apply-snap-layout-menu), [NC down](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-nclbuttondown), [NC move](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-ncmousemove), [capture](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setcapture), [capture lost](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-capturechanged), [tracking](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-trackmouseevent), [subclass](https://learn.microsoft.com/en-us/windows/win32/api/commctrl/nf-commctrl-setwindowsubclass), [default chain](https://learn.microsoft.com/en-us/windows/win32/api/commctrl/nf-commctrl-defsubclassproc), [PointToScreen](https://learn.microsoft.com/en-us/dotnet/api/system.windows.media.visual.pointtoscreen?view=windowsdesktop-10.0).

Локальный agterm e0b48445ad0a59c7e767b3eb54be1a31d258c3e2 прочитан без fetch: WindowAppearance.swift сохраняет AppKit traffic lights и отделяет background alpha от foreground; WindowControlArea.swift даёт decorative header drag/double-click платформенные операции; site/docs.html и CHANGELOG.md описывают Hidden. Собственные Windows buttons/NC bridge — явно разрешённое исследовательское отступление только isolated fixture, не новое продуктовое решение.

Pinned [WezTerm window.rs](https://github.com/wezterm/wezterm/blob/e68a8ec27727fbbda15e07f0a0737cd5e16481f6/window/src/os/windows/window.rs), [mouseevent.rs](https://github.com/wezterm/wezterm/blob/e68a8ec27727fbbda15e07f0a0737cd5e16481f6/wezterm-gui/src/termwindow/mouseevent.rs), [window_buttons.rs](https://github.com/wezterm/wezterm/blob/e68a8ec27727fbbda15e07f0a0737cd5e16481f6/wezterm-gui/src/termwindow/render/window_buttons.rs): адресно set_maximize_button_position, wm_nchittest, nc_mouse_button/move, mouse_leave, WindowButton actions. Идея — своя отрисовка плюс системные операции и NC max rectangle. Press-on-down, неполный NC release/capture bridge и move-only stale rect не копируются. Foreign code, glyph arrays, fonts/assets не включены; собственные код/Geometry сохраняют [MIT репозитория](../../../LICENSE). Чужие репозитории не собирались/не запускались. Source/API conclusions отделены от runtime-приёмки.

## Замеры размещения содержимого

Отдельный прототип вычисляет отступы содержимого maximized из actual client rect в экранных пикселях, work area фактического монитора и доступного simple window region, затем переводит каждую сторону в DIP через actual DPI окна. В normal эти отступы сбрасываются. Уведомления размера, положения, состояния и DPI планируют новый layout; HWND frame, alpha pipeline и мост caption input сохраняют прежнее поведение.

Интерактивный trace содержит версионированную layout metadata: actual client/monitor/work/DPI, источник clip, ожидаемые и применённые отступы, точные arranged screen bounds header, viewport WebView, content, трёх кнопок и их glyphs. Layout bounds и пересечения с clip разделены; ожидающие или недоступные замеры получают UNKNOWN. Эти замеры не доказывают видимость пикселей, отсутствие перекрытий или отрисовку glyphs. Сборка и чистая арифметика не доказывают runtime DPI и clipping. Любой запуск окна этой ревизии требует отдельного разрешения.

## Диагностика Click trace

Интерактивный trace содержит диагностические записи версии 1 только с managed metadata: вход Click-обработчика, отказ activation guard в исходном порядке (`stopped`, `disabled`, `invisible`, `window-disabled`, `owns-press`), принятие, ToggleMaximize, вход операции и dispatch/return SystemCommands. Записи используют существующие sequence/лимит 2048 и writer, содержат монотонное время в миллисекундах, activation ID, фиксированный ID кнопки, route, operation, flags, state и counters. В диагностических записях нет native layout snapshot; для проверки layout нужны полные записи. Ошибка записи сохраняет `TraceWriteFailure`; отсутствующий/обрезанный/частичный trace означает UNKNOWN.

`wpf` обозначает наблюдаемый стандартный обработчик Button.Click, а не источник вызова или доказанную связь с UIA. Вход обработчика не наблюдает вход отложенного callback WPF AutomationButtonBaseClick. Dispatch/return не доказывает переход ОС; нужна независимая проверка state/counters/layout. Стандартные Button/peer, guards и порядок операций сохранены. Дополнительные синхронные записи влияют на время и расходуют лимит trace. Это подготовка диагностики, не исправление Restore и не результат runtime.

Запись trace использует одного append writer (`FileAccess.Write`, `FileShare.Read`) и readers, явно разрешающих этого writer (`FileAccess.Read`, `FileShare.ReadWrite`). Reader берёт только первоначально наблюдённую длину в байтах; частичная строка JSON не является полным snapshot. Удаление/ротация при открытом файле не разрешены sharing и не используются. Первый IO/access отказ блокирует дальнейшую запись и сразу пытается однократно создать `trace-write-failure.json` только с фиксированной причиной, фазой, UTC-временем, типом исключения, HRESULT и необязательным Win32 code. Сообщение исключения и пользовательский путь не сохраняются. Отказ сохранения metadata явно обозначается UNKNOWN в stderr и в последующей lifecycle-записи. `traceCount` считает только успешно закрытые append, а `traceTruncated` означает настоящий лимит 2048 записей; ни одно поле не доказывает физическую или сквозную полноту сохранения.

Windows managed file checks запускаются отдельно от fixture: они подключают только IO source и создают новые временные папки, без вызовов WPF/native/UIA:

```powershell
dotnet run --project .\HeadlessChecks\HeadlessChecks.csproj
```

Проверяются прежний sharing failure, параллельные readers/append, точные итоговые байты/sequence, частичный хвост, отказы открытия, сохранность первой ошибки, metadata fallback и отделение лимита. Проверки не запускают fixture и не доказывают GUI readiness, поведение Restore или физическую сохранность после отключения питания.

## Пассивная диагностика native host по явному включению

Только отдельно разрешённый внешний запуск `--auto` может добавить `--native-diagnostics <runner-QPC-origin> <QPC-frequency> <binding-SHA256>` после прежних восьми аргументов. По умолчанию остаётся исходный WebView2 без диагностических вызовов. При включении используется подкласс того же SDK-контрола; исходный position callback вызывается ровно один раз, в прежнем порядке. Существующий queued layout callback и алгоритм layout сохранены. Новых timer, resize, пересчётов layout или ожиданий готовности нет.

Источник read-only геометрии — `HwndHost.Handle` этого browser, с проверкой fixture PID/root до и после максимум четырёх вызовов геометрии. Измеряется native **host**, а Chromium inner/controller/renderer bounds и пиксели остаются UNKNOWN. Перечисления HWND и обхода дочерних окон нет. Записываются QPC-интервалы, layout generation, queued/measure/arrange flags, WPF viewport, native window/client/client-to-screen rect и координатные системы. Чтения последовательные, не атомарные; несовместимость generation/часов, пропуски и ошибки дают UNKNOWN. Native screen coordinates сохраняют DPI-контекст вызывающего потока; неявного scaling нет.

Диагностика резервирует максимум 128 записей по 8192 UTF-8 bytes и максимум 12 native calls на запись (1536 всего). Явно отмечаются dropped, первая ошибка capture/write и partial status. Записи хранятся в памяти до записи `native-host-geometry.json` существующим Stop; аварийное завершение может их потерять. Измерение и IO могут блокировать. Они не дают права на input и не доказывают завершённость layout. Связанный с production source проект `HeadlessChecks/NativeDiagnostics.csproj` использует только managed fake native adapters; сборка fixture не разрешает её запуск.

## DOM viewport diagnostic

Явный `--dom-viewport` после контекста native-диагностики включает один фиксированный read-only запрос `CoreWebView2.ExecuteScriptAsync` к собственной завершённой `NavigateToString`-странице стенда. Запрос однократно допускает существующий первый post-max layout callback; в Normal запроса нет. До/после сохраняются навигация, identity, поколения control и layout и общие QPC-интервалы. Неизвестная страница запрос не допускает. Numeric/null результат ограничен 8192 байт UTF-8; отсутствующие, неверные, поздние и незавершённые результаты остаются UNKNOWN. Source-linked fake-проверки в `HeadlessChecks/DomViewport.csproj` не требуют дополнительных polling, settle, input, native reads или browser runtime.

Размеры DOM — CSS pixels; DPR и visual viewport scale сохраняются отдельно. Scroll extent и client-размеры элементов не заменяют frame viewport. Диагностика сохраняет сырые числовые разницы; нормализованное screen-сравнение остаётся UNKNOWN до подтверждения zoom/screen mapping. Async round trip и UIA acquisition не атомарны; renderer pixels остаются UNKNOWN. Прежние containment/layout/usable gates сохранены. Эта опция не разрешает запуск GUI.

## Диагностика первого исключения fixture

Границы initialization и terminal catch удерживают первое исходное исключение до Stop/cleanup. `firstOriginalFixtureFailure` добавляется в существующую итоговую запись. Одна best-effort попытка записать `fixture-first-failure.json` после решения о завершении покрывает также отказ cleanup или итогового writer; разрешения на запуск она не добавляет. Отказ записи остаётся UNKNOWN, без повторов, рекурсии и замены исходной причины. Успешный возврат IO не доказывает физическую сохранность; IO может блокироваться.

Запись обозначает собственные локальные stage/call boundary и operation. Граница не является точным местом throw; точным помечен только явный throw fixture при неуспешной навигации. Контекст операции RunCases локален для данного async-вызова. Сохраняются тип/HResult исключения, полезное сообщение до 1024 символов после удаления URI/путей/credential/token patterns, до трёх внутренних причин и до шестнадцати отфильтрованных managed frames на причину. Frames содержат только имена assembly/type/method этой fixture, System, WPF или WebView2; значения аргументов, строки исходников и пути файлов не собираются. JSON ограничен 16 KiB, при необходимости сообщения/frames сокращаются. Redaction, truncation и отказ сбора обозначены явно. Фильтрация шаблонов не является универсальным классификатором секретов.

Capture QPC использует существующие часы без сброса origin. Контекст берёт валидированный diagnostic binding, собственные сохранённые counters/navigation state и managed thread IDs; недоступный контекст и состояние окна равны null. Ради failure capture browser/native/process state не читается. Сохранены прежние guards, порядок callback/base-call, rethrow, обработка dispatcher и последовательность shutdown. First-chance hook, дополнительные callback, timer, browser request и запуск GUI не добавляются.

Production-linked managed fake проверки запускаются отдельно от fixture:

```powershell
dotnet run --project .\HeadlessChecks\FixtureFailure.csproj -- .
```

Проверяются исходные reference/message/stack, вложенные и async-границы, поздние отказы, ограниченная redaction, рекурсия, отказ writer и порядок callback. Проверки не создают WPF Application, Dispatcher, Window или WebView2. Сборка и headless PASS не разрешают запуск fixture даже для справки.

## События собственной навигации

При `--dom-viewport` единственный взведённый начальный запрос проверяется по сохранённому core, точному собственному документу, ID навигации и текущему поколению. Фиксированная HTML получает невидимый одноразовый случайный маркер в комментарии. Одна immutable строка передаётся в NavigateToString и заранее преобразуется в canonical `data:text/html;charset=utf-8;base64,` UTF-8 representation. Starting требует точного ordinal bounded совпадения; произвольные data, blank start, другие encoding/case/padding/content/token отклоняются. SourceChanged (необязательный, максимум один new-document event в pending) и Completed по-прежнему требуют точный итоговый `about:blank`. Ownership устанавливается до публикации асинхронного результата. Completion без разрешённого start, ошибка, redirect, прежний Cancel, fragment, чужой source/core, перекрытие или повтор навсегда закрывают admission. ID ноль и максимум ulong — значения; только null внутри означает неизвестность. Синхронная ошибка вызова закрывает admission. STOP запрещает выполнение collector, даже если поздний matching completion устанавливает ownership. Обычный режим сохраняет прежнюю HTML и контракт навигации. Ожидание шесть секунд и единственный NavigateToString не меняются. Runtime encoding и доставка SDK events остаются UNKNOWN: synthetic headless success не аттестует browser runtime.

Существующие собственные callbacks также сохраняют best-effort `navigation-events.json`: максимум 32 записи и 32 КиБ с числовыми/enum ID, результатом/ошибкой, Cancel до/после, причиной policy, классом URI, признаками new-document/redirect, кэшированными ownership/поколением и общим QPC-контекстом. Raw URI, HTML, marker, expected representation и content hash не записываются. Необязательное чтение статуса ошибки/часов и ошибка IO не меняют решение навигации; отсутствующие или неполные метаданные остаются UNKNOWN. Записи служат диагностикой, не доказательством готовности renderer или исправления runtime. Дополнительных запросов к браузеру, таймеров и повторов нет. Managed-регрессии в `HeadlessChecks/Navigation.csproj` используют fake events с production subscriber и ownership tracker, без создания браузера или нативного окна.
