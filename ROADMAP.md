# Roadmap форка SharpDevelop (#develop)

Форкт этого проекта — [icsharpcode/SharpDevelop](https://github.com/icsharpcode/SharpDevelop) (архивная ветка 5.0).
Цель форка: реанимировать IDE на современной платформе .NET Framework 4.6–4.8.1 и .NET Core, сохранив
её главный актив — модульную систему плагинов AddInTree и редактор AvalonEdit.

Правило работы: **одна веха = один завершённый этап = один коммит + push + отчёт**. Следующая веха
начинается только после проверки предыдущей.

---

## Веха 1 — Фундамент сборки (✅ готова)

1. Форк выделен отдельно: `upstream` = оригинальный репозиторий, `origin` = форк; публичный репозиторий.
2. **C++ заглушен и больше не развивается.** Из сборки исключены:
   - `CppBinding` (привязка C++/vcxproj-проектов),
   - весь `Profiler` (он требует нативного CorProfiler-hook на C++ из `src/AddIns/Analysis/Profiler/Hook`,
     который не собирается без Visual C++ 2008 SDK).
   Код оставлен в дереве как есть, трогать и доделывать его не планируется.
3. Сборка переведена на **современный MSBuild** (находится через `vswhere`, вместо жёстко прошитого
   MSBuild 12.0) и на **.NET Framework 4.8** — целевые сборки больше не требуют отсутствующих
   targeting-pack'ов v4.5/v4.5.1/v4.5.2.
4. Добавлен `build.cmd` — единая точка сборки с автоматическим поиском MSBuild и с глобальным
   переопределением `TargetFrameworkVersion=v4.8` (это выключает MSB3644 у submodule-проектов
   AvalonEdit/NRefactory/WpfDesigner, внутри которых ещё прошиты v3.5/v4.0/v4.5).
5. Build-worker IDE переведён на установленный MSBuild 15+ вместо исчезнувшего Build Tools 14.0:
   `ICSharpCode.SharpDevelop.BuildWorker140` теперь ссылается на `$(MSBuildBinPath)\Microsoft.Build[.Framework].dll`
   (с копированием в `bin\`), а его `app.config` переадресует все `Microsoft.Build*` на 15.1.0.0.
   `MSBuildEngineWorker` выбирает этот worker по новому признаку `DotnetDetection.IsModernMSBuildInstalled()`.
6. Из решений дополнительно выведены проекты, которые физически не собираются без отсутствующего
   окружения (не «доделывать», а заглушить, как и C++):
   - `PackageManagement` + `PackageManagement.PowerShell` / `.Cmdlets` (+ их тесты) — требуют
     `System.Management.Automation`, которого нет ни в GAC-ссыночных сборках 4.8, ни в `Reference Assemblies`;
   - `ICSharpCode.SharpDevelop.BuildWorker120` — ссылки на MSBuild 12.0, которого больше нет;
   - в `SharpDevelop.Tests.sln`: `ICSharpCode.AvalonEdit.Tests`, `WpfDesign.Tests` — submodule-тесты,
     ссылающиеся на `nunit.framework` из несуществующего в репозитории `src/Libraries/NUnit`.

Итог (проверено сборкой): `SharpDevelop.sln` — **0 ошибок**, `bin\SharpDevelop.exe` собирается и
**запускается**: IDE стартует, аддины грузятся, workbench поднимается, Start Page открывается.
`SharpDevelop.Tests.sln` — **0 ошибок**.

## Веха 2 — .NET Framework 4.6 / 4.7 / 4.8 / 4.8.1 в самой IDE (✅ готова)

1. В список целевых фреймворков IDE добавлены v4.6, v4.6.1, v4.6.2, v4.7, v4.7.1, v4.7.2, v4.8, v4.8.1:
   константы в `Versions`, `TargetFramework.Net46 … Net481`, свойство `TargetFramework.SupportedNet4xFrameworks`
   (список 4.x от новых к старых) и регистрация всех новых фреймворков в AddInTree-секции
   `/SharpDevelop/TargetFrameworks` файла `ICSharpCode.SharpDevelop.addin` — теперь IDE знает их все,
   а не только Net20/30/35/40/45/451/452.
2. `DotnetDetection` дополнен `IsDotnet461/462/47/471/472/48/481Installed()` (по ключу реестра
   `NET Framework Setup\NDP\v4\Full\Release`) и `FindModernMSBuildBinPath()` / `IsModernMSBuildInstalled()`.
   `RedistLists` дополнен `FromTargetingPack(...)`: список разрешённых сборок для 4.6–4.8.1 читается из
   реально установленного targeting pack (`Reference Assemblies\...\.NETFramework\v4.8\RedistList\FrameworkList.xml`),
   с откатом на статический список Net45, если пак отсутствует.
3. Все шаблоны проектов (`.xpt`, C# и VB — 46 файлов в `data/templates/project/…`) теперь объявляют
   новые целевые фреймворки: в тег `<SupportedTargetFrameworks>` добавлены `v4.0;v4.8`
   (механизм `ProjectTemplateImpl` раскрывает их через `IsBasedOn` во все 4.x от 4.0 до 4.8.1,
   поэтому отдельного `.xpt`-варианта на каждую версию не требуется). Исключение —
   `SilverlightApplication.xpt`: Silverlight 5 действительно поддерживает только v4.0/Silverlight5,
   ему новые фреймворки не добавляли. Формат `v4.6;v4.6.1;…` в шаблонах не используется: те же версии
   IDE уже даёт из списка AddInTree, а в диалоге «New Project» показывается только то, что реально
   установлено на машине.
   AssemblyInfo-шаблоны (`DefaultAssemblyInfo.cs`, `WPFAssemblyInfo.cs`, `PortableAssemblyInfo.cs`)
   от версии фреймворка не зависят — новых файлов не потребовалось.
4. `TargetFramework.DefaultTargetFrameworkVersion` больше не зашит как `v4.0`: это свойство,
   которое предлагает v4.8, если его runtime установлен (`DotnetDetection.IsDotnet48Installed()`),
   и v4.0 иначе. Диалог «New Project» по умолчанию теперь предлагает 4.8, а не 4.0.
5. `build.cmd` починен: поиск MSBuild через `vswhere` был сломан (в `for /f` путь из `vswhere`
   обрезается по пробелу → `MSBuild.exe не найден`), теперь путь читается из временного файла;
   добавлены запасные каталоги поиска (`Program Files`, `Program Files (x86)`, Preview-установки VS);
   аргумент `tests` больше не попадает в командную строку MSBuild (раньше `build.cmd tests` давал
   `MSBUILD : error MSB1008`).

Итог (проверено сборкой на этой машине): `build.cmd tests` — `SharpDevelop.sln` и
`SharpDevelop.Tests.sln` собираются с **0 ошибок** (97 и 4 предупреждения CS0618 — устаревшие
события `ProjectService.*`, к вехе отношения не имеют). Все 50 `.xpt` после правки остаются
корректным XML.

## Веха 3 — Поддержка .NET Core (ASP.NET пока без) (⏳ в работе)

1. Новый backend-binding `NetCoreBinding`: SDK-style `.csproj` (`<Project Sdk="Microsoft.NET.Sdk">`),
   `TargetFramework` = `net8.0` / `net6.0` / `net10.0`, сборка через `dotnet build` (`ProcessRunner`),
   запуск проекта через `dotnet run`.
2. IntelliSense/анализ для Core-проектов через существующий NRefactory + разрешённые сборки из
   `Microsoft.NETCore.App`/`Microsoft.WindowsDesktop.App` runtime-папок.
3. Шаблоны проектов .NET Core (Console, Class Library, WPF).
4. ASP.NET / ASP.NET Core — **сознательно отложено** на следующий шаг.

## Веха 4 — Загрузка своих (внешних) шаблонов (⏳ в работе)

1. `TemplateService` дополнен каталогом пользовательских шаблонов: `%APPDATA%\SharpDevelop\UserTemplates`
   и настраиваемые дополнительные пути в опциях IDE.
2. Команда **«Import Template Package…»** — распаковка/копирование внешнего набора шаблонов
   (`.zip` или папка с `.xpt`/`.xft`) в пользовательский каталог с проверкой манифеста.
3. Проверочные примеры-наборы: **Photino** (Photino.NET console/blank app) и **DevExpress**-style
   заготовка — демонстрируют загрузку чужих шаблонов без правки ядра.

## Веха 5 — Реанимация системы плагинов (⏳ в работе)

1. AddInManager2 переведён на рабочие NuGet-репозитории (V3, `https://api.nuget.org/v3/index.json`);
   исправлены битые ссылки в `AddInManager2.Tests.sln` (`samples/PortSD4AddInToSD5` более не существует).
2. Подхвачены внешние директории аддинов: `%APPDATA%\SharpDevelop\AddIns` и пути из
   `SharpDevelop.addin` (`/SharpDevelop/Workbench/AddIns/…`), т.е. плагин можно положить в папку и
   получить команды/пады/привязки без пересборки IDE.
3. AddInScout/`AddInTree`-диагностика: ошибки загрузки манифестов показываются в Message View, а не «тихо».

## Веха 6 — Тёмная тема + импорт схем и keymap из Rider (⏳ в работе)

1. Тёмная тема IDE (WPF ResourceDictionary `Dark.xaml`: окна, вкладки, пады, ProjectBrowser, меню)
   + тёмный вариант раскладки/цветов редактора.
2. **Импорт JetBrains `.icls`** (проверено на `Rider_Dark.icls`): парсер XML-атрибуты
   `<option name="...BACKGROUND_COLOR"/"FOREGROUND_COLOR">` → собственная цветовая схема AvalonEdit
   (`CustomizedHighlightingColor`), с назначением импорта в опциях подсветки.
3. **Импорт keymap**: схема клавиш Rider/VS (`.xml` keymap) → маппинг команд IDE.

## Веха 7 — Markdown, современные стандарты C#, улучшенный IntelliSense (⏳ в работе)

1. Markdown: подсветка `.md/.markdown` (собственный `.xshd`), предпросмотр **во внешнем браузере**
   (не во встроенном), экспорт/открытие как обычного текста.
2. Современные стандарты C#: подсветка и completion для C# 6/7/8+ синтаксиса (expression-bodied
   members, `record`, `async`/`await`, pattern matching, nullable-аннотации, interpolated strings,
   raw string literals) — обновление xshd-режима и NRefactory-настроек парсера.
3. IntelliSense: completion на основе NRefactory с приоритетом по частоте использования
   (`CodeCompletionDataUsageCache`), импорты-подсказки (`ImportCompletionData`), фильтрация по
   CamelHumps, актуальные подписки на изменения проекта.

## Веха 8 — Диалоги настроек деревом + отказ от встроенного браузера (⏳ в работе)

1. Списки выбора в опциях заменены **деревом** там, где выбор иерархический (целевые фреймворки,
   шаблоны проектов/файлов, категории опций IDE, списки схем подсветки/тем) — используется
   `SharpTreeView`/`TreeViewOptionsDialog` вместоплоских ComboBox/ListBox.
2. **Встроенный браузер (WebBrowser/IE) убран** из путей IDE: ссылки (`http(s)://`, help-просмотры,
   Markdown-превью, NuGet-страницы) открываются **браузером по умолчанию** через
   `Process.Start(UseShellExecute = true)`.

---

## Отложено / не делаем

- C++ и CppBinding, Profiler (нативный хук) — заглушены, остаются как есть.
- ASP.NET / ASP.NET Core project binding — следующий после .NET Core шаг.
- Легаси-форматы `.vcproj`, Boo/IronPython/IronRuby — не развиваем.
