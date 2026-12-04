# 10. Конфигурация, запуск, эксплуатация

Сквозные функции: конфигурация, `.env`, логирование, health checks, порядок старта, офлайн-режим, сборка,
Docker, вспомогательные скрипты. Текущая реализация: `Api/Program.cs`, `Api/Configuration/`, `Api/Logging/`,
`Api/Health/`, `appsettings*.json`, `scripts/`, `Dockerfile`, `docker-compose.yml`.

---

<a id="F141"></a>
## F141. Система конфигурации и полный перечень ключей

Источники (по возрастанию приоритета): `appsettings.json` → `appsettings.<Environment>.json` → переменные окружения
(`:` → `__`, элемент массива — индекс: `Pipeline__Steps__0`). Content root = текущая папка процесса (production
запускается из `out/app`, иначе «Orca:Agents: the agent catalog is empty» / «WebRootPath was not found»).

| Секция:ключ | По умолчанию | Функция |
|---|---|---|
| `Pipeline:Steps` / `RequiredArtifacts` | `[extract-keywords, adapt, compress, review, render-latex, export-pdf]` / `[pdf]` | [F14](02-pipeline-jobs.md#F14); `extract-keywords` — пауза на выбор навыков ([F16a](02-pipeline-jobs.md#F16a)), без него адаптация идёт без навыков |
| `Adaptation:Compress:MaxChars` / `MaxAttempts` | 4000 / 2 (`MaxChars` > 0, `MaxAttempts` ≥ 1, проверка при старте) | [F39b](03-adaptation.md#F39b) |
| `Jobs:MaxConcurrency` / `QueueCapacity` | 3 / 100 (оба ≥ 1, проверка при старте) | [F19](02-pipeline-jobs.md#F19), [F20](02-pipeline-jobs.md#F20) |
| `Jobs:Ttl` / `CleanupInterval` | 02:00:00 / 00:05:00 | [F30](02-pipeline-jobs.md#F30) |
| `Applications:ConnectionString` | `""` | [F80](07-persistence.md#F80) |
| `Applications:IgnoredAfter` / `IgnoredCheckInterval` | 14.00:00:00 / 01:00:00 (> 0) | [F83](07-persistence.md#F83) |
| `Prompts:Directory` | `~/.cv-accelerator/prompts` | [F86](07-persistence.md#F86) |
| `Achievements:DefaultFile` | `""` | [F86](07-persistence.md#F86) |
| `Workspace:Root` / `KeepWorkDirs` / `OrphanMaxAge` | `""` / false / 1.00:00:00 | [F31](02-pipeline-jobs.md#F31) |
| `Latex:TemplatesRoot` / `Template` | `templates/latex` / `default` | [F65](05-rendering-pdf.md#F65) |
| `Latex:Tectonic:*` | `tectonic`, `""`, false, 00:02:00, true | [F69](05-rendering-pdf.md#F69), [F71](05-rendering-pdf.md#F71) |
| `Latex:Fit:MaxAttempts` | 10 | [F68](05-rendering-pdf.md#F68) |
| `Orca:Enabled` + `Orca:*` | true + см. [F52](04-llm-providers.md#F52) | [F52](04-llm-providers.md#F52)–[F59](04-llm-providers.md#F59) |
| `OpenRouter:*` | см. [F51](04-llm-providers.md#F51) | [F46](04-llm-providers.md#F46)–[F51](04-llm-providers.md#F51) |
| `Serilog:MinimumLevel` | Information (Debug в Development), `Microsoft.AspNetCore`=Warning, `Microsoft.Hosting.Lifetime`=Information | [F143](#F143) |
| `AllowedHosts` | `*` | — |

Часто используемые переменные: `ASPNETCORE_URLS`, `OPENROUTER_API_KEY`, `Orca__ExecutablePath`,
`Latex__Tectonic__ExecutablePath`, `Latex__Tectonic__CacheDirectory`, `Workspace__Root`, `Jobs__MaxConcurrency`,
`Pipeline__Steps__0`, `Applications__ConnectionString`.

---

<a id="F142"></a>
## F142. Загрузка `.env`

**До** построения конфигурации: найти ближайший `.env`, поднимаясь от текущей папки (затем от папки приложения);
строки `KEY=VALUE` (пустые и `#…` пропускаются, ключ/значение обрезаются, парные кавычки `"…"`/`'…'` снимаются)
копируются в переменные окружения, **не перезаписывая** уже заданные. Затем `PGHOST/PGPORT/PGDATABASE/PGUSER/PGPASSWORD`
(если не заданы) берутся из `POSTGRES_HOST/PORT/DB/USER/PASSWORD` или умолчаний `localhost/5433/cv_accelerator/cv_accelerator/—`.
Так IDE-запуск видит те же настройки, что `docker compose`. Шаблон — `.env.example` (`OPENROUTER_API_KEY`,
`POSTGRES_*`, закомментированные `Achievements__DefaultFile`, `Orca__*` для WSL). `.env` — вне git.

---

<a id="F143"></a>
## F143. Логирование

- Serilog, консоль, обогащение из контекста; конфигурация из секции `Serilog`.
- Скоупы: `JobId` (процессор, runner), `CorrelationId` (Orca).
- Логирование HTTP-запросов: успешные `GET` (код < 400) — **Debug** (UI поллит каждую секунду и `/health` каждые
  30 с); прочие — Information; исключение или 5xx — Error. Запись идёт **до** обработчика исключений, чтобы
  фиксировать финальный код.
- Значимые события: построение промпта (версия, провайдер, агент, модель), длительность шагов, попытки подгонки,
  стоимость OpenRouter, жизненный цикл воркера Orca, эвикция задач, пометка «проигнорированных», импорт файлов.
- Аргументы процессов логируются на Debug, усечение до 200 символов на аргумент.

---

<a id="F144"></a>
## F144. Health checks

Регистрируются: `orca` (только при `Orca:Enabled`), `openrouter`, `tectonic`. Ответ — [F108](08-http-api.md#F108).
Unhealthy-проверка провайдера, который не используется, на работу не влияет (UI её скрывает, [F134](09-frontend.md#F134)).

---

<a id="F145"></a>
## F145. Порядок старта и остановки

Hosted-сервисы стартуют в порядке регистрации:
1. Инициализация БД/миграции ([F87](07-persistence.md#F87)) — ошибка останавливает старт.
2. Импорт наследуемых файлов ([F86](07-persistence.md#F86)).
3. Пометка «проигнорированных» ([F83](07-persistence.md#F83)) — фоновая.
4. Очистка осиротевших рабочих папок ([F31](02-pipeline-jobs.md#F31)).
5. Очистка истёкших задач ([F30](02-pipeline-jobs.md#F30)) — фоновая.
6. Валидация пайплайна ([F14](02-pipeline-jobs.md#F14)) — ошибка останавливает старт.
7. Процессор задач ([F20](02-pipeline-jobs.md#F20)).
8. Прогрев Tectonic ([F71](05-rendering-pdf.md#F71)) — фоновый.
Валидация опций (`Jobs`, `Applications`, `Orca`, `OpenRouter`) — при старте (`ValidateOnStart`).
Остановка: процессор отменяет задачи (они становятся Failed «Выполнение отменено»); при включённой Orca
`ShutdownTimeout ≥ Orca:CleanupTimeout + 10 с`, чтобы воркеры успели убраться ([F56](04-llm-providers.md#F56)).

---

<a id="F146"></a>
## F146. Офлайн-режим (без LLM)

- `Pipeline__Steps__1=copy-base-cv` (индекс 1 — место `adapt`; индекс 0 занят `extract-keywords`) — базовое CV без
  изменений проходит `compress`, `review`, `render-latex` и `export-pdf`; адаптация провайдеры не вызывает (их health
  checks могут быть Unhealthy — не влияет). `extract-keywords`, видя `copy-base-cv` в `Pipeline:Steps`, тоже не
  вызывает LLM и не встаёт на паузу выбора навыков ([F16a](02-pipeline-jobs.md#F16a)); галочка «Выбрать навыки
  вакансии» в этом режиме ни на что не влияет.
- Независимо от конфигурации: задача с **пустым текстом вакансии** не вызывает LLM для адаптации
  ([F33](03-adaptation.md#F33)) — кнопка UI «Сгенерировать без адаптации».
- Шаг `compress` ([F39b](03-adaptation.md#F39b)) вызывает LLM, если CV с лимитом одной страницы длиннее
  `Adaptation:Compress:MaxChars`, — и в этих двух случаях тоже. Без LLM он не падает: CV идёт дальше с предупреждением.
  Полностью без LLM — снять «Уместить на 1 страницу» или задать большой `Adaptation__Compress__MaxChars`.
- В Docker без `OPENROUTER_API_KEY` адаптация невозможна (ошибка шага), PDF без вакансии — работает (длинное CV —
  с предупреждением шага `compress`).

---

<a id="F147"></a>
## F147. Сборка и режимы запуска

- **Production — один процесс:** `scripts/build.sh` = `npm ci && npm run build` (frontend → `backend/src/CvAccelerator.Api/wwwroot`)
  + `dotnet publish` → `out/app`; проверка наличия `wwwroot/index.html`, `templates/latex/default/{resume.cls,cv.tex.scriban}`.
  Запуск: `cd out/app && ASPNETCORE_URLS=http://localhost:5080 dotnet CvAccelerator.Api.dll`. Шаблоны LaTeX
  копируются в вывод сборки (`templates/latex/**`).
- **Dev:** `scripts/dev.sh` — API (`dotnet run`, профиль `http`, `http://localhost:5080`, Development) + Vite
  (`:5173`, proxy `/api`, `/health`); Ctrl+C останавливает оба. `scripts/serve-dev.sh` — сборка frontend в `wwwroot` +
  `dotnet run` (UI и API на `:5080`).
- Требования: .NET SDK 10.0.100+ (`global.json`), Node 24+, Tectonic 0.17, PostgreSQL 18, Orca 1.4.221+ (опц.),
  ключ OpenRouter (опц.). Backend: `TreatWarningsAsErrors`, nullable, Central Package Management.

---

<a id="F148"></a>
## F148. Docker

- `docker-compose.yml`: сервис `cv-accelerator` (образ из `Dockerfile`, порт `5080:8080`, volume `data:/data`,
  `OPENROUTER_API_KEY`, `Applications__ConnectionString=Host=postgres;Port=5432;Database=…;Username=…;Password=${POSTGRES_PASSWORD:?}`,
  `depends_on postgres: service_healthy`, `restart: unless-stopped`) и `postgres` (`postgres:18`, порт
  `${POSTGRES_PORT:-5433}:5432` на всех интерфейсах, volume `pgdata:/var/lib/postgresql`, healthcheck `pg_isready`).
- `Dockerfile` (multi-stage): `node:24-slim` — сборка frontend; Tectonic 0.17 static musl под `amd64|arm64`;
  `dotnet publish`; **прогрев кэша Tectonic при сборке** (`scripts/render-cv.cs` компилирует `samples/base-cv.json`
  в `/opt/tectonic-cache`); финальный `aspnet:10.0`, пользователь `app`, `WORKDIR /app`, порт 8080, `VOLUME /data`.
  Env: `Orca__Enabled=false`, `Prompts__Directory=/data/prompts`, `Latex__Tectonic__CacheDirectory=/opt/tectonic-cache`.
- В контейнере: единственный провайдер — OpenRouter; рабочие папки — `/tmp/cv-accelerator/jobs`; задачи не
  переживают перезапуск; `/health` проверяет `openrouter` и `tectonic`.

---

<a id="F149"></a>
## F149. Вспомогательные инструменты разработки

| Инструмент | Назначение |
|---|---|
| `scripts/smoke-api.sh [--base-url] [--provider] [--agent] [--model] [--timeout-sec]` | сквозной прогон против запущенного API: `/health` → `POST /api/jobs` (samples) → поллинг до терминального статуса → PDF в `out/` → проверка «1 страница A4». Exit 0 PASS / 1 FAIL |
| `dotnet run scripts/check-pdf.cs -- <pdf> [--expect-pages N] [--expect-a4] [--contains "<text>"]…` | печатает число страниц, размер, Title/Author/Keywords, шрифты, извлечённый текст; проверяет ожидания (0/1/2) |
| `dotnet run scripts/render-cv.cs -- [cv.json] [--template default] [--out dir] [--no-fit]` | рендер и компиляция CV без API и LLM тем же кодом (`render-latex` + `export-pdf`); `--no-fit` — одна компиляция |
| `scripts/orca-spike.sh`, `scripts/orca-setup-workspace.sh` | [F60](04-llm-providers.md#F60) |
| `backend/src/CvAccelerator.Api/CvAccelerator.Api.http` | примеры всех запросов API |
| `samples/base-cv.json`, `samples/vacancy-example.txt` | тестовые данные |

Проверки качества сейчас: `dotnet build` (0 warnings), `npm run lint && npm run build`, smoke-прогон; автотесты —
только golden-тесты scoring ([F79](06-ats-scoring.md#F79)).

---

<a id="F150"></a>
## F150. Разрешение путей из конфигурации

`~` и `~/x` (`~\x`) — от домашней папки пользователя; относительный путь — от папки приложения
(`AppContext.BaseDirectory`); результат — нормализованный абсолютный путь. Применяется к `Workspace:Root`,
`Latex:TemplatesRoot`, `Latex:Tectonic:CacheDirectory`, `Orca:WorkspacePath`, `Prompts:Directory`,
`Achievements:DefaultFile`. Источник: `Core/IO/PathResolver.cs`.
