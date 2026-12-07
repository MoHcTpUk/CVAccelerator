# 02. Пайплайн и жизненный цикл задач

Ядро системы: асинхронная задача (job) проходит конфигурируемую цепочку шагов. Задачи ставятся в очередь,
выполняются фоновым процессором с ограничением параллелизма, могут вставать на паузу для проверки пользователем,
дорабатываться агентом, отменяться. Состояние и результаты живут в памяти процесса с TTL.

Текущая реализация: `Core/Pipeline/*`, `Infrastructure/Jobs/*`, `Infrastructure/Workspaces/*`, часть логики — в
`Api/Endpoints/JobsEndpoints.cs`.

```
POST /api/jobs ──▶ JobStore.Create(Queued) ──▶ Queue ──▶ JobProcessor ──▶ PipelineRunner
                                                         │                 ├─ extract-keywords (checkpoint: пауза на выбор?)
                                                         │                 ├─ adapt (или copy-base-cv)
                                                         │                 ├─ compress (сжатие до лимита символов)
                                                         │                 ├─ review   (checkpoint: score, пауза?)
                                                         │                 ├─ render-latex
                                                         │                 └─ export-pdf
                                                         ├─ Succeeded → PDF, итоговое CV
                                                         ├─ Paused    → AwaitingSkills (извлечённые навыки)
                                                         │              или AwaitingReview (предложенное CV)
                                                         ├─ Failed / Cancelled
POST skills  ──▶ Queued ──▶ JobProcessor: resume после extract-keywords с выбором навыков
POST approve ──▶ Queued ──▶ JobProcessor: resume после review с подтверждённым CV
POST refine  ──▶ Queued ──▶ JobProcessor: агент дорабатывает CV (+ сжатие) ──▶ снова AwaitingReview
```

---

<a id="F13"></a>
## F13. Контракт шага пайплайна и контрольной точки

**Шаг** — stateless singleton: `Name` (имя в конфиге), `Reads` (ключи артефактов [F7](01-domain-model.md#F7)),
`Writes`, `Execute(context, ct)`.

**Контрольная точка (checkpoint)** — шаг, после которого пайплайн может встать на паузу. При возобновлении
восстанавливаются **только её `Writes`**, поэтому последующие шаги не могут читать то, что произведено до неё.

**Контекст выполнения.** `JobId`, `Request` ([F3](01-domain-model.md#F3)), `WorkDir` (временная папка задачи,
[F31](#F31)), `Artifacts`, `Progress` (поток `StepProgress`), `ResumeAfterStep?`, `StepSucceeded?` (хук после
успешного шага, до публикации `Succeeded`), `RequestPause(message)` (только в checkpoint), `PauseRequested`.

**Зарегистрированные шаги.**

| Имя | Reads | Writes | Функция |
|---|---|---|---|
| `extract-keywords` (checkpoint) | — | `job-keywords`, `skill-selection` | [F16a](#F16a) |
| `adapt` | — (`job-keywords`, `skill-selection` — если есть) | `adapted-cv`, `skill-violations` | [F33](03-adaptation.md#F33) |
| `copy-base-cv` | — | `adapted-cv` | [F17](#F17) |
| `compress` | `adapted-cv` | `adapted-cv`, `skill-violations` | [F17a](#F17a) |
| `review` (checkpoint) | `adapted-cv` | `job-keywords`, `ats-score`, `adapted-cv` | [F36](03-adaptation.md#F36) |
| `render-latex` | `adapted-cv` | `latex` | [F61](05-rendering-pdf.md#F61) |
| `export-pdf` | `adapted-cv`, `latex` | `pdf` | [F68](05-rendering-pdf.md#F68) |

Будущие шаги (cover-letter, translate, export-docx…) добавляются без изменения существующих.

---

<a id="F14"></a>
## F14. Конфигурация и валидация цепочки при старте

**Конфиг.** `Pipeline:Steps` (по умолчанию `["extract-keywords","adapt","compress","review","render-latex","export-pdf"]`),
`Pipeline:RequiredArtifacts` (по умолчанию `["pdf"]`; пустой список заменяется дефолтом). Элементы массивов
переопределяются переменными окружения по индексу (`Pipeline__Steps__1=copy-base-cv`).

**Валидация (при старте приложения; ошибка — приложение не запускается):**
1. Шаг с одним именем зарегистрирован дважды → ошибка с именами классов.
2. `Steps` пуст → «Pipeline has no steps configured (Pipeline:Steps).»
3. Шаг из конфига не зарегистрирован → ошибка со списком зарегистрированных.
4. Для каждого шага каждый `Reads` должен быть в множестве «доступных» (записанных предыдущими шагами).
5. После checkpoint множество доступных **сужается до её `Writes`**.
6. Каждый `RequiredArtifacts` должен быть доступен в конце.

**Источник.** `PipelineRunner.BuildOrderedSteps`, `PipelineValidationService`.

**Критерии приёмки.** `["render-latex","export-pdf"]` → ошибка (нет `adapted-cv`); `["copy-base-cv","render-latex","export-pdf"]` — валидно;
`["compress","review",…]` → ошибка (`compress` читает `adapted-cv`).

---

<a id="F15"></a>
## F15. Выполнение пайплайна (runner)

**Поведение.**
1. Лог-скоуп `JobId`.
2. Если задан `ResumeAfterStep`, он обязан быть checkpoint-шагом цепочки (иначе исключение). Шаги до него
   **включительно** пропускаются (без событий прогресса).
3. Для каждого шага: событие `Started` → проверка отмены → `Execute`.
4. Исключение шага → ошибка `PipelineError(step, message, details)`:
   - отмена (OperationCanceled при отменённом токене) → `«Выполнение отменено»`, лог warning без стека;
   - доменная ошибка шага (`PipelineException`) → её `Message` и `Details`;
   - прочее → `«Внутренняя ошибка шага '<step>': <ex.Message>»`, `Details` = полный текст исключения.
   Публикуется `Failed` с сообщением и длительностью; результат — `Failure`. **Повторов нет.**
5. Если после шага запрошена пауза: шаг не checkpoint → `Failed` «Внутренняя ошибка шага '<step>': пауза возможна
   только в контрольной точке»; иначе публикуется `Running` с сообщением паузы, результат `Paused(step)`.
6. Иначе: лог длительности → хук `StepSucceeded` → событие `Succeeded` с длительностью.
7. Все шаги прошли → `Success`.

**Источник.** `Core/Pipeline/PipelineRunner.cs`.

---

<a id="F16"></a>
## F16. Пауза на проверку и возобновление (семантика)

- Пауза возможна только в checkpoint. Их две: `extract-keywords` (выбор навыков вакансии, статус `AwaitingSkills`,
  сообщение «Ожидает выбора навыков») и `review` (проверка CV, статус `AwaitingReview`, сообщение «Ожидает проверки
  изменений»). Шаг остаётся в статусе `Running` с сообщением паузы.
- При паузе ([F22](#F22)) рабочая папка удаляется; для `review` предложенное CV сохраняется в job store, для
  `extract-keywords` — только извлечённые навыки в снимке (CV ещё нет).
- При возобновлении создаётся **новая** рабочая папка, `StartedAt` не меняется, runner пропускает шаги до checkpoint
  включительно. В артефакты заранее кладутся `Writes` checkpoint: после `review` — подтверждённое CV под ключом
  `adapted-cv`; после `extract-keywords` — `job-keywords` и `skill-selection` из снимка (подтверждённое CV не нужно).
- Обе паузы истекают через TTL от `PausedAt` ([F30](#F30)) и отменяются ([F26](#F26)).

---

<a id="F16a"></a>
## F16a. Шаг `extract-keywords` (извлечение навыков вакансии)

Первый шаг пайплайна, checkpoint; `Reads = []`, `Writes = [job-keywords, skill-selection]`. Извлекает термины
вакансии ([F35](03-adaptation.md#F35)), которые дальше получают адаптация, сжатие и ATS score.
1. `vacancyText` пуст → сообщение «Вакансия не указана: навыки не извлекаются», без LLM и без паузы.
1a. В `Pipeline:Steps` есть `copy-base-cv` (офлайн-режим, [F146](10-configuration-ops.md#F146)) → сообщение
   «Адаптация выключена (copy-base-cv): навыки не извлекаются», без LLM, без артефактов и без паузы.
1b. В запросе есть `PresetSkills` (перегенерация с изменённым выбором, [F18](#F18)) → `job-keywords` и
   `skill-selection` берутся из запроса, без LLM и без паузы (даже при `SelectSkills = true`); сообщение «Навыки и выбор
   взяты из предыдущего запуска. Выбрано навыков: N из M[, исключено: K]».
2. Ошибка извлечения (кроме отмены) или пустой ответ → предупреждение «Навыки вакансии не извлечены, адаптация пойдёт
   без них: <сообщение>» в прогрессе шага, без артефактов и без паузы. Шаг завершается успешно.
3. `request.SelectSkills = false` → `job-keywords` кладётся как есть («Извлечено навыков: N»), паузы нет,
   `skill-selection` не создаётся (это и есть признак «режим без выбора»).
4. `request.SelectSkills = true` → в `job-keywords` кладутся только безопасные термины (не длиннее 80 символов, без
   управляющих символов и обратных кавычек), каждый один раз — в первом списке, где он встретился. Остался хоть один
   термин → `RequestPause(«Ожидает выбора навыков»)`; иначе — предупреждение из п.2, без паузы.

После успешного шага `JobProcessor` сразу сохраняет `job-keywords` (и `skill-selection`, если есть) в снимок задачи —
при любом исходе задачи и с выбором, и без него, чтобы UI показывал навыки на шаге и позволял перегенерировать CV.

Выбор подтверждается `POST /api/jobs/{id}/skills` ([F23a](#F23a)). Без `extract-keywords` в `Pipeline:Steps`
адаптация идёт без навыков, а выбор ни на что не влияет; конфигурация остаётся валидной. Резервное извлечение в
`review` ([F36](03-adaptation.md#F36)) остаётся.

---

<a id="F17"></a>
## F17. Шаг `copy-base-cv` (офлайн-режим)

Кладёт `Request.BaseCv` в `adapted-cv` без вызова LLM. Включается конфигом `Pipeline__Steps__1=copy-base-cv`.
Источник: `Adaptation/CopyBaseCvStep.cs`. См. также [F146](10-configuration-ops.md#F146).

---

<a id="F17a"></a>
## F17a. Шаг `compress` (сжатие CV до лимита символов)

Стоит между `adapt` и `review`; `Reads = [adapted-cv]`, `Writes = [adapted-cv, skill-violations]`, ключевые слова
берёт из артефакта `job-keywords`, если они извлечены (не обязателен), выбор — из `skill-selection`. При наличии выбора
после сжатия CV проверяется на соответствие ему ([F37a](03-adaptation.md#F37a)). Вызывает `CvCompressor` ([F39b](03-adaptation.md#F39b)) и кладёт результат
обратно в `adapted-cv`. Сообщение шага:
- `OnePage=false` — «Лимит страницы выключен: сжатие не требуется» (LLM не вызывается);
- длина ≤ лимита — «Длина N / M, сжатие не требуется» (LLM не вызывается);
- сжато до лимита — «Сжато: N → K / M», отчёт сжатия — в `Summary` шага;
- лимит не достигнут после всех попыток или LLM/разбор ответа упали — предупреждение «⚠️ CV длиннее лимита: K / M
  символов…», отчёт с причиной — в `Summary`. Задача **не падает** и идёт дальше с последней валидной версией CV;
  последняя страховка — уплотнение вёрстки в `export-pdf` ([F68](05-rendering-pdf.md#F68)).

Падает только при отмене задачи. Работает и для задачи без вакансии (`adapt` отдаёт базовое CV) и после
`copy-base-cv`. Отключение — убрать `compress` из `Pipeline:Steps` (сжатие после доработки агентом при этом остаётся,
[F24](#F24)) или поставить большой `Adaptation:Compress:MaxChars`. Источник: `Adaptation/CompressStep.cs`.

---

<a id="F18"></a>
## F18. Создание задачи

**Триггер.** `POST /api/jobs` ([F91](08-http-api.md#F91)).

**Поведение.**
1. `agentId` пустой → `null`. Проверка провайдера/агента/модели ([F45](03-adaptation.md#F45)); проблема → 400 с текстом.
2. `baseCv` разбирается: объект или строка с JSON ([F2](01-domain-model.md#F2)); отсутствует → 400 `«baseCv: поле обязательно»`;
   другой тип → 400 `«baseCv: ожидается JSON-объект или строка с JSON, получено: <Kind>»`; ошибка разбора → 400 `«baseCv: <сообщение>»`.
3. `companyName`: пробелы → `null`; обрезка; > 200 → 400. `vacancyUrl`: аналогично, ≤ 1000 (свободный текст).
4. `extraPrompt`: обрезка; > 4000 → 400.
5. `vacancyText`: пусто/пробелы → `""` (тогда `adapt` не вызывает LLM).
6. Поле `achievements` старого клиента игнорируется: факты о кандидате берутся только из базового CV
   ([F8](01-domain-model.md#F8)).
7. `review` по умолчанию `false`; `invention` по умолчанию `null`; `selectSkills` по умолчанию `false`.
7a. `skills` (необязательно) → `PresetSkills`: термины санитизируются, как для паузы ([F16a](#F16a) п.4), выбор
   строится по `invention.skills` запроса, как в [F23a](#F23a); ошибки — 400 с префиксом `skills.`. Без текста вакансии
   или без единого термина → 400. Снимок создаётся сразу с `JobKeywords` и `SkillSelection` из `PresetSkills`.
8. Список шагов задачи = `Pipeline:Steps`, **без `review`, если ревью не запрошено** (шаг всё равно выполняется и
   считает score, но не показывается; его события игнорируются [F5](01-domain-model.md#F5)).
9. Снимок `Queued` сохраняется; задача ставится в очередь. Очередь полна → снимок становится `Failed` с ошибкой
   `{ step: "job", message: «Очередь задач переполнена» }`, ответ 503 с тем же текстом.
10. Ответ `202 { jobId }` + `Location: /api/jobs/{id}`.

**Источник.** `JobsEndpoints.CreateAsync`.

---

<a id="F19"></a>
## F19. Очередь задач

Ограниченная in-process очередь id задач ёмкостью `Jobs:QueueCapacity` (100). `TryEnqueue` возвращает `false` при
заполнении (не блокирует). Читатель — процессор ([F20](#F20)); несколько читателей/писателей допустимы.
Источник: `Infrastructure/Jobs/ChannelJobQueue.cs`.

---

<a id="F20"></a>
## F20. Фоновый процессор задач

**Назначение.** Выполняет задачи из очереди, не более `Jobs:MaxConcurrency` (3) одновременно; никогда не роняет хост.

**Алгоритм `Process(id)`.**
1. Лог-скоуп `JobId`. Регистрация токена отмены задачи ([F26](#F26)) **до** перевода в Running.
2. Нет запроса в store (истёк TTL) → warning, пропуск.
3. Атомарно: если `Queued` → `Running`, `StartedAt ??= now`. Иначе (например, `Cancelled` в очереди) → лог «skipped», выход.
4. `resumeAfter = PausedAtStep`; если задан и это не `extract-keywords`, загрузить подтверждённое CV (нет →
   внутренняя ошибка).
5. Создать рабочую папку ([F31](#F31)) — удаляется в конце.
6. Если `RefinementPrompt` задан → ветка доработки [F24](#F24), выход.
7. Собрать контекст: прогресс применяется к снимку **синхронно в порядке поступления** ([F5](01-domain-model.md#F5));
   `StepSucceeded` → сохранение артефакта шага ([F28](#F28)).
8. При возобновлении после `extract-keywords`: положить `JobKeywords` и `SkillSelection` снимка в артефакты
   `job-keywords` и `skill-selection`. При возобновлении после `review`: положить подтверждённое CV в `adapted-cv`;
   сохранить его как результат шага checkpoint (скачивание JSON на шаге `review`); пересчитать ATS score
   ([F25](#F25)); при наличии выбора пересчитать только нарушения по подтверждённому CV, **не меняя его**
   (пользователь мог оставить термин сознательно) — в снимок и в артефакт `skill-violations`.
9. Запустить runner. Итог: `Success` → [F21](#F21); `Paused` → [F22](#F22); отменено пользователем → [F26](#F26);
   иначе → [F27](#F27).
10. Любое исключение вне пайплайна: отмена пользователем → `Cancelled`; остановка хоста → Failed «Выполнение
    отменено»; прочее → Failed `{ step: "job", message: «Внутренняя ошибка обработки задачи: <msg>» }`.

**Источник.** `Infrastructure/Jobs/JobProcessor.cs`, `SyncProgress.cs`.

---

<a id="F21"></a>
## F21. Успешное завершение задачи

1. Взять `pdf`, `adapted-cv`, `ats-score` из артефактов.
2. Имя файла — [F29](#F29) по итоговому CV.
3. Сохранить PDF и **итоговое CV** (из него собирается запись истории).
4. Снимок: `Succeeded, FinishedAt=now, CurrentStep=null, PdfFileName, AtsScore`, `SkillViolations` из артефакта
   `skill-violations` (если он есть, иначе прежнее значение).
5. Лог: имя файла, размер, длительность `FinishedAt − StartedAt`.

---

<a id="F22"></a>
## F22. Обработка паузы

Пауза на `extract-keywords`: снимок `AwaitingSkills, CurrentStep=PausedAtStep=<step>, JobKeywords=<артефакт>,
PausedAt=now`; CV не сохраняется.

Пауза на `review`:
1. Сохранить `adapted-cv` как **предложенное CV**.
2. Снимок: `AwaitingReview, CurrentStep=PausedAtStep=<step>, JobKeywords=<артефакт или null>, AtsScore=<артефакт или null>,
   SkillViolations=<артефакт skill-violations или прежнее>, PausedAt=now`.

---

<a id="F23a"></a>
## F23a. Подтверждение выбора навыков

**Триггер.** `POST /api/jobs/{id}/skills { selected, excluded? }` ([F96a](08-http-api.md#F96a)).

**Поведение.**
1. Нет задачи → 404; статус не `AwaitingSkills` → 409 «Задача не ожидает выбора навыков»; `selected` отсутствует → 400.
2. `SkillSelection.Create(JobKeywords, selected, Invention.Skills, excluded)`: термины сравниваются без учёта
   регистра; `Selected`, `Excluded` и `Unselected` (остальные) — в написании и порядке извлечённых; `UnselectedAllowed`
   фиксируется сейчас из `request.Invention.Skills`. Термин не из извлечённых → 400 «selected: можно выбрать только
   навыки, извлечённые из вакансии» / «excluded: можно исключить только навыки, извлечённые из вакансии»; термин и в
   `selected`, и в `excluded` → 400 «excluded: навык не может быть одновременно выбран и исключён» (задача продолжает
   ждать). Запрещённые термины выбора (`SkillSelection.Forbidden`) — исключённые всегда и неотмеченные при
   `UnselectedAllowed = false`; навыки второй очереди (`Secondary`) — неотмеченные при `UnselectedAllowed = true`.
3. Атомарно (с повторной проверкой `AwaitingSkills` внутри обновления; гонка → 409):
   `Apply(step, Succeeded, «Выбрано навыков: N из M[, исключено: K]»)`, `Status=Queued, PausedAt=null, SkillSelection=<выбор>`.
4. Поставить в очередь. Очередь полна → вернуть в `AwaitingSkills` (`PausedAt=now`, `SkillSelection=null`, шаг →
   `Running` «Ожидает выбора навыков»), ответ 503.
5. `202 { jobId }`. Процессор продолжает с `adapt` ([F20](#F20) п.8).

---

<a id="F23"></a>
## F23. Подтверждение ревью (approve)

**Триггер.** `POST /api/jobs/{id}/approve { cv }` ([F96](08-http-api.md#F96)).

**Можно ли проверять (`CanReview`).** `Status == AwaitingReview` **или** (`Succeeded` и `ApplicationId == null` и в
шагах задачи есть `review`) — успешную, ещё не отправленную задачу можно переподтвердить и пересобрать PDF.

**Поведение.**
1. Нет задачи → 404 «Задача не найдена»; `!CanReview` → 409 «Задача не ожидает проверки».
2. Разобрать `cv` ([F2](01-domain-model.md#F2)); ошибка → 400 (задача продолжает ждать).
3. Сравнить с эталоном: для `Succeeded` — итоговое CV, иначе — предложенное. `edited` = канонические сериализации различаются.
4. `step = PausedAtStep ?? "review"`.
5. Атомарно (с повторной проверкой `CanReview` внутри обновления — защита от двойного подтверждения):
   - для `Succeeded` сначала [ReopenReview](01-domain-model.md#F6) с сообщением «Ожидает проверки изменений»;
   - `Apply(step, Succeeded, edited ? «Подтверждено с правками» : «Подтверждено»)`;
   - `Status=Queued, PausedAt=null, RefinementPrompt=null`.
   Гонка → 409.
6. Сохранить подтверждённое CV; поставить в очередь. Очередь полна → вернуть задачу в `AwaitingReview`
   (`PausedAt=now`, шаг `step` → `Running` «Ожидает проверки изменений», `CurrentStep=step`), ответ 503.
7. `202 { jobId }`.

Процессор продолжает с шага после checkpoint ([F20](#F20) п.8).

**Известное поведение.** При повторном открытии успешной задачи прежний PDF в store не удаляется до новой сборки.

---

<a id="F24"></a>
## F24. Доработка CV агентом по «Описанию правок» (refine)

**Триггер.** `POST /api/jobs/{id}/refine { cv, instructions }` ([F97](08-http-api.md#F97)).

**Эндпоинт.** `instructions` пусто → 400 «instructions: опишите правки для агента»; > 4000 → 400. Далее как
[F23](#F23) п.1–4, но обновление снимка: для `Succeeded` — `ReopenReview(step, «Агент дорабатывает CV…»)`;
`Apply(step, Running, «Агент дорабатывает CV…»)`; `Status=Queued, PausedAt=null, RefinementPrompt=instructions`.
Присланное CV сохраняется как подтверждённое (вход для агента). Очередь полна — как в [F23](#F23) п.6.

**Процессор (ветка доработки).**
1. Прогресс доработки → `Running`-сообщения шага `step`.
2. Вызвать рефайнер ([F42](03-adaptation.md#F42)) с запросом задачи, присланным CV, инструкциями, `JobKeywords`
   и `SkillSelection` снимка, рабочей папкой. При `OnePage=true` результат длиннее лимита рефайнер сам сжимает
   ([F39b](03-adaptation.md#F39b)); при наличии выбора проверяет результат ([F37a](03-adaptation.md#F37a)).
3. Успех: сохранить результат как **новое предложенное CV** и его нарушения выбора в снимок; пересчитать ATS score
   на `JobKeywords` снимка (с выбором — только по отмеченным, [F25](#F25));
   `Apply(step, Running, «Ожидает проверки изменений», Summary=<отчёт агента + отчёт сжатия>)`, `AwaitingReview`,
   `CurrentStep=step`, `PausedAt=now`, `RefinementPrompt=null`.
4. Доменная ошибка агента: задача **не падает** — возврат в `AwaitingReview` с сообщением шага
   «Доработка не удалась: <сообщение>» (пользователь может изменить описание и повторить).

---

<a id="F25"></a>
## F25. Пересчёт ATS score при изменении CV

Score считается детерминированно без LLM на ключевых словах, сохранённых в `JobSnapshot.JobKeywords` на паузе
(при наличии `SkillSelection` — `JobKeywords.Restrict(selection)`, только отмеченные термины):
- при возобновлении после approve — по подтверждённому CV (пользователь мог править вручную);
- после успешной доработки агентом — по новому предложенному CV.
Результат (или `null`, если оценка невозможна) записывается в `AtsScore` снимка. Подробности — [F74](06-ats-scoring.md#F74).

---

<a id="F26"></a>
## F26. Отмена задачи

**Эндпоинт** `POST /api/jobs/{id}/cancel` ([F98](08-http-api.md#F98)):
1. Нет задачи → 404.
2. Атомарно: `Queued`, `AwaitingReview` или `AwaitingSkills` → [Cancel](01-domain-model.md#F6) сразу.
3. Если после этого `Running` → сигнал отмены токена задачи (реестр выполняющихся задач).
4. Иначе, если статус не `Cancelled` (т.е. `Succeeded`/`Failed`) → 409 «Задача уже завершена».
5. `202` (повторная отмена отменённой — тоже 202).

**Реестр выполняющихся задач.** Процессор регистрирует для каждой задачи связанный (с остановкой хоста) источник
отмены; `Cancel(id)` отменяет его (нет записи / уже освобождён — no-op).

**Процессор.** Различает отмену пользователем (токен задачи отменён, токен хоста — нет) и остановку хоста.
Отмена пользователем → `Cancel(now)` снимка (выполнявшийся шаг становится `Failed` «Выполнение отменено»).
Задача, отменённая в очереди, при извлечении пропускается ([F20](#F20) п.3).

---

<a id="F27"></a>
## F27. Падение задачи

`Status=Failed, FinishedAt=now, CurrentStep=null, Error=<PipelineError>`. Запись делается без токена отмены (должна
сохраниться и при остановке). Ошибки вне шагов имеют `step = "job"`. Ошибки записи в store только логируются.

---

<a id="F28"></a>
## F28. Скачиваемые результаты шагов

**Назначение.** У каждого успешного видимого шага — файл для скачивания из UI.

**Поведение.** После успеха шага (и при возобновлении — для checkpoint) берётся **последний** из его `Writes`,
для которого есть формат:
- `adapted-cv` → `<имя>.json`, `application/json`, каноническая сериализация CV;
- `latex` → `<имя>.tex`, `application/x-tex`, исходник;
- `pdf` → имя PDF ([F29](#F29)), `application/pdf`.
Остальные ключи файла не дают. Результат заменяет прежний того же шага; в снимке шагу ставится `ArtifactFileName`.
Ошибки сохранения логируются и **не** роняют задачу.

Итого: `adapt`/`compress`/`review` → JSON CV, `render-latex` → `.tex`, `export-pdf` → `.pdf`.

---

<a id="F29"></a>
## F29. Именование файлов результата

- **PDF:** `<basics.name>_CV.pdf`, где имя: обрезка, последовательности пробелов → `_`, удалены управляющие и
  `<>:"/\|?*`, без ведущих/хвостовых `.` и `_`. Пустое имя → правило ниже с `.pdf`.
- **Прочие файлы (и PDF без имени):** `cv-<slug>-<yyyy-MM-dd><ext>` (дата локальная), без компании — `cv-<date><ext>`.
  `slug` из `meta.targetCompany`: нижний регистр, буквы/цифры Unicode сохраняются, остальное → `-`, схлопнуто,
  обрезано по краям, ≤ 40 символов (без разрыва суррогатной пары, хвостовой `-` срезается).

Источник: `Infrastructure/Jobs/PdfFileNameBuilder.cs`.

**Критерии приёмки.** `name="Oleg  Ivanov"` → `Oleg_Ivanov_CV.pdf`; без имени, `targetCompany="ООО «Яндекс»"` →
`cv-ооо-яндекс-2026-11-15.pdf`.

---

<a id="F30"></a>
## F30. Хранилище задач в памяти и TTL

**Хранит на задачу:** снимок, запрос, PDF, предложенное CV, подтверждённое CV, итоговое CV, результаты шагов (по имени шага).

**Операции.** `Create` (дубликат → ошибка), `Get`, `GetRequest`, `Update(id, f)` — атомарно под блокировкой
записи (f не может вернуть `null` или сменить id; нет задачи → KeyNotFound), `Save/Get` для PDF, proposed,
approved, result CV, step artifacts.

**TTL (`Jobs:Ttl`, 2 ч).** Задача истекает: `Succeeded/Failed/Cancelled` — через TTL от `FinishedAt`;
`AwaitingReview` и `AwaitingSkills` — через TTL от `PausedAt` (в задачах, сохранённых до переименования, поле
называлось `reviewRequestedAt` и читается как `PausedAt`); `Queued/Running` — никогда. Истёкшая задача **сразу невидима**
для всех операций; физически удаляется сервисом очистки каждые `Jobs:CleanupInterval` (5 мин).

**Ограничение.** Перезапуск процесса теряет все задачи и PDF (история подач — в БД). Замена на персистентный store
не должна менять API.

Источник: `Infrastructure/Jobs/InMemoryJobStore.cs`, `JobStoreCleanupService.cs`.

---

<a id="F31"></a>
## F31. Временные рабочие папки задач

- Корень `Workspace:Root` (пусто → `<temp>/cv-accelerator/jobs`; поддерживает `~` и относительные пути, [F150](10-configuration-ops.md#F150)).
- На каждый запуск/возобновление — папка `<root>/<jobId>`; удаляется по завершении обработки, если не
  `Workspace:KeepWorkDirs=true` (отладка). Ошибки удаления — warning.
- Содержимое (для отладки): `adapt/{prompt.md, vacancy.txt, base-cv.json, llm-output.json}`,
  `extract-keywords/{prompt.md, vacancy.txt, base-cv.json, job-keywords.json}`, `refine/{prompt.md, vacancy.txt, current-cv.json, instructions.txt, llm-output.json}`,
  `latex/{cv.tex, resume.cls, cv.pdf, cv.log}`.
- При старте приложения удаляются папки в корне старше `Workspace:OrphanMaxAge` (1 сутки) по времени изменения.

Источник: `Infrastructure/Workspaces/*`.

---

<a id="F32"></a>
## F32. Упорядоченная доставка прогресса и запись состояния

- События прогресса применяются к снимку **синхронно в потоке шага** (не через асинхронный `Progress<T>`), чтобы
  `Succeeded` шага не обогнал его `Started` и сообщения шли в порядке публикации.
- Каждое событие → атомарное `Update(id, s => s.Apply(event, now))` ([F5](01-domain-model.md#F5)).
- Ошибка записи прогресса логируется (Error) и не прерывает шаг.
- UI видит изменения поллингом `GET /api/jobs/{id}` раз в секунду ([F125](09-frontend.md#F125)); SSE/WebSocket
  (`GET /api/jobs/{id}/events`) **не реализованы** — кандидат для новой архитектуры при сохранении поллинга как fallback.
