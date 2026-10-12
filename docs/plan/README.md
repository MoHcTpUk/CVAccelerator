# План реализации CV Accelerator

Основа — [docs/architecture.md](../architecture.md). План разбит на 8 последовательных частей. Каждая часть —
самостоятельное ТЗ для агента-исполнителя: контекст, контракты, шаги, тесты и критерии приёмки.
Части выполняются строго по порядку; после восьмой получается полностью работающий продукт:
React UI → API → адаптация через Orca → LaTeX → одностраничный PDF A4.

| № | Файл | Что есть в конце части |
|---|------|------------------------|
| 1 | [01-orca-spike.md](01-orca-spike.md) | Подтверждённый протокол работы с Orca CLI: документ, скрипты, JSON-фикстуры |
| 2 | [02-backend-foundation.md](02-backend-foundation.md) | Solution, Core (модель CV, пайплайн, задачи), Infrastructure (процессы, рабочие папки, job store) |
| 3 | [03-latex-template-and-renderer.md](03-latex-template-and-renderer.md) | Эталонный шаблон на Scriban, экранирование, шаг `render-latex` |
| 4 | [04-pdf-export-and-fit.md](04-pdf-export-and-fit.md) | Tectonic, fit-to-one-page, шаг `export-pdf`: базовое CV → PDF без LLM |
| 5 | [05-adaptation-and-orca-client.md](05-adaptation-and-orca-client.md) | Промпт, шаг `adapt`, `OrcaLlmClient` |
| 6 | [06-api-and-jobs.md](06-api-and-jobs.md) | HTTP API, фоновые задачи, health, ошибки → ProblemDetails |
| 7 | [07-frontend.md](07-frontend.md) | React UI, сборка в `wwwroot` (один процесс) |
| 8 | [08-e2e-hardening-and-docs.md](08-e2e-hardening-and-docs.md) | Сквозная проверка с реальной Orca, доводка, README |

Зависимости: 2 → 3 → 4; 1 + 2 → 5; 2…5 → 6 → 7 → 8. Часть 1 не зависит от остальных (её можно делать
параллельно со второй), но её выводы обязательны для пятой.

## Как отдавать часть агенту

Одна часть — одна сессия агента. Достаточно промпта:

> Выполни часть плана `docs/plan/0N-<имя>.md`. Начни с раздела «0. Перед началом». Работай только в рамках
> этой части. В конце проверь критерии приёмки и добавь запись в `docs/plan/PROGRESS.md`.

После каждой части: проверьте критерии приёмки, просмотрите diff и закоммитьте сами
(по умолчанию агент не коммитит). `PROGRESS.md` — журнал: каждая часть дописывает итог, отклонения
от плана и решения, важные для следующих частей.

Части 1 и 5–8 запускают реальных воркеров Claude Code через Orca (нужна запущенная Orca, тратятся токены).
Частям 3–4 нужен Tectonic; при холодном кэше первая компиляция скачивает пакеты из сети.

## Сквозные соглашения (повторены в каждой части)

- Источник истины — `docs/architecture.md` и файл части. Если код предыдущих частей расходится с описанием,
  важнее код: агент адаптируется и фиксирует расхождение в `PROGRESS.md`.
- Код, идентификаторы, логи — на английском. Сообщения об ошибках для пользователя (`Message` исключений
  пайплайна, `detail` в ProblemDetails, тексты UI) — на русском.
- .NET 10 (`net10.0`), nullable, `TreatWarningsAsErrors`, Central Package Management.
- Никаких абсолютных путей и машинно-специфичных значений в коде: всё в `appsettings.json` и переменных окружения.
- Внешние процессы — только через `IProcessRunner`, аргументы передаются списком (не shell-строкой).
- Повторов и обходных путей нет: ошибка шага → исключение-наследник `PipelineException` → задача `Failed`.
- Всё, что попадает в LaTeX, JSON и имена файлов, форматируется в `CultureInfo.InvariantCulture`.
- Тесты: xUnit v3 + Shouldly (FluentAssertions 8+ не использовать — коммерческая лицензия). Тесты с внешними
  инструментами пропускаются (`Assert.Skip…`), если инструмента нет. Live-тесты с Orca запускаются только
  при `CVACC_ORCA_LIVE=1`.

## Уточнения архитектуры, принятые в плане

Решения ниже следуют из проверок при подготовке плана. Часть 8 переносит их в `architecture.md`.

1. **Orca.** У бэкенда собственный терминал-координатор (`orca terminal create` + `--from <handle>`);
   `run-create` вызывается с `--objective`. Дочерним процессам `orca` бэкенд передаёт окружение без переменных `ORCA_*`.
   Воркеры работают в отдельной папке, зарегистрированной в Orca. Детали подтверждает часть 1.
2. **Общие абстракции** (`IProcessRunner`, `IWorkspaceFactory`, `IJobStore`, `IJobQueue`, `ILatexRenderer`,
   `LayoutOptions`, `LatexDocument`) объявлены в Core, реализации живут в Infrastructure и подсистемах. Так
   подсистемы зависят только от Core. Исключение — `Llm.Orca`: он зависит ещё и от `Adaptation`, потому что реализует `ILlmClient`.
3. **Артефакт `latex`** — `LatexDocument` (исходник, каталог ассетов шаблона, `LayoutOptions`), а не `string`:
   компилятору нужен `resume.cls`, а fit-to-one-page — текущие параметры вёрстки.
4. **Экранирование.** Все строки экранируются при построении модели шаблона, а не фильтром Scriban:
   забыть экранирование в шаблоне невозможно. `LatexEscaper` по-прежнему единственная реализация.
5. **Расширения JSON Resume в `meta`**: `targetCompany`, `targetPosition`, `atsKeywords`. Схема это разрешает.
   Поля нужны для метаданных PDF и имени файла `cv-<company>-<date>.pdf`.
6. **ATS.** В текстовом слое PDF стоят настоящие пробелы, переносы отключены, текст выровнен влево. Вместо подписи
   «LinkedIn» показывается сам URL профиля.
7. **Шаг `copy-base-cv`** (без LLM) — для тестов и офлайн-режима.
8. **Прогресс задачи** — поллинг. SSE (`/api/jobs/{id}/events`) в этой итерации не реализуется.
9. **`ILlmClient`** принимает промпт, вложения и имя выходного файла. Orca-клиент сам управляет папкой обмена
   внутри рабочей папки воркеров.

## Проверено при подготовке плана (2026-10-12, эта машина)

**Orca 1.4.221**
- Вне терминала Orca (нет `ORCA_TERMINAL_HANDLE`) команды `orca orchestration …` падают с
  `no_active_sender_terminal`. Внешний процесс может создать свой терминал
  (`orca terminal create --worktree path:<dir> --title <t> --json` → `result.terminal.handle`) и использовать его как
  идентичность: `run-current --from <handle>` и `check --terminal <handle> --peek` отвечают `ok: true`;
  `orca terminal close --terminal <handle> --tab --json` закрывает его. Полный цикл с воркером не проверялся — это задача части 1.
- `orca status --json` работает и в «чистом» окружении (`env -i PATH=… HOME=…`).
- `run-create` требует `--objective`. `repo add --path` принимает только git-репозитории.
- Ответ `--json` — конверт `{ id, ok, result | error{code, message, data?}, _meta }`.
- Orca запускает Claude Code как `claude --dangerously-skip-permissions` (настройка пользователя для вкладок агентов).

**Tectonic 0.17.0**
- `cv_template/resume_faangpath.tex` компилируется за ~0.4 с (кэш прогрет): 1 страница A4 (595.28×841.89 pt),
  Latin Modern с ToUnicode, текст извлекается («Chișinău», «C#»).
- В эталоне есть перенос «gov-ernment» — для ATS переносы нужно отключить.
- По умолчанию в текстовом слое нет пробелов-глифов (`page.Text` в PdfPig → «SeniorSoftwareEngineer»).
  `\XeTeXinterwordspaceshaping=2` + `\frenchspacing` добавляют настоящие пробелы.
- `fontspec` со шрифтом из бандла по имени файла работает (`lmroman10`, `texgyreheros`); дробный кегль через
  `\@setfontsize\normalsize{10.5pt}{12.6pt}` работает.
- `\href` внутри аргумента макроса: URL с экранированием `\_ \~ \& \# \%` даёт корректный URI ссылки.
- Кэш пакетов: `~/Library/Caches/TectonicProject.Tectonic`. `TECTONIC_CACHE_DIR` учитывается, `--only-cached` работает.
  Загрузка с relay.fullyjustified.net бывает нестабильной.

**Scriban 7.5.0**: `\textbf{{{ name }}}` — ошибка парсинга; `\textbf{ {{~ name ~}} }` → `\textbf{Oleg}`.

**Версии**: .NET SDK 10.0.100 / runtime 10.0.0; Node 24.10. NuGet: Scriban 7.5.0, CliWrap 3.10.5,
PdfPig 0.1.16 (id пакета — **`PdfPig`**, не `UglyToad.PdfPig`), Serilog.AspNetCore 10.0.0, xunit.v3 4.0.2,
xunit.runner.visualstudio 4.0.1, Microsoft.NET.Test.Sdk 18.10.1, Shouldly 4.3.0, NSubstitute 6.2.0;
`Microsoft.Extensions.*` / `Microsoft.AspNetCore.Mvc.Testing` — 10.0.0 (= установленный runtime).
npm: vite 8.3, react 19.3, @tanstack/react-query 5.104, vitest 5.0.
