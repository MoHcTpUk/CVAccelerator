# Журнал реализации

Каждая часть плана по завершении дописывает запись в конец файла. Предыдущие записи не переписываются.
Следующая часть читает журнал перед началом работы: здесь фиксируются отклонения от плана и решения,
от которых зависят следующие части.

## Шаблон записи

```markdown
### Часть N — <название> — <YYYY-MM-DD>
- Статус: done | partial | blocked (причина) | GO / NO-GO (для части 1)
- Сделано: …
- Отклонения от плана и почему: …
- Решения и контракты, важные для следующих частей (имена, сигнатуры, конфиг): …
- Как проверить: команды
- Известные проблемы / TODO: …
```

---

### Часть 1 — Spike: протокол работы с Orca CLI — 2026-10-12
- Статус: **GO**. Orca 1.4.221, Claude Code 2.1.296, macOS.
- Сделано:
  - `scripts/orca-setup-workspace.sh`: идемпотентная настройка `~/.cv-accelerator/orca-workspace` (CLAUDE.md роли
    воркера, `.claude/settings.json` с deny, `jobs/`, `.gitignore`, `git init` + `orca repo add`); повторный запуск
    → «Папка уже зарегистрирована», код 0.
  - `scripts/orca-spike.sh` (`--mode success|fail|timeout|no-output|silent|cv`, `--model`, `--agent`, `--workspace`,
    `--timeout-sec`, `--keep`, `--capture`), чистое окружение, trap-уборка, тайминги, PASS/FAIL.
  - `docs/orca-integration.md` (ответы на Q1–Q10), `docs/orca-fixtures/` (45 JSON + stderr + преамбула + README),
    `docs/architecture.md` §5 переписан.
- Прогоны: `success` haiku-4.5 ×2 подряд — PASS (20 и 29 с до worker_done); sonnet-5.5 — PASS (12 с);
  opus-5.5 и алиас `haiku` — PASS; `cv` на sonnet (адаптация JSON Resume) — PASS за 22 с; два параллельных
  `success` — оба PASS. `fail` → FAIL «агент сообщил о неудаче»; `no-output` → FAIL «не создал output.json»;
  `timeout --timeout-sec 90` → FAIL по дедлайну, worker-stop; `silent` → FAIL «завершил ход, не отправив
  worker_done» за 74 с (без дедлайна). Во всех случаях уборка полная.
- Отклонения от плана и почему:
  - Регистрация папки — только `git init` + `orca repo add`: `project setup-existing-folder --kind folder` для новой
    папки из CLI невозможен (id проекта `repo:<uuid>` выводится Orca после импорта, иначе «Imported folder does not
    match the selected project identity» и откат).
  - Удаление `ORCA_*` у дочерних `orca` — **обязательно**, а не «на всякий случай»: с унаследованным
    `ORCA_TERMINAL_HANDLE` `--from` отклоняется (`consumer_fenced`).
  - Неудачный `worker-start` отвечает `ok: true` с кодом 1 — проверять код и `result.state == "ready"`.
  - `payload` в `worker_done` — JSON-строка; `outcome: succeeded` без файла возможен.
  - После `worker-stop` нужен ещё `worker-release` (ресурс `retained` → `released`); `worker-read` — до stop
    (архив после stop недоступен).
  - Добавлен режим `silent` и признак «ход завершён без worker_done» (`worker-show`: `projection.stage.activity ==
    "done"` при `projection.outcome == "in_progress"`, 2 наблюдения подряд); им же ловится несуществующая модель
    (Orca модель не валидирует, воркер доходит до `ready`). Добавлен режим `cv` для замера Q8.
  - В `check --types` добавлен `question`: `ask` воркера бэкенд не может обслужить → ошибка сразу.
  - `timeout` с `sleep 1800` haiku отклонил и прислал `escalation` — инструкция заменена на `sleep 300`
    (запускать с `--timeout-sec` < 300); escalation обработан как ошибка.
- Решения и контракты для следующих частей:
  - Координатор — схема (a): свой терминал + свой Run на задачу (терминал привязан к одному Run).
  - Папка `~/.cv-accelerator/orca-workspace`, селектор `path:<папка>`, папки обмена `jobs/<id>/`.
  - `OrcaOptions` по умолчанию: `ExecutablePath=orca`, `WorkspacePath=~/.cv-accelerator/orca-workspace`,
    `WorktreeSelector=""`→`path:<WorkspacePath>`, `JobsDirectory=jobs`, `CommandTimeout=60с`,
    `WorkerStartTimeout=3мин` (+30 с к таймауту процесса), `WorkerTimeout=15мин`, `WaitSlice=60с`
    (таймаут процесса `check` = WaitSlice + CommandTimeout), **новое** `IdleRecheckSlice=10с`,
    `CleanupTimeout=30с`, `CoordinatorTitle="CV Accelerator"`, `RemoveEnvironmentPrefixes=["ORCA_"]`,
    `KeepExchangeDirectories=false`; типы ожидания `worker_done,escalation,question`.
  - `MaxConcurrency` = 2 (проверено 2 параллельно).
  - Таблица ошибок для `OrcaInvocationException` — `docs/orca-integration.md` §6; уборка — §7.
- Тайминги: терминал и Run < 1 с; `ready` 2–6 с; тривиальная задача до worker_done 12–33 с; адаптация CV на sonnet
  22 с (16 с работы модели); уборка 3–6 с (закрытие терминала асинхронно, 1–3 с).
- Как проверить:
  - `scripts/orca-setup-workspace.sh` (дважды) → код 0, без повторной регистрации.
  - `scripts/orca-spike.sh --mode success` (haiku по умолчанию), `--model claude-sonnet-5-5`,
    `--mode cv --model claude-sonnet-5-5`; `--mode fail|no-output|silent`, `--mode timeout --timeout-sec 90` → код 1.
  - Проверка уборки после всех прогонов:
    ```
    $ orca terminal list --worktree path:$HOME/.cv-accelerator/orca-workspace --json | jq '{totalCount, terminals}'
    {"totalCount":0,"terminals":[]}
    $ orca orchestration worker-list --limit 100 --json | jq '<воркеры папки по terminalState>'
    {"total":22,"byTerminalState":{"released":21,"retained":1},"needAction":[]}
    ```
    `retained` — dispatch `ctx_8eee4ca1c2f9` в `abandoned` (терминал помечен `user_owned` после вмешательства в
    видимую вкладку; закрыт вручную `terminal close`), действий не требует.
- Известные проблемы / TODO:
  - «Orca не запущена» не проверялось (спайк внутри Orca) — ожидаемое поведение описано в §11.
  - `observation.agentWait` в bypass-режиме не воспроизведён; обработка — по документации.
  - Bash deny по префиксу обходим (python/`bash -c`); транскрипты воркеров с текстом вакансии копятся в
    `~/.claude/projects/…cv-accelerator-orca-workspace/`; воркер наследует глобальные MCP/хуки пользователя.
  - Случай `user_owned` (`stop_unknown`) воспроизвелся 1 раз, причина не подтверждена (вероятно, клик во вкладку).

### Часть 2 — Backend: каркас решения, Core, Infrastructure — 2026-10-12
- Статус: **done**.
- Сделано:
  - `global.json`, `backend/CvAccelerator.slnx` (src/ + tests/), `Directory.Build.props`, `Directory.Packages.props` (CPM),
    `.gitignore`. Пустые проекты Adaptation, Llm.Orca, Rendering.Latex, Export.Pdf со ссылками по таблице §3.
  - Core: модель JSON Resume (`CvAccelerator.Core.Cv`, у всех типов `ExtensionData` с `init`, работает), `CvJson`,
    пайплайн (`ArtifactKey`/`ArtifactKeys`/`ArtifactBag`, `IPipelineStep`, `PipelineContext`, `PipelineRunner`,
    `PipelineException`, `PipelineConfigurationException`), задачи (`JobId`, `AdaptationRequest`, `JobSnapshot`,
    `IJobStore`), `IProcessRunner` + `ProcessSpec`/`ProcessResult`/исключения, `IWorkspaceFactory`, `PathResolver`,
    `services.AddCvCore(configuration)`.
  - Infrastructure: `CliWrapProcessRunner`, `FileSystemWorkspaceFactory` + `WorkspaceJanitorService`,
    `InMemoryJobStore` + `JobStoreCleanupService`, `services.AddInfrastructure(configuration)`.
  - Api: Serilog, `GET /health` (заглушка), `launchSettings.json` (`http://localhost:5080`), `appsettings.json`.
  - `samples/base-cv.json` из `cv_template/resume_faangpath.tex`.
  - Тесты: Core 40, Infrastructure 22, Architecture 9 — всего 71, все зелёные.
- Отклонения от плана и почему:
  - **Тесты запускаются через Microsoft.Testing.Platform**: xunit.v3 4.x построен на MTP, а в .NET 10 SDK режим VSTest
    для MTP-проектов запрещён («Testing with VSTest target is no longer supported»). В `global.json` добавлено
    `"test": { "runner": "Microsoft.Testing.Platform" }`. Из-за этого команда — `dotnet test --solution backend/CvAccelerator.slnx`
    (позиционный путь к решению в новом режиме не принимается). `Microsoft.NET.Test.Sdk` и `xunit.runner.visualstudio`
    оставлены для обнаружения тестов в IDE.
  - **Core ссылается ещё на `Microsoft.Extensions.Options.ConfigurationExtensions` и `Configuration.Abstractions`**: без
    первого нельзя привязать `PipelineOptions` к секции в `AddCvCore(IConfiguration)`. Пакет из семейства
    `Microsoft.Extensions.Options`, явно разрешён в Architecture.Tests.
  - `PipelineOptions.RequiredArtifacts` по умолчанию `["pdf"]` — через `PostConfigure` в `AddCvCore`; в `appsettings.json`
    задан явно.
  - `PathResolver` дополнительно понимает `~` без хвоста и `~\x`.
- Решения и контракты, важные для следующих частей:
  - Публичные сигнатуры §4 соблюдены. Дополнительно: `PipelineOptions.SectionName = "Pipeline"`,
    `PipelineOptions.DefaultRequiredArtifacts`; `PipelineResult.Success` / `PipelineResult.Failure(error)`;
    конструкторы `ProcessTimeoutException(spec, timeout, partialStdout, partialStderr, inner?)`,
    `ProcessStartException(spec, inner?)`, `CvJsonException(message, inner?)`;
    `JobId.ToString()` → формат `N`; `WorkspaceOptions`/`JobsOptions` — в `CvAccelerator.Infrastructure.Workspaces`/`.Jobs`
    с `SectionName`; `FileSystemWorkspaceFactory.RootDirectory`; `WorkspaceJanitorService.DeleteOrphans()`.
  - `PipelineRunner`: порядок шагов строится лениво при первом `Validate()`/`RunAsync()`; ошибка конфигурации из
    `RunAsync` бросается как `PipelineConfigurationException` (не превращается в `PipelineResult`). Пустой
    `Pipeline:Steps` → `PipelineConfigurationException`. Перед каждым шагом проверяется токен отмены.
    Лог-скоуп `JobId` на время прогона. При ошибке прогресс `Failed` содержит `Message` ошибки и `Elapsed`.
  - `JobSnapshot.Apply`: прогресс для неизвестного шага игнорируется (возвращается тот же экземпляр); `Running`/
    `Succeeded`/`Failed` без `Message` сохраняют прежнее сообщение шага.
  - `InMemoryJobStore`: `CreateAsync` с существующим id → `InvalidOperationException`; `UpdateAsync`/`SavePdfAsync`
    для отсутствующей или просроченной задачи → `KeyNotFoundException`; `update` не может менять `Id`.
    Регистрируется как singleton `InMemoryJobStore` + `IJobStore` (тот же экземпляр).
  - `TimeProvider.System` регистрируется через `TryAddSingleton` (тесты могут подменить заранее).
  - `samples/base-cv.json`: строка «Languages» из навыков `.tex` перенесена в `languages[]`; `basics.url` не задан.
- Версии пакетов: CliWrap 3.10.5; Serilog.AspNetCore 10.0.0; Microsoft.Extensions.* 10.0.0; xunit.v3 4.0.2;
  xunit.runner.visualstudio 4.0.1; Microsoft.NET.Test.Sdk 18.10.1; Shouldly 4.3.0. SDK 10.0.100.
- Как проверить:
  ```
  dotnet build backend/CvAccelerator.slnx                # 0 warnings, 0 errors
  dotnet test --solution backend/CvAccelerator.slnx      # 71 passed
  dotnet run --project backend/src/CvAccelerator.Api &
  curl -s localhost:5080/health                          # {"status":"Healthy"}, 200
  ```
- Известные проблемы / TODO:
  - `Validate()` при старте не вызывается (шагов ещё нет) — подключит часть 6.
  - Тесты процессов проверены только на macOS; на Windows пропускаются (`Assert.Skip`).

### Часть 3 — Шаблон LaTeX и рендеринг JSON → LaTeX — 2026-10-12
- Статус: **done**.
- Сделано:
  - Core (`CvAccelerator.Core.Rendering`): `LayoutOptions`, `LatexDocument`, `ILatexRenderer`;
    `ArtifactKeys.Latex` (`ArtifactKey<LatexDocument>`, имя `latex`).
  - `templates/latex/default/`: адаптированный `resume.cls`, `cv.tex.scriban`, `README.md` (переменные, правила Scriban).
  - `CvAccelerator.Rendering.Latex`: `LatexEscaper`, `DateRangeFormatter`, `CvTemplateModel` + `CvTemplateModelBuilder`,
    `ScribanLatexRenderer`, `LatexOptions`, `LatexRenderException`, `RenderLatexStep`,
    `services.AddLatexRendering(IConfiguration)` (вызов добавлен в `Program.cs` Api, секция `Latex` — в `appsettings.json`).
    Scriban 7.5.0 в `Directory.Packages.props`.
  - `scripts/check-pdf.cs` (PdfPig 0.1.16): страницы, размер, Title/Author/Subject/Keywords, шрифты, текст;
    `--expect-pages N`, `--expect-a4`, `--contains` (многократно); код 0 / 1 (ожидание не выполнено) / 2 (ошибка запуска/чтения).
  - Тесты `CvAccelerator.Rendering.Latex.Tests` (94): экранирование, URL, даты (в т.ч. под `ru-RU`), построитель модели
    (включая «отравленное» CV), рендерер (golden `Golden/base-cv.tex`, `ru-RU`, битый шаблон, неизвестная переменная
    и поле, нет папки/файла, параллельный рендер), шаг. Тест `WriteBaseCvForManualCompilation` кладёт
    `cv.tex` + `resume.cls` в `TestResults/base-cv/` в корне репозитория.
- Итоговые `LayoutOptions` (значения по умолчанию = эталон): `FontSizePt` 11, `LineSpacing` 1.24, `MarginIn` 0.4,
  `NameSkipPt` 6, `AddressSkipPt` 3, `SectionSkipPt` 6, `SectionLineSkipPt` 6, `ParSkipRatio` 0.5, `BulletSepPt` -3,
  `JobSkipPt` 0. Добавлены вычисляемые `BaselineSkipPt` (= FontSizePt × LineSpacing) и `ParSkipPt`
  (= ParSkipRatio × BaselineSkipPt). Числа в шаблоне — округление до 2 знаков (AwayFromZero), без хвостовых нулей.
- Переменные модели: как в §6 плана (`layout.*`, `pdf.*`, `name`, `address_lines`, `summary`, `skills`, `work`, `projects`,
  `education`, `certificates`, `awards`, `publications`, `volunteer`); полный список — `templates/latex/default/README.md`.
  Записи без содержательных полей отбрасываются (пустая секция не выводится).
- Решения и контракты, важные для следующих частей:
  - `LatexDocument.AssetsDirectory` — абсолютный путь `<TemplatesRoot>/<Template>`; там `resume.cls`, `cv.tex.scriban`,
    `README.md` (копировать всё, кроме `*.scriban` и `*.md`).
  - `LatexOptions` (секция `Latex`): `TemplatesRoot` = `templates/latex` (через `PathResolver` от `AppContext.BaseDirectory`),
    `Template` = `default`; константы `LatexOptions.SectionName`, `LatexOptions.TemplateFileName`. Часть 4 кладёт свои
    `Latex:Tectonic`/`Latex:Fit` в ту же секцию — `LatexOptions` лишние ключи не мешают.
  - `ScribanLatexRenderer` — singleton, разобранный шаблон кэшируется по имени (ошибка загрузки не кэшируется);
    папка шаблона проверяется при каждом `Render`. `RenderLatexStep.StepName = "render-latex"`.
  - `LatexRenderException(message, details?, inner?)`: Message по-русски («Ошибка разбора шаблона LaTeX «default».»,
    «Ошибка выполнения шаблона LaTeX …», «Папка/Файл шаблона LaTeX … не найден(а)»), Details — сообщения Scriban и путь.
  - `DateRangeFormatter.FormatDate(string?)` — одиночная дата (сертификаты, награды, публикации).
  - Шаблоны копируются в output всех потребителей (`Content … LinkBase="templates\latex"`): проверено в `bin` Api и тестов.
- Изменения `resume.cls` относительно эталона: fontspec + `lmroman10` по имени файла; `\XeTeXinterwordspaceshaping=2`,
  `\frenchspacing`; без переносов (`\hyphenpenalty`/`\exhyphenpenalty` = 10000); `\raggedright` в `\AtBeginDocument`
  вместе с `\setlength{\parskip}{\resumeparskip}` (пакет `parskip` значение не перетирает); `\setresumefontsize`;
  интервалы — длины `\resumenameskip`, `\resumeaddressskip`, `\resumesectionskip`, `\resumesectionlineskip`,
  `\resumeparskip`, `\resumebulletsep`, `\resumejobskip` (команды `\nameskip` и др. сохранены поверх них);
  класс-опция кегля и `rSubsection` удалены; `\address` выводит строки в порядке объявления.
- Отклонения от плана и почему:
  - `EscapeUrl`: в §5 список «как есть» `-._/:?=+@!*'(),;` содержит `_`, но тот же `_` указан в списке «с обратным
    слешем», а пример требует `a\_b`. Реализовано по примеру: `_` экранируется `\_` (в «как есть» — `-./:?=+@!*'(),;`).
  - `\raggedright` переопределяет `\\` в `\@centercr` (= `\par`), из-за чего в `\rJob` между строками появлялся бы
    `\parskip`, а дата уходила бы не вправо. После `\raggedright` восстанавливается `\let\\\@normalcr`.
  - В эталонном классе первый `\address` попадал в `@addresstwo`, а третий выводился первым; порядок исправлен
    (1→2→3). Модель выдаёт не более 2 строк (строки 1 и 2 из §6), класс поддерживает 3.
  - Рендерер дополнительно включает `EnableRelaxedMemberAccess = false`: опечатка в имени поля (`layout.font_sise`) —
    тоже ошибка, а не пустая строка.
  - Навык без `keywords` выводится как `name: level`; профиль без `url` — `network: username`.
- Намеренные отличия от эталона (сверено визуально): шрифт через fontspec (тот же Latin Modern); выравнивание влево
  и отсутствие переносов (из-за этого 4 пункта опыта переносятся на строку раньше, страница по-прежнему одна с запасом
  снизу); `linkedin.com/in/shmatkov-oleg-199bab205` вместо подписи «LinkedIn»; «Bachelor's degree in Software
  Engineering» вместо «… of …»; строка Languages после Soft Skills. Секции, порядок, тексты, даты, жирный/курсив,
  интервалы — совпадают.
- Ручная проверка (§10):
  - `tectonic -X compile TestResults/base-cv/cv.tex` → без ошибок и предупреждений.
  - `dotnet run scripts/check-pdf.cs -- TestResults/base-cv/cv.pdf --expect-pages 1 --expect-a4 --contains "Senior Software
    Engineer" --contains "Kubernetes" --contains "Present"` → код 0; 1 страница 595.28 × 841.89 pt; Title «Shmatkov Oleg -
    Senior Software Engineer CV», Keywords — 15 технических навыков; шрифты LMRoman10 Regular/Bold/Italic (+ CMSY10 для ⋄
    и •); текст с нормальными пробелами, без переносов внутри слов.
  - Эталон `tectonic -X compile cv_template/resume_faangpath.tex --outdir <tmp>` и наш PDF сравнены постранично — см.
    «Намеренные отличия».
  - Дополнительно: URL `https://example.com/a_b/c~d?x=1&y=2#frag%20` и `https://a.io/my file/ș{}\^$` внутри `\address`
    дают в PDF URI `…/a_b/c~d?x=1&y=2#frag%20` и `…/my%20file/%C8%99%7B%7D%5C%5E%24`. CV со всеми секциями и строкой
    `x\y{z}&50%$#_~^ -- --- "q" <a>|b ș—é` + перевод строки во всех полях компилируется, текст извлекается дословно.
- Как проверить:
  ```
  dotnet build backend/CvAccelerator.slnx                # 0 warnings
  dotnet test --solution backend/CvAccelerator.slnx      # 165 passed (94 новых)
  UPDATE_GOLDEN=1 dotnet test --project backend/tests/CvAccelerator.Rendering.Latex.Tests   # перезапись golden
  tectonic -X compile TestResults/base-cv/cv.tex
  dotnet run scripts/check-pdf.cs -- TestResults/base-cv/cv.pdf --expect-pages 1 --expect-a4 --contains "Present"
  ```
- Известные проблемы / TODO:
  - Main font грузится с `Ligatures=TeX` (по умолчанию fontspec): `"` в данных выводится как ”, `''` — как ”,
    `` !` ``/`` ?` `` — как ¡/¿. Текст в PDF отличается от исходного только этими символами.
  - Шаг `render-latex` всегда рендерит с `LayoutOptions.Default`; перерендер с другими параметрами делает fit (часть 4).

### Часть 4 — LaTeX → PDF: Tectonic и fit-to-one-page — 2026-10-12
- Статус: **done**. Tectonic 0.17.0, macOS.
- Сделано (`CvAccelerator.Export.Pdf`, зависит только от Core):
  - `TectonicOptions` (`Latex:Tectonic`: `ExecutablePath`, `CacheDirectory`, `OnlyCached`, `CompileTimeout`,
    `WarmUpOnStartup`), `FitOptions` (`Latex:Fit:MaxAttempts`); секции добавлены в `appsettings.json` Api.
  - `ILatexCompiler` + `TectonicCompiler`: копирует ассеты шаблона (кроме `*.scriban`, `*.md`, с подпапками), пишет
    `cv.tex` (UTF-8 без BOM), запускает `tectonic -X compile cv.tex --outdir <dir> --keep-logs --untrusted
    [--only-cached]` через `IProcessRunner`, `TECTONIC_CACHE_DIR` — если задан `CacheDirectory` (через `PathResolver`).
    Перед запуском удаляет старые `cv.pdf`/`cv.log` (чтобы попытка fit не прочитала лог предыдущей).
  - `TectonicLogParser.Parse(log, stderr, source) → CompilationFailure(Message, Details)`; `LatexCompilationException`.
  - `PdfInspector` (`GetPageCount`, `IsA4`), PdfPig 0.1.16 в `Directory.Packages.props`.
  - `IFitStrategy` + `StepwiseFitStrategy` (база) + `CompactSpacingStrategy`/`ShrinkMarginsStrategy`/`ShrinkFontStrategy`,
    `OnePageFitter` → `FitResult(Pdf, Layout, Attempts)`, `FitAttempt`, `OnePageFitException`.
  - `ExportPdfStep` (`export-pdf`, Reads `[adapted-cv, latex]`, Writes `[pdf]`, папка `<WorkDir>/latex`),
    `TectonicHealthCheck`, `TectonicWarmupService`, `services.AddPdfExport(IConfiguration)` (вызов в `Program.cs`).
  - Тесты `CvAccelerator.Export.Pdf.Tests` (63): стратегии, fitter (фейковый компилятор + PDF из `PdfDocumentBuilder`),
    парсер логов (реальные логи/stderr Tectonic 0.17 в `Fixtures/`, включая сетевую ошибку с несуществующим bundle URL),
    компилятор с фейковым `IProcessRunner`, инспектор, шаг, health check, регистрация DI, warm-up;
    6 интеграционных с реальным Tectonic (выполняются, не пропускаются).
- Итоговые стратегии и границы (значения плана, без подстройки):
  1. `compact-spacing`: (a) name/section/sectionLine skip → 4pt, ParSkipRatio → 0.35; (b) section → 2pt, sectionLine → 3pt,
     ParSkipRatio → 0.2, BulletSep → −4pt.
  2. `shrink-margins`: MarginIn 0.35 → 0.3in.
  3. `shrink-font`: FontSizePt 10.5 → 10 (+ LineSpacing 1.2 на 10pt).
  Каждый шаг только уплотняет (`Math.Min` по полю), поэтому стратегия не ослабляет результат предыдущей и не уходит
  ниже своего последнего шага; при значениях уже ниже шага `Next` → `null`. Полная цепочка — 7 компиляций (≤ MaxAttempts 10).
  Самая плотная вёрстка: 10pt × 1.2, поля 0.3in, name 4pt, section 2pt, sectionLine 3pt, ParSkipRatio 0.2, BulletSep −4pt.
- Тайминги компиляции базового CV: холодный кэш (пустой `TECTONIC_CACHE_DIR`, скачивание 42 МБ + генерация формата) —
  **131 с**; прогретый — 0.48 с (CLI), ~0.53 с через пайплайн (`render-latex` + `export-pdf`). Попытка fit ≈ 0.5 с.
- «Длинное» CV: highlights ×2 помещается на **7-й попытке** (последней: 10pt, поля 0.3in); PDF читабелен
  (`TestResults/export-pdf/long-cv.pdf`). Базовое CV — 1 попытка.
- Отклонения от плана и почему:
  - «Длинное» CV в тесте — highlights **×2**, а не ×3: ×3 остаётся на 2 страницах даже на самой плотной вёрстке выше
    нижних границ читаемости (границы не ослаблял). «Огромное» ×10 → `OnePageFitException` после 7 попыток.
  - `TectonicOptions.WarmUpOnStartup` (по умолчанию `true`) — в тех же опциях `Latex:Tectonic`.
  - `TectonicLogParser`: строка `l.<номер>` ищется не только в следующей строке после `! `, а в пределах 20 строк до
    следующей `! ` (у `Missing $ inserted` между ними `<inserted text>`); ведущие `!` и хвостовые точки убираются
    (`! ! LaTeX Error: File … not found..` → `LaTeX Error: File … not found`). Без лога номер строки берётся из
    `error: cv.tex:N: …` в stderr. Сетевая подсказка проверяется по stderr при любом виде лога.
  - Дополнительные ошибки компилятора: нет папки ассетов, код 0 без `cv.pdf` — тоже `LatexCompilationException`.
  - `OnePageFitException.Attempts` (`FitAttempt(Number, Layout, Pages, Strategy)`) — история попыток и для кода, не только в Details.
  - `ExportPdfStep` берёт `latex` как начальный документ (его `Layout` — стартовая точка цепочки), CV — из `adapted-cv`.
  - Команда тестов — `dotnet test --solution backend/CvAccelerator.slnx` (как в части 2): позиционный путь MTP отклоняет
    («Specifying a solution for 'dotnet test' should be via '--solution'»).
  - В Directory.Packages.props добавлены `Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions`,
    `Microsoft.Extensions.Configuration` и `Microsoft.Extensions.DependencyInjection` (последние два — только для тестов).
- Решения и контракты, важные для следующих частей:
  - `ILatexCompiler.CompileAsync(LatexDocument, DirectoryInfo, CancellationToken) → byte[]`; `TectonicCompiler.SourceFileName/
    PdfFileName/LogFileName`, `CacheDirectoryVariable = "TECTONIC_CACHE_DIR"`.
  - `ExportPdfStep.StepName = "export-pdf"`, `LatexDirectoryName = "latex"`. Прогресс fit — `StepState.Running`,
    «Подгонка под одну страницу: попытка N — K стр.; шрифт Xpt, поля Yin».
  - `AddPdfExport` требует зарегистрированных `IProcessRunner` (Infrastructure) и `ILatexRenderer` (Rendering.Latex).
    `TectonicHealthCheck` зарегистрирован как singleton-сервис; часть 6 добавляет его в `AddHealthChecks()`
    (`AddCheck<TectonicHealthCheck>("tectonic")`) и заменяет заглушку `/health`.
  - `TectonicWarmupService` — hosted service, ошибки → warning в лог, приложение не останавливает.
  - Сообщения ошибок (Message, по-русски): «Ошибка компиляции LaTeX: <текст> (строка N)», «Tectonic не найден: '<path>'. …»,
    «Компиляция LaTeX не уложилась в N с», сетевая подсказка `TectonicLogParser.NetworkErrorMessage`,
    «CV не помещается на одну страницу … (страниц: N). Сократите содержимое.»
- Ручная проверка (§9):
  - `TestResults/export-pdf/base-cv.pdf` сравнён с `cv_template/resume_faangpath.tex`, скомпилированным Tectonic, —
    отличия только намеренные из части 3 (подпись LinkedIn, «degree in», выравнивание влево, порядок Languages).
  - `dotnet run scripts/check-pdf.cs -- TestResults/export-pdf/base-cv.pdf --expect-pages 1 --expect-a4` → код 0
    (1 стр., 595.28 × 841.89 pt, Title/Author/Keywords заполнены, шрифты LMRoman10). То же для `long-cv.pdf` → код 0.
  - Лог попыток «длинного» CV и итоговая вёрстка — `TestResults/export-pdf/integration.log` (дописывается при каждом прогоне).
- Как проверить:
  ```
  dotnet build backend/CvAccelerator.slnx                # 0 warnings
  dotnet test --solution backend/CvAccelerator.slnx      # 228 passed, 0 skipped (63 новых)
  dotnet run scripts/check-pdf.cs -- TestResults/export-pdf/base-cv.pdf --expect-pages 1 --expect-a4
  ```
- Известные проблемы / TODO:
  - Холодная компиляция (131 с) дольше `CompileTimeout` по умолчанию (2 мин): первая задача на машине без кэша может
    упасть по таймауту. Смягчение — warm-up при старте (хотя и он ограничен тем же таймаутом; процесс убивается,
    но скачанное остаётся в кэше и следующий запуск продолжает). Для Docker — прогревать кэш при сборке образа и
    включать `OnlyCached`.
  - Интеграционные тесты используют общий кэш Tectonic пользователя; на чистой машине первый прогон долгий и требует сети.
