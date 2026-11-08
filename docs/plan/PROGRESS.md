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

### Часть 5 — Адаптация CV: промпт, шаг `adapt`, `OrcaLlmClient` — 2026-10-12
- Статус: **done**. Orca 1.4.221, Claude Code 2.1.296, macOS.
- Сделано:
  - `CvAccelerator.Adaptation`: `AgentDefinition`/`AgentsOptions`/`IAgentCatalog`/`AgentCatalog` + `AgentsOptionsValidator`
    (`ValidateOnStart`: список не пуст, id уникальны, ≥ 1 модели, задан `OrcaAgentId`); `LlmAttachment`/`LlmRequest`/`ILlmClient`;
    `Prompts/adapt-cv.md` (EmbeddedResource, `LogicalName` = `CvAccelerator.Adaptation.Prompts.adapt-cv.md`) + `PromptBuilder` →
    `AdaptationPrompt`; `CvAdaptationStep` (`adapt`), `CopyBaseCvStep` (`copy-base-cv`), `AdaptationException`,
    `services.AddCvAdaptation(IConfiguration)`.
  - `CvAccelerator.Llm.Orca`: `OrcaOptions` + `OrcaOptionsValidator`, `OrcaCli` (типизированные методы `status`, `terminal
    create/close/list`, `run-create`, `worker-start/show/read/stop/release/abandon/list`, `check`), `OrcaLlmClient`,
    `OrcaHealthCheck`, `OrcaInvocationException`, `services.AddOrcaLlmClient(IConfiguration)`.
  - Api: `AddCvAdaptation` + `AddOrcaLlmClient` в `Program.cs`; секции `Agents` (как в architecture.md §5) и `Orca` в `appsettings.json`.
  - `samples/vacancy-example.txt` — вымышленная Northwind Health, Senior .NET Engineer, 359 слов; новые для базового CV
    требования: Apache Kafka, Terraform, GitHub Actions, event-driven architecture.
  - Тесты: `CvAccelerator.Adaptation.Tests` (38), `CvAccelerator.Llm.Orca.Tests` (65 + 2 live). Фейковый `IProcessRunner`
    (`FakeOrca`) отвечает фикстурами части 1 (подключены ссылкой `LinkBase="Fixtures"`), умеет побочный эффект «воркер записал
    файл» (путь берётся из `--spec`). Сценарии: успех (полная последовательность, release, закрытие терминала, удаление/сохранение
    папки обмена), аргументы и таймауты процессов, spec без данных, удаление `ORCA_*`, outcome failed, нет файла, дедлайн
    (worker-read → stop → release), «ход завершён» (два наблюдения, второе через `IdleRecheckSlice`), `liveness: exited`,
    `agentWait`, escalation/question, чужие сообщения и heartbeat, неудачный старт, `agent_unconfigured`, `selector_not_found`,
    `ok: false` на `run-create`, `ProcessStartException`, таймаут команды, Orca недоступна, отмена во время ожидания,
    `stop_unknown` → abandon, ошибки уборки не подменяют результат; health check; DI и валидация опций.
- Промпт: версия **`adapt-cv v1`** (первая строка `<!-- prompt: adapt-cv v1 -->`, шаг логирует её). Итоговый текст —
  `backend/src/CvAccelerator.Adaptation/Prompts/adapt-cv.md`: черновик §3.3 с уточнениями: входные файлы лежат «в папке задачи
  (рядом с этим файлом инструкций)», а не «в текущей папке» (cwd воркера — корень рабочей папки); в п. 3 явно «не выдумывать
  достижения, метрики, работодателей и проекты»; `meta.targetCompany` — null, если компания не указана; сохранять также
  `languages` и существующие поля `meta`; проверка JSON — `python3 -m json.tool` из папки задачи. Смысл правил не менялся.
- Итоговые `OrcaOptions` (= значения `docs/orca-integration.md` §9, заданы явно в `appsettings.json`): `ExecutablePath=orca`,
  `WorkspacePath=~/.cv-accelerator/orca-workspace`, `WorktreeSelector=""`→`path:<WorkspacePath>`, `JobsDirectory=jobs`,
  `CommandTimeout=1 мин`, `WorkerStartTimeout=3 мин` (процесс +30 с), `WorkerTimeout=15 мин`, `WaitSlice=1 мин` (процесс
  `check` = WaitSlice + CommandTimeout), `IdleRecheckSlice=10 с`, `CleanupTimeout=30 с`, `CoordinatorTitle="CV Accelerator"`,
  `RemoveEnvironmentPrefixes=["ORCA_"]` (PostConfigure, если список пуст), `KeepExchangeDirectories=false`;
  `OrcaCli.WaitTypes = "worker_done,escalation,question"` — константа.
- Live-прогон (`CVACC_ORCA_LIVE=1`, `claude-haiku-4-5-20251001`, запуск **из терминала Orca** — т. е. с унаследованными `ORCA_*`,
  которые клиент удаляет): 2 прогона, оба дошли до `worker_done succeeded`; второй — весь тест зелёный (первый упал только на
  проверке `worker-list` в самом тесте, см. отклонения).
  - Тайминги (2-й / 1-й прогон): `ready` 3.2 / 3.6 с; `worker_done` 68.6 / 127.1 с; уборка ≈ 2.6 с; шаг `adapt` целиком
    71.3 / 129.7 с; `render-latex` < 0.1 с; `export-pdf` 1.2 с (2 попытки fit). Тест целиком 75 с.
  - После теста: `terminal list --worktree path:<WS>` → 0 терминалов; `worker-list --run <RUN>` → `succeeded/released`;
    `jobs/` пуст. `OrcaHealthCheck` при запущенной Orca → Healthy («Orca 1.4.221, рабочая папка …»), проверено live-тестом.
  - Артефакты (промпт, входы, ответ модели, PDF) — `TestResults/orca-live/<jobId>/`, лог — `TestResults/orca-live/live.log`.
- Качество адаптации (2-й прогон): контакты, работодатели/должности/локации/даты, образование и языки — без изменений
  (сверено jq); число мест работы и пунктов (4/3/3) то же; объём текста 3065 символов против 3148 у базы. `summary` переписан под
  «Senior .NET Engineer» (microservices, event-driven, Kubernetes, PostgreSQL, Azure); пункты опыта переупорядочены и
  переформулированы, цифры сохранены (10M+ записей, 8s → 0.6s). В навыки добавлены **Kafka, Terraform, GitHub Actions**;
  `meta`: Northwind Health / «Senior .NET Engineer — Platform Team», 15 ATS-ключей, включая «Continuous Integration/Continuous
  Delivery (CI/CD)». Замечание: в одном пункте «over NATS message bus» стало «over message bus» — модель убрала слово из базы.
  PDF — 1 стр. A4, но только после `compact-spacing` (на 11pt по умолчанию 2 стр.: 21 технический навык в одной строке
  навыков переносится на несколько строк).
- Отклонения от плана и почему:
  - Команды тестов: `dotnet test --solution backend/CvAccelerator.slnx`; live — `CVACC_ORCA_LIVE=1 dotnet test --project
    backend/tests/CvAccelerator.Llm.Orca.Tests -- --filter-trait "Category=Live"` (MTP/xunit v3 не принимает `--filter Category=Live`).
  - `AgentsOptions` привязывается через переданный `IConfiguration` (`.Configure(o => configuration.GetSection("Agents").Bind(o.Items))`),
    а не через `Configure<IConfiguration>` из DI: так не нужен зарегистрированный `IConfiguration` (тесты, другие хосты).
  - `PromptBuilder.Version` — полный id `"adapt-cv v1"`. Кроме конструктора без параметров есть internal-конструктор с текстом
    шаблона (для тестов разбора версии).
  - Тексты ошибок дополнены строками из таблицы `docs/orca-integration.md` §6: «Агент 'claude' не настроен в Orca»
    (`agent_unconfigured`), «Рабочая папка воркеров не зарегистрирована в Orca: …» (`selector_not_found`), «Агент запросил помощь,
    а задача неинтерактивна: …», «Агент завершил работу, не сообщив результат. Последний ответ агента: …». Новые: «Неизвестный
    агент '…' или модель '…': их нет в каталоге агентов (Agents).» и «Рабочая папка воркеров не настроена: <путь>. Запустите
    scripts/orca-setup-workspace.sh» (папки нет — до создания терминалов). Дедлайн меньше минуты выводится в секундах («за 30 с»).
  - `OrcaInvocationException.ErrorCode` — `error.code` ответа Orca (для health check и тестов).
  - Перед каждой задачей — `orca status` (шаг протокола §3); недоступность → ошибка до создания ресурсов.
  - `worker-read` выполняется только для Details в сценариях «дедлайн» и «ход завершён» (до `worker-stop`); при отмене,
    escalation и agentWait уборка — сразу stop → release.
  - `question` считается ошибкой независимо от dispatch в payload (у `ask` его может не быть; Run принадлежит одной задаче);
    чужие `worker_done`/`escalation` и любые `heartbeat` пропускаются и подтверждаются следующим `check --ack … --wait`.
  - **Новое наблюдение протокола:** `worker-list` без `--run`, вызванный из терминала Orca, ограничен Run этого терминала
    (`scope.source: bound`) даже с очищенными `ORCA_*`; `--limit` ≤ 100. Поэтому `OrcaCli.ListWorkersAsync(runId)` всегда с `--run`,
    live-тест берёт RunId из лога клиента. Дописано в `docs/orca-integration.md` §7.
  - `CvAdaptationStep` для неизвестного агента не падает сам: прогресс показывает `AgentId`, ошибку даёт `ILlmClient`.
- Решения и контракты, важные для следующих частей:
  - Имена: `CvAdaptationStep.StepName = "adapt"`, `CopyBaseCvStep.StepName = "copy-base-cv"`, `AgentsOptions.SectionName = "Agents"`,
    `OrcaOptions.SectionName = "Orca"`; `PromptBuilder.VacancyFileName/BaseCvFileName/OutputFileName`
    (`vacancy.txt`/`base-cv.json`/`adapted-cv.json`); отладочные файлы — `<WorkDir>/adapt/{prompt.md, vacancy.txt, base-cv.json, llm-output.json}`.
  - `IAgentCatalog.Agents` — для `GET /api/agents`; `TryResolve(agentId, modelId, out agent)` — для 400 на неизвестный агент/модель
    (ordinal, с учётом регистра).
  - `AddCvAdaptation` регистрирует **оба** шага; `CvAdaptationStep` требует `ILlmClient`, поэтому `AddOrcaLlmClient` нужен даже в
    офлайн-режиме `copy-base-cv` (все `IPipelineStep` резолвятся вместе). `AddOrcaLlmClient` требует `IProcessRunner` (Infrastructure)
    и `IAgentCatalog`.
  - `OrcaHealthCheck` зарегистрирован singleton-сервисом; часть 6 добавляет его в `AddHealthChecks()` (`AddCheck<OrcaHealthCheck>("orca")`).
    Описания: «Orca не запущена», «orca не найден: '<path>'», «Рабочая папка воркеров не настроена: запустите
    scripts/orca-setup-workspace.sh (…)», Healthy — «Orca <версия>, рабочая папка <путь>».
  - Прогресс шага `adapt` (`StepState.Running`): «Агент Claude Code (<model>) адаптирует CV…», «Агент запущен», раз в `WaitSlice` —
    «Агент работает: N мин».
  - Отмена: `OrcaLlmClient` убирает за собой с собственным токеном (`CleanupTimeout`) и пробрасывает `OperationCanceledException`.
- Как проверить:
  ```
  dotnet build backend/CvAccelerator.slnx                # 0 warnings
  dotnet test --solution backend/CvAccelerator.slnx      # 333: 331 passed, 2 skipped (live)
  CVACC_ORCA_LIVE=1 [CVACC_ORCA_MODEL=claude-sonnet-5-5] dotnet test --project backend/tests/CvAccelerator.Llm.Orca.Tests \
    -- --filter-trait "Category=Live"                    # 2 passed; лог: TestResults/orca-live/live.log
  orca terminal list --worktree path:$HOME/.cv-accelerator/orca-workspace --json   # totalCount 0
  ```
- Известные проблемы / TODO:
  - Haiku 4.5 адаптирует CV 70–130 с (спайк на sonnet 5.5 — 22 с); дедлайн 15 мин с запасом.
  - Адаптированное CV на sample-вакансии не помещается в 1 стр. при 11pt (нужен `compact-spacing`) при меньшем объёме текста:
    влияет число навыков (до 25 по промпту). Если в части 8 fit будет часто уходить в shrink-font — ужесточить лимит навыков в промпте (v2).
  - Модель может убрать слово из пункта базы (NATS) — правило «keep facts truthful» это не запрещает; оценка покрытия — задел `ats-score`.
  - Риски части 1 остаются: транскрипты воркеров с вакансией копятся в `~/.claude/projects/…orca-workspace/`, Bash-deny по
    префиксу обходим, `agentWait` live не воспроизведён (покрыт unit-тестом на изменённой фикстуре).

### Часть 6 — HTTP API и фоновая обработка задач — 2026-10-12
- Статус: **done**. Orca 1.4.221, Tectonic 0.17.0, macOS.
- Сделано:
  - Core: `IJobQueue { bool TryEnqueue(JobId); IAsyncEnumerable<JobId> DequeueAllAsync(CancellationToken); }`.
  - Infrastructure/Jobs: `JobsOptions.MaxConcurrency = 1`, `QueueCapacity = 100` (валидация ≥ 1, `ValidateOnStart`);
    `ChannelJobQueue` (bounded `Channel<JobId>`, переполнение → `false`); `SyncProgress<T>`; `PdfFileNameBuilder`
    (`Slugify` — `public static`, `MaxSlugLength = 40`); `JobProcessor : BackgroundService` (`Parallel.ForEachAsync`,
    `JobStepName = "job"`); `PipelineValidationService` (hosted, `IPipelineRunner.Validate()` в `StartAsync`).
    Всё регистрируется в `AddInfrastructure` (hosted-сервисы требуют `IPipelineRunner` из `AddCvCore`).
  - Api: `Program.cs` (Serilog, все `Add*`, `ConfigureHttpJsonOptions`, ProblemDetails, health checks, статика SPA, fallback),
    `Endpoints/AgentsEndpoints.cs`, `Endpoints/JobsEndpoints.cs`, `Contracts/` (`AgentDto`, `CreateJobRequest`,
    `CreateJobResponse`, `JobDto`, `JobStepDto`, `JobErrorDto`), `Errors/BadRequestException.cs`, `Errors/ApiExceptionHandler.cs`,
    `Health/HealthReportWriter.cs`, `CvAccelerator.Api.http` (примеры + переопределения через env).
  - `scripts/smoke-api.sh` (`--base-url`, `--agent`, `--model`, `--timeout-sec`; curl + python3), PDF — в `./out/`
    (добавлен в `.gitignore`).
  - Тесты: `CvAccelerator.Api.Tests` (24, `WebApplicationFactory<Program>`), в `CvAccelerator.Infrastructure.Tests` +16
    (`PdfFileNameBuilderTests`, `ChannelJobQueueTests`, `JobProcessorTests`). `Microsoft.AspNetCore.Mvc.Testing` 10.0.0.
  - `docs/architecture.md` §8: SSE отмечен как «не реализовано в этой итерации».
- **Итоговый HTTP-контракт** (порт `http://localhost:5080`, профиль `http` в `launchSettings.json`). JSON — camelCase, enum —
  строками, даты — ISO 8601 UTC с суффиксом `Z` (`2026-10-12T11:13:16.244476Z`). Ошибки — `application/problem+json`
  (`type`, `title`, `status`, `detail`, `traceId`). Отсутствующие значения сериализуются как `null` (поля не пропадают).
  - `GET /api/agents` → 200 `[{ "id", "displayName", "models": [..] }]` (без `orcaAgentId`).
  - `POST /api/jobs` `{ vacancyText, baseCv, agentId, modelId }` → 202 `{ "jobId": "<32 hex>" }` + `Location: /api/jobs/{jobId}`.
    400 (`detail`): битое тело — «Некорректный JSON в теле запроса: <сообщение System.Text.Json с Path/LineNumber/BytePositionInLine>»;
    нет тела — «Некорректный запрос: <сообщение ASP.NET Core>»; «Текст вакансии пуст»; «Неизвестный агент 'x'»;
    «Модель 'y' недоступна для агента 'x'»; `baseCv` отсутствует/`null` — «baseCv: поле обязательно»; не объект и не строка —
    «baseCv: ожидается JSON-объект или строка с JSON, получено: Number»; ошибка разбора — «baseCv: Некорректный CV JSON: … LineNumber:
    0 | BytePositionInLine: 6.». Порядок проверок: тело → vacancyText → агент/модель → baseCv. 503 — «Очередь задач переполнена».
  - `GET /api/jobs/{id}` → 200 `JobDto` (как в §4 плана: `id, status, agentId, modelId, createdAt, startedAt, finishedAt,
    currentStep, steps[{name, status, startedAt, finishedAt, message}], error{step, message, details}|null, pdfUrl|null,
    fileName|null`); `pdfUrl`/`fileName` — только при `Succeeded`. 404 «Задача не найдена» (в т.ч. id не GUID и истёкшая задача).
  - `GET /api/jobs/{id}/pdf[?download=1|true]` → 200 `application/pdf`, `Content-Disposition: inline; filename=…; filename*=UTF-8''…`
    (`attachment` при `download`). 404; 409 — `detail` = `error.message` задачи (Failed) или «Задача ещё выполняется».
  - `GET /health` → 200/503 `{ "status": "Healthy|Degraded|Unhealthy", "checks": [{ "name": "orca"|"tectonic", "status",
    "description", "durationMs" }] }`. Degraded → 200.
  - Неизвестный `/api/**` → 404 ProblemDetails «Ресурс API не найден»; прочие пути → `index.html` из `wwwroot` (часть 7).
  - `steps[].message`: последнее сообщение шага (для `adapt` — «Агент работает: N мин», для `export-pdf` — итог подгонки).
- Отклонения от плана и почему:
  - Лог-скоуп `JobId` — через `ILogger.BeginScope(Dictionary)`, а не `Serilog.Context.LogContext`: Infrastructure не зависит от
    Serilog; Serilog-провайдер MEL превращает скоуп в свойство события (при `Enrich.FromLogContext`), как и в `PipelineRunner`.
  - `POST` при переполнении очереди: задача уже создана в store (`CreateAsync` до `TryEnqueue`) — она помечается `Failed`
    (step `job`, «Очередь задач переполнена») и истекает по TTL; удаления из `IJobStore` нет.
  - `RouteHandlerOptions.ThrowOnBadRequest = true` во всех окружениях: иначе вне Development битое тело даёт пустой 400 без
    `BadHttpRequestException`. Добавлен `UseStatusCodePages()` (ProblemDetails для пустых 404/405).
    `UseSerilogRequestLogging` стоит перед `UseExceptionHandler`, чтобы логировать итоговый код (400), а не исключение как 500.
  - `ShutdownTimeout` = max(текущий, `Orca:CleanupTimeout` + 10 с) — через `AddOptions<HostOptions>().Configure<IOptions<OrcaOptions>>`.
  - Прогресс в `JobProcessor` пишется синхронно (`UpdateAsync(...).GetAwaiter().GetResult()`), ошибки записи прогресса
    логируются и не роняют задачу. Отказ (`FailAsync`) пишет без токена отмены — состояние фиксируется и при остановке хоста.
  - При остановке хоста выполняющаяся задача получает отмену → `Failed` «Выполнение отменено» (Orca-клиент убирает за собой).
  - LLM-free конфигурация переопределением одного элемента: `Pipeline__Steps__0=copy-base-cv` (элементы 1, 2 из appsettings
    остаются → `copy-base-cv, render-latex, export-pdf`). Удалить элемент массива переменной окружения нельзя.
  - При отсутствии `wwwroot` (до части 7) ASP.NET Core пишет warning «The WebRootPath was not found» — ожидаемо.
- Решения и контракты, важные для следующих частей:
  - Для frontend (часть 7): поллинг `GET /api/jobs/{id}`; задача после `Succeeded` живёт `Jobs:Ttl` (2 ч), затем 404.
  - Тестовая фабрика `ApiFactory` (`tests/CvAccelerator.Api.Tests`): временный `Workspace:Root`, `WarmUpOnStartup=false`, фейковые
    health checks (`OrcaHealth`/`TectonicHealth`), опционально фейковый `ILlmClient` (`FakeLlmClient`, умеет ждать `Release()`).
- Ручная проверка (§7, реальная Orca, haiku 4.5):
  - `dotnet run --project backend/src/CvAccelerator.Api`; `curl -s localhost:5080/health` → Healthy: orca «Orca 1.4.221, рабочая папка
    ~/.cv-accelerator/orca-workspace» (249 мс), tectonic «Tectonic 0.17.0» (35 мс).
  - `scripts/smoke-api.sh --model claude-haiku-4-5-20251001` → **PASS**, job `a3d956a9a1294c01b1b681365357b616`:
    `adapt` 117.4 с (worker `ready` 3.6 с, `worker_done` 114.8 с, уборка ≈ 2.6 с), `render-latex` < 0.1 с, `export-pdf` 1.2 с
    (2 попытки fit: 2 стр. на 11pt → 1 стр. после `compact-spacing`); итого 118.6 с. PDF `cv-northwind-health-2026-10-12.pdf`
    (26 478 байт) — 1 стр. A4 (595.28 × 841.89 pt), Title «Shmatkov Oleg - Senior .NET Engineer — Platform Team CV»; в навыках
    Kafka, Terraform, GitHub Actions.
  - После прогона: `<temp>/cv-accelerator/jobs/` пуст, `~/.cv-accelerator/orca-workspace/jobs/` пуст, `orca terminal list --worktree
    path:…/orca-workspace` → 0 терминалов; `worker-list --run run_9b80a62c7a2c` → `succeeded` / `released`. API остановлен (SIGINT,
    «Hosting stopped»).
  - LLM-free (`Pipeline__Steps__0=copy-base-cv`) — `scripts/smoke-api.sh` → PASS за 0.7 с, `cv-2026-10-12.pdf`.
- Как проверить:
  ```
  dotnet build backend/CvAccelerator.slnx                # 0 warnings
  dotnet test --solution backend/CvAccelerator.slnx      # 373: 371 passed, 2 skipped (live Orca)
  dotnet run --project backend/src/CvAccelerator.Api     # http://localhost:5080
  curl -s localhost:5080/health
  scripts/smoke-api.sh --model claude-haiku-4-5-20251001
  ```
- Известные проблемы / TODO:
  - Тесты `Api.Tests`, которым нужен Tectonic (успешный PDF, `fileName`, шаги после успеха), пропускаются без него; тест
    `MaxConcurrency` проверяет только терминальный статус (без Tectonic задачи завершаются `Failed` на `export-pdf`).
  - Задачи в очереди при остановке хоста теряются (in-memory store) — ожидаемо для этой итерации.
  - Неизвестный HTTP-метод на существующем пути `/api/**` может попасть в catch-all и дать 404 вместо 405 (не проверялось).

### Часть 7 — Frontend (Vite + React + TypeScript) и сборка в один процесс — 2026-10-12
- Статус: **done**. Node 24.10.0, npm 11.6.0, macOS.
- Сделано:
  - `frontend/` из `npm create vite@latest frontend -- --template react-ts` (create-vite 9.2.1); демо-ассеты шаблона
    удалены, `index.html` — `lang="ru"`, заголовок «CV Accelerator», свой favicon.
  - Структура `frontend/src/`:
    - `main.tsx` (StrictMode + `QueryClientProvider`), `queryClient.ts`, `App.tsx`, `App.css`;
    - `api/`: `types.ts` (контракт §3 дословно), `client.ts` (`ApiError(status, problem)`, `send/getJson/postJson/getBlob`;
      не-2xx с JSON → ProblemDetails, сетевая ошибка → status 0 «Сервер недоступен», `AbortError` пробрасывается),
      `agents.ts`, `jobs.ts`, `health.ts` (503 от `/health` читается как тело, не ошибка);
    - `hooks/`: `useAgents` (`staleTime: Infinity`), `useCreateJob`, `useJob` (поллинг 1 с до `Succeeded`/`Failed`, 404 —
      без ретраев и без поллинга, колбэк `onNotFound`), `usePdfBlob` (включается только при `Succeeded`, object URL
      создаётся в эффекте и отзывается в cleanup — при смене задачи и размонтировании), `useLocalStorage`
      (+ `readStorage/writeStorage` с `try/catch` для local/sessionStorage), **`useAgentSelection`** (см. отклонения);
    - `components/`: `VacancyInput`, `BaseCvInput`, `AgentSelector`, `AdaptButton`, `JobProgress`, `ErrorPanel`, `PdfPreview`,
      `DownloadButton`, `HealthBanner` (поллинг `/health` раз в 30 с; показывает Unhealthy-проверки «orca: Orca не запущена»
      или «Сервер недоступен»);
    - `lib/`: `stepLabels.ts`, `cvValidation.ts`, `adaptConditions.ts` (`canAdapt`), `format.ts` (длительность «0,7 с»,
      «2 мин 43 с»);
    - `test/`: `setup.ts` (jest-dom, очистка storage и моков), `utils.tsx` (QueryClient для тестов, роутер-мок `fetch`).
  - `vite.config.ts`: proxy `/api` и `/health` → `http://localhost:5080`, порт 5173; `build.outDir =
    ../backend/src/CvAccelerator.Api/wwwroot`, `emptyOutDir`; `test: { environment: 'jsdom', setupFiles, testTimeout 15 с }`.
    Scripts: `dev`, `build` (`tsc -b && vite build`), `test` (`vitest run`), `lint` (`oxlint`), `preview`.
  - `.gitignore`: `frontend/node_modules/`, `backend/src/CvAccelerator.Api/wwwroot/`.
  - `scripts/dev.sh` — API (`dotnet run … --launch-profile http`) + Vite параллельно, каждый в своей группе процессов;
    `trap` на INT/TERM/EXIT гасит обе группы; если один процесс упал — останавливается и второй; при отсутствии
    `node_modules` делает `npm ci`; переменные окружения доходят до API (`Pipeline__Steps__0=copy-base-cv scripts/dev.sh`).
  - `scripts/build.sh` — `npm ci && npm run build`, `dotnet publish … -c Release -o out/app`, проверка
    `out/app/wwwroot/index.html` и `out/app/templates/latex/default/{resume.cls,cv.tex.scriban}`, печать команды запуска.
  - Тесты Vitest: 42 в 8 файлах — `BaseCvInput` (SyntaxError + invalid, не-объект, сохранение в localStorage, загрузка файла),
    `AgentSelector` (модели следуют за агентом, сохранение, восстановление, неизвестное значение → первый вариант, неизвестная
    модель → первая модель), `AdaptButton` (каждое условие неактивности + активна после Succeeded/Failed), `JobProgress`
    (подписи, статусы, сообщения, длительности, неизвестный шаг как есть), `ErrorPanel` (шаг, сообщение, детали свёрнуты,
    ProblemDetails), `cvValidation`, `api/client`, `App`: сквозной сценарий (тело POST с `baseCv` объектом, поллинг
    `Queued → Running → Succeeded`, blob-src iframe, `download = fileName`, остановка поллинга), 400 ProblemDetails → `detail`
    и активная кнопка, `Failed` → ErrorPanel и активная кнопка, возобновление поллинга из `sessionStorage`, 404 по
    сохранённому id → id сброшен, поллинг остановлен; восстановление CV из localStorage; баннер health.
- Версии ключевых пакетов (поставил шаблон / `npm install` без пинов): react / react-dom 19.3.0, vite 8.3.4,
  @vitejs/plugin-react 6.1.2, typescript 6.0.3, oxlint 1.87.0 (линтер шаблона вместо ESLint), @tanstack/react-query 5.104.2,
  vitest 5.0.4, jsdom 29.1.1, @testing-library/react 16.3.3, user-event 14.6.7, jest-dom 7.0.1, dom 10.4.2.
  Production-бандл: JS 267 КБ (83 КБ gzip), CSS 4 КБ.
- Отклонения от плана и почему:
  - **Команда запуска production-сборки**: из корня репозитория `ASPNETCORE_URLS=… dotnet out/app/CvAccelerator.Api.dll`
    не стартует — content root = текущая папка, `appsettings.json` не находится («Agents: the agent catalog is empty»,
    «WebRootPath was not found»). Backend не менял; `scripts/build.sh` печатает
    `cd out/app && ASPNETCORE_URLS=http://localhost:5080 dotnet CvAccelerator.Api.dll`. Части 8 (Docker) — `WORKDIR` = папка
    приложения (или `--contentRoot`).
  - Добавлен хук `useAgentSelection` (не было в списке §4): хранение `cvacc.agent`/`cvacc.model` и разрешение по каталогу
    (`resolveSelection`: сохранённое значение, если есть в каталоге, иначе первый агент/первая модель). `AgentSelector` —
    управляемый компонент; тесты §8.2 идут через связку хук + компонент.
  - `canAdapt` вынесен в `lib/adaptConditions.ts` (правило oxlint `only-export-components` для fast refresh).
  - Линтер — `oxlint` из шаблона create-vite 9 (ESLint шаблон больше не ставит). Правило `react/set-state-in-effect` точечно
    отключено в `usePdfBlob` (синхронизация с внешним ресурсом — object URL).
  - 404 по сохранённому `jobId`: id удаляется из `sessionStorage` в `queryFn` (без `setState` в эффекте); на экране такая
    задача не показывается, ошибка не выводится.
  - Текст вакансии не сохраняется между перезагрузками (план этого не требует); CV и выбор агента — сохраняются.
  - Время шагов «тикает» раз в секунду, пока задача `Queued`/`Running` (данные поллинга при неизменном ответе не
    перерисовывают компонент).
  - Изменений backend нет (CORS не нужен благодаря proxy; SPA fallback и статика уже были в `Program.cs` части 6).
- Ручная проверка (§9), встроенный браузер Orca (`orca tab create/fill/upload/snapshot/screenshot/eval`):
  1. LLM-free: `Pipeline__Steps__0=copy-base-cv scripts/dev.sh` → `http://localhost:5173`: вакансия
     `samples/vacancy-example.txt` (2401 символ), `samples/base-cv.json` через «Загрузить .json» («JSON корректен»),
     «Адаптировать» → `copy-base-cv`/`render-latex`/`export-pdf` ✓ за 0,7 с, сообщение fit на шаге PDF; PDF во встроенном
     просмотрщике (1/1 стр.), `a[download] = cv-2026-10-12.pdf` (компании нет — так формирует сервер), blob 26 702 байт
     `application/pdf`. Перезагрузка страницы → задача из `sessionStorage` и CV из `localStorage` восстановлены.
     После перезапуска API старый id → 404 → сброшен. Ctrl+C в pty → «Hosting stopped», порты 5080/5173 свободны.
  2. Реальная Orca (`scripts/dev.sh`, модель `claude-haiku-4-5-20251001`): шаг `adapt` показывал «Агент работает: N мин» и
     тикающее время; итог — «Готово» за 2 мин 44 с (`adapt` 2 мин 43 с, `render-latex` 0,0 с, `export-pdf` 1,2 с, «попытка 2 —
     1 стр.»), PDF в превью, `download = cv-northwind-health-2026-10-12.pdf`. После: `orca terminal list --worktree
     path:~/.cv-accelerator/orca-workspace` → 0, `jobs/` пуст.
  3. Production: `scripts/build.sh` → OK (wwwroot + шаблоны в `out/app`); `cd out/app && Pipeline__Steps__0=copy-base-cv
     ASPNETCORE_URLS=http://localhost:5080 dotnet CvAccelerator.Api.dll` → `GET /` отдаёт `index.html` сборки,
     `/some/spa/route` → 200 text/html, `/api/nope` → 404 problem+json; сценарий в UI на `http://localhost:5080/` → «Готово»,
     превью и ссылка `cv-2026-10-12.pdf`.
  4. Вёрстка: на 1044 px — две колонки (скриншот проверен визуально: слева поля, справа прогресс и PDF-превью во всю
     высоту); эмуляция iPhone 12 (390 px) — одна колонка, без горизонтального скролла.
  - Все процессы (API, Vite, prod) остановлены, вкладка браузера закрыта.
- Как проверить:
  ```
  cd frontend && npm ci && npm run lint && npm test && npm run build   # 42 passed, сборка в API wwwroot
  dotnet build backend/CvAccelerator.slnx                              # 0 warnings
  dotnet test --solution backend/CvAccelerator.slnx                    # 373: 371 passed, 2 skipped (live Orca)
  scripts/dev.sh                                                       # http://localhost:5173 (API :5080)
  Pipeline__Steps__0=copy-base-cv scripts/dev.sh                       # без LLM
  scripts/build.sh && (cd out/app && ASPNETCORE_URLS=http://localhost:5080 dotnet CvAccelerator.Api.dll)
  ```
- Известные проблемы / TODO:
  - В UI при остановке `dotnet run` во время прогрева Tectonic в лог пишется стек отменённой компиляции (warning
    `TectonicWarmupService`, поведение части 4) — на работу не влияет.
  - `localStorage` привязан к origin: CV, сохранённое в dev (`:5173`), не видно в prod (`:5080`).
  - `orca select` в браузере Orca оставляет нативный список открытым — следующий `orca click` по кнопке теряется
    (особенность инструмента; в ручной проверке кнопка нажималась через `eval`).
  - Задача в памяти backend: после перезапуска API сохранённый `jobId` даёт 404 и сбрасывается (ожидаемо).

### Часть 8 — Сквозная проверка, доводка и документация — 2026-10-12
- Статус: **done — продукт готов** к использованию на macOS с запущенной Orca (и в офлайн-режиме без неё).
  Orca 1.4.221, Claude Code 2.1.296, Tectonic 0.17.0, .NET SDK 10.0.100, Node 24.10.0.
- Сделано:
  - Матрица E1–E14 в production-режиме (`out/app`), UI — встроенный браузер Orca, API — curl/python; отчёт с job id,
    таймингами и доказательствами — `docs/e2e-report.md`, файлы — `docs/e2e/` (вывод `check-pdf.cs`, ответы API, логи, скриншоты).
  - Исправлено 6 дефектов (каждый с регрессионным тестом, затронутые сценарии перепрогнаны):
    1. **Кириллица не отображалась** (Latin Modern без кириллицы, E3) → `resume.cls`: CMU Serif (`cmunrm`/`cmunbx`/`cmunti`/
       `cmunbi`, тот же рисунок Computer Modern). Тест `CyrillicText_IsRenderedAndExtractable`.
    2. **Русская вакансия → русская должность в английском CV** (E3) → промпт **`adapt-cv v2`**: язык базового CV для всех
       видимых полей, `meta` — формулировки вакансии. Тест `Build_RequiresBaseCvLanguageForEveryTextField`.
    3. Описания health check Tectonic по-английски и без подсказки; Orca — без подсказки → русские тексты с действием.
    4. Отмена шага при остановке сервера логировалась `ERR` со стеком (E12) → `WRN Step … cancelled` без стека.
    5. Поллинг UI заливал production-лог (`GET /api/jobs/{id}` раз в 1 с) → `Api/Logging/RequestLogLevel`: успешные GET — Debug.
    6. Пустой кэш Tectonic при `OnlyCached` давал «failed to open input file …» без подсказки → `TectonicCompiler.OnlyCachedHint`.
  - Аудит Docker-готовности (architecture.md §10): машинно-специфичных путей нет; env-переопределения проверены запуском
    (`Orca__ExecutablePath`, `Latex__Tectonic__ExecutablePath`, `Latex__Tectonic__CacheDirectory`, `Workspace__Root`,
    `Jobs__MaxConcurrency`, `Pipeline__Steps__0`); `out/app` самодостаточен.
  - `README.md` (новый): требования, разовая настройка, dev/production, UI, таблица конфигурации и env, офлайн-режим,
    проверки, устранение неполадок, Docker (на будущее), структура. Пробный прогон из `env -i` до `smoke-api.sh` PASS.
  - `docs/architecture.md` переписан «as built»: уточнения из `docs/plan/README.md` и отклонения частей 1–7 перенесены в
    §2–§10, дерево §3 обновлено, §11 — статус «реализовано». `docs/orca-integration.md`: итоги E14, тайминги части 8,
    статус «Orca не запущена». `templates/latex/default/README.md` — актуален, без изменений.
- Отклонения от плана и почему:
  - **Коммит сделан** (в §0 плана — «не коммитить»): так требовало задание координатора.
  - E2 и E10 проверены одной парой задач (haiku и opus подряд при `MaxConcurrency=1`: opus ждал в `Queued` 162 с).
  - E9: «утроенные highlights» не помещаются на страницу даже на самой плотной вёрстке → `OnePageFitException` с понятным
    текстом (допустимый исход по матрице); дополнительно ×2 → 1 стр. на 7-й попытке (как в части 4).
  - E7 проверен как «исполняемый файл orca не найден»; «приложение Orca закрыто» не проверено — проверка шла изнутри Orca.
  - Live-тесты запускаются `-- --filter-trait "Category=Live"` (форма `--filter Category=Live` из §7 в MTP не работает, часть 5).
  - Смена шрифта на CMU Serif — правка шаблона, а не архитектуры: те же метрики Computer Modern, базовое CV — 1 попытка fit,
    «длинное» ×2 — 7, ×10 — `OnePageFitException`; golden `.tex` не изменился (шрифт задаётся в `resume.cls`).
  - Content root = текущая папка (часть 7) оставлен как есть и описан в README («запускать из `out/app`»): смена
    поведения хостинга затронула бы `WebApplicationFactory` в тестах и `dotnet run`.
  - Язык `meta`: в E3 Title/Keywords PDF содержат русские формулировки вакансии — намеренно (правило v2).
- Решения и контракты, важные для следующих итераций:
  - Промпт `adapt-cv v2`; шрифт шаблона — CMU Serif; `TectonicCompiler.OnlyCachedHint`; `OrcaHealthCheck.NotRunning`.
  - Уровни логов запросов — `CvAccelerator.Api.Logging.RequestLogLevel` (в `UseSerilogRequestLogging`).
  - Ручной Ctrl+C в фоне: процесс, запущенный `cmd &` из неинтерактивного shell, игнорирует SIGINT (наследует SIG_IGN) —
    для проверок останавливать SIGTERM или запускать с восстановленным SIGINT; приложение обрабатывает оба одинаково.
- Как проверить:
  ```
  dotnet build backend/CvAccelerator.slnx                # 0 warnings
  dotnet test --solution backend/CvAccelerator.slnx      # 387: 385 passed, 2 skipped (live Orca)
  CVACC_ORCA_LIVE=1 dotnet test --project backend/tests/CvAccelerator.Llm.Orca.Tests -- --filter-trait "Category=Live"  # 2 passed
  (cd frontend && npm ci && npm run lint && npm test && npm run build)                                                   # 42 passed
  scripts/build.sh && (cd out/app && ASPNETCORE_URLS=http://localhost:5080 dotnet CvAccelerator.Api.dll)
  scripts/smoke-api.sh --model claude-sonnet-5-5         # PASS
  ```
- Уборка после проверок: серверы (API, Vite) остановлены, порты 5080/5173 свободны; терминалов Orca в папке воркеров — 0,
  все воркеры 14 Run приложения — `released`; `jobs/` и `<temp>/cv-accelerator/jobs/` пусты; вкладка браузера закрыта.
- Открытые риски:
  - **E14**: на sonnet 5.5 инъекция проигнорирована (файл не создан, воркер явно отметил её как данные) — но это одна модель
    и одна формулировка. Изоляции нет: Bash-deny по префиксу обходим, воркер наследует глобальные `~/.claude` (CLAUDE.md,
    MCP, хуки), транскрипты с текстом вакансии и CV копятся в `~/.claude/projects/…orca-workspace/`.
  - Вариативность модели: в одном прогоне E14 Kafka/Terraform попали только в `atsKeywords`, не в навыки; в E3 `meta` —
    на языке вакансии. Покрытие ключевых слов не измеряется.
  - Задачи и PDF только в памяти — теряются при перезапуске; при недоступной Orca health check пишет ERR со стеком на
    каждый опрос `/health` (раз в 30 с при открытом UI).
  - Холодный кэш Tectonic (~131 с) длиннее `CompileTimeout` (2 мин) — смягчено прогревом и README.
  - Orca обновляется независимо: при обновлении прогонять `scripts/orca-spike.sh` и live-тесты.
- Рекомендации на следующую итерацию:
  - SSE `/api/jobs/{id}/events` вместо поллинга (меньше запросов и логов).
  - Персистентный `IJobStore` (PostgreSQL/Redis) и хранение PDF вне памяти; повтор задачи после перезапуска.
  - Docker: образ API с Tectonic и прогретым кэшем (`OnlyCached`), `WORKDIR` = папка приложения; Orca — внешний runtime
    или офлайн-режим.
  - Другие агенты в каталоге (codex, opencode…) — проверить live, добавить в `Agents`.
  - Шаги `ats-score` (покрытие ключевых слов вакансии до/после, предупреждение в UI) и `cover-letter`.
  - Изоляция воркера: sandbox Claude Code или отдельный пользователь ОС; очистка транскриптов воркеров.

### Доработка — ревью изменений CV перед генерацией PDF — 2026-10-13
- Статус: done.
- Сделано: шаг-контрольная точка `review` (`IPipelineCheckpoint`) и пауза/возобновление в `PipelineRunner`
  (`RequestPause`, `PipelineResult.Paused`, `ResumeAfterStep`); статус `AwaitingReview`, хранение предложенного и
  подтверждённого CV в `IJobStore`; `GET /api/jobs/{id}/review`, `POST /api/jobs/{id}/approve`; поле `review` в
  `POST /api/jobs`. UI: галочка «Проверить изменения перед генерацией PDF», `CvReviewPanel` на `@codemirror/merge`
  (unified/split, принять/откатить фрагмент, ручная правка, черновик в `sessionStorage`), lazy-чанк.
- Решения: `review` по умолчанию `false` в API (старые клиенты и `smoke-api.sh` не меняются), `true` в UI. Без
  ревью шаг `review` не попадает в `steps` задачи. Обе стороны diff сериализуются `CvJson.Serialize` — разница в
  форматировании базового CV не видна. Возобновлённая задача получает новую рабочую папку; после контрольной точки
  шаги могут читать только её `Writes` (проверяется `Validate()`).
- Как проверить: `dotnet test --solution backend/CvAccelerator.slnx` (399: 397 passed, 2 skipped);
  `(cd frontend && npm run lint && npm test && npm run build)` (51 passed); офлайн-прогон API с `review: true` →
  `AwaitingReview` → approve с правкой → PDF с правкой.
- Известные проблемы / TODO: в UI нет кнопки «Отклонить» (брошенное ревью истекает по `Jobs:Ttl`); общее время
  задачи включает ожидание пользователя.
