# 04. Провайдеры LLM: OpenRouter и Orca

Два реализованных провайдера контракта [F44](03-adaptation.md#F44). Оба работают с **одним и тем же файловым
промптом**; отличаются транспортом.

| | `openrouter` | `orca` |
|---|---|---|
| Транспорт | HTTP `POST chat/completions` | Orca CLI → supervised-воркер Claude Code (реальные файлы) |
| Агенты | нет (`agents: null`), модель из каталога | есть (конфиг `Orca:Agents`) |
| Где работает | везде, в т.ч. Docker | только рядом с запущенным desktop-приложением Orca; в Docker выключен |
| Время | обычно один запрос, быстрее | 30–60 с (sonnet/opus), 2–3 мин (haiku) |

Текущая реализация: `backend/src/CvAccelerator.Llm.OpenRouter/`, `backend/src/CvAccelerator.Llm.Orca/`.
Протокол Orca (argv, JSON-пути, фикстуры ответов) — нормативный документ [`docs/orca-integration.md`](../orca-integration.md)
и `docs/orca-fixtures/`; **сохранить при переписывании**.

---

<a id="F46"></a>
## F46. OpenRouter: построение запроса

1. Нет API-ключа → ошибка «Не задан API-ключ OpenRouter: задайте переменную окружения OPENROUTER_API_KEY (или
   OpenRouter__ApiKey) и перезапустите сервис».
2. Дедлайн = `request.Timeout ?? OpenRouter:RequestTimeout` (5 мин).
3. `POST {BaseUrl}chat/completions`, `Authorization: Bearer <key>`, заголовок `X-OpenRouter-Title: <AppTitle>` (если
   задан), тело — строкой с `Content-Length` (не chunked). HTTP-клиент без собственного таймаута.
4. Тело:
   ```json
   { "model": "<modelId>",
     "messages": [ { "role": "system", "content": "<system>" }, { "role": "user", "content": "<user>" } ],
     "max_tokens": <OpenRouter:MaxTokens>,
     "response_format": { "type": "json_object" },
     "plugins": [ { "id": "response-healing" } ] }      // только если OpenRouter:ResponseHealing
   ```
5. **System message** (перевод файлового протокола в чат):
   ```
   You work through an API, without a file system or a shell: do not try to read or write files or run commands, and skip any step of the instructions that needs them (just make sure the JSON you return is valid).
   The input files mentioned in the instructions are given in the user message, each inside <file name="..."> ... </file>.
   Writing a file means returning its content: reply with ONE JSON object and nothing else, whose keys are the names of the files to write:
   - "<OutputFileName>": the file content as a JSON value (an object, not a string)   ← для *.json
   - "<SummaryFileName>": the file content as a string                                 ← для прочих
   ```
6. **User message**: промпт, затем каждое вложение `\n\n<file name="<name>">\n<content>\n</file>`.

---

<a id="F47"></a>
## F47. OpenRouter: разбор ответа и ошибки

**HTTP ≠ 200** → ошибка с `Details` = начало тела (≤ 4000), детали из `error.message` тела (или имя статуса):
| Код | Сообщение |
|---|---|
| 400 | «OpenRouter отклонил запрос (400): <detail>» |
| 401 | «OpenRouter отклонил API-ключ (401): проверьте OPENROUTER_API_KEY» |
| 402 | «Недостаточно кредитов OpenRouter (402): <detail>» |
| 403 | «OpenRouter запретил запрос (403): <detail>» |
| 408 | «OpenRouter прервал запрос по таймауту (408): <detail>» |
| 429 | «Превышен лимит запросов OpenRouter (429): повторите позже. <detail>» |
| 502/503 | «Модель '<model>' сейчас недоступна в OpenRouter (<code>): <detail>» |
| прочие | «OpenRouter вернул ошибку <code>: <detail>» |

Таймаут → «OpenRouter не ответил за <N мин | N с>; задача остановлена». Сетевая ошибка → «Не удалось связаться с OpenRouter: <msg>».

**HTTP 200:**
1. Тело не JSON → «OpenRouter вернул ответ не в формате JSON».
2. `error` в корне или в `choices[0]` (ошибка во время генерации) → «Модель вернула ошибку: <message>».
3. Лог: модель, upstream-провайдер, `finish_reason`, токены prompt/completion, `usage.cost`, длительность.
4. `finish_reason == "length"` → «Ответ модели обрезан: достигнут лимит OpenRouter:MaxTokens (<N>). Увеличьте лимит или выберите другую модель».
5. Пустой `choices[0].message.content` → «Модель вернула пустой ответ».
6. Из content взять подстроку от первой `{` до последней `}` (текст вокруг, например ограда, игнорируется) и
   разобрать как JSON-объект; ошибка → «Ответ модели не является корректным JSON: <msg>»; нет объекта → «Ответ модели не является JSON-объектом с файлами».
7. Ключ `<OutputFileName>` обязателен → иначе «В ответе модели нет файла <name>». Значение-строка берётся как есть,
   значение-JSON сериализуется с отступами (без экранирования не-ASCII).
8. `<SummaryFileName>` — необязателен, обрезается; пусто → `Summary=null`.

---

<a id="F48"></a>
## F48. OpenRouter: прогресс

Сразу — «Запрос отправлен в OpenRouter»; далее раз в минуту — «Модель отвечает: N мин» (округление минут). Стоимость
запроса — только в логе.

---

<a id="F49"></a>
## F49. OpenRouter: каталог моделей

- Источник — публичный `GET {BaseUrl}models` (без ключа), дедлайн `CatalogTimeout` (15 с).
- Фильтр: непустой `id`, **не** оканчивается на `:batch`, `architecture.output_modalities` содержит `text`,
  `supported_parameters` содержит `response_format`. Сортировка по `id` (ordinal).
- Поля: `id, name, context_length`, цены `pricing.prompt/completion` (строки, $ за токен) → $ за 1M токенов,
  округление до 4 знаков; отрицательная цена (переменная) → `null`.
- Кэш на `ModelsCacheDuration` (1 ч), загрузка под блокировкой (одна одновременно). Ошибка перезагрузки при наличии
  старого списка → warning, отдать старый; без старого → ошибка («Каталог моделей OpenRouter не ответил вовремя» /
  «Не удалось загрузить каталог моделей OpenRouter: <msg>»).
- `DefaultModelId` = `OpenRouter:DefaultModel` (пусто → `null`, UI берёт первую модель).

---

<a id="F50"></a>
## F50. OpenRouter: health check `openrouter`

- Нет ключа → Unhealthy «не задан API-ключ: задайте OPENROUTER_API_KEY (или OpenRouter__ApiKey) и перезапустите сервис».
- `GET key` с ключом, дедлайн `CatalogTimeout`: 401 → Unhealthy «API-ключ недействителен (401): проверьте OPENROUTER_API_KEY»;
  иной не-2xx → Unhealthy «ответ <code>: <error.message | reason>»; таймаут → «OpenRouter не ответил вовремя»;
  сеть/JSON → «OpenRouter недоступен: <msg>».
- OK → Healthy «OpenRouter, ключ «<data.label>», остаток лимита ключа $<limit_remaining>» (или «без лимита на ключе»).

---

<a id="F51"></a>
## F51. OpenRouter: конфигурация

Секция `OpenRouter`: `BaseUrl` (`https://openrouter.ai/api/v1/`, слэш в конце добавляется), `ApiKey` (пусто → env
`OPENROUTER_API_KEY`; обрезается; **не хранить в appsettings/git**), `DefaultModel` (`anthropic/claude-sonnet-5.5`),
`RequestTimeout` (5 мин), `MaxTokens` (16000; также ограничивает резерв кредитов), `ResponseHealing` (true),
`ModelsCacheDuration` (1 ч), `CatalogTimeout` (15 с), `AppTitle` («CV Accelerator»).
Валидация при старте: `BaseUrl` — абсолютный http(s); `MaxTokens > 0`; таймауты/длительности > 0. Отсутствие ключа
на старт не влияет (видно в health и при запуске задачи). Провайдер регистрируется всегда.

---

<a id="F52"></a>
## F52. Orca: каталог агентов и конфигурация

Секция `Orca` (`Orca:Enabled=false` → ни провайдер, ни его health check не регистрируются — так в Docker).

| Ключ | По умолчанию | Смысл |
|---|---|---|
| `ExecutablePath` | `orca` | Orca CLI (имя в PATH или путь) |
| `WorkspacePath` | `~/.cv-accelerator/orca-workspace` | папка воркеров, зарегистрированная в Orca ([F60](#F60)) |
| `WorktreeSelector` | `""` → `path:<WorkspacePath в виде пути воркера>` | значение `--worktree` |
| `WorkerPathStyle` | `Native` | `Windows`: API в WSL, Orca на Windows ([F59](#F59)) |
| `JobsDirectory` | `jobs` | подпапка папок обмена (относительная, без `.`/`..`) |
| `CommandTimeout` | 1 мин | таймаут процесса обычной команды |
| `WorkerStartTimeout` | 3 мин | `worker-start --timeout-ms`; процессу +30 с |
| `WorkerTimeout` | 15 мин | общий дедлайн результата воркера |
| `WaitSlice` | 1 мин | `--timeout-ms` одного `check --wait`; процессу + `CommandTimeout` |
| `IdleRecheckSlice` | 10 с | короткое ожидание после первого признака «ход завершён без отчёта» |
| `CleanupTimeout` | 30 с | бюджет уборки (свой токен) |
| `CoordinatorTitle` | `CV Accelerator` | заголовок терминала-координатора `<title> <jobId>` |
| `RemoveEnvironmentPrefixes` | `["ORCA_"]` | переменные окружения, удаляемые для дочерних `orca` |
| `KeepExchangeDirectories` | false | не удалять папки обмена (отладка) |
| `Agents[]` | `{ id: "claude-code", displayName: "Claude Code", orcaAgentId: "claude", models: ["claude-opus-5-5","claude-sonnet-5-5","claude-haiku-4-5-20251001"] }` | агенты для UI; `orcaAgentId` — значение `--agent` |

**Валидация при старте:** обязательны `ExecutablePath`, `WorkspacePath`, `CoordinatorTitle`; при `Windows` —
`WorkspacePath` под `/mnt/<диск>`; `JobsDirectory` относительный без `.`/`..`; префиксы непустые; все таймауты > 0;
`Agents` непуст («Orca:Agents: the agent catalog is empty.»), `Id` уникальны и непусты, `OrcaAgentId` непуст,
у каждого агента ≥ 1 непустой модели.

**Провайдер:** `Id=orca`, `DisplayName=Orca`, `Agents` из конфига (без `orcaAgentId`), `DefaultModelId=null`,
каталог моделей пуст. Хост получает `ShutdownTimeout ≥ CleanupTimeout + 10 с`, чтобы успеть убрать воркер.

---

<a id="F53"></a>
## F53. Orca: запуск воркера на задачу

1. Агент по `(AgentId, ModelId)` из каталога; нет → «Неизвестный агент '<a>' или модель '<m>': их нет в каталоге агентов (Orca:Agents).»
2. `correlation` = `CorrelationId` с заменой символов не из `[A-Za-z0-9-_]` на `-`, ≤ 64 (пусто → `job`).
   Папка обмена: `<WorkspacePath>/<JobsDirectory>/<correlation>-<8 hex случайных>`.
3. `orca status` → runtime недоступен → «Orca не запущена или недоступна. Запустите приложение Orca и повторите.»
4. Папка воркеров не существует → «Рабочая папка воркеров не настроена: <path>. Запустите scripts/orca-setup-workspace.sh».
5. Записать в папку обмена все вложения и `instructions.md` (= промпт), UTF-8 без BOM; удалить старые выходной файл и
   файл отчёта. Имена файлов должны быть «чистыми» (без путей).
6. `orca terminal create --worktree <sel> --title "<CoordinatorTitle> <correlation>"` → handle координатора `H`.
7. `orca orchestration run-create --objective "cv-accelerator <correlation>" --from H` → run id
   (поддерживаются оба формата ответа: `result.run.id` и `result.runId`).
8. `orca orchestration worker-start --spec <spec> --worktree <sel> --agent <orcaAgentId> --model <modelId> --run <run> --from H --timeout-ms <WorkerStartTimeout>`.
   Spec (данные остаются в файлах, в argv не попадают; пути — как их видит воркер):
   ```
   CV Accelerator job. Job folder (absolute path): <dir>
   Read <dir>/instructions.md and do exactly what it says. The only files you may write are <output> and the report <summary>; do not create or modify any other files.
   When finished, send worker_done exactly once: --outcome succeeded if the instructions were carried out, otherwise --outcome failed with the reason in --subject.
   ```
   (без файла отчёта: «The only file you may write is <output>; …»).
   `agent_unconfigured` → «Агент '<orcaAgentId>' не настроен в Orca». Успех — **только** exit 0 и `state == "ready"`;
   иначе «Не удалось запустить агента '<DisplayName>' (модель '<m>'): <failedStage|state>/<lastError|unknown>»
   (терминал, созданный неудачным стартом, освобождается через release).
9. Прогресс «Агент запущен»; ожидание [F54](#F54); результат [F55](#F55); уборка [F56](#F56) — всегда в `finally`.

---

<a id="F54"></a>
## F54. Orca: ожидание `worker_done`

Цикл до дедлайна `request.Timeout ?? WorkerTimeout`:
1. Срез ожидания = `WaitSlice`, но после первого «idle»-наблюдения — `min(WaitSlice, IdleRecheckSlice)`; не больше остатка.
2. `orca orchestration check --terminal H --run <run> [--ack <delivery>] --wait --types worker_done,escalation,question --timeout-ms <slice>`.
   Предыдущая доставка подтверждается `--ack` в следующем вызове (доставка — вся FIFO-очередь Run, повторяется до ack).
3. Есть сообщения → запомнить `deliveryId` для ack; разобрать (`payload` — JSON-строка или объект с `taskId, dispatchId, outcome`).
   «Наше» = `dispatchId` совпадает и (`taskId` совпадает или неизвестен):
   - `worker_done` наше → результат;
   - `escalation` наше или любой `question` → ошибка «Агент запросил помощь, а задача неинтерактивна: <subject|body>» (бэкенд не может ответить);
   - `heartbeat` — пропуск; прочее/чужое — debug-лог и пропуск.
4. Пусто: при первом пустом срезе — прогресс «Агент работает: N мин» (минуты с начала вызова).
   Затем `orca orchestration worker-show --dispatch <id>`:
   - `observation.agentWait` не null → «Агент ожидает действия пользователя в Orca; задача остановлена» (Details — raw agentWait);
   - `projection.liveness.verdict == "exited"` → «ход завершён без отчёта» (ниже);
   - `projection.stage.activity == "done"` и `projection.outcome == "in_progress"` **два раза подряд** (исключает
     гонку worker_done между check и show) → «ход завершён без отчёта».
   «Ход завершён без отчёта»: прочитать хвост транскрипта (`worker-read`, до stop) → «Агент завершил работу, не
   сообщив результат. Последний ответ агента: <≤300 символов | нет>» (Details — хвост транскрипта).
5. Дедлайн → хвост транскрипта → «Агент не завершил работу за <15 мин>; задача остановлена».

**Хвост транскрипта:** `worker-read --dispatch <id> --limit 20`; сообщения как `role: text` (текст блоков, имя
инструмента или вывод, пробелы схлопнуты), последние 5 по ≤ 400 символов, итог ≤ 2000 (обрезка слева с `…`);
отдельно — последний текст ассистента. Ошибка чтения — только warning.

---

<a id="F55"></a>
## F55. Orca: результат и отчёт

- `worker_done.outcome != "succeeded"` → «Агент сообщил о неудаче: <subject>» (Details — body).
- Нет выходного файла → «Агент завершил работу, но не создал файл <name>» (Details — subject/body).
- `Content` = содержимое выходного файла. `Summary` = файл отчёта, если существует и непуст, иначе тело `worker_done`; обрезка; пусто → `null`.

---

<a id="F56"></a>
## F56. Orca: уборка (всегда, со своим токеном `CleanupTimeout`)

1. Неподтверждённая доставка → `check --ack <delivery>`.
2. Есть dispatch: если не «settled» (не было `worker_done` и не провалился старт) → `worker-stop`; ответ
   `state == "stop_unknown"` (человек перехватил терминал воркера) → `worker-abandon` (оставить терминал
   пользователю, warning) и **без** release; иначе → `worker-release`.
3. `terminal close --terminal H --tab`.
4. Удалить папку обмена (если не `KeepExchangeDirectories`).
Каждый шаг уборки — try/catch с warning; при отмене задачи уборка выполняется, затем отмена пробрасывается.

---

<a id="F57"></a>
## F57. Orca CLI: обёртка процесса

- Каждый вызов: `orca <команда> <аргументы> --json`, аргументы списком (без shell-квотинга), таймаут процесса,
  окружение — текущее **минус** все переменные с префиксами `RemoveEnvironmentPrefixes` (наследованный
  `ORCA_TERMINAL_HANDLE` ломает `--from` ошибкой `consumer_fenced`).
- Ответ — конверт `{ ok, result | error{code, message, data} }`.
  - stdout не JSON → «Orca CLI: команда '<cmd>' завершилась ошибкой: код <N>, ответ не в формате JSON».
  - `ok: false`: `selector_not_found` → «Рабочая папка воркеров не зарегистрирована в Orca: запустите scripts/orca-setup-workspace.sh»;
    иначе «Orca CLI: команда '<cmd>' завершилась ошибкой: <message|code>» (код ошибки сохраняется).
  - exit ≠ 0 при `ok: true` → ошибка «… код <N>», кроме команд с `allowNonZeroExit` (`worker-start`, `worker-stop`).
  - процесс не стартовал → «Не найден исполняемый файл Orca CLI: '<path>'. Проверьте Orca:ExecutablePath.»
  - таймаут → «Orca CLI не ответил за <N> с (команда '<cmd>')».
- `Details` ошибок: `exit code`, stdout JSON (≤ 4000), последние 10 строк stderr (`check --wait` пишет keepalive в stderr).
- `status` никогда не бросает на `ok:false`/exit≠0 — это «недоступна»; `reachable = exit 0 && ok && result.runtime.reachable == true`, версия — `result.runtime.appVersion`.
- Команды: `status`, `terminal create|close|list`, `orchestration run-create|worker-start|check|worker-show|worker-read|worker-stop|worker-release|worker-abandon|worker-list`.

---

<a id="F58"></a>
## F58. Orca: health check `orca`

1. `status` не reachable → Unhealthy «Orca не запущена: запустите приложение Orca».
2. Папки воркеров нет → «Рабочая папка воркеров не настроена: запустите scripts/orca-setup-workspace.sh (<path>)».
3. `terminal list --worktree <sel>` (ничего не создаёт) → проверка селектора.
4. Healthy «Orca <appVersion>, рабочая папка <path>».
Ошибки: исполняемый файл не найден → «orca не найден: '<path>'. Установите Orca или проверьте Orca:ExecutablePath»;
`selector_not_found` → «… (селектор <sel> не найден в Orca)»; прочие → сообщение исключения.

---

<a id="F59"></a>
## F59. Orca: режим «API в WSL, Orca на Windows»

`WorkerPathStyle=Windows`: все пути, передаваемые Orca и агенту (селектор, spec), переводятся
`/mnt/<x>/a/b` → `X:\a\b`; путь вне `/mnt/<диск>` → ошибка. Папка воркеров должна лежать на диске Windows.
Разовая ручная операция: доверие папке в Claude Code на Windows (`cd D:\…; claude` → «Yes, I trust this folder»),
иначе воркер закрывается сразу (`turn_start_unobserved`).

---

<a id="F60"></a>
## F60. Orca: разовая настройка папки воркеров (скрипт)

`scripts/orca-setup-workspace.sh [DIR]` — идемпотентно: определяет `orca` (`$ORCA_BIN` > `Orca__ExecutablePath`
(env/.env) > PATH > в WSL `%LOCALAPPDATA%\Programs\orca\resources\bin\orca.exe`), папку (аргумент >
`$CVACC_ORCA_WORKSPACE` > `Orca__WorkspacePath` > дефолт); создаёт `CLAUDE.md` (роль воркера), `.claude/settings.json`
(deny-правила), `jobs/`, `.gitignore`; `git init`; регистрирует папку `orca repo add --path` (в WSL — Windows-путь);
печатает селектор и строки для `.env`. Повторный запуск перезаписывает `CLAUDE.md`/`settings.json` эталоном.
Сопутствующий инструмент проверки протокола после обновления Orca — `scripts/orca-spike.sh` (режимы
`success|fail|timeout|no-output|silent|cv`).
