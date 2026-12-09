# 0015. Прототип заголовка WindowChrome

Статус: исторический прототип; продуктовая композиция описана в
[ADR0016](0016-windowchrome-product-frame.md), оконные кнопки и alpha — в
[ADR0017](0017-custom-caption-background-alpha.md).

## Контекст

ADR0001 оставляет основной интерфейс в одной странице WebView2, а WPF — оболочкой
окна и меню. Прототип исследует WPF toolbar над отдельным HWND WebView2 и поведение
WindowChrome. В agterm toolbar использует SwiftUI, оконные кнопки — AppKit.

## Решение

Прототип `tools/prototypes/Titlebar58` отделён от основного solution и поставки,
не ссылается на продуктовые проекты и использует отдельные output и WebView profile.
Он содержит макетные действия и WPF Popup. Продуктовые настройки, state и
установленные файлы не являются его входными данными.

Исследуемая композиция сохраняет native frame/caption buttons и размещает
клиентский toolbar над WebView2. Hidden использует клиентскую drag-полосу 3 DIP
в дополнение к штатной верхней рамке Windows. Высота видимой рамки зависит от
состояния окна и DPI; fullscreen макета ограничен основным монитором.

## Границы

Прототип не доказывает невозможность DOM toolbar, CompositionControl, layered
windows или иных вариантов. Его результаты не означают полное покрытие Snap,
DPI, прозрачности, accessibility или продуктовых действий.
Продуктовая интеграция сохраняет actions, настройки, native menu и close pipeline
[ADR0014](0014-modal-results-before-last-window-exit.md).
