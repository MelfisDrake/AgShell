# Стенд прозрачности

Независимый опыт WPF/WebView2 вне solution и продуктовых build paths.
Открывает собственное полноэкранное witness-окно с сеткой и тестовое окно. Shell,
удалённые подключения и настройки продукта не используются. Запускайте один экземпляр.
Witness занимает основной экран на время опыта; закрытие тестового окна завершает стенд.

## Сборка и запуск

Используются Windows PowerShell, имеющиеся .NET 10 SDK, WebView2 runtime и кэш
продуктовых NuGet-пакетов. Выберите абсолютный рабочий каталог вне репозитория:

```powershell
.\run.ps1 -WorkspaceDirectory C:\temp\transparency-probe -Renderer child
```

Renderer: `child` (WindowChrome/native captions), `composition` (экспериментальный
CompositionControl), `child-layered`, `composition-layered` (экспериментальный borderless
AllowsTransparency), `child-layered-chrome` (экспериментальная смена native style layered
WPF-окна; не поддерживаемый продуктовый дизайн). Автоматической замены варианта нет.

## Управление стендом

В возвращённом каталоге команд появится `ready.json`. Записывайте команду с уникальным
`id` в `command.json` атомарной заменой файла. Перед следующей командой дождитесь
совпадающего `done.json`. Ошибки пишутся в `command-error.txt`; остановитесь и разберите
их перед продолжением. `capture` сохраняет только прямоугольник тестового окна, обрезанный
по witness, и native metadata. Это локальные артефакты опыта; не добавляйте их в репозиторий.

```json
{"id":"1","action":"configure","mechanism":"none","mode":"compact","alpha":0.5,"light":false,"opaqueReserve":true}
{"id":"2","action":"pattern","phase":0}
{"id":"3","action":"capture"}
{"id":"4","action":"pattern","phase":1}
{"id":"5","action":"capture"}
{"id":"6","action":"close"}
```

По умолчанию runner использует `-Mechanism alpha` с opacity 0.5; для сравнения — `-Mechanism none`.
Область native captions оставлена без заливки, чтобы не перекрывать кнопки; оттенка темы там нет.

Механизмы: `alpha` (DWMSBT_NONE → full glass → blur API с region вне клиента), `none` (DWMSBT_NONE и полный glass), `glass-zero`, `blur-api`,
`blur-api-region`, `mica`, `acrylic`, `uniform` (диагностика альфы всего окна, проверять последним).
`refresh-style` переключает WPF WindowStyle для диагностики; alpha-путь этого не требует.
Для выяснения причин запускайте свежий процесс: DWM может сохранять состояние между механизмами.
`configure` принимает также диагностический `captionFill:true` для заливки поверх native captions.
`normal`, `compact`, `hidden` меняют геометрию местного заголовка. `width` принимает `width`;
`maximize` и `fullscreen` — boolean `value`. `inactive` активирует witness;
следующий capture должен содержать `inactive:true`. `hit-surface` принимает boolean `value`
и рисует диагностическую WPF-подложку с альфой 1/255; это меняет контракт альфы.

`input` принимает виртуальную `key` или экранные `x`/`y`. `chord` принимает массив виртуальных
`keys`. Перед каждым событием проверяются точные PID и foreground root теста; перед мышью —
также принадлежность WindowFromPoint этому root. При отказе событие мыши не отправляется.
Временное объединение очередей ввода при активации всегда отменяется.
Захват допускает собственный witness в прозрачных точках; guard ввода строже.
Не взаимодействуйте с другим приложением во время последовательности захватов.

`external` принимает PID отдельно подготовленного изолированного продукта, ставит его над
witness и прячет малое окно fixture. Используйте только тестовую копию с отдельными
state/config/profile. `external-effect` применяет DWM-механизм к этому тестовому root.
`close` не закрывает внешний процесс; завершите его отдельно и проверьте уборку.

## Границы

Снимки должны показать смену маркеров witness сквозь фон при непрозрачном тексте.
WPF Opacity, вычисленный CSS и успешные HRESULT сами по себе не доказывают desktop alpha.
Layered и CompositionControl — диагностические варианты, не принятая замена native captions
или renderer продукта. Минимальные header/menu не претендуют на продуктовый паритет,
полное покрытие Snap, DPI, IME или accessibility. Системные настройки вида и прозрачности не меняются.

## Ограниченный опыт caption

`run-caption.ps1` — отдельный экспериментальный runner. Без `-ShowCaptionExperiment`
он только собирает, в том числе с `-BuildOnly`. Сборка не открывает окна. Перед
видимым запуском получите явное согласие на точную геометрию и длительность:

```powershell
.\run-caption.ps1 -WorkspaceDirectory C:\temp\caption-probe -BuildOnly
.\run-caption.ps1 -WorkspaceDirectory C:\temp\caption-probe -Mechanism redirection -Left 1540 -Top 40 -Seconds 45 -ShowCaptionExperiment
.\run-caption.ps1 -WorkspaceDirectory C:\temp\caption-probe -Mechanism alpha -Left 1540 -Top 40 -Seconds 45 -ShowCaptionExperiment
```

Каждый видимый запуск создаёт два собственных topmost окна без запроса активации:
witness 980×680 DIP в Left/Top и тест 920×600 DIP с отступом 24 DIP. Они должны
помещаться в рабочую область основного монитора; при 96 DPI DIP равен пикселю экрана.
Остальной экран остаётся открытым. В этом режиме нет fullscreen, вызовов foreground,
перемещения указателя, синтеза ввода, управления внешними окнами и команд из файла.
Действия пользователя не нужны; не перемещайте и не меняйте размер теста при измерении.
Закрытие теста завершает запуск. Окна закрываются после измерений либо по таймеру
(10–60 с); runner завершает дерево своего процесса при превышении лимита на две секунды.
Прежний runner и режим exe с двумя аргументами сохраняют исходный полноэкранный
опыт для воспроизводимости; это не новая команда показа.

Оба механизма используют WindowChrome, настоящие DWM caption controls и прежний child
HWND WebView2. Оттенок задаёт одна кисть WPF root; HTML/body и default background
WebView прозрачны. Дополнительных заливок header/buttons/body, общей opacity окна
и собственной отрисовки captions нет. `redirection` проверяет документированный
DWMWA_REDIRECTIONBITMAP_ALPHA (39, Windows 11 build 26100+); `alpha` — прежнюю
последовательность NONE → glass → blur region вне клиента. Автозамены нет.

Шесть случаев снимаются в двух фазах сетки/маркеров: dark 0.5 compact до и после
native frame repaint, light 0.5 compact, dark 0.5 normal, dark 0 и dark 1 compact.
Перерисовка — RedrawWindow(INVALIDATE|FRAME|UPDATENOW|NOCHILDREN), glyphs приложение
не рисует. Это непроверенная гипотеза композиции, а не заявление о равномерном caption.
Для каждого механизма нужен свежий запуск, чтобы изолировать DWM state. Состояние
active/inactive записывается, но не переключается. Native button input, Snap,
maximize/restore и покрытие active требуют отдельно описанного согласованного опыта;
этот runner их не доказывает. Caption bounds запрашиваются без синтетических hit-test сообщений.

Захват ограничен прямоугольником теста внутри witness. Ограниченный обход native z-order
отказывает при пересечении с видимым чужим окном выше witness и требует, чтобы тест
был выше witness. Это не атомарная блокировка перекрытий:
прямоугольник стенда должен оставаться открытым во время запуска. Evidence
и профили браузера остаются вне репозитория. `ready.json`, PNG/JSON каждого случая,
`completed.json`, `closed.json` или `error.txt` отдельно фиксируют готовность, измерения,
завершение, закрытие и ошибки. Таймаут, HRESULT и сборка не доказывают physical alpha.

Исходный попиксельный guard превысил бюджет матрицы 45 с в обоих запусках;
нынешний z-order guard затем завершил полный alpha-запуск из шести случаев. Исходные запуски достигли пар
фаз dark/light compact и одной normal фазы. Пригодного равномерного native caption
они не доказали: redirection не дал desktop alpha; прежний alpha-путь с root tint
оставил пиксели native glyphs зависимыми от фазы фона.
Исправление продукта и полная матрица не заявляются.

Завершённый контроль воспроизвёл одинаковую alpha фона header/buttons при 0, 0.5
и 1. Пиксели native glyphs подчинялись формуле наложения tint поверх исходного кадра;
при opacity 1 root-кисть закрашивала их полностью. Native frame repaint это
не исправил. Все captures — inactive; active controls, native input, Snap и
maximize/restore не проверены. Это отрицательный результат этих механизмов и
порядка отрисовки, а не заявление о невозможности в Windows вообще.

Проверенные версии переиспользовали helper метаданных, посылавший WM_NCHITTEST
своему test root. Это вышло за границу без hit-test и не принимается как proof ввода;
финальный caption-режим только читает DWM bounds. Исправление метаданных проверено
сборкой и статически, без нового видимого запуска. На части строки фона наблюдалась
системная декорация max-кнопки; она исключена из выборок равномерного tint.
