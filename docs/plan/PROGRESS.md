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
