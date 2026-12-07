# 08. HTTP API

REST + JSON поверх ASP.NET Core Minimal API; UI использует только эти эндпоинты. Контракт (пути, поля, коды,
тексты `detail`) — **публичный**: новая реализация должна быть совместима, иначе потребуется синхронная правка UI.
Примеры запросов — `backend/src/CvAccelerator.Api/CvAccelerator.Api.http`.

---

<a id="F88"></a>
## F88. Общие соглашения API

- JSON: имена свойств **camelCase**, enum — **строками** (`"Succeeded"`), даты — ISO-8601 UTC.
- Ошибки — **ProblemDetails** (`{ type?, title?, status, detail, traceId? }`), `detail` — по-русски:
  - `BadRequestException` (валидация эндпоинтов) → 400 с её сообщением;
  - некорректный JSON тела → 400 «Некорректный JSON в теле запроса: <сообщение парсера с путём/позицией>»;
    иные ошибки биндинга (нет тела и т.п.) → «Некорректный запрос: <msg>» (поведение одинаково во всех окружениях);
  - прочее → 500 «Внутренняя ошибка сервера» (с логом Error).
- Неизвестный путь под `/api/**` → 404 ProblemDetails «Ресурс API не найден» (никогда не `index.html`).
- Статические файлы SPA из `wwwroot` (`index.html` по умолчанию); любой другой путь → fallback на `index.html`.
- Status code pages включены (пустые ответы с кодом получают тело).
- Файлы отдаются с явным `Content-Disposition` (`inline`/`attachment`, `filename*` для Unicode).
- Аутентификации нет (однопользовательское локальное приложение).

---

<a id="F89"></a>
## F89. `GET /api/providers` — провайдеры LLM

`200 [ { id, displayName, defaultModelId: string|null, agents: [ { id, displayName, models: string[] } ] | null } ]`
в порядке регистрации ([F45](03-adaptation.md#F45)). `agents: null` — провайдер без агентов. `orcaAgentId` наружу не отдаётся.

---

<a id="F90"></a>
## F90. `GET /api/providers/{id}/models` — каталог моделей

`200 [ { id, name, contextLength, promptPrice, completionPrice } ]` (цены — $ за 1M токенов, `null` — неизвестно);
у провайдера с агентами — `[]`. Нет провайдера → 404 «Провайдер не найден». Каталог недоступен → 502 с сообщением.

---

<a id="F91"></a>
## F91. `POST /api/jobs` — создать задачу

**Тело:**
```json
{ "vacancyText": "string?", "baseCv": {…} | "json-string", "providerId": "string", "agentId": "string?",
  "modelId": "string", "review": false, "companyName": "string?", "vacancyUrl": "string?",
  "extraPrompt": "string?",
  "invention": { "skills": false, "metrics": false, "achievements": false }, "onePage": true,
  "selectSkills": false,
  "skills": { "keywords": { "role": "string?", "requiredSkills": [], "preferredSkills": [], "keywords": [],
                            "inCv": [ { "term": "string", "evidence": "string" } ] },
              "selected": [], "excluded": [] } }
```
`skills` (необязательно) — перегенерация с изменённым выбором: термины прошлой задачи (`jobKeywords` из
[F97](#F97)) и выбор среди них, как в [F96a](#F96a). Задача не извлекает навыки и не останавливается на выбор.
`skills.keywords.inCv` (необязательно) — отметки «есть в CV» прошлой задачи: переносятся в новую задачу без повторного
сопоставления с CV; отметки к терминам не из `keywords`, с пустыми или небезопасными строками и повторы отбрасываются
(не 400).
400 — нет `vacancyText`, нет `skills.keywords`/`skills.selected`, нет терминов, навык не из `keywords`, навык и выбран,
и исключён.
`selectSkills` (по умолчанию `false`) — пауза после извлечения навыков вакансии до `POST /api/jobs/{id}/skills`
([F96a](#F96a)). Неизвестные поля (например, `achievements` от старого клиента) игнорируются.
**Ответ:** `202 { "jobId": "<32 hex>" }`, `Location: /api/jobs/{id}`.
**Ошибки:** 400 — провайдер/агент/модель ([F45](03-adaptation.md#F45)), `baseCv` (обязательно / тип / разбор), длины
(`companyName` ≤ 200, `vacancyUrl` ≤ 1000, `extraPrompt` ≤ 4000 — «<field>: не длиннее N символов»); 503 — очередь полна.
Логика — [F18](02-pipeline-jobs.md#F18).

---

<a id="F92"></a>
## F92. `GET /api/jobs/{id}` — состояние задачи (поллинг)

`200 JobDto`, нет задачи / истекла / некорректный id → 404 «Задача не найдена».
```
JobDto {
  id, status: Queued|Running|AwaitingSkills|AwaitingReview|Succeeded|Failed|Cancelled,
  providerId, agentId, modelId, companyName, vacancyUrl, onePage,
  invention: { skills, metrics, achievements },   // политика выдумывания задачи (всё false, если не задана)
  createdAt, startedAt, finishedAt, currentStep,
  steps: [ { name, status: Pending|Running|Succeeded|Failed, startedAt, finishedAt, message,
             artifactUrl,            // "/api/jobs/{id}/steps/{escaped step}/artifact" если ArtifactFileName есть
             artifactFileName, summary } ],
  error: { step, message, details } | null,
  pdfUrl,                            // "/api/jobs/{id}/pdf" только при Succeeded
  fileName,                          // только при Succeeded
  reviewUrl,                         // "/api/jobs/{id}/review" только когда CanReview (F23)
  applicationId,                     // после «Отправлено»
  refinementPrompt,                  // пока агент дорабатывает CV
  atsScore: AtsScoreDto | null,
  cvLength: number | null,           // видимые символы CV на ревью, затем подтверждённого (F39b); null — старая задача
  cvLengthLimit: number | null,      // лимит Adaptation:Compress:MaxChars; null при onePage=false и у старых задач
  jobKeywords: { role, requiredSkills[], preferredSkills[], keywords[], inCv: [ { term, evidence } ] } | null,
                                     // извлечённые навыки вакансии; в AwaitingSkills — то, из чего выбирают;
                                     // inCv — навыки, найденные в базовом CV, с цитатой (F35); [] без отметок
  skillSelection: { selected[], unselected[], unselectedAllowed, excluded[] } | null,
                                     // выбор пользователя; null — задача без выбора
  skillViolations: [ { term, path } ] | null }
                                     // запрещённые (исключённые; неотмеченные при
                                     // unselectedAllowed=false) навыки в тексте CV (path — JSON-путь поля, напр.
                                     // "work[0].highlights[1]"); null — без выбора, [] — нарушений нет
```
`cvLength`/`cvLengthLimit` пишутся в снимок, когда CV попадает на ревью (после пайплайна и после доработки агентом),
при возобновлении с подтверждённым CV и при успешном завершении. `skillViolations` — там же
([F37a](03-adaptation.md#F37a)); сохраняется с завершённой задачей и показывается после перезапуска.

---

<a id="F93"></a>
## F93. `GET /api/jobs/{id}/pdf[?download=1|true]`

- 404 — нет задачи; `Failed` → 409 с `error.message` (или «Задача завершилась с ошибкой»); `Queued/Running` → 409
  «Задача ещё выполняется» (так же для `AwaitingSkills`); PDF нет → 404.
- `200 application/pdf`, `Content-Disposition: inline` (или `attachment` при `download=1|true`, регистр не важен),
  имя — `PdfFileName` (по умолчанию `cv.pdf`).
- Замечание: в `AwaitingReview` после переоткрытия успешной задачи отдаётся прежний PDF.

---

<a id="F94"></a>
## F94. `GET /api/jobs/{id}/steps/{step}/artifact`

Результат шага как `attachment` ([F28](02-pipeline-jobs.md#F28)): JSON CV / `.tex` / `.pdf`. 404 «Задача не найдена»
или «Результат шага недоступен» (шага нет среди видимых, у шага нет `artifactFileName`, файл не сохранён).

---

<a id="F95"></a>
## F95. `GET /api/jobs/{id}/review`

`200 { baseCv: string, proposedCv: string }` — оба сериализованы **одинаково** ([F2](01-domain-model.md#F2)), чтобы
построчный diff показывал только смысловые изменения. Для `Succeeded` `proposedCv` = итоговое CV, иначе — предложенное.
404 — нет задачи/данных; 409 «Задача не ожидает проверки» — `!CanReview`.

---

<a id="F96"></a>
## F96. `POST /api/jobs/{id}/approve`

Тело `{ cv: {…} | "json-string" }` → `202 { jobId }`. 400 — некорректное CV (задача ждёт дальше); 404; 409 «Задача
не ожидает проверки» (в т.ч. конкурентное повторное подтверждение); 503 — очередь полна (задача остаётся в
`AwaitingReview`). Для `Succeeded` (не отправленной) — повторное открытие ревью и пересборка PDF. Логика — [F23](02-pipeline-jobs.md#F23).

---

<a id="F96a"></a>
## F96a. `POST /api/jobs/{id}/skills` — подтвердить выбор навыков

Тело `{ "selected": ["Terraform", "Kafka"], "excluded": ["Kubernetes"] }` — отмеченные и исключённые навыки из
`jobKeywords` (без учёта регистра); остальные извлечённые считаются неотмеченными. `excluded` необязателен; пустые
массивы допустимы. Исключённый навык не должен попасть в CV при любом `invention.skills`.
- `202 { jobId }` — задача поставлена в очередь и продолжится с `adapt`;
- 400 — `selected` отсутствует или содержит навык, которого нет среди извлечённых («selected: можно выбрать только
  навыки, извлечённые из вакансии»); `excluded` содержит неизвлечённый навык или навык из `selected` (400 с
  префиксом `excluded:`); задача продолжает ждать;
- 404 — нет задачи;
- 409 «Задача не ожидает выбора навыков» — статус не `AwaitingSkills` (в т.ч. повторное подтверждение);
- 503 — очередь полна (задача остаётся в `AwaitingSkills`).

`unselectedAllowed` фиксируется в момент подтверждения из `invention.skills` задачи. Логика —
[F23a](02-pipeline-jobs.md#F23a).

---

<a id="F97"></a>
## F97. `POST /api/jobs/{id}/refine`

Тело `{ cv, instructions }` → `202`. 400 — пустое описание («instructions: опишите правки для агента»), > 4000,
некорректное CV; 404; 409; 503. Логика — [F24](02-pipeline-jobs.md#F24).

---

<a id="F97a"></a>
## F97a. `POST /api/cv/length` — длина CV в видимых символах

Тело `{ cv: {…} | "json-string" }` → `200 { length }` — `CvTextLength.Count` ([F39b](03-adaptation.md#F39b)), тот же
подсчёт, что у лимита одной страницы. Без состояния, задача не нужна. 400 — `cv` нет, не объект/строка, строка с
некорректным JSON или тело не JSON. Используется счётчиком длины на шаге проверки ([F114a](09-frontend.md#F114a)).

---

<a id="F98"></a>
## F98. `POST /api/jobs/{id}/cancel`

Тело `{}` → `202 { jobId }` (в т.ч. повторно; задачи в `AwaitingSkills` и `AwaitingReview` отменяются сразу). 404;
409 «Задача уже завершена» для `Succeeded/Failed`.
Логика — [F26](02-pipeline-jobs.md#F26).

---

<a id="F99"></a>
## F99. `POST /api/applications` — «Отправлено»

Тело `{ jobId, comment?, fallback? }`; `fallback` — что браузер знает о задаче: `{ companyName, vacancyUrl,
vacancyText, providerId, agentId, modelId, adaptedAt, pdfFileName, pdfBase64, atsScore }` (PDF — тот, что браузер
скачал для предпросмотра; фронтенд шлёт `fallback` всегда).
1. `jobId` не GUID → 400 «jobId: ожидается идентификатор задачи». `comment` обрезается; > 4000 → 400 «comment: не длиннее 4000 символов».
2. Нет задачи/запроса и есть `fallback` → запись из него: CV JSON = NULL, PDF из `pdfBase64` (нет → NULL; не base64 →
   400), `AdaptedAt = adaptedAt ?? now`, `PdfFileName ?? "cv.pdf"`; без `providerId`/`modelId` → 400; дубликат → 409;
   `201 { id }`. Нет задачи/запроса без `fallback` → 404 «Задача не найдена». `Status ≠ Succeeded` → 409 «CV ещё не готово: задача не завершилась
   успешно». `ApplicationId` задан → 409 «Эта задача уже отмечена как отправленная».
3. Нет PDF или итогового CV → 404.
4. Запись: `JobId`, компания, ссылка, текст вакансии, провайдер/агент/модель — **из запроса задачи**;
   `AdaptedAt = FinishedAt ?? now`; `SubmittedAt = now`; `PdfFileName ?? "cv.pdf"`; итоговое CV (канонически), PDF,
   комментарий (пустой → NULL), `AtsScore` задачи. Дубликат в БД → 409.
5. В снимке задачи `ApplicationId = id`.
6. `201 { id }`, `Location: /api/applications/{id}`.

---

<a id="F100"></a>
## F100. `GET /api/applications` — история

`200 ApplicationDto[]` в порядке [F82](07-persistence.md#F82) (избранные, затем новые сверху).
```
ApplicationDto { id, jobId, companyName, vacancyUrl, providerId, agentId, modelId, adaptedAt, submittedAt,
                 pdfFileName, pdfUrl: "/api/applications/{id}/pdf" | null, cvUrl: "/api/applications/{id}/cv" | null,
                 vacancyText: null (в списке), comment, color, isFavorite, isRejected, isAnswered, isIgnored, atsScore }
```

---

<a id="F101"></a>
## F101. `GET /api/applications/export` — CSV

- `attachment; filename="applications-YYYY-MM-DD.csv"` (дата — локальная серверная), `text/csv; charset=utf-8`,
  **UTF-8 с BOM** (для Excel/кириллицы).
- RFC 4180: разделитель `,`, строки `CRLF`, поле с `,` `"` `CR` `LF` — в кавычках с удвоением кавычек.
- Порядок строк — как в списке. Даты — локальная зона сервера, формат `yyyy-MM-dd HH:mm`.
- Колонки: `Дата подачи, CV адаптировано, Компания, Вакансия, Провайдер, Агент, Модель, PDF, Избранное, Отказ,
  Ответили, Проигнорировали, Цвет, Комментарий, ATS score, ATS score базового CV, Текст вакансии`.
  Флаги — `да` или пусто; score — `0.0` (InvariantCulture) или пусто.

---

<a id="F102"></a>
## F102. `GET /api/applications/{id}`, `/pdf`, `/cv`

- `/{id}` → `200 ApplicationDto` **с** `vacancyText`; 404 «Запись истории не найдена».
- `/{id}/pdf[?download=1|true]` → PDF `inline`/`attachment` с именем `pdfFileName`; 404.
- `/{id}/cv` → итоговое CV `application/json`, `attachment`, имя = `pdfFileName` с расширением `.json`; 404.
- `PUT /{id}/pdf?fileName=` — тело: PDF (`application/pdf`, ≤ 20 МБ, начинается с `%PDF-`, иначе 400) заменяет PDF
  записи; `pdfFileName` = имя файла без пути (без `.pdf` — дописывается; пустое/> 255 — `cv.pdf`). `200 ApplicationDto` / 404.
- `PUT /{id}/cv` — тело: CV JSON (≤ 2 МБ, должен разбираться как CV, иначе 400 с ошибкой разбора) заменяет итоговое CV
  записи (сохраняется канонически). `200 ApplicationDto` / 404.

---

<a id="F103"></a>
## F103. `PATCH /api/applications/{id}` — пометки

Тело `{ comment?, color?, isFavorite?, isRejected?, isAnswered? }`: отсутствующее (`null`) — не менять; `""` очищает
`comment`/`color`. `comment` обрезается, ≤ 4000; `color` ∈ `red|orange|yellow|green|blue|purple|""`, иначе 400
«color: ожидается одно из red, orange, yellow, green, blue, purple или пустая строка». `isAnswered=true` или
`isRejected=true` снимает `isIgnored`. `200 ApplicationDto` (без `vacancyText`) / 404. `isIgnored` напрямую не задаётся.

---

<a id="F104"></a>
## F104. `DELETE /api/applications/{id}`

`204` / `404 «Запись истории не найдена»`.

---

<a id="F105"></a>
## F105. Промпты: `/api/prompts`

- `GET /api/prompts` → `PromptDto[]` (порядок [F37](03-adaptation.md#F37)).
- `GET /api/prompts/{id}` → `PromptDto` / 404 «Промпт не найден».
- `PUT /api/prompts/{id}` `{ text }` → пустой/пробелы → 400 «text: промпт не может быть пустым»; > 100 000 → 400;
  иначе сохранить (равный встроенному = сброс) → `200 PromptDto` / 404.
- `POST /api/prompts/{id}/reset` → `200 PromptDto` (встроенный) / 404.
```
PromptDto { id, title, description, text, defaultText, isCustomized, version,
            placeholders: [ { name, value, description } ] }
```

---

<a id="F106"></a>
## F106. Профиль кандидата: `/api/profile`

- `GET` → `200 { baseCv: string|null }` (`baseCv` — как ввёл пользователь, `null` пока не сохранено).
- `PUT /base-cv` `{ text }` → `null` → 400 «text: поле обязательно»; > 100 000 → 400; не парсится ([F2](01-domain-model.md#F2))
  → 400 «text: <msg>»; сохраняется **исходный текст** (не нормализуется) → `200` профиль.

---

<a id="F107"></a>
## F107. Источники: `/api/sources`

- `GET` → `200 SourceDto[]` (`{ id, name, lastCheckedOn: "yyyy-MM-dd"|null, comment }`) в порядке пользователя.
- `POST` `{ name, lastCheckedOn?, comment? }` → `201 SourceDto`, `Location: /api/sources/{id}`.
- `PUT /{id}` — то же тело, **заменяет запись целиком** (отсутствующие дата/комментарий очищаются) → `200` / 404 «Источник не найден».
- `PUT /order` `{ ids }` → нет `ids` → 400 «ids: укажите порядок источников»; повторы → 400 «ids: источники не должны
  повторяться»; набор ≠ существующим → 409 «Список источников изменился, порядок не сохранён» (порядок не меняется);
  иначе `200 SourceDto[]` в новом порядке.
- `DELETE /{id}` → `204` / 404.
- Валидация: `name` обрезается, пусто → 400 «name: укажите источник», > 2000 → 400; `comment` обрезается, > 4000 → 400,
  пустой → `null`.

---

<a id="F108"></a>
## F108. `GET /health`

`{ status: Healthy|Degraded|Unhealthy, checks: [ { name, status, description, durationMs } ] }`; 503 при Unhealthy
(тело то же). `description` — описание проверки или сообщение исключения. Проверки: `orca` (если включена,
[F58](04-llm-providers.md#F58)), `openrouter` ([F50](04-llm-providers.md#F50)), `tectonic` ([F72](05-rendering-pdf.md#F72)).
Состав — [F144](10-configuration-ops.md#F144).
