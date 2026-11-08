# CV Accelerator

<img width="1437" height="745" alt="image" src="https://github.com/user-attachments/assets/e9bf50b6-614b-4246-a516-f9ba4d4c44e9" />

Утилита адаптирует базовое CV (JSON Resume) под текст вакансии с помощью LLM — через провайдера Orca (агент
Claude Code через Orca CLI) или OpenRouter (любая модель его каталога) — и выдаёт одностраничный PDF A4,
рассчитанный на прохождение ATS-фильтров.

```
React UI ──HTTP──▶ ASP.NET Core API ──▶ очередь задач ──▶ Pipeline
                                                           ├─ adapt         JSON → JSON (провайдер: воркер Claude Code через Orca или модель OpenRouter)
                                                           ├─ review        пауза: diff и правка JSON в UI (по галочке)
                                                           ├─ render-latex  JSON → LaTeX (Scriban-шаблон)
                                                           └─ export-pdf    LaTeX → PDF (Tectonic, подгонка под 1 стр. A4)
```

UI и API в production — один процесс (`out/app`). Задачи хранятся в памяти, прогресс UI получает поллингом;
история отправленных CV, базовое CV, достижения и изменённые промпты — в PostgreSQL (отдельный контейнер из
`docker-compose.yml`).
Подробности — [docs/architecture.md](docs/architecture.md).

## Требования

| Что | Версия | Зачем |
|-----|--------|-------|
| macOS или Linux | — | проверено на macOS |
| [.NET SDK](https://dotnet.microsoft.com/download) | 10.0.100+ (`global.json`) | backend, `scripts/check-pdf.cs` |
| [Node.js](https://nodejs.org) | 24+ (npm 11) | сборка frontend |
| [Tectonic](https://tectonic-typesetting.github.io) | 0.17 | LaTeX → PDF (`brew install tectonic`; Linux/WSL — см. ниже) |
| PostgreSQL | 18 (контейнер `postgres` из `docker-compose.yml`) | история подач, базовое CV, достижения, промпты |
| Orca с агентом Claude Code | 1.4.221+ | провайдер `orca` шага `adapt`; приложение Orca должно быть запущено |
| API-ключ [OpenRouter](https://openrouter.ai/settings/keys) | — | провайдер `openrouter` шага `adapt` (необязательно) |
| `python3`, `curl`, `git` | — | скрипты |

Для адаптации нужен хотя бы один провайдер: запущенная Orca или ключ OpenRouter. Без них продукт работает в
офлайн-режиме (CV без адаптации, см. ниже).

Для запуска в Docker из всего списка нужен только Docker — см. раздел [«Docker»](#docker).

Tectonic в Linux/WSL (статическая сборка, та же, что в `Dockerfile`):

```bash
curl -fsSL "https://github.com/tectonic-typesetting/tectonic/releases/download/tectonic%400.17.0/tectonic-0.17.0-x86_64-unknown-linux-musl.tar.gz" \
  | sudo tar -xz -C /usr/local/bin tectonic
```

## Разовая настройка

```bash
# 1. Папка воркеров Orca: ~/.cv-accelerator/orca-workspace (CLAUDE.md роли, deny-правила, jobs/),
#    git init + регистрация в Orca. Идемпотентно; запускать при запущенной Orca.
scripts/orca-setup-workspace.sh

# 2. Прогрев кэша Tectonic (первая компиляция скачивает ~42 МБ пакетов и длится ~2 мин).
#    Приложение тоже прогревает кэш при старте (Latex:Tectonic:WarmUpOnStartup), но первая задача
#    на холодном кэше может упереться в CompileTimeout (2 мин) — лучше прогреть заранее:
mkdir -p /tmp/cvacc-warmup && cp templates/latex/default/resume.cls /tmp/cvacc-warmup/ \
  && printf '\\documentclass{resume}\n\\begin{document}\nwarm-up\n\\end{document}\n' > /tmp/cvacc-warmup/w.tex \
  && tectonic -X compile /tmp/cvacc-warmup/w.tex && rm -rf /tmp/cvacc-warmup

# 3. PostgreSQL для истории подач, CV, достижений и промптов: контейнер из docker-compose.yml на localhost:5433 (снаружи — тоже 5433).
#    Хост, порт, база, логин и пароль — POSTGRES_HOST, POSTGRES_PORT, POSTGRES_DB, POSTGRES_USER, POSTGRES_PASSWORD
#    в .env (шаблон — .env.example); API читает .env сам, так что работает и запуск из Rider.
cp -n .env.example .env    # затем впишите POSTGRES_PASSWORD (и OPENROUTER_API_KEY, если нужен)
docker compose up -d postgres
#    При первом старте API схема создаётся сама.

# 4. OpenRouter (необязательно): ключ — в переменной окружения процесса API, не в appsettings.json и не в git.
#    Например, в ~/.zshrc, затем перезапустите scripts/dev.sh / serve-dev.sh:
export OPENROUTER_API_KEY=sk-or-v1-...
```

## Запуск

**Development** — API (`dotnet run`, http://localhost:5080) и Vite (http://localhost:5173, проксирует `/api` и
`/health`) вместе; Ctrl+C останавливает оба:

```bash
scripts/dev.sh                                  # откройте http://localhost:5173
Pipeline__Steps__0=copy-base-cv scripts/dev.sh  # без LLM
```

**Development без Vite** — сборка frontend в `wwwroot` и `dotnet run` (окружение Development); UI и API отдаёт
один процесс на http://localhost:5080, как в production. После изменений во frontend скрипт нужно перезапустить:

```bash
scripts/serve-dev.sh                                  # откройте http://localhost:5080
Pipeline__Steps__0=copy-base-cv scripts/serve-dev.sh  # без LLM
```

**Production** — сборка frontend в `wwwroot` и `dotnet publish` в `out/app`:

```bash
scripts/build.sh
cd out/app && ASPNETCORE_URLS=http://localhost:5080 dotnet CvAccelerator.Api.dll   # откройте http://localhost:5080
```

Запускать нужно **из `out/app`**: content root = текущая папка, иначе не найдутся `appsettings.json` и `wwwroot`
(ошибка «Orca:Agents: the agent catalog is empty»). Шаблоны LaTeX ищутся относительно папки приложения.

## Как пользоваться

1. Вставьте текст вакансии. Необязательно: укажите компанию и ссылку на вакансию — они попадут в историю подач.
   Если в истории уже есть подача в эту компанию (одно название содержит другое, без учёта регистра, от 2 символов:
   «Янд» и «ООО Яндекс» находят «Яндекс»), под полем «Компания» появится «Уже отправляли: «…» — дата». Клик по
   подаче открывает её в «Истории»: строка прокручивается в центр и на пару секунд подсвечивается.
2. Загрузите базовое CV (`.json` в формате [JSON Resume](https://jsonresume.org/schema), пример —
   [`samples/base-cv.json`](samples/base-cv.json)) или вставьте JSON. Ошибка разбора показывается сразу.
   Необязательно: на шаге «Достижения по работе» перечислите свои достижения и выполненные задачи — по вкладке на
   место работы («+» добавляет вкладку, «×» удаляет), в каждой «Название работы» и «Достижения» (без названия —
   относятся к последнему месту работы). При адаптации вкладки склеиваются в один текст (`## <работа>` + достижения).
   Агент берёт их за основу пунктов опыта и предпочитает выдуманным. CV и достижения хранятся в БД и сохраняются автоматически через секунду после правки
   (CV — только корректный JSON), рядом с полем — «Сохранено»; «Сброс» возвращает CV к сохранённому и не трогает
   достижения.
3. В футере выберите провайдера, агента и модель, нажмите «Адаптировать». У Orca — агент (Claude Code) и его
   модели из конфига. У OpenRouter агентов нет: модель вводится с подсказками из всего каталога OpenRouter (под
   полем — цена за 1M токенов и контекст; id не из каталога подсвечивается). Выбор запоминается в браузере.
   Прогресс шагов обновляется раз в секунду; перезагрузка страницы не прерывает задачу.
4. С галочкой «Проверить изменения перед генерацией PDF» (по умолчанию включена) после адаптации задача
   останавливается: справа — diff базового и адаптированного JSON в стиле Git (красное — было, зелёное — стало,
   изменённые слова выделены; вид «Построчно» или «Рядом»). Отдельные изменения можно принять или откатить, JSON —
   поправить вручную. «Подтвердить и собрать PDF» продолжает пайплайн с вашей версией. Неотправленные правки
   переживают перезагрузку страницы; брошенное ревью удаляется через `Jobs:Ttl`.
5. Результат — предпросмотр PDF и кнопка «Скачать PDF» (`cv-<компания>-<дата>.pdf`). При ошибке — шаг, сообщение
   и раскрываемые подробности.
6. Отправили CV работодателю — при желании оставьте заметку на последнем шаге «Комментарий» и нажмите в футере
   «Отправлено»: компания, ссылка, текст вакансии, комментарий, провайдер, агент и модель, итоговое CV (JSON), PDF, дата
   адаптации и дата подачи сохраняются в БД. Кнопка доступна, пока задача жива
   (`Jobs:Ttl`). Раздел «История» в шапке — все подачи (новые сверху), поиск по компании, PDF, JSON, текст вакансии,
   удаление. Подач в одну компанию и на одну вакансию может быть сколько угодно.
7. Раздел «Промпты» в шапке — текст промпта адаптации для агента: его можно отредактировать и сохранить (действует
   на следующие запуски) или «Сбросить по умолчанию» — вернуть встроенный текст. Плейсхолдеры вида
   `{{OUTPUT_FILE}}` при запуске заменяются именами файлов; под редактором видно, каких из них нет в тексте.
8. Раздел «Источники» в шапке — ваш список мест, где вы ищете вакансии: ссылка или название канала, последняя дата
   проверки и комментарий. Список хранится в БД.

Сквозной сценарий через Orca занимает 30–60 с на `claude-sonnet-5-5`/`claude-opus-5-5` и 2–3 мин на
`claude-haiku-4-5-20251001` (почти всё — работа модели); через OpenRouter — один запрос к модели, обычно быстрее
(OpenRouter платный: стоимость запроса — в логе API). Пример вакансии — [`samples/vacancy-example.txt`](samples/vacancy-example.txt).

## Конфигурация

`backend/src/CvAccelerator.Api/appsettings.json` (в production — `out/app/appsettings.json`). Любой ключ
переопределяется переменной окружения: `:` → `__`, элемент массива — индекс (`Pipeline__Steps__0`). Пути
понимают `~` и относительные пути (от папки приложения).

| Секция | Ключ | По умолчанию | Назначение |
|--------|------|--------------|------------|
| `Pipeline` | `Steps` | `["adapt", "review", "render-latex", "export-pdf"]` | шаги по порядку; `copy-base-cv` вместо `adapt` — офлайн; без `review` пауза на проверку невозможна |
| | `RequiredArtifacts` | `["pdf"]` | что цепочка обязана произвести (проверяется при старте) |
| `Jobs` | `MaxConcurrency` | `3` | одновременно выполняемые задачи — вакансии во вкладках UI работают параллельно, сверх лимита ждут в `Queued`; задача на проверке места не занимает. Каждая задача Orca — отдельный процесс Claude Code и вкладка Orca (в спайке проверено 2 параллельно), плюс лимиты подписки |
| | `QueueCapacity` | `100` | очередь; сверх — `503` |
| | `Ttl` / `CleanupInterval` | `02:00:00` / `00:05:00` | сколько живёт завершённая задача и PDF (и задача, ожидающая проверки) |
| `Applications` | `Database` | `PostgreSql` | БД приложения (история подач, базовое CV, достижения, изменённые промпты): `PostgreSql` или `Sqlite` (выбирается одна — вторая не используется) |
| | `ConnectionString` | `""` | PostgreSQL (Npgsql), при `Database=PostgreSql`; пустая — хост, порт, база, логин и пароль берутся из `PG*` (Npgsql), которые API заполняет из `.env`: `POSTGRES_HOST` (`localhost`), `POSTGRES_PORT` (`5433`), `POSTGRES_DB` (`cv_accelerator`), `POSTGRES_USER` (`cv_accelerator`), `POSTGRES_PASSWORD`. Схема создаётся/мигрирует при старте |
| | `SqlitePath` | `~/.cv-accelerator/applications.db` | файл SQLite, при `Database=Sqlite`; создаётся при старте, если нет |
| | `IgnoredAfter` / `IgnoredCheckInterval` | `14.00:00:00` / `01:00:00` | подачи старше `IgnoredAfter` без отметок «Ответили» и «Отказано» получают статус «Проигнорировали»; проверка — при старте и затем каждые `IgnoredCheckInterval` (пропущенная — например, пока компьютер спал, — выполняется сразу; неудачная повторяется через 5 мин) |
| `Prompts` | `Directory` | `~/.cv-accelerator/prompts` | только для переноса: прежние файлы изменённых промптов (`<id>.md`) при старте переносятся в БД, если там такого промпта нет, и переименовываются в `<id>.md.imported` |
| `Achievements` | `DefaultFile` | `""` | только для переноса: прежний файл достижений при старте копируется в БД, если достижений там ещё нет (файл не меняется). После переноса настройку можно убрать из `.env` |
| `Workspace` | `Root` | `""` → `<temp>/cv-accelerator/jobs` | временные папки задач |
| | `KeepWorkDirs` | `false` | не удалять папки задач (отладка: промпт, ответ модели, `cv.tex`) |
| | `OrphanMaxAge` | `1.00:00:00` | при старте удаляются более старые папки |
| `Latex` | `TemplatesRoot` / `Template` | `templates/latex` / `default` | шаблон CV |
| `Latex:Tectonic` | `ExecutablePath` | `tectonic` | путь или имя в `PATH` |
| | `CacheDirectory` | `""` (кэш Tectonic по умолчанию) | `TECTONIC_CACHE_DIR` |
| | `OnlyCached` | `false` | `--only-cached`: не качать пакеты (нужен прогретый кэш) |
| | `CompileTimeout` | `00:02:00` | таймаут одной компиляции |
| | `WarmUpOnStartup` | `true` | прогрев кэша в фоне при старте |
| `Latex:Fit` | `MaxAttempts` | `10` | предел компиляций при подгонке под 1 страницу (цепочка — 7) |
| `Orca` | `Enabled` | `true` | `false` — провайдер `orca` и его health check не подключаются (так в Docker) |
| | `Agents` | Claude Code: `claude-opus-5-5`, `claude-sonnet-5-5`, `claude-haiku-4-5-20251001` | агенты провайдера `orca` и их модели для UI; `orcaAgentId` — id агента Orca |
| | `ExecutablePath` | `orca` | Orca CLI |
| | `WorkspacePath` | `~/.cv-accelerator/orca-workspace` | папка воркеров (`scripts/orca-setup-workspace.sh`) |
| | `WorktreeSelector` | `""` → `path:<WorkspacePath>` | селектор `--worktree` |
| | `WorkerPathStyle` | `Native` | `Windows` — API в WSL, Orca на Windows (см. [«API в WSL, Orca на Windows»](#api-в-wsl-orca-на-windows)) |
| | `WorkerTimeout` | `00:15:00` | дедлайн работы агента |
| | `CommandTimeout`, `WorkerStartTimeout`, `WaitSlice`, `IdleRecheckSlice`, `CleanupTimeout` | `1 мин`, `3 мин`, `1 мин`, `10 с`, `30 с` | см. [docs/orca-integration.md §9](docs/orca-integration.md) |
| | `KeepExchangeDirectories` | `false` | не удалять `jobs/<id>/` в папке воркеров |
| `OpenRouter` | `ApiKey` | `""` → `OPENROUTER_API_KEY` | ключ провайдера `openrouter`; задавайте переменной окружения |
| | `DefaultModel` | `anthropic/claude-sonnet-5.5` | модель, предлагаемая в UI при выборе OpenRouter |
| | `MaxTokens` | `16000` | `max_tokens` ответа; ограничивает и резерв кредитов на время запроса |
| | `RequestTimeout` | `00:05:00` | дедлайн одного запроса к модели |
| | `ResponseHealing` | `true` | плагин OpenRouter, чинящий некорректный JSON в ответе |
| | `ModelsCacheDuration` / `CatalogTimeout` | `01:00:00` / `00:00:15` | кэш каталога моделей; таймаут запросов каталога и health check |
| | `BaseUrl`, `AppTitle` | `https://openrouter.ai/api/v1/`, `CV Accelerator` | адрес API; имя приложения в статистике OpenRouter |
| `Serilog` | `MinimumLevel` | `Information` (`Debug` в Development) | успешные `GET` (поллинг) пишутся на уровне Debug |

Часто нужные переменные: `ASPNETCORE_URLS`, `OPENROUTER_API_KEY`, `Orca__ExecutablePath`, `Latex__Tectonic__ExecutablePath`,
`Latex__Tectonic__CacheDirectory`, `Workspace__Root`, `Jobs__MaxConcurrency`, `Pipeline__Steps__0`, `Applications__DatabasePath`.

### API в WSL, Orca на Windows

API вызывает Windows-`orca.exe` через interop WSL. Папка воркеров должна лежать на диске Windows (`/mnt/<диск>/…`):
Orca и агент получают её Windows-путь (`D:\…`), API читает и пишет по `/mnt/d/…`.

```bash
# В WSL, при запущенной Orca: регистрирует папку в Orca по Windows-пути и печатает строки для .env.
# orca.exe скрипт находит сам (%LOCALAPPDATA%\Programs\orca\...), если `orca` нет в PATH; папка по умолчанию —
# %USERPROFILE%\.cv-accelerator\orca-workspace. Явно: ORCA_BIN=… или Orca__ExecutablePath / Orca__WorkspacePath в .env.
scripts/orca-setup-workspace.sh /mnt/d/cvacc-orca-workspace
```

Затем в `.env` (или в переменных окружения):

```
Orca__ExecutablePath=/mnt/c/Users/<user>/AppData/Local/Programs/orca/resources/bin/orca.exe
Orca__WorkspacePath=/mnt/d/cvacc-orca-workspace
Orca__WorkerPathStyle=Windows
```

Claude Code на Windows спрашивает, доверяете ли вы папке, и Orca этот диалог не пропускает: без доверия воркер
закрывается сразу после старта (`turn_start_unobserved`). Один раз в Windows-терминале выполните
`cd D:\cvacc-orca-workspace; claude`, выберите «Yes, I trust this folder» и выйдите (`/exit`).

### Офлайн-режим (без LLM)

```bash
Pipeline__Steps__0=copy-base-cv scripts/dev.sh
# или в production:
cd out/app && Pipeline__Steps__0=copy-base-cv ASPNETCORE_URLS=http://localhost:5080 dotnet CvAccelerator.Api.dll
```

Базовое CV без изменений проходит `render-latex` и `export-pdf`; провайдеры не вызываются (health checks `orca` и
`openrouter` при этом могут быть Unhealthy — на работу не влияет).

Без API и без адаптации — скомпилировать CV шаблоном из `templates/latex/` как есть (тот же рендер, Tectonic и
подгонка под одну страницу, что в `render-latex` + `export-pdf`):

```bash
dotnet run scripts/render-cv.cs                                  # samples/base-cv.json → out/render/base-cv/cv.pdf
dotnet run scripts/render-cv.cs -- my-cv.json --template default --out out/my --no-fit
```

`--no-fit` компилирует начальную вёрстку один раз, даже если она длиннее страницы. Рядом с `cv.pdf` остаются `cv.tex`
и `resume.cls` — их можно править и пересобирать вручную (`tectonic -X compile cv.tex`).
Шаблоны читаются с диска при каждом запуске, а изменения C#-кода бэкенда кэш `dotnet run` не замечает — после них
запустите один раз с `dotnet run --no-cache scripts/render-cv.cs`.

## Проверки

**Проект — прототип: автотестов нет, и писать их не нужно.** Изменения проверяются сборкой, линтером и ручным
прогоном приложения:

```bash
dotnet build backend/CvAccelerator.slnx                       # 0 warnings (TreatWarningsAsErrors)
(cd frontend && npm ci && npm run lint && npm run build)
scripts/smoke-api.sh [--model claude-sonnet-5-5]              # сквозной прогон против запущенного API, PDF → out/
scripts/smoke-api.sh --provider openrouter --model google/gemini-3.8-flash   # то же через OpenRouter
dotnet run scripts/check-pdf.cs -- out/<файл>.pdf --expect-pages 1 --expect-a4 --contains "Kafka"
```

Протокол Orca после обновления Orca проверяется `scripts/orca-spike.sh` ([docs/orca-integration.md](docs/orca-integration.md)).

## Устранение неполадок

| Симптом | Причина и что делать |
|---------|----------------------|
| `no_active_sender_terminal` в логе/деталях | `orca orchestration` вызван без своего терминала. Бэкенд сам создаёт терминал-координатор; если ошибка из своих скриптов — передавайте `--from <handle>`/`--terminal`. См. [orca-integration.md §2](docs/orca-integration.md) |
| Баннер «orca: Orca не запущена» / задача падает на `adapt` с «Orca не запущена или недоступна» | Запустите приложение Orca (`orca open`), проверьте `orca status --json` → `runtime.reachable: true` |
| «orca не найден» / «Не найден исполняемый файл Orca CLI» | Orca CLI не в `PATH` → задайте `Orca__ExecutablePath` (macOS: `/Applications/Orca.app/Contents/Resources/bin/orca`) |
| «Рабочая папка воркеров не настроена/не зарегистрирована» | `scripts/orca-setup-workspace.sh` |
| Шаг `adapt` долго «Агент работает: N мин» | Откройте вкладку воркера в Orca: агент мог ждать действия пользователя (диалог доверия, лимиты подписки). Задача остановится по `Orca:WorkerTimeout` (15 мин) с сообщением «Агент не завершил работу…»; «Агент ожидает действия пользователя в Orca» — то же, обнаруженное раньше. Не кликайте во вкладку воркера: Orca передаст терминал вам, и бэкенд оставит его открытым |
| «Агент завершил работу, не сообщив результат» | Обычно неверный id модели (Orca его не проверяет) или сбой агента; текст последнего ответа — в «Подробностях» |
| Баннер «openrouter: не задан API-ключ» / «Не задан API-ключ OpenRouter» на `adapt` | Задайте `OPENROUTER_API_KEY` в окружении процесса API и перезапустите его. Если OpenRouter не нужен — баннер можно игнорировать |
| «OpenRouter отклонил API-ключ (401)» / баннер «API-ключ недействителен» | Ключ отозван или с опечаткой — создайте новый на openrouter.ai/settings/keys |
| «Недостаточно кредитов OpenRouter (402)» | Пополните баланс или поднимите лимит ключа; остаток лимита ключа виден в `/health` |
| «Модели нет в каталоге OpenRouter» в UI / 400 «Модель … не найдена в каталоге OpenRouter» | Выберите id из подсказок (каталог обновляется раз в `OpenRouter:ModelsCacheDuration`) |
| «Ответ модели обрезан: достигнут лимит OpenRouter:MaxTokens» | Рассуждающие модели тратят токены на размышления — увеличьте `OpenRouter__MaxTokens` или выберите другую модель |
| «Ответ модели не является корректным JSON» / «В ответе модели нет файла adapted-cv.json» | Модель не следует формату ответа — выберите другую; ответ — в «Подробностях» |
| «Tectonic не смог скачать пакеты LaTeX» / «Кэш пакетов Tectonic пуст…» | Нет сети при холодном кэше или включён `OnlyCached` без прогрева — прогрейте кэш (раздел «Разовая настройка») |
| «Компиляция LaTeX не уложилась в 120 с» на первой задаче | Холодный кэш Tectonic: дождитесь окончания прогрева (лог «Tectonic package cache warmed up») или увеличьте `Latex__Tectonic__CompileTimeout` |
| «CV не помещается на одну страницу даже при минимальных параметрах вёрстки» | Сократите базовое CV (пункты опыта, навыки). Подгонка уменьшает интервалы, поля (до 0.3in) и шрифт (до 10pt) |
| `Failed to bind to address http://127.0.0.1:5080: address already in use` | Порт занят (часто — забытый процесс API): `lsof -nP -iTCP:5080 -sTCP:LISTEN`, остановите его или задайте другой `ASPNETCORE_URLS` (в dev ещё и proxy в `frontend/vite.config.ts`) |
| Production не стартует: «Orca:Agents: the agent catalog is empty», «WebRootPath was not found» | Запуск не из `out/app` — см. «Запуск» |
| API не стартует: `Failed to connect to …:5433` / `password authentication failed for user "cv_accelerator"` | Не запущен контейнер `postgres` (`docker compose up -d postgres`) или не передан пароль: `POSTGRES_PASSWORD` в `.env` (dev-скрипты читают его сами) либо `PGPASSWORD` / `Applications__ConnectionString` с `Password=…` |

## Docker

Два контейнера: `cv-accelerator` (UI и API в одном процессе, как `out/app`) и `postgres` (PostgreSQL 18, история
подач, CV, достижения, промпты). **Orca в контейнере отключена** (`Orca__Enabled=false`): единственный провайдер — OpenRouter, ему нужен
только `OPENROUTER_API_KEY`. Без ключа работает офлайн-режим.

```bash
cp -n .env.example .env                          # впишите OPENROUTER_API_KEY и POSTGRES_PASSWORD; .env — в .gitignore
docker compose up -d --build                     # откройте http://localhost:5080
docker compose logs -f                           # логи (Serilog, консоль)
```

PostgreSQL опубликован на всех интерфейсах хоста, порт `5433` (другой — `POSTGRES_PORT=…` в `.env`):

```bash
psql "host=<хост> port=5433 dbname=cv_accelerator user=cv_accelerator"   # пароль — POSTGRES_PASSWORD
```

Порт открыт наружу — пароль должен быть надёжным; при необходимости ограничьте доступ файрволом или замените
`"${POSTGRES_PORT:-5433}:5432"` на `"127.0.0.1:…"`. Данные PostgreSQL — volume `pgdata`.

Или без compose (PostgreSQL — свой):

```bash
docker build -t cv-accelerator .
docker run -d -p 5080:8080 -e OPENROUTER_API_KEY=sk-or-v1-... -v cv-accelerator-data:/data \
  -e 'Applications__ConnectionString=Host=<хост>;Port=5432;Database=cv_accelerator;Username=cv_accelerator;Password=…' \
  cv-accelerator
```

Что внутри (`Dockerfile`):

- Сборка — та же, что `scripts/build.sh`: `npm ci && npm run build` (frontend → `wwwroot`) и `dotnet publish` API.
  Образ — `mcr.microsoft.com/dotnet/aspnet:10.0`, пользователь `app`, порт `8080`, `WORKDIR /app` (content root).
- Tectonic 0.17 — статическая сборка из релизов GitHub под архитектуру образа (`amd64`/`arm64`). Для сервера с
  другой архитектурой: `docker build --platform linux/amd64 …`.
- Кэш пакетов Tectonic прогревается при сборке образа: `scripts/render-cv.cs` компилирует `samples/base-cv.json`
  настоящим шаблоном (`/opt/tectonic-cache`, `Latex__Tectonic__CacheDirectory`). Первая задача не качает ~42 МБ, а
  компиляция работает и без доступа в сеть; `OnlyCached` выключен, так что недостающий пакет докачается.
- Данные — в PostgreSQL (`Applications__ConnectionString`): история подач, базовое CV, достижения, промпты. Volume
  `/data` — `/data/applications.db` при `Applications__Database=Sqlite` и прежние файлы промптов `/data/prompts`
  (переносятся в БД при старте). При bind mount папка хоста должна быть доступна на запись UID 1654 (пользователь
  `app`).
- Временные папки задач — `/tmp/cv-accelerator/jobs` внутри контейнера, задачи и PDF живут в памяти процесса
  (`Jobs:Ttl`) и не переживают перезапуск.

Остальная конфигурация — переменными окружения, как обычно (`-e Jobs__MaxConcurrency=2`, `-e OpenRouter__DefaultModel=…`,
офлайн-режим `-e Pipeline__Steps__0=copy-base-cv`). `/health` в контейнере проверяет `openrouter` и `tectonic`.

## Структура репозитория

```
backend/                     .NET 10: CvAccelerator.slnx, src/ (Api, Core, Adaptation, Llm.Orca, Llm.OpenRouter,
                             Rendering.Latex, Export.Pdf, Infrastructure)
frontend/                    Vite + React + TypeScript (сборка → backend/src/CvAccelerator.Api/wwwroot)
Dockerfile                   образ UI + API без Orca (раздел «Docker»)
docker-compose.yml           образ (порт 5080, volume /data) + PostgreSQL (порт 5433); ключ и пароль из .env
templates/latex/default/     LaTeX-шаблон CV: cv.tex.scriban + resume.cls (README внутри)
samples/                     base-cv.json, vacancy-example.txt
scripts/                     dev.sh, serve-dev.sh, build.sh, smoke-api.sh, check-pdf.cs, render-cv.cs,
                             orca-setup-workspace.sh, orca-spike.sh
cv_template/                 эталонный LaTeX-шаблон пользователя (исходник для templates/)
docs/
  architecture.md            архитектура (as built)
  orca-integration.md        протокол работы с Orca CLI; orca-fixtures/ — ответы Orca
  e2e-report.md              сквозная проверка (часть 8); e2e/ — доказательства
  plan/                      план реализации по частям и журнал PROGRESS.md
```
