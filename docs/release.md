# Сборка и публикация релиза

## Подготовка 0.5.4

Версия 0.5.4 подготовлена, но не опубликована. Официальные EN/RU изменения описаны
в README.md / README.ru.md: доступность настроек, восстановление управляющего канала
после раннего отключения, сохранение прав ресурса Event Log при обновлении и откате,
явный isolated-live и официальный favicon. Метаданные продукта и плагинов должны
совпадать с версией запуска release workflow.

Публичный репозиторий исходников создан заново. Выпуски 0.5.1–0.5.3, source `83ff817`
и прежние запуски Actions относятся к удалённому репозиторию. Они не подтверждают
происхождение assets нового репозитория; старые теги и бинарники не переносятся.

Для выпуска проверить source, чистоту main, remotes и GitHub repository ID
`1490063135`, visibility `public`, default branch `main` и происхождение от root
`72d4d95661ed475a88f55b4de93312cf631885a5`. Проверить отсутствие `v0.5.4`, release
0.5.4 и конкурирующего запуска. После локальных проверок и просмотра публичного diff
отправить только согласованный main, дождаться успешного CI для точного SHA и запустить
существующий `release.yml` на main с `version=0.5.4`. Отправка исходников и выпуск —
отдельные действия. Во время выпуска main не менять; workflow создаёт тег от main.
Локальные бинарники не заменяют assets штатного GitHub workflow.

Нужна свежая генерация фронтенда с полным комплектом HTML/JavaScript/CSS/favicon
во всех стадиях копирования, publish и ZIP. Неполный локальный dist нельзя использовать
как релизный payload. После workflow проверить tag/source/run, версии, состав,
лицензии, runtime, размеры и SHA-256 опубликованных ZIP/setup, затем безопасные
проверки опубликованных файлов. Установка — отдельный этап.

Представительские проверки настроек не означают полную accessibility-матрицу.
Реальное обновление, расшифровка новых событий Operational/Debug, удаление регистрации
и полная OS/DPI/вводная матрица для накопленных изменений не проверены. Это границы
покрытия, а не подтверждённые дефекты.

## Сборка и проверки

Нужны Windows x64, .NET SDK 10, Node.js LTS и WebView2 Runtime. Для нативной VT нужен
Zig версии, закреплённой build-скриптом; для Native AOT — C++ build tools, для установщика — Inno Setup.
Новые компоненты окружения устанавливает владелец отдельно.

```powershell
scripts/build-agshell-vt.ps1
dotnet build agshell.slnx
dotnet test agshell.slnx
scripts/release.ps1 0.5.4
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
без GUI использовать `scripts/release.ps1 0.5.4 -HeadlessTests`: только эти cases
исключаются явным VSTest filter, остальные этапы/payload/AOT/installer не меняются.
Такой результат не равен полному runtime smoke; исключённые cases и запрет запуска
portable/setup указываются в отчёте. Параметр не разрешает установку или публикацию.


Перед сборкой сохранить прежний dist вне репозитория вместе с полным manifest/hashes.
Проверить root LICENSE, THIRD-PARTY-NOTICES.md и все тексты licenses/ в конечном ZIP,
а также реальные compiler inputs установщика. Исторический manifest 0.5.1 включал 35 license files; новый комплект проверяется отдельно,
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
вручную с version=0.5.4 на проверенном main и передаёт `-Repository MelfisDrake/AgShell` явно.
Перед запуском проверить repository ID,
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
