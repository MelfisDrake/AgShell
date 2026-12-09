# 0016. Продуктовая композиция заголовка WindowChrome

Статус: принято. Уточняет [ADR0001](0001-ui-wpf-webview2.md) и заменяет ограничение
[ADR0015](0015-windowchrome-titlebar-prototype.md) только прототипом.
Положения об оконных кнопках и alpha уточнены в
[ADR0017](0017-custom-caption-background-alpha.md).

## Основание

Выбрана композиция WPF/WindowChrome с отдельным HWND WebView2. WPF содержит toolbar,
identity и popup, а терминалы и их состояние сохраняют прежнюю модель.
Hidden normal при 96 DPI включает штатную верхнюю рамку 4 px и клиентскую полосу
3 DIP; maximized сохраняет видимые 3 DIP. Это продуктовый выбор внешнего вида,
а не доказательство невозможности общей высоты 3 DIP.

## Решение и граница

Общая WPF-строка над native menu и WebView2 содержит read-only identity и кластер
recent/attention, scratch/split/overlay, dashboard/quick/custom, sidebar toggle.
Основной интерфейс остаётся в WebView2.

Identity: workspace выбранной сессии → displayName main/split → пользовательское имя окна;
контекст заменяет detail в normal и идёт после host в compact. Scratch не меняет identity main/split.
Dashboard показывает своё имя; zoom — identity сессии. Существующие toolbarMode и Interface toggles
сохраняют ключи и defaults. MinWidth остаётся 640. Native captions и resize принадлежат ОС.

Переносятся проверенные insets maximized, DWM caption reserve и его закраска ниже native buttons,
Hidden NonClientFrameEdges.Top и сохранение обычных restore bounds при fullscreen из maximized.
Обычное окно оставляет 6 DIP по бокам и снизу вне HWND WebView2: эти зоны получает WPF/native resize;
WebView и pageLayer имеют одинаковые отступы. В maximized/fullscreen эти клиентские отступы снимаются.
WindowChrome сохраняется при fullscreen; окно занимает полный текущий монитор, а не только основной.
Существующий reveal product menu и close pipeline, включая ADR0014, сохраняются.
Драйверы опытов и макетные действия в продукт не входят.

A не заменяется на B, собственные caption buttons, layered window или CompositionControl.
С125/С128 и alpha без blur этим решением не закрыты. Это не объявление всей 5.8 готовой.

## Проекция и клавиатура второго среза

AppModel остаётся источником данных. Как у существующего native menu, страница строит только проекцию состояния:
видимость, gates, glyph, tooltip с текущим keymap, строки MRU/attention/custom. WPF не хранит независимые сессии,
историю или настройки. Выбор передаёт id на страницу, где он повторно проверяется по свежему состоянию и проходит
через прежние command/toggleSplit/runCustom (включая selection/context и учёт usage).
Сочетания в popup передаются с native scan code в тот же JS shortcut matcher, включая key-up/repeat:
второго keymap parser в WPF нет. Обработанное сочетание закрывает свой popup по generation token;
обычные навигационные клавиши и Escape остаются у списка, ввод за ним не синтезируется. Host дополнительно отсекает
ask/pick и смену cover до доставки следующей проекции. Меню, API, keymap и defaults не меняются.

Открытый popup удерживает auto-follow на host независимо от DOM suppression. Сообщение toolbarPopover удерживает
страницу от автоматического захвата терминального ввода. Popup получает native focus на свой HWND, затем WPF
keyboard focus на строку; Tab/стрелки перемещают выбор, Enter выбирает, Escape закрывает. Собственная активация
popup HWND отличается от ухода к другому окну. Возврат разрешён только пока foreground принадлежит владельцу или
именно его popup; восстанавливается прежний native HWND, включая page overlay. Outside click, уход к другому окну,
пустой/запрещённый список, смена режима/cover закрывают popup. ADR0014 и close cancel сохраняются.

Финальная регрессия: проекция передаёт также текущий DOM gate (`held`), включая clipboard prompt и welcome;
межоконный attention сохраняет его у цели и повторно проверяет источник/цель до handoff. Снятие popup-cover
не разрешает странице неактивного окна забирать foreground: native page восстанавливает focus только при
совпадении foreground с корневым HWND владельца, в том числе после асинхронной инициализации страницы.

Общая DOM action row удаляется целиком; `--chrome-top` внутри WebView равен нулю. Все main/split/scratch/overlay,
HUD, pageLayer, dashboard и quick остаются в прежних подсистемах, получают viewport ниже WPF toolbar/menu.
При narrow 640 сжимается read-only identity и отпускается привязка к sidebar, actions сохраняют ширину, captions —
свой reserve. В zoom/dashboard доступны только соответствующие exit controls; Hidden не раскрывает controls.

## Отличия от agterm

agterm использует SwiftUI toolbar и AppKit controls. Здесь выбрана WPF-композиция
с popup HWND; сама сложность focus/airspace не доказывает невозможность DOM toolbar.
Windows сохраняет свою семантику resize, maximize и system menu. При нехватке места
identity освобождает выравнивание по sidebar, сохраняя ширину action controls.

## Границы проверки

Проверки прототипа не являются доказательством полного продуктового Snap,
accessibility, Windows/DPI или графического покрытия. Публичные ограничения
описаны в [границах исходного снимка](../sanitation-summary.md).
