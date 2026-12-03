# 01. Доменная модель

Модуль описывает данные, которыми оперирует вся система: CV, входной запрос задачи, состояние задачи и её шагов,
артефакты пайплайна, записи истории, источники и тексты пользователя. Всё здесь — «чистые» модели и функции без
ввода-вывода. Текущая реализация: `backend/src/CvAccelerator.Core/`.

Формат каждой функции: **Назначение → Поведение → Граничные случаи → Связи → Источник (as-is) → Критерии приёмки**.

---

<a id="F1"></a>
## F1. Модель CV (JSON Resume + расширения `meta`)

**Назначение.** Единственный формат CV во всей системе — [JSON Resume v1.0.0](https://jsonresume.org/schema).
Базовое CV, адаптированное, подтверждённое, итоговое — все в этой схеме.

**Поведение.**
- Корень — объект с необязательными разделами: `basics`, `work[]`, `volunteer[]`, `education[]`, `awards[]`,
  `certificates[]`, `publications[]`, `skills[]`, `languages[]`, `interests[]`, `references[]`, `projects[]`, `meta`.
- Поля разделов (все строки необязательны):
  - `basics`: `name, label, image, email, phone, url, summary, location{address, postalCode, city, countryCode, region}, profiles[]{network, username, url}`.
  - `work[]`: `name, location, description, position, url, startDate, endDate, summary, highlights[]`.
  - `volunteer[]`: `organization, position, url, startDate, endDate, summary, highlights[]`.
  - `education[]`: `institution, url, area, studyType, startDate, endDate, score, courses[]`.
  - `awards[]`: `title, date, awarder, summary`. `certificates[]`: `name, date, url, issuer`.
  - `publications[]`: `name, publisher, releaseDate, url, summary`.
  - `skills[]`: `name, level, keywords[]`. `languages[]`: `language, fluency`. `interests[]`: `name, keywords[]`.
  - `references[]`: `name, reference`.
  - `projects[]`: `name, description, highlights[], keywords[], startDate, endDate, url, roles[], entity, type`.
  - `meta`: `canonical, version, lastModified` + **расширения CV Accelerator**: `targetCompany`, `targetPosition`,
    `atsKeywords[]` (заполняет LLM; используются для метаданных PDF и имени файла).
- **Неизвестные поля на любом уровне сохраняются** (round-trip): у каждого объекта есть «extension data», которые
  десериализуются и сериализуются обратно без потерь (например `$schema`).

**Граничные случаи.** Любое поле может отсутствовать; пустые массивы допустимы. `null`-поля при сериализации
опускаются (см. [F2](#F2)).

**Связи.** Парсинг/сериализация — [F2](#F2); рендер — [F62](05-rendering-pdf.md#F62); scoring — [F75](06-ats-scoring.md#F75).

**Источник.** `Core/Cv/CvDocument.cs`.

**Критерии приёмки.**
- CV с полями вне схемы (`$schema`, `basics.foo`, `work[0].bar`) после parse → serialize содержит их же.
- `meta.targetCompany/targetPosition/atsKeywords` читаются типизированно.

---

<a id="F2"></a>
## F2. Разбор и каноническая сериализация CV

**Назначение.** Единая точка (де)сериализации CV, дающая предсказуемые сообщения об ошибках и одинаковое
форматирование (нужно для построчного diff на ревью — [F95](08-http-api.md#F95)).

**Поведение.**
- `Parse(string)`:
  1. Пустая/пробельная строка → ошибка `«CV JSON пустой.»`.
  2. JSON читается с допуском **висячих запятых** и **комментариев** (пропускаются).
  3. Ошибка синтаксиса → `«Некорректный CV JSON: <сообщение парсера с путём и позицией>»`.
  4. Корень не объект → `«CV JSON должен быть объектом, получено: <ValueKind>.»`.
  5. Десериализация в модель [F1](#F1) (имена свойств — camelCase, регистронезависимо).
- `Parse(JsonElement)` — то же для уже разобранного элемента (тело запроса API).
- `Serialize(cv)` — **каноническая форма**: camelCase, `null` не пишутся, отступы (indented), без экранирования
  не-ASCII (кириллица и кавычки читаемы), висячие запятые и комментарии в выводе отсутствуют.

**Граничные случаи.** Тип ошибки — отдельное исключение «CvJson» (маппится в 400 на API, в `AdaptationException`
на шаге адаптации).

**Источник.** `Core/Cv/CvJson.cs`.

**Критерии приёмки.**
- `Serialize(Parse(x))` для двух JSON, различающихся только форматированием/порядком пробелов, даёт одинаковую строку.
- `{ "basics": {}, }` (висячая запятая) и `// comment` внутри — парсятся.
- `[]` → ошибка «должен быть объектом».

---

<a id="F3"></a>
## F3. Входной запрос задачи (`AdaptationRequest`) и политика выдумывания

**Назначение.** Неизменяемые входные данные одной задачи; доступны всем шагам пайплайна (не артефакт).

**Поля.**

| Поле | Тип | Смысл |
|---|---|---|
| `VacancyText` | string | Текст вакансии; `""` — адаптации нет, PDF из базового CV ([F33](03-adaptation.md#F33)) |
| `BaseCv` | CV ([F1](#F1)) | Базовое CV |
| `ProviderId` | string | Провайдер LLM (`orca`, `openrouter`) |
| `AgentId` | string? | Агент провайдера; `null` у провайдера без агентов |
| `ModelId` | string | Модель |
| `ReviewRequired` | bool (false) | Пауза после шага `review` до подтверждения пользователем |
| `CompanyName` | string? | Компания (для истории), ≤ 200 |
| `VacancyUrl` | string? | Ссылка/email/заметка, ≤ 1000 |
| `Achievements` | string (`""`) | Достижения пользователя **уже склеенные в текст для промпта** ([F8](#F8)) |
| `ExtraPrompt` | string (`""`) | Доп. инструкции к этой вакансии, ≤ 4000 |
| `Invention` | `InventionPolicy?` | Что агенту разрешено выдумывать; `null` = всё запрещено |

`InventionPolicy(Skills=false, Metrics=false, Achievements=false)`; `InventionPolicy.None` — все `false`.

**Связи.** Создаётся в [F18](02-pipeline-jobs.md#F18); используется в [F33](03-adaptation.md#F33), [F38](03-adaptation.md#F38),
[F42](03-adaptation.md#F42), [F99](08-http-api.md#F99).

**Источник.** `Core/Jobs/AdaptationRequest.cs`.

---

<a id="F4"></a>
## F4. Состояние задачи (`JobSnapshot`) и статусы

**Назначение.** Неизменяемый снимок состояния задачи; любое изменение — атомарная замена снимка
(`Update(id, s => s')`, [F30](02-pipeline-jobs.md#F30)).

**Статусы задачи (`JobStatus`).** `Queued`, `Running`, `AwaitingReview` (пайплайн на паузе в `PausedAtStep`),
`Succeeded`, `Failed`, `Cancelled`.

**Статусы шага (`JobStepStatus`).** `Pending`, `Running`, `Succeeded`, `Failed`.

**Шаг (`JobStepSnapshot`).** `Name, Status, StartedAt?, FinishedAt?, Message?` + `ArtifactFileName?` (есть
скачиваемый результат шага, [F28](02-pipeline-jobs.md#F28)) + `Summary?` (отчёт шага в Markdown, например отчёт агента).

**Поля задачи.**

| Поле | Смысл |
|---|---|
| `Id` | [F9](#F9) |
| `Status`, `CreatedAt`, `StartedAt?`, `FinishedAt?` | `StartedAt` выставляется при первом переходе в Running и не меняется при возобновлении |
| `ProviderId`, `AgentId?`, `ModelId`, `CompanyName?`, `VacancyUrl?` | копия из запроса |
| `Steps[]` | список шагов, видимых пользователю (без `review`, если ревью не запрошено — [F18](02-pipeline-jobs.md#F18)) |
| `CurrentStep?` | шаг, который сейчас «в работе» |
| `Error?` | `{ Step, Message, Details? }` |
| `PdfFileName?` | имя PDF ([F29](02-pipeline-jobs.md#F29)) |
| `PausedAtStep?` | контрольная точка паузы; **сохраняется после подтверждения**, чтобы процессор знал, откуда продолжать |
| `ReviewRequestedAt?` | когда задача вошла в `AwaitingReview`; от него считается TTL брошенного ревью |
| `RefinementPrompt?` | «Описание правок», пока агент дорабатывает CV ([F24](02-pipeline-jobs.md#F24)) |
| `ApplicationId?` | id записи истории после «Отправлено» ([F99](08-http-api.md#F99)) |
| `AtsScore?` | ATS score текущего CV ([F74](06-ats-scoring.md#F74)) |
| `JobKeywords?` | ключевые слова вакансии, сохранённые на паузе для пересчётов score |
| `CvLength?` / `CvLengthLimit?` | видимые символы CV на ревью (затем подтверждённого) и лимит одной страницы ([F39b](03-adaptation.md#F39b)); лимит `null` при `OnePage=false`, оба `null` у старых задач |

Константы сообщений: `CancelledMessage = «Выполнение отменено»`, `AwaitingReviewMessage = «Ожидает проверки изменений»`.

**Создание (`CreateQueued`).** `Status=Queued`, `CreatedAt=now`, копия полей запроса, все шаги `Pending` без времени.

**Источник.** `Core/Jobs/JobSnapshot.cs`.

---

<a id="F5"></a>
## F5. Применение прогресса шага к задаче (`Apply`)

**Назначение.** Чистая функция `Apply(snapshot, StepProgress, now) → snapshot`, переводящая события шагов в
состояние задачи. Порядок событий важен (см. [F20](02-pipeline-jobs.md#F20) — синхронная доставка).

**Вход.** `StepProgress(Step, State, Message?, Elapsed?, Summary?)`, `State ∈ {Started, Running, Succeeded, Failed}`.

**Поведение.**
1. Шаг ищется по имени (ordinal). Нет такого шага в `Steps` → снимок не меняется (так игнорируется скрытый `review`).
2. `Started` → `Status=Running, StartedAt=now, FinishedAt=null, Message=progress.Message, Summary=null` (отчёт
   сбрасывается при повторном старте шага).
3. `Running` → `Message = progress.Message ?? прежнее`.
4. `Succeeded` → `Status=Succeeded, FinishedAt=now, Message = progress.Message ?? прежнее`.
5. `Failed` → `Status=Failed, FinishedAt=now, Message = progress.Message ?? прежнее`.
6. Если `progress.Summary != null` → `Summary` шага заменяется.
7. `CurrentStep` = имя шага при `Started/Running`, иначе — имя первого шага в статусе `Running` или `null`.

**Источник.** `JobSnapshot.Apply`.

**Критерии приёмки.** Событие для неизвестного шага не меняет снимок; `Running` с `Message=null` сохраняет прежнее
сообщение; повторный `Started` очищает `Summary`.

---

<a id="F6"></a>
## F6. Переходы «Отмена» и «Повторное открытие ревью»

**`Cancel(now)`.** `Status=Cancelled, FinishedAt=now, CurrentStep=null, ReviewRequestedAt=null`; каждый шаг в
статусе `Running` (в т.ч. `review`, ожидающий проверки) → `Failed, FinishedAt=now, Message=«Выполнение отменено»`.

**`ReopenReview(reviewStep, message, now)`** — возврат **успешной** задачи на контрольную точку (повторная проверка и
пересборка PDF, [F23](02-pipeline-jobs.md#F23)):
- нет шага `reviewStep` → исключение (внутренняя ошибка);
- `Status=AwaitingReview, FinishedAt=null, CurrentStep=PausedAtStep=reviewStep, ReviewRequestedAt=now`;
- шаг ревью → `Running, FinishedAt=null, Message=message`;
- все шаги **после** ревью → `Pending`, время, сообщение, `Summary`, `ArtifactFileName` сброшены;
- шаги до ревью не меняются.

**Источник.** `JobSnapshot.Cancel`, `JobSnapshot.ReopenReview`.

---

<a id="F7"></a>
## F7. Артефакты пайплайна

**Назначение.** Типизированный обмен данными между шагами (шаги не знают друг о друге).

| Ключ (имя) | Тип значения | Кто пишет | Кто читает |
|---|---|---|---|
| `job-keywords` | `JobKeywords` ([F35](03-adaptation.md#F35)) | `adapt`, `review` | `compress` (если есть), `review` |
| `adapted-cv` | CV ([F1](#F1)) | `adapt` / `copy-base-cv` / `compress` / `review` / процессор при возобновлении | `compress`, `review`, `render-latex`, `export-pdf` |
| `ats-score` | `AtsScoreResult` ([F74](06-ats-scoring.md#F74)) | `review`, процессор | процессор (completion) |
| `latex` | `LatexDocument(Source, AssetsDirectory, Layout)` ([F61](05-rendering-pdf.md#F61)) | `render-latex` | `export-pdf` |
| `pdf` | `byte[]` | `export-pdf` | процессор |

**Поведение хранилища (`ArtifactBag`).** Потокобезопасный словарь; ключи равны по имени. `Set` (не `null`),
`Get` (нет → исключение «Artifact '<name>' has not been produced.»), `TryGet`, `Contains`.

**Источник.** `Core/Pipeline/ArtifactKey.cs`, `ArtifactBag.cs`.

---

<a id="F8"></a>
## F8. Формат достижений и склейка для промпта

**Назначение.** UI хранит достижения как JSON-массив вкладок по местам работы; агент получает один Markdown-текст.

**Формат хранения.** `[{ "job": "<работа>", "text": "<достижения>" }, …]`. Допускается и **свободный текст**
(наследие и сторонние клиенты API).

**Алгоритм `ToPromptText(saved)`.**
1. `null`/пробелы → `""`.
2. Обрезать пробелы; если не начинается с `[` → вернуть как есть.
3. Не парсится как JSON или корень не массив → вернуть обрезанный текст как есть.
4. Взять элементы-объекты, прочитать `job`/`text` (не строка → `""`), обрезать; отбросить записи с пустым `text`.
5. Стабильно упорядочить: сначала записи **без** `job`, затем с `job` (порядок вкладок сохраняется внутри групп).
6. Склеить через пустую строку (`\n\n`): запись без `job` — только текст; с `job` — `## <job>\n<text>`.

**Связи.** Вызывается при создании задачи ([F18](02-pipeline-jobs.md#F18)) — один раз, поэтому доработка
([F24](02-pipeline-jobs.md#F24)) получает тот же текст. UI-сторона — [F121](09-frontend.md#F121).

**Источник.** `Core/UserTexts/AchievementsText.cs`.

**Критерии приёмки.** `[{"job":"A","text":"x"},{"job":"","text":"y"}]` → `"y\n\n## A\nx"`; `"просто текст"` → без изменений.

---

<a id="F9"></a>
## F9. Идентификатор задачи

GUID; строковая форма — 32 hex-символа без дефисов (`"N"`). Разбор принимает любой формат GUID; некорректный id в
URL трактуется как «задача не найдена» (404). Источник: `Core/Jobs/JobId.cs`.

---

<a id="F10"></a>
## F10. Запись истории подач (`Application`)

**Назначение.** CV, отправленное работодателю; одна запись на задачу, сколько угодно записей на компанию/вакансию.

**Поля.** `Id (long)`, `JobId`, `CompanyName?`, `VacancyUrl?`, `VacancyText`, `ProviderId`, `AgentId?`, `ModelId`,
`AdaptedAt` (когда завершилась задача), `SubmittedAt` (когда нажато «Отправлено»), `PdfFileName`, `Comment?`,
`Color?`, `IsFavorite`, `IsRejected` («Отказано»), `IsAnswered` («Ответили»), `IsIgnored` («Проигнорировали»,
ставит сервер), `AtsScore?`. Хранятся также (вне списка) итоговое CV (каноническая сериализация [F2](#F2)) и PDF.

**Цвета.** `red | orange | yellow | green | blue | purple` (или нет цвета).

**Изменение пометок (`AnnotationsUpdate`).** Поле `null` — не менять; пустая строка — очистить `comment`/`color`;
`IsAnswered=true` или `IsRejected=true` дополнительно **снимает** `IsIgnored`.

**Источник.** `Core/Applications/ApplicationRecord.cs`, `IApplicationStore.cs`. Хранение — [F82](07-persistence.md#F82).

---

<a id="F11"></a>
## F11. Источник вакансий (`Source`)

`Id (long)`, `Name` (свободный текст: ссылка, канал, что угодно), `LastCheckedOn?` (календарный день, `yyyy-MM-dd`),
`Comment?`. Порядок задаётся пользователем; новые — в конец. Обновление заменяет все поля целиком.
Источник: `Core/Sources/ISourceStore.cs`. Хранение — [F85](07-persistence.md#F85).

---

<a id="F12"></a>
## F12. Тексты пользователя (ключ → текст)

Хранилище «ключ → текст» для данных, которые пользователь редактирует в UI и которые живут между задачами.

| Ключ | Содержимое |
|---|---|
| `base-cv` | Базовое CV — JSON Resume **как ввёл пользователь** (текст, не нормализуется) |
| `achievements` | Достижения (JSON-массив вкладок или свободный текст, [F8](#F8)) |
| `prompt:<promptId>` | Пользовательский текст промпта; отсутствие записи = встроенный текст ([F37](03-adaptation.md#F37)) |

Операции: `Get(key) → text?`, `Save(key, text)` (upsert), `Delete(key) → bool`.
Источник: `Core/UserTexts/IUserTextStore.cs`. Хранение — [F84](07-persistence.md#F84).
