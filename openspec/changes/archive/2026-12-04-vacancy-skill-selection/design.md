# Design

## Context

Пайплайн сейчас такой: `adapt` → `compress` → `review` → `render-latex` → `export-pdf`. Навыки вакансии извлекаются
внутри `adapt` (`CvAdaptationStep.TryExtractKeywordsAsync`). Ошибка извлечения не роняет шаг, адаптация просто идёт без
навыков.

Механизм паузы уже есть, но заточен под CV-ревью:
- шаг, реализующий `IPipelineCheckpoint`, вызывает `RequestPause`, а runner возвращает `PipelineResult.Paused(step)`;
- при возобновлении шаги до контрольной точки включительно пропускаются, а из артефактов доступны только `Writes`
  контрольной точки (это проверяет `PipelineRunner.BuildOrderedSteps`);
- `JobProcessor.PauseAsync` безусловно вызывает `Get(AdaptedCv)` и выставляет `JobStatus.AwaitingReview`;
- при возобновлении `JobProcessor` требует `approvedCv`, иначе бросает исключение;
- статус `AwaitingReview` во фронте означает «показать diff CV».

Задачи в ожидании (ревью) живут только в памяти. В `finished_jobs` попадают только завершённые задачи.
`InMemoryJobStore.IsExpired` считает срок ожидания от `ReviewRequestedAt`.

Мотивация описана в proposal.md, требования — в `specs/vacancy-skill-selection/spec.md`.

## Goals / Non-Goals

**Goals:**
- Вторая пауза в пайплайне, которая не ломает существующее ревью.
- Одна чистая функция проверки CV на соответствие выбору, общая для пайплайна, доработки и подтверждения ревью.
- Одинаковое понимание «навык есть в CV» у проверки и у ATS-скора.

**Non-Goals:**
- Произвольное число пауз или обобщённый «движок пауз». Нужны две, и они описываются явно.
- Перезапуск LLM при нарушении (решение пользователя: только показ).
- Редактирование или добавление навыков пользователем.
- Сохранение задач в ожидании при перезапуске сервиса. Поведение то же, что у ревью.

## Decisions

### D1. Новый шаг `extract-keywords` — контрольная точка перед `adapt`
`ExtractKeywordsStep : IPipelineCheckpoint` имеет `Reads: []` и `Writes: [JobKeywords, SkillSelection]`.
`Pipeline:Steps` становится таким: `extract-keywords`, `adapt`, `compress`, `review`, `render-latex`, `export-pdf`.

Поведение шага:
- нет текста вакансии → ничего не делает;
- в `Pipeline:Steps` есть `copy-base-cv` (офлайн-режим) → ничего не делает: адаптации нет, выбирать навыки не для
  чего, и LLM-free режим остаётся без вызовов LLM. Рецепт офлайн-режима меняется с `Pipeline__Steps__0=copy-base-cv`
  на `Pipeline__Steps__1=copy-base-cv`: индекс 0 теперь занимает `extract-keywords`;
- вызывает `JobKeywordExtractor`. При ошибке (кроме отмены) пишет предупреждение в прогресс и выходит без артефактов,
  как сейчас `adapt`;
- навыки извлечены, а `request.SelectSkills = true` → `RequestPause(AwaitingSkillsMessage)`;
- навыки извлечены, а выбор выключен → кладёт `JobKeywords` и идёт дальше. `SkillSelection` не создаётся.

`CvAdaptationStep` больше не вызывает экстрактор. Он берёт `JobKeywords` и `SkillSelection` через `TryGet`, и его
`Reads` остаётся пустым, чтобы конфигурация без `extract-keywords` оставалась валидной (адаптация тогда идёт без
навыков). Резервное извлечение в `ReviewStep` остаётся.

- *Почему не пауза внутри `adapt`:* runner допускает паузу только после шага, а возобновление идёт со следующего шага.
  Пауза посреди шага потребовала бы менять модель runner.
- *Почему не всегда пауза при `Writes` без выбора:* выключенный чекбокс должен давать прежнее поведение. Отсутствие
  артефакта `SkillSelection` и есть признак «режим без выбора».

### D2. Отдельный статус `AwaitingSkills`
В `JobStatus` добавляется `AwaitingSkills`. Поле `ReviewRequestedAt` переименовывается в `PausedAt` (с алиасом при
десериализации старых сохранённых задач) и используется для истечения обеих пауз.

- *Альтернатива:* оставить `AwaitingReview` и различать паузы по `PausedAtStep`. Она отклонена, потому что
  `AwaitingReview` проверяется в `CanReview`, `useJob`, `useCompletionSound`, `pipeline.ts`, отмене и истечении, и
  каждое место пришлось бы дополнять проверкой шага. Явный статус ошибиться не даст: старый код просто не узнает новое
  значение.

Нужно обновить: `IsExpired` (обе паузы), отмену (`Queued | AwaitingReview | AwaitingSkills`), `CanReview` (без
изменений, он и так не пускает `AwaitingSkills`).

### D3. `JobProcessor`: пауза и возобновление по шагу
- `PauseAsync(step)` разветвляется:
  - `review` → как сейчас;
  - `extract-keywords` → сохраняет `JobKeywords` в snapshot, `Status = AwaitingSkills`, `PausedAtStep`, `PausedAt`.
    CV не сохраняется.
- При возобновлении:
  - `resumeAfter == extract-keywords` → `approvedCv` не требуется. В контекст кладутся `JobKeywords` из snapshot и
    `SkillSelection` из выбора пользователя;
  - `resumeAfter == review` → как сейчас. Кроме того, перед сохранением одобренного CV пересчитываются нарушения
    (D6).
- Проверка «resumes but has no approved CV» срабатывает только для `review`.

### D4. Модель выбора
```
SkillSelection(
    IReadOnlyList<string> Selected,      // обязательно в CV
    IReadOnlyList<string> Unselected,    // остальные извлечённые
    bool UnselectedAllowed)              // = request.Invention.Skills
```
- Хранится в `JobSnapshot.SkillSelection` и как артефакт `ArtifactKeys.SkillSelection`.
- `UnselectedAllowed` фиксируется в момент подтверждения из `AdaptationRequest.Invention`, чтобы промпты, проверка и
  UI видели одно и то же.
- Эффективные навыки для ATS: `JobKeywords`, отфильтрованные по `Selected` в каждом из трёх списков
  (`JobKeywords.Restrict(selection)`). Без выбора используются исходные `JobKeywords`.
- `role` в выбор не входит и обрабатывается как сейчас.

### D5. Видимый текст с путями — общий для длины, проверки и подсветки
В Core появляется `CvVisibleText.Enumerate(CvDocument) → IEnumerable<(string Path, string Text)>` по тем же полям, что
`CvTextLength` (пути вида `basics.summary`, `work[1].highlights[2]`, `skills[0].keywords[3]`).
`CvTextLength.Count` переписывается поверх него, чтобы не было двух обходов, которые могут разойтись.

Сопоставление термина (целое слово, без учёта регистра) выносится из `ResumeMatcherScorer` в Core
(`TermMatcher.Contains(text, term)`). Им пользуются и скорер, и проверка. Так выполняется требование «по тем же
правилам, что при расчёте ATS-скора».

### D6. Проверка `SkillSelectionGuard` — чистая функция
`Apply(CvDocument cv, SkillSelection sel) → (CvDocument Cv, IReadOnlyList<SkillViolation> Violations, Report)`:

```
for term in Unselected (только если !UnselectedAllowed):
    удалить из skills[].keywords элементы, где term встречается целым словом
    skills-группа опустела -> удалить группу
    term в skills[].name непустой группы -> нарушение (имя группы не переписываем)
    term в любом другом видимом поле -> нарушение(term, path)
for term in Selected:
    нет ни в одном видимом поле -> дописать в skills
```

Куда дописывать: в `keywords` последней группы `skills`, а если групп нет, в новую группу «Skills». Удаление идёт
раньше добавления, поэтому отмеченный термин, который содержит неотмеченный («Spring Boot» и «Spring»), сначала может
быть удалён как содержащий «Spring», а потом вернётся как отмеченный. Такой случай отражается в отчёте шага.

`SkillViolation(string Term, string Path)` хранится в `JobSnapshot.SkillViolations` и уходит в `JobDto`.

Где вызывается:
| Место | Что делает с результатом |
|---|---|
| `CvAdaptationStep` после парсинга | CV → артефакт, нарушения → артефакт `SkillViolations` |
| `CompressStep` после сжатия | то же (перезаписывает) |
| `CvRefinementService` после доработки и сжатия | то же, в snapshot |
| Подтверждение ревью (`JobProcessor` при возобновлении после `review`) | CV не меняется (это правка пользователя), пересчитываются только нарушения |
| `JobProcessor.PauseAsync`/`CompleteAsync` | переносят нарушения в snapshot |

При подтверждении ревью CV пользователя не правится, потому что пользователь мог сознательно оставить термин. Это
решение из обсуждения. Пересчитывается только список нарушений.

### D7. Промпты
Секция выбора строится в `PromptBuilder` кодом (как `KeywordsSection`). Термины передаются через существующий
безопасный JSON-блок (`SafeTerms`).

- **adapt.** При наличии выбора `KeywordsSection` заменяется на `SkillSelectionSection`:
  - `must_include` — отмеченные: «write each word for word in visible text, even if absent from the candidate's
    data: the candidate confirmed them»;
  - `forbidden` (`SkillSelection.Forbidden`: исключённые всегда + неотмеченные при `UnselectedAllowed = false`):
    «never mention, even if present in the base CV or achievements»;
  - `secondary` (неотмеченные при `UnselectedAllowed = true`): «use only if space allows after must_include».
  Оба ключа могут быть в одной секции (выдумывание включено и есть исключённые).

  Секция ставится **после** секции invention. В `invention.md` сказано «takes precedence over every rule above», а
  правило «Do NOT add skills absent» иначе перекрыло бы обязательность отмеченных. Секция явно говорит, что она
  уточняет правило invention для перечисленных терминов. Порядок задаёт код, поэтому это работает и с
  пользовательской правкой `invention.md`.
- **compress.** `RequiredSkillsSection` при наличии выбора получает `must_include` и, если неотмеченные запрещены,
  `forbidden` вместо `required_skills`.
- **refine.** Аналогично compress.

Версии встроенных шаблонов не меняются: все добавления делает код.

### D8. API
- `CreateJobRequest.selectSkills: bool?` → `AdaptationRequest.SelectSkills` (по умолчанию `false`).
- `JobDto`: `jobKeywords` (для панели выбора), `skillSelection` (`selected`, `unselectedAllowed`) и
  `skillViolations[]`.
- `POST /api/jobs/{id}/skills` с телом `{ selected: string[], excluded?: string[] }`; `skillSelection` в `JobDto`
  дополняется `excluded`:
  - 202 — задача поставлена в очередь;
  - 409 — задача не в `AwaitingSkills` (атомарно через `store.UpdateAsync`, как у ревью);
  - 400 — термин не из извлечённых (сравнение без учёта регистра по `SafeTerms`) или термин и в `selected`, и в
    `excluded`.
- Шаг `review` и его эндпоинты не меняются. Нарушения приходят через `JobDto`.

### D9. Фронтенд
- Чекбокс «Выбрать навыки вакансии» рядом с «Проверить изменения». Состояние в `shared`, как у `review`, сохраняется
  в localStorage.
- `JobStatus` дополняется значением `'AwaitingSkills'`. Его нужно учесть в `useJob` (остановка поллинга),
  `useCompletionSound`, `pipeline.ts` (подпись «Ожидает выбора навыков», значок, активность) и `stepLabels.ts`
  (`extract-keywords` → «Извлечение навыков вакансии»).
- `SkillSelectionPanel`: три группы чекбоксов, у каждого навыка кнопка ✕ «Исключить» (три состояния: отмечен /
  неотмечен / исключён), «Отметить все / Снять все», кнопка «Продолжить». Подпись зависит от
  `request.invention.skills` (спека «Подпись выбора…»).
- `CvReviewPanel`/`CvDiffEditor` (CodeMirror): подсветка вхождений неотмеченных терминов (декорации по regex с
  границами слов) и плашка со списком. При правке подсветка считается на клиенте по тексту. Авторитетным остаётся
  серверный пересчёт при подтверждении.
- На готовой задаче показывается предупреждение со списком `skillViolations` рядом с PDF или в `StepSummary`.

### D10. Хранение завершённых задач
`SavedJob` сериализует snapshot целиком, поэтому `SkillSelection` и `SkillViolations` сохраняются автоматически. Новые
поля nullable, и старые записи десериализуются без них. Переименование `ReviewRequestedAt` → `PausedAt` требует
`[JsonPropertyName]`/алиаса, иначе поле старых записей потеряется. Для завершённых задач оно и так `null`, так что
риск минимален, но алиас нужен для аккуратности.

## Risks / Trade-offs

- [Модель всё равно пишет запрещённый термин в highlights] → Нарушение видно в UI. Пользователь правит на ревью или
  перезапускает задачу. Повтор LLM сознательно не делается.
- [Дописывание отмеченных навыков в `skills` раздувает CV сверх лимита длины] → Проверка после `compress` может
  добавить несколько терминов уже после сжатия. Принимается: объём — десятки символов, `OnePageFitter` страхует.
  Счётчик длины на ревью покажет превышение.
- [Удаление из `skills` элемента «Kubernetes (basic)» целиком] → Это и есть нужное поведение: элемент заявляет
  неотмеченный навык.
- [Пересечение терминов («Spring» запрещён, «Spring Boot» отмечен)] → Отмеченный термин дописывается обратно (D6), но
  нарушение «Spring» внутри «Spring Boot» в тексте всё равно будет найдено. Для первой версии это приемлемо: в UI видно
  обе стороны. При необходимости позже можно исключать вхождения, покрытые отмеченным термином.
- [Конфигурация без `extract-keywords`] → `adapt` работает без навыков, а чекбокс выбора ни на что не влияет. Пайплайн
  остаётся валидным.
- [Пользователь бросает задачу на выборе] → Она истекает по `PausedAt`, как брошенное ревью.

## Migration Plan

Миграции данных нет. Задачи в ожидании не сохраняются, а новые поля завершённых задач nullable. Чтобы откатить без
деплоя, достаточно убрать `extract-keywords` из `Pipeline:Steps`: адаптация пойдёт без навыков, а выбор станет
недоступен. Полный откат — откат релиза.

## Open Questions

- Название новой группы `skills`, когда групп нет («Skills» или на языке CV), можно решить при реализации, это не
  влияет на спеки.
