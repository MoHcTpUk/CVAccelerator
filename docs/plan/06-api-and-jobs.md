# Часть 6/8 — HTTP API и фоновая обработка задач

> ТЗ для агента-исполнителя. Выполняй только эту часть.

## 0. Перед началом

1. Прочитай `docs/architecture.md` (§4, §8 «Backend API» и «Обработка ошибок», §10) и `docs/plan/PROGRESS.md`
   (контракты частей 2–5: `IJobStore`, `JobSnapshot`, имена шагов, опции).
2. Проверь предусловия: `dotnet test backend/CvAccelerator.slnx` зелёный; `tectonic --version`;
   `orca status --json` (нужен для ручной проверки).
3. Общие правила:
   - Если код предыдущих частей расходится с описанием здесь — важнее код; зафиксируй расхождение в PROGRESS.md.
   - Не реализуй функциональность других частей. Код и логи — на английском, ответы об ошибках (`detail`) — на русском.
   - Никаких абсолютных путей в коде. Повторов нет: упавшая задача остаётся `Failed`.
   - Не делай `git commit`/`push`, если об этом явно не попросили.

## 1. Контекст

Подсистемы готовы: модель и пайплайн (часть 2), `render-latex` (3), `export-pdf` (4), `adapt` и `copy-base-cv` (5).
Эта часть собирает их в работающий сервис: асинхронные задачи (LLM-шаг идёт минуты), очередь с ограничением
параллелизма, HTTP-контракт для frontend, health check, ошибки в формате ProblemDetails.

## 2. Результат

- Api принимает задачу, обрабатывает её в фоне и отдаёт статус и PDF. Запуск с реальной Orca даёт PDF по
  `samples/vacancy-example.txt`.
- Интеграционные тесты `CvAccelerator.Api.Tests` на `WebApplicationFactory`.

## 3. Фоновая обработка (Core + Infrastructure)

- **Core**: `IJobQueue { bool TryEnqueue(JobId id); IAsyncEnumerable<JobId> DequeueAllAsync(CancellationToken ct); }`.
- **Infrastructure/Jobs**:
  - В `JobsOptions` (секция `Jobs`) добавь `MaxConcurrency = 1` и `QueueCapacity = 100`.
  - `ChannelJobQueue` — bounded `Channel<JobId>`; переполнение → `TryEnqueue == false`.
  - `JobProcessor : BackgroundService`: `Parallel.ForEachAsync(queue.DequeueAllAsync(ct), MaxDegreeOfParallelism = MaxConcurrency)`.
    Для одной задачи:
    1. Лог-скоуп `JobId` (Serilog `LogContext`).
    2. Статус `Running`, `StartedAt`.
    3. `IWorkspaceFactory.CreateAsync` (`await using`).
    4. `PipelineContext` с `Progress = new SyncProgress<StepProgress>(p => store.UpdateAsync(id, s => s.Apply(p, now)))`.
       **Синхронный** `IProgress`: стандартный `Progress<T>` шлёт обратные вызовы через пул потоков, и `Succeeded`
       может прийти раньше `Started`.
    5. `IPipelineRunner.RunAsync`.
    6. Успех → `SavePdfAsync`, `PdfFileName`, статус `Succeeded`, `FinishedAt`. Неудача → `Failed` + `Error`.
    7. Любое исключение вне пайплайна (например, при создании папки) → `Failed` со step `job`. Сервис не падает никогда.
  - `PdfFileNameBuilder`: `cv-<slug(meta.targetCompany)>-<yyyy-MM-dd>.pdf` (локальная дата через `TimeProvider`).
    Slug: нижний регистр, буквы и цифры Unicode, остальное → `-`, повторы схлопнуть, края обрезать, ≤ 40 символов.
    Пустой slug → `cv-<date>.pdf`.
  - `PipelineValidationService` (hosted): в `StartAsync` вызывает `IPipelineRunner.Validate()`. Ошибка конфигурации
    роняет старт с понятным сообщением.
- Время остановки хоста (`HostOptions.ShutdownTimeout`) — не меньше `Orca:CleanupTimeout` + 10 с: Orca-клиент
  успевает остановить воркера и закрыть терминал.

## 4. HTTP-контракт

Все JSON — camelCase, enum — строками (`JsonStringEnumConverter`), даты — ISO 8601 UTC. Ошибки — `application/problem+json`.

| Метод | Путь | Ответы |
|-------|------|--------|
| GET | `/api/agents` | 200 `AgentDto[]` |
| POST | `/api/jobs` | 202 `{ "jobId" }` + `Location: /api/jobs/{id}`; 400; 503 (очередь полна) |
| GET | `/api/jobs/{id}` | 200 `JobDto`; 404 |
| GET | `/api/jobs/{id}/pdf[?download=1]` | 200 `application/pdf`; 404; 409 |
| GET | `/health` | 200 / 503 — отчёт проверок |

```jsonc
// AgentDto (orcaAgentId наружу не отдаём)
{ "id": "claude-code", "displayName": "Claude Code", "models": ["claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-4-5-20251001"] }

// POST /api/jobs — тело
{ "vacancyText": "…", "baseCv": { /* JSON Resume объектом; строка с JSON тоже принимается */ }, "agentId": "claude-code", "modelId": "claude-sonnet-5-5" }

// JobDto
{
  "id": "…", "status": "Queued|Running|Succeeded|Failed",
  "agentId": "claude-code", "modelId": "claude-sonnet-5-5",
  "createdAt": "…", "startedAt": null, "finishedAt": null,
  "currentStep": "adapt",
  "steps": [ { "name": "adapt", "status": "Pending|Running|Succeeded|Failed", "startedAt": null, "finishedAt": null, "message": null } ],
  "error": { "step": "adapt", "message": "…", "details": "…" },   // null, если ошибки нет
  "pdfUrl": "/api/jobs/{id}/pdf",                                  // только при Succeeded
  "fileName": "cv-northwind-health-2026-10-12.pdf"                 // только при Succeeded
}

// /health
{ "status": "Healthy|Degraded|Unhealthy", "checks": [ { "name": "orca", "status": "Healthy", "description": "…", "durationMs": 120 } ] }
```

**Поведение `POST /api/jobs`** («входные данные не валидируются отдельно» — только разбор и минимальные проверки):
- нет тела или битый JSON тела → 400, `detail` с текстом ошибки разбора;
- `vacancyText` пуст или из пробелов → 400 «Текст вакансии пуст»;
- агент или модель не из каталога → 400 «Неизвестный агент 'x'» / «Модель 'y' недоступна для агента 'x'»;
- `baseCv`: отсутствует или `null` → 400; объект → `CvJson.Parse(JsonElement)`; строка → `CvJson.Parse(string)`;
  другой тип → 400; `CvJsonException` → 400 с `detail = "baseCv: " + message` (путь и позиция ошибки);
- иначе: `JobSnapshot.CreateQueued` (все шаги из `PipelineOptions.Steps` в `Pending`) → `IJobStore.CreateAsync` →
  `TryEnqueue` (false → 503 «Очередь задач переполнена») → 202.

**`GET /api/jobs/{id}/pdf`**: неизвестная или истёкшая задача → 404. `Failed` → 409 с `detail` = сообщение ошибки задачи.
`Queued`/`Running` → 409 «Задача ещё выполняется». `Succeeded` → PDF; по умолчанию
`Content-Disposition: inline; filename="<fileName>"`, при `download=1` — `attachment` (с `filename*` для Unicode).

## 5. Composition root (`CvAccelerator.Api`)

- `Program.cs`: Serilog (`UseSerilogRequestLogging`, `Enrich.FromLogContext`), `AddCvCore`, `AddInfrastructure`,
  `AddLatexRendering`, `AddPdfExport`, `AddCvAdaptation`, `AddOrcaLlmClient`. Опции с `ValidateOnStart`, где это
  уместно. `ConfigureHttpJsonOptions` (camelCase, `JsonStringEnumConverter`).
- Эндпоинты — Minimal API, `MapGroup("/api")`, по файлам: `Endpoints/AgentsEndpoints.cs`, `Endpoints/JobsEndpoints.cs`;
  DTO — `Contracts/`.
- Ошибки: `AddProblemDetails()` + `UseExceptionHandler()` + `IExceptionHandler`:
  - `BadRequestException(detail)` (своя) → 400;
  - `BadHttpRequestException` → 400, `detail` из внутреннего `JsonException`, если он есть;
  - остальное → 500 «Внутренняя ошибка сервера» и лог с исключением.
- Health: `AddHealthChecks().AddCheck<OrcaHealthCheck>("orca").AddCheck<TectonicHealthCheck>("tectonic")`,
  `MapHealthChecks("/health")` со своим JSON-writer'ом (формат выше). Unhealthy → 503.
- Статика под SPA (сборку положит часть 7): `UseDefaultFiles`, `UseStaticFiles`; неизвестный `/api/**` → 404
  ProblemDetails (**не** `index.html`); `MapFallbackToFile("index.html")` — для остальных путей.
- `appsettings.json` содержит все секции: `Serilog`, `Workspace`, `Jobs`, `Pipeline`, `Latex`, `Agents`, `Orca`.
  Переопределения — через переменные окружения (`Orca__ExecutablePath`, `Pipeline__Steps__0` …); пример — в комментарии
  к файлу или в `.http`.
- `CvAccelerator.Api.http` — примеры запросов (agents, создание задачи с `samples/base-cv.json`, статус, PDF).
- `scripts/smoke-api.sh`: на `curl` + `python3` (jq может не быть) — `/health` → POST `samples/base-cv.json` +
  `samples/vacancy-example.txt` → поллинг до терминального статуса (с таймаутом) → скачивание PDF в `./out/` →
  проверка через `dotnet run scripts/check-pdf.cs -- <pdf> --expect-pages 1 --expect-a4`. Флаги:
  `--base-url`, `--agent`, `--model`.

## 6. Тесты (`CvAccelerator.Api.Tests`)

Пакет `Microsoft.AspNetCore.Mvc.Testing` — версии установленного runtime ASP.NET Core (сейчас 10.0.0).
`WebApplicationFactory<Program>` с переопределением конфигурации: `Workspace:Root` — временная папка;
LLM-free пайплайн `copy-base-cv, render-latex, export-pdf` либо пайплайн `adapt` с фейковым `ILlmClient`
(подмена в `ConfigureTestServices`). Health checks в тестах подменяй, если они мешают. Тесты, которым нужен Tectonic,
пропускаются без него.

1. `GET /api/agents` → данные каталога, без `orcaAgentId`.
2. LLM-free: POST → 202 + `Location` → поллинг до `Succeeded` (таймаут 60 с) → `GET pdf` → `application/pdf`,
   1 страница (PdfPig); `download=1` → `attachment`.
3. Фейковый LLM возвращает CV с `meta.targetCompany = "Northwind Health"` → `fileName` начинается с `cv-northwind-health-`.
4. Фейковый LLM возвращает невалидный JSON → `Failed`, `error.step == "adapt"`, сообщение про JSON; `GET pdf` → 409.
5. `baseCv` строкой с битым JSON → 400, `detail` содержит позицию ошибки. Неизвестный агент или модель → 400.
   Пустая вакансия → 400. Битое тело → 400.
6. Неизвестный id → 404. PDF выполняющейся задачи (фейковый LLM ждёт сигнала) → 409.
7. `steps`: сразу после создания все `Pending`; после успеха все `Succeeded`, `currentStep == null`.
8. `MaxConcurrency = 1`: две задачи — вторая `Queued`, пока выполняется первая; обе завершаются.
9. Неизвестный шаг в `Pipeline:Steps` → приложение не стартует (`PipelineConfigurationException`).
10. `GET /api/unknown` → 404 ProblemDetails.
11. `/health` → JSON нужного формата.

## 7. Ручная проверка с реальной Orca

1. `dotnet run --project backend/src/CvAccelerator.Api`; `curl -s localhost:5080/health` → orca и tectonic Healthy.
2. `scripts/smoke-api.sh --model claude-haiku-4-5-20251001` → PDF получен, проверка 1 страницы A4 пройдена.
3. После прогона: папка задачи удалена, у Orca нет оставшихся терминалов и воркеров.

## 8. Вне объёма

Frontend и его сборка (часть 7). SSE `/api/jobs/{id}/events` в этой итерации не делаем — поллинга достаточно;
отметь это в `architecture.md` §8. Аутентификация, персистентное хранилище задач.

## 9. Критерии приёмки

- `dotnet build` — 0 warnings; `dotnet test` — зелёный.
- Ручная проверка §7 пройдена; job id, длительности шагов и итог — в PROGRESS.md.

## 10. Завершение

Запись в `docs/plan/PROGRESS.md`: итоговый HTTP-контракт (если отличается от §4 — точные поля, frontend опирается
на него), порт, команды запуска, результаты smoke-проверки, отклонения от плана.
