# CV Accelerator — высокоуровневая архитектура

## 1. Цель

Утилита берёт базовое CV (JSON) и текст вакансии (свободный текст), адаптирует CV под вакансию
с помощью LLM (через Orca CLI) и возвращает готовый одностраничный PDF (A4), оптимизированный
для прохождения ATS-фильтров.

```
React UI ──HTTP──▶ ASP.NET Core API ──▶ Pipeline
                                         ├─ 1. Adapt      (JSON → JSON, LLM через Orca CLI)
                                         ├─ 2. RenderLatex (JSON → LaTeX по эталонному шаблону)
                                         └─ 3. ExportPdf   (LaTeX → PDF, контроль «1 страница A4»)
```

LaTeX живёт только в памяти/временной папке задачи и удаляется после компиляции.

## 2. Принятые допущения (можно пересмотреть)


| Вопрос           | Решение по умолчанию                                | Почему                                                                  |
| ---------------- | --------------------------------------------------- | ----------------------------------------------------------------------- |
| Схема CV         | [JSON Resume](https://jsonresume.org/schema)        | ✅ Согласовано. Стандартная схема, понятная LLM                          |
| LaTeX-движок     | Tectonic (XeTeX внутри)                             | ✅ Согласовано. Один бинарник, сам тянет пакеты, легко кладётся в Docker |
| Эталонный шаблон | `cv_template/` (resume.cls + resume\_faangpath.tex) | ✅ Предоставлен. Конвертируется в Scriban-шаблон, см. раздел 6           |
| Режим API        | Асинхронные задачи (job), а не один долгий запрос   | LLM-шаг занимает минуты, HTTP-таймауты                                  |


## 3. Структура репозитория

```
CVAccelerator/
├─ backend/
│  ├─ CvAccelerator.slnx
│  ├─ src/
│  │  ├─ CvAccelerator.Api/              # Composition root: Minimal API, DI, конфиг, раздача SPA
│  │  ├─ CvAccelerator.Core/             # Модель CV, абстракции пайплайна, Job, ошибки
│  │  ├─ CvAccelerator.Adaptation/       # Подсистема 1: промпты, ILlmClient          
│  │  ├─ CvAccelerator.Llm.Orca/         # Реализация ILlmClient через Orca CLI
│  │  ├─ CvAccelerator.Rendering.Latex/  # Подсистема 2: JSON → LaTeX (шаблоны, экранирование)
│  │  ├─ CvAccelerator.Export.Pdf/       # Подсистема 3: ILatexCompiler, fit-to-one-page
│  │  └─ CvAccelerator.Infrastructure/   # ProcessRunner, рабочие папки, job store
├─ frontend/                             # Vite + React + TypeScript
├─ templates/latex/default/              # Эталонный шаблон (cv.tex.scriban + .cls/.sty, шрифты)
└─ docs/
```

Правило зависимостей: `Core` ни от чего не зависит; подсистемы зависят только от `Core`;
`Api` собирает всё вместе. Подсистемы не знают друг о друге — общаются только через контекст пайплайна.

## 4. Пайплайн (ядро расширяемости)

```csharp
public interface IPipelineStep
{
    string Name { get; }                       // "adapt", "render-latex", "export-pdf"
    Task ExecuteAsync(PipelineContext ctx, CancellationToken ct);
}

public sealed class PipelineContext
{
    public required AdaptationRequest Request { get; init; } // вакансия, базовое CV, агент, модель
    public required DirectoryInfo WorkDir { get; init; }     // временная папка задачи
    public ArtifactBag Artifacts { get; } = new();           // типизированные артефакты шагов
    public IProgress<StepProgress> Progress { get; init; }   // статус для UI
}
```

- Артефакты типизированы ключами: `ArtifactKeys.AdaptedCv` (`CvDocument`), `ArtifactKeys.Latex` (`LatexDocument`),
`ArtifactKeys.Pdf` (`byte[]`). Шаг явно объявляет, что читает и что пишет → `PipelineRunner`
на старте проверяет, что цепочка собрана корректно.
- Порядок шагов задаётся в конфиге, шаги регистрируются в DI по имени:
  ```json
  "Pipeline": { "Steps": [ "adapt", "render-latex", "export-pdf" ] }
  ```
- `PipelineRunner` выполняет шаги последовательно, логирует длительность, публикует прогресс.
Повторов и обходных путей нет: любая проблема в шаге — исключение, пайплайн останавливается,
задача помечается `Failed`, ошибка уходит на фронтенд (см. «Обработка ошибок»).
- Будущие шаги добавляются без правки существующих: `ats-score` (оценка покрытия ключевых слов
до/после), `cover-letter`, `translate`, `export-docx` и т.д.

## 5. Подсистема 1 — Адаптация CV (LLM)

### Компоненты

- `CvAdaptationStep : IPipelineStep` — оркестрирует шаг.
- `PromptBuilder` — собирает промпт из шаблонов (`Prompts/adapt-cv.md`, хранятся как ресурсы, версионируются).
- `ILlmClient` — абстракция LLM: `Task<string> CompleteAsync(LlmRequest req, CancellationToken ct)`
(`req`: prompt, agentId, modelId, timeout). Реализация — `OrcaLlmClient`.
- Ответ LLM десериализуется в `CvDocument` без дополнительной проверки и без повторных запросов;
если JSON не разбирается — `AdaptationException` с текстом ошибки парсинга.

### Контракт промпта

Вход: базовое CV (JSON) + текст вакансии. Выход: **строго JSON по той же схеме**. Правила для модели:

1. Извлечь из вакансии hard/soft skills, технологии, обязанности, формулировки требований.
2. Переписать `summary` под роль; переупорядочить и переформулировать пункты опыта, поднимая релевантные.
3. Использовать **точные формулировки ключевых слов из вакансии** (ATS ищет буквальные совпадения),
включая аббревиатуру и полную форму («CI/CD», «Continuous Integration»).
4. Можно добавить необходимые навыки или технологии которых не было в оригинальном шаблоне. Разрешается придумывать некоторые навыки которых не было в изначальном шаблоне CV.

### Интеграция с Orca CLI (`OrcaLlmClient`)

У Orca нет команды «промпт → stdout»; работа делегируется supervised-воркеру. Протокол подтверждён спайком —
точные argv, JSON-пути, ошибки и уборка: [`docs/orca-integration.md`](orca-integration.md), ответы —
[`docs/orca-fixtures/`](orca-fixtures/README.md).

Разово: `scripts/orca-setup-workspace.sh` создаёт папку воркеров `~/.cv-accelerator/orca-workspace`
(вне репозитория: `CLAUDE.md` с ролью воркера, `.claude/settings.json` с deny-правилами, `jobs/`) и
регистрирует её в Orca (`git init` + `orca repo add`); селектор — `path:<папка>`.

На задачу (все `orca` — без переменных `ORCA_*`, иначе `--from` отклоняется):

1. Папка обмена `<WorkspacePath>/jobs/<id>/`: `vacancy.txt`, `base-cv.json`, `instructions.md`.
2. Свой терминал-координатор `orca terminal create --worktree <sel>` → `H` и свой Run
   `orca orchestration run-create --objective … --from H` (терминал привязан ровно к одному Run).
3. `orca orchestration worker-start --spec "<путь к папке, прочитай instructions.md, пиши только adapted-cv.json>"
   --agent <orcaAgentId> --model <modelId> --worktree <sel> --run <run> --from H --json` — успех только при
   коде 0 и `state: ready`.
4. Ожидание: `orca orchestration check --terminal H --run <run> --wait --types worker_done,escalation,question
   --timeout-ms 60000` в цикле до дедлайна, пачки подтверждаются `--ack`; принимается `worker_done` своего
   dispatch (`payload` — JSON-строка с `outcome`). После пустого ожидания — `worker-show`: «ход завершён без
   `worker_done`» (`activity: done`) ведёт к ошибке без ожидания дедлайна.
5. `outcome: succeeded` + файл есть → чтение файла. Уборка: `worker-release` (после `worker_done`) или
   `worker-read` → `worker-stop` → `worker-release`; затем `terminal close --terminal H --tab`, удаление папки обмена.

Все вызовы — через `IProcessRunner` (CliWrap), путь к `orca` и таймауты — из конфига (`OrcaOptions`).


### Каталог агентов и моделей

Конфигурационный, отдаётся фронтенду через `GET /api/agents`:

```json
"Agents": [
  { "id": "claude-code", "displayName": "Claude Code", "orcaAgentId": "claude",
    "models": [ "claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-4-5-20251001" ] }
]
```

Сейчас поддерживается только Claude Code. Другой агент, который Orca запускает через `--agent`
(codex, cursor, opencode…), добавляется записью в каталоге без изменений кода.

## 6. Подсистема 2 — JSON → LaTeX

- `ILatexRenderer.Render(CvDocument cv, LayoutOptions layout) → LatexDocument` (абстракции — в
`CvAccelerator.Core.Rendering`, их использует и fit-to-one-page). `LatexDocument(Source, AssetsDirectory, Layout)`:
исходник `cv.tex`, абсолютный путь к папке шаблона (компилятор копирует оттуда всё, кроме `*.scriban` и `*.md`)
и параметры вёрстки, с которыми он отрендерен.
- Шаблонизатор **Scriban** (логика-less, безопасный, удобен для не-HTML текста). Эталонный шаблон —
`templates/latex/default/cv.tex.scriban` + `resume.cls`; папка шаблонов и имя шаблона — конфиг
`Latex:TemplatesRoot` / `Latex:Template` (задел на несколько шаблонов). `StrictVariables` включён.
- **Экранирование — при построении модели шаблона**, а не фильтром Scriban: `CvTemplateModelBuilder`
пропускает каждое значение CV через `LatexEscaper` (посимвольно, за один проход: `\ { } & % $ # _ ~ ^`,
разрыв лигатур `--`, нормализация пробелов, удаление управляющих символов; URL для `\href` — отдельным
правилом). LaTeX-фрагменты (`\href`, разделители адреса, `--` в датах) собирает только код из уже
экранированных частей. Модель содержит только готовый LaTeX, поэтому забыть экранирование в шаблоне
невозможно; сырой LaTeX из данных не допускается.
- `LayoutOptions` (кегль, межстрочный интервал, поля, интервалы имени/адреса/секций/абзацев/пунктов)
пробрасываются в шаблон как строки с единицами в `InvariantCulture` — их меняет fit-to-one-page.
- Шаг `render-latex` (`RenderLatexStep`): `AdaptedCv` → `Latex` с `LayoutOptions.Default`.

ATS-требования к шаблону: одна колонка, без таблиц/иконок/графики в тексте, стандартные заголовки
секций (Summary, Experience, Skills, Education), даты в едином формате, извлекаемый текст
(XeTeX + fontspec с обычным шрифтом, корректный ToUnicode), метаданные PDF через `hyperref`
(title, author, keywords из вакансии).

## 7. Подсистема 3 — LaTeX → PDF

- `ILatexCompiler.CompileAsync(string tex, DirectoryInfo workDir) → byte[]`; реализация `TectonicCompiler`
(`tectonic -X compile cv.tex --outdir …`), путь к бинарнику и кэш пакетов — из конфига.
Альтернатива `XeLatexCompiler` — та же абстракция.
- Ошибка компиляции → `LatexCompilationException` с выдержкой из лога Tectonic (первая ошибка `!` и строка).
- **Fit-to-one-page** (`OnePageFitter`): после компиляции считает страницы (PdfPig).
Если &gt; 1 — применяет цепочку `IFitStrategy` по возрастанию «агрессивности», каждый раз
перерендеривая LaTeX и перекомпилируя:
  1. уплотнение вёрстки (интервалы → поля → шрифт 11 → 10.5 → 10pt, с нижней границей читаемости);

## 8. Backend API


| Метод | Путь                    | Назначение                                                                 |
| ----- | ----------------------- | -------------------------------------------------------------------------- |
| GET   | `/api/agents`           | Каталог агентов и моделей                                                  |
| POST  | `/api/jobs`             | Тело: `{ vacancyText, baseCv (JSON), agentId, modelId }` → `202 { jobId }` |
| GET   | `/api/jobs/{id}`        | Статус: `Queued/Running/Succeeded/Failed`, текущий шаг, ошибка             |
| GET   | `/api/jobs/{id}/events` | SSE с прогрессом шагов — **не реализовано в этой итерации** (поллинг `GET /api/jobs/{id}`) |
| GET   | `/api/jobs/{id}/pdf`    | `application/pdf` (inline; `?download=1` → attachment)                     |
| GET   | `/health`               | Health check (наличие orca и tectonic)                                     |


- Задачи: `Channel<JobId>` + `BackgroundService` (ограничение параллелизма из конфига), `IJobStore`
(in-memory, TTL; позже Redis/БД без изменения API).
- Входные данные не валидируются отдельно: если `baseCv` не десериализуется — `400 ProblemDetails`
с текстом ошибки парсинга.
- Логи — `ILogger` + Serilog; корреляция по `jobId`.
- Итоговый HTTP-контракт (поля DTO, коды ответов, тексты ошибок) — запись части 6 в `docs/plan/PROGRESS.md`.

### Обработка ошибок

- Каждая подсистема бросает своё исключение, наследник `PipelineException`
(`AdaptationException`, `OrcaInvocationException`, `LatexRenderException`,
`LatexCompilationException`, `OnePageFitException`): `Step`, понятное `Message`, `Details`
(stderr Orca/Tectonic, выдержка из лога).
- `OrcaInvocationException` — ненулевой код возврата `orca`, таймаут ожидания, отсутствие файла результата.
- `PipelineRunner` не перехватывает исключения ради повтора: ловит один раз на верхнем уровне,
пишет в лог и сохраняет в задачу `{ status: "Failed", error: { step, message, details } }`.
- `GET /api/jobs/{id}` отдаёт эту ошибку; `GET /api/jobs/{id}/pdf` для упавшей задачи — `409 ProblemDetails`.
- Синхронные ошибки запроса (некорректный JSON, неизвестный агент/модель) — `400 ProblemDetails`
через глобальный exception handler (`UseExceptionHandler` + `AddProblemDetails`).
- Все внешние зависимости — через Options (`OrcaOptions`, `LatexOptions`, `PipelineOptions`, `AgentsOptions`).

## 9. Frontend (Vite + React + TypeScript)

Один экран, две колонки: слева ввод, справа предпросмотр.

- `VacancyInput` — textarea для текста вакансии.
- `BaseCvInput` — загрузка `.json` / вставка текста, клиентская проверка JSON, последний CV в `localStorage`.
- `AgentSelector` — два select: агент → модели (из `GET /api/agents`).
- `AdaptButton` — POST `/api/jobs`, блокируется на время обработки.
- `JobProgress` — шаги пайплайна и их статус (поллинг/SSE).
- `ErrorPanel` — при `Failed` или `400` показывает шаг, сообщение и раскрываемые детали (stderr/лог);
кнопка «Адаптировать» снова активна.
- `PdfPreview` — `<iframe>`/`<object>` на blob URL (`/api/jobs/{id}/pdf`).
- `DownloadButton` — скачивание PDF (`cv-<company>-<date>.pdf`).

Данные — TanStack Query; API-клиент в `src/api/`. В dev — proxy Vite на backend; в prod сборка
кладётся в `wwwroot` API (один процесс) — или отдельным nginx-контейнером.

## 10. Готовность к Docker

- Никаких абсолютных путей и машинно-специфичных настроек в коде: всё в `appsettings` + переменные окружения.
- Временные файлы — в настраиваемом `WorkRoot` (в контейнере — volume/tmpfs), очистка после задачи.
- Внешние инструменты (`orca`, `tectonic`) вызываются по имени/пути из конфига; health check проверяет их.
- Stateless API (job store за абстракцией) → горизонтальное масштабирование позже.
- Будущий `docker-compose`: `api` (образ .NET + tectonic + шрифты, прогретый кэш пакетов), `web` (nginx со сборкой React).
- **Orca в контейнере** пока не требуется

## 11. Порядок реализации

1. Spike Orca: подтвердить сценарий `worker-start → результат в файл → worker_done` для Claude Code.
2. `Core` + `PipelineRunner`.
3. Шаблон LaTeX + `LatexRenderer` + `TectonicCompiler` + `OnePageFitter` (на базовом CV, без LLM).
4. `Adaptation` + `OrcaLlmClient`.
5. API (jobs, agents, pdf) + фоновая обработка.
6. Frontend.