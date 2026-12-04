# 0017. Собственные caption buttons и общий background alpha

Статус: принято, 2026-11-18. Ограниченно заменяет ADR0016 в части штатных кнопок,
DWM caption reserve/закраски и запрета собственных caption buttons. Первый продуктовый
срез проверяется без GUI; решение не означает runtime-приёмку или готовность выпуска.

## Основание

Нужен единый background tint заголовка, области оконных кнопок и обычного terminal body,
в том числе прозрачность без blur, при непрозрачном foreground. Владелец разрешил собственные
WPF caption buttons и первый headless-срез. Невозможность всех native Windows вариантов
этим выбором не утверждается.

Образец: [agterm WindowAppearance.swift](https://github.com/umputun/agterm/blob/e0b48445ad0a59c7e767b3eb54be1a31d258c3e2/agterm/Views/WindowAppearance.swift),
[WindowControlArea.swift](https://github.com/umputun/agterm/blob/e0b48445ad0a59c7e767b3eb54be1a31d258c3e2/agterm/Views/WindowControlArea.swift),
[Appearance/Hidden](https://github.com/umputun/agterm/blob/e0b48445ad0a59c7e767b3eb54be1a31d258c3e2/site/docs.html)
и [CHANGELOG](https://github.com/umputun/agterm/blob/e0b48445ad0a59c7e767b3eb54be1a31d258c3e2/CHANGELOG.md).
Там остаются AppKit standardWindowButton, background-only alpha, непрозрачное представление
при fullscreen/Reduce Transparency без изменения saved values, системные drag/double-click
и доступные через клавиатуру/меню оконные операции.

## Решение и граница

Normal/compact используют настоящие WPF Buttons: Minimize, Maximize/Restore, Close.
WindowChrome сохраняется, UseAeroCaptionButtons выключен, GlassFrameThickness равен нулю.
Размер области кнопок следует layout кластера; штатные glyphs и пустой DWM reserve не рисуются.
Сохраняются высоты normal/compact, MinWidth 640, identity/actions, popovers и их gates.

Windows сохраняет frame/resize/drag, свободный title double-click, system menu, Alt+Space,
Alt+F4 и Snap. Внешний HWND subclass перед WPF возвращает HTMAXBUTTON только для актуальной,
arranged, visible/enabled max rect вне resize. Остальные сообщения идут в DefSubclassProc;
собственного NCCALCSIZE/frame алгоритма нет. PointToScreen даёт physical screen bounds,
координаты сообщений знаковые, resize DIP переводится текущим TransformToDevice.
Layout/location/size/state/DPI/visibility/enabled/detach инвалидируют hit rect и press.

NC down не выполняет действие. Один press/capture owner; inside release освобождает его
до одного guarded action. Outside/capture-loss/cancel/deactivate/изменение bounds/hidden/dispose
отменяют действие. Второй double-click max подавляется; NC activation не пересылается WPF.
Keyboard Space/Enter и стандартный ButtonAutomationPeer идут в тот же action adapter;
кнопки имеют стабильные AutomationId, локализованные Name/tooltip, динамический Restore,
visible focus и обычный Tab/Shift+Tab. Пока caption держит keyboard focus, DOM не возвращает
его терминалу автоматически. Обычный терминальный ввод не перехватывается новым keymap parser.

Оконные данные остаются в AppModel/WindowLibrary; WindowState и существующий fullscreen state —
источник runtime-состояния. Controls хранят только transient input/visual state.
Существующие window.minimize/zoom/fullscreen и API close не меняются, новых настроек/протокольных
команд нет. Пользовательский caption Close вызывает Close → OnClosing → AskClose;
он не вызывает API window.close/CloseWithoutAsking и не выставляет closeAnswered.
Page window.close guard, подтверждения, ask/pick, recent/grace/hooks/state, multiwindow
и last-window drain [ADR0014](0014-modal-results-before-last-window-exit.md) сохраняются.

Общий WPF root рисует один background tint; Window.Opacity остаётся 1. Обычные DOM/root/xterm
поверхности прозрачны, foreground не умножается на alpha. Sidebar shift остаётся отдельной
wash; selection, HUD, overlays и явные backgrounds сохраняют своё назначение.
No-blur использует surface alpha с пустой DWM blur region без Mica; blur использует Acrylic.
Перед сменой режима прежние blur/backdrop очищаются. При alpha1, fullscreen, high contrast,
выключенной системной прозрачности и неподдерживаемой композиции представление opaque.
High contrast использует системные цвета текста/фокуса/disabled. Saved BackgroundOpacity/Blur,
defaults и null normalization не меняются; миграции и технического toggle нет.
Settings — отдельное opaque окно, поэтому DOM применяет его исключение перед host projection.
Theme preview и системные изменения обновляют всю композицию.

Все остальные положения [ADR0016](0016-windowchrome-product-frame.md) действуют:
WPF + обычный child HWND WebView2, native menu/pageLayer, toolbar/popover focus и gates,
6 DIP resize-поля normal, maximized insets, Hidden native top + 3 DIP (normal 7 px при 96 DPI,
maximized 3 DIP), fullscreen/restore bounds. Hidden/F11 скрывают кнопки и инвалидируют hit rect.
Совместимость Hidden native top с новой alpha-композицией требует отдельной runtime-проверки;
при доказанной несовместимости нужен новый выбор владельца, а не молчаливый full-bleed.

## Альтернативы и корень отступления

Сохранение native buttons оставляет вопрос общего tint под ними открытым; новый цикл
исследования native painting не входит в этот срез. Layered window/AllowsTransparency,
CompositionControl и замена renderer/стека не приняты.

Собственные WPF buttons вместо AppKit/native buttons → общий tint в сохранённой
WPF/WindowChrome/child HWND композиции → [решение пользователя 18.11.2026].
Windows maximize/restore/system menu сохраняют платформенную семантику.
Hidden native top + 3 DIP → принятый вид → [решение пользователя 03.11.2026, ADR0016].

## Проверки и ограничения

Первый срез: review close/action ownership/teardown; production policy/input/action tests,
переходы effective alpha с неизменными saved inputs, root/DOM/xterm без двойного tint,
StringsTests, DocsTests, релевантные close/ADR0014 и frontend regressions, сборка.
Headless-проверки не создают Window/WebView2 и не доказывают Windows pixels/ввод.
Синтетические rect/DPI тесты проверяют только арифметику.

До личной приёмки остаются mouse max→restore/minimize/cancel, drag/resize/system operations,
product Snap hover/Win+Z/выбор зоны, Tab/Space/Enter/focus/UIA всех кнопок, Close cancel/confirm
с ask/pick и last-/multiwindow, alpha0/.5/1 и blur/opaque/Hidden/F11/Settings/theme transitions.
Нужны фактические clipping и frame/client/visible-pixel/CSS→screen доказательства;
арифметика не заменяет runtime и не разрешает ослаблять допуски.
До выпуска — Narrator, high contrast/text scale, Windows10 fallback/Windows11,
DPI100/125/150/200, mixed-monitor/negative coords, IME, themes/covers/multiwindow и графика.
5.8, С125/С128 и полная приёмка остаются открыты. GUI и установка требуют отдельного согласия.

## Уточнение области приёмки — 02.12.2026

[Решение владельца 2026-12-02]: для рассматриваемого неопубликованного
кандидата проверяется текущий ПК: Windows 11 build26300/x64/96 DPI,
основной монитор и текущий GPU. Другие Windows/DPI/monitor/GPU среды
исключены из обязательной приёмки и не являются блокером рассмотрения
этого кандидата. Их статус — NOTTESTED/OUT_OF_SCOPE_BY_OWNER, а не PASS
или обещание поддержки. Прежнее требование полной внешней матрицы выше
в этой части отменено. Архитектура и правила рендеринга не меняются.

Текущий остаток пункта7: две конечные группы на финальном ordinary App —
темы/alpha/blur/светлая Hidden-полоса и main/split/scratch/overlay
geometry/clipping/foreground. Глобальные переключения OS/доступности
не включены в эти опыты; применимый локальный остаток формулируется
отдельно после результата. GUI, установка и публикация по-прежнему
требуют соответствующего явного согласия.

03.12.2026: runtime выявил регрессию floating program overlay: общий прозрачный terminalhost переопределял opaque backing и показывал нижние терминалы даже при opacity1. Исправление сохраняет модель agterm: floatingpanel имеет непрозрачную подложку, full/paneoverlay сохраняют прежнюю прозрачность; explicitbackgroundprecedence не меняется. Передача floatingcontext в hostpaint не меняет ADR/renderer/closepipeline. Sourcefix и headlessregression готовы; новая ordinaryсборка и GUIподтверждение ещё не выполнены.
