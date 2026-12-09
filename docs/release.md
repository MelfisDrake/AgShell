# Сборка и публикация релиза

## Выпуск 0.5.3 — 07.12.2026

[0.5.3 опубликована](https://github.com/MelfisDrake/AgShell/releases/tag/v0.5.3)
штатным GitHub release workflow из [source `83ff817`](https://github.com/MelfisDrake/AgShell/tree/83ff8173328c19a98e0b54088cbb45c356a207ac).
[CI](https://github.com/MelfisDrake/AgShell/actions/runs/47774093905) и
[release](https://github.com/MelfisDrake/AgShell/actions/runs/47775323718) прошли по 1193 теста.
Tag v0.5.3 указывает на этот source; release nondraft/nonprerelease. EN/RU notes —
в README.md / README.ru.md и release body. Default Version и plugin manifests — 0.5.3.

ZIP/setup скачаны анонимно, размеры и SHA-256 совпали с GitHub digests. Проверены
866 файлов ZIP, 35 license texts, версии executable 0.5.3, встроенные runtimeconfig/deps
App с .NET и WindowsDesktop 10.0.14. Native AOT CLI/live подтверждены workflow,
compiler/runtime packs 10.0.14, PE без CLR header и пятью headless smokes.
PE header сам по себе не доказывает версию связанного runtime.

Локально проверены 6 WebView2 cases с 8 сценариями, включая закрытие до создания
controller. Причина прежнего локального Debug CLR crash остаётся неустановленной;
успешные CI/release — отдельное доказательство. Опубликованные App/GUI и installer
не запускались; новой приёмки обновления нет. Установка требует отдельного согласования
и проверки происхождения assets. Builds unsigned.

Для следующего выпуска согласовать новую версию, проверить source/remotes/repository ID,
отсутствие tag/release/чужого run, выполнить локальные проверки до push и дождаться
exact-head CI. Выпускать только существующим workflow, не двигать main во время release;
после него проверить tag/source/run/assets и дополнить EN/RU notes. Локальные бинарники
не заменяют опубликованные assets. Pipeline и механизм выпуска не менялись.

## Сборка и проверки

Первый публичный бинарный выпуск — [0.5.1](https://github.com/MelfisDrake/AgShell/releases/tag/v0.5.1).
Конкретные изменения относительно прежней 0.5.0 описаны в README.md / README.ru.md:
MIT собственных вкладов, полная атрибуция source/distributions/отдельных hooks и skills,
provenance runtime, узкие Source/registry/reply проверки HTML-моста, публичный адрес
и приватный security channel. Локальный HTML остаётся доверенным и имеет командные
полномочия. Source/registry/reply guard — defense in depth; remote exploit не установлен.
Отдельно закрыта гонка закрытия HTML overlay во время async-инициализации WebView2.

Нужны Windows x64, .NET SDK 10, Node.js LTS и WebView2 Runtime. Для нативной VT нужен
Zig версии, закреплённой build-скриптом; для Native AOT — C++ build tools, для установщика — Inno Setup.
Новые компоненты окружения устанавливает владелец отдельно.

```powershell
scripts/build-agshell-vt.ps1
dotnet build agshell.slnx
dotnet test agshell.slnx
scripts/release.ps1 0.5.3
```

Последняя команда из чистого source собирает локальные ZIP/setup с VT, Native AOT,
тестами и Inno Setup, без публикации. Directory.Build.props задаёт AgShellReleaseRuntimeVersion=10.0.14 по умолчанию
для обычного restore/build и Native AOT publish; релизный скрипт явно передаёт ту же версию
для тестов, приложения, CLI и live. Это исключает выбор затронутого
[GHSA-p3jp-9v83-76w9](https://github.com/dotnet/runtime/security/advisories/GHSA-p3jp-9v83-76w9)
ILCompiler 10.0.13 установленным SDK 10.0.402 без подавления NuGet audit.
Поставка должна соответствовать проверенным runtime notices.
Directory.Build.targets адресно задаёт runtime/host/AOT/linker packs .NET 10; Windows SDK
reference сохраняет свою версию. SDK и прямые PackageReference этим не обновляются. Без Inno локальный скрипт предупреждает
о пропущенном setup; такой неполный комплект не считается готовым выпуском.
Не использовать -NoAot для окончательной поставки.

Полный `dotnet test` включает шесть GUI cases `AgShell.App.Tests.NativePagesBridgeTests`
(два partial source-файла): они показывают WPF/WebView2 окно, хотя не активируют его
и не добавляют в taskbar. Перед полным запуском нужно разрешение GUI. Для подготовки
без GUI использовать `scripts/release.ps1 0.5.3 -HeadlessTests`: только эти cases
исключаются явным VSTest filter, остальные этапы/payload/AOT/installer не меняются.
Такой результат не равен полному runtime smoke; исключённые cases и запрет запуска
portable/setup указываются в отчёте. Параметр не разрешает установку или публикацию.


Перед сборкой сохранить прежний dist вне репозитория вместе с полным manifest/hashes.
Проверить root LICENSE, THIRD-PARTY-NOTICES.md и все тексты licenses/ в конечном ZIP,
а также реальные compiler inputs установщика. Manifest 0.5.1 включает 35 license files,
в том числе Windows SDK projection/WinRT: оригинальные SDK terms, их текстовый вариант
и CsWinRT MIT; собственная MIT AgShell не заменяет условия этих компонентов. Сверить runtime/package versions с manifest
и официальными пакетами, source SHA, версии executable, AOT и hashes. Совпадение исходников
не доказывает идентичность local и GitHub self-contained сборок.

Проверка portable выполняется в отдельном state/config/WebView профиле: version/tree,
нативный заголовок/action popup, возврат ввода и локальный HTML-мост. Installer проверяется
компиляцией и статически; runtime upgrade/регистрация требуют отдельного этапа.
Сохранить работу шеллов и резервную копию состояния перед обновлением, закрыть старые окна.
Сборки не подписаны; SmartScreen может предупредить о неизвестном издателе.

Публичный репозиторий: https://github.com/MelfisDrake/AgShell.
Приватные сообщения об уязвимостях — по SECURITY.md. Штатный workflow release запускается
вручную с version=0.5.3 на проверенном main и передаёт `-Repository MelfisDrake/AgShell` явно.
Локальный `-Publish` также требует явный Repository. Перед запуском проверить repository ID,
visibility/remotes, отсутствие тега/release/чужого запуска, чистый pushed main и exact-head CI.
Во время workflow не двигать main: скрипт создаёт release с target main.
После успеха дополнить generated body конкретными EN/RU notes из README, требованиями,
ограничениями и immutable source URL; проверить nondraft/nonprerelease, tag commit,
анонимно скачать оба assets и сверить их GitHub digests/sizes, payload и published smoke.
ZIP и setup хранятся в GitHub Releases без дублирования в Actions artifacts.
Диагностика тестов release загружается только при failure и хранится 1 день;
при отсутствии файлов upload пропускается.
При failure сначала изучить console/TRX/diagnostic artifact и фактическое состояние release;
повтор или замена опубликованных assets не должны происходить молча.

Проверенный scope — экспериментальный Windows 11 x64 / 96 DPI. Windows 10, другие/mixed
DPI, IME, accessibility, text scale/high contrast и полная графическая/alpha матрица
не проверены; у прозрачности без blur остаются ограничения.
