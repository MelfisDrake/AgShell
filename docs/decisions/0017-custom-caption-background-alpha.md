# 0017. Собственные caption buttons и общий background alpha

Статус: принято. Уточняет [ADR0016](0016-windowchrome-product-frame.md) в части
штатных кнопок, DWM caption reserve и общего background tint.

## Основание

Нужен единый tint заголовка, области оконных кнопок и обычного terminal body при
сохранении непрозрачного foreground. Выбраны WPF caption buttons в существующей
WindowChrome/child HWND композиции. Это не утверждение о невозможности всех
вариантов native Windows painting.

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
Совместимость Hidden native top с alpha-композицией требует отдельной runtime-проверки.

## Альтернативы

Layered windows/AllowsTransparency, CompositionControl и замена renderer не являются
выбранным продуктовым решением. Собственные WPF buttons поддерживают общий tint
в существующей композиции. Windows maximize, restore и system menu сохраняют
платформенную семантику; Hidden сохраняет native top и клиентскую полосу 3 DIP.

## Границы проверки

Headless policy/input/action tests и синтетическая DPI-арифметика не доказывают
фактические пиксели, Snap или пользовательский ввод. Полная матрица caption input,
focus, close, clipping, alpha/blur, тем и состояний окна остаётся отдельной проверкой.
Текущее проверенное окружение ограничено Windows 11 x64 при 96 DPI. Windows 10,
другие и смешанные DPI, IME, Narrator, высокая контрастность, масштаб текста и
полная графическая матрица не подтверждены.
