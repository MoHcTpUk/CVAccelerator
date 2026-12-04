# Tasks

## 1. Видимый текст и сопоставление терминов (Core)

- [ ] 1.1 Добавить `CvVisibleText.Enumerate(CvDocument)` с путями полей (D5) и переписать `CvTextLength.Count` поверх него; проверить: существующие тесты `CvTextLengthTests` проходят без изменений, новый тест проверяет пути `basics.summary`, `work[i].highlights[j]`, `skills[i].keywords[j]`
- [ ] 1.2 Вынести сопоставление термина целым словом без учёта регистра из `ResumeMatcherScorer` в Core (`TermMatcher`) и перевести скорер на него; проверить: golden-тесты `AtsScoreTests` проходят, unit-тест «Java» не находится в «JavaScript»

## 2. Модель выбора и проверка

- [ ] 2.1 Добавить `SkillSelection`, `SkillViolation`, `ArtifactKeys.SkillSelection`/`SkillViolations`, `JobKeywords.Restrict(selection)` (D4); проверить: unit-тест `Restrict` оставляет в каждом списке только отмеченные термины
- [ ] 2.2 Реализовать `SkillSelectionGuard.Apply` (D6): удаление неотмеченных из `skills` при `UnselectedAllowed = false`, удаление пустых групп, нарушения в имени группы и прочих видимых полях, дописывание отсутствующих отмеченных; проверить: unit-тесты на сценарии спеки «Агент пропустил навык», «Навык из базового CV», «Навык в highlights», «Неотмеченный навык в CV» (при `UnselectedAllowed = true` ничего не меняется), «Часть другого слова», случай «Spring»/«Spring Boot»

## 3. Шаг `extract-keywords` и пауза

- [ ] 3.1 Добавить `AdaptationRequest.SelectSkills` и `CreateJobRequest.selectSkills` (по умолчанию `false`); проверить: тест API, где задача без поля создаётся с `SelectSkills = false`
- [ ] 3.2 Добавить `ExtractKeywordsStep : IPipelineCheckpoint` (D1), зарегистрировать, вставить первым в `Pipeline:Steps`; убрать извлечение из `CvAdaptationStep` (берёт `JobKeywords` через `TryGet`); проверить: тесты шага «нет вакансии — без LLM», «ошибка извлечения — предупреждение, без паузы и артефактов», «выбор выключен — без паузы», «выбор включён — пауза»; `PipelineValidationService` принимает новую конфигурацию
- [ ] 3.3 Добавить `JobStatus.AwaitingSkills`, переименовать `ReviewRequestedAt` → `PausedAt` с алиасом для десериализации, учесть новый статус в `IsExpired` и отмене (D2, D10); проверить: тесты «брошенный выбор истекает», «задачу в ожидании выбора можно отменить», старая сохранённая задача с `reviewRequestedAt` десериализуется
- [ ] 3.4 В `JobProcessor` разветвить `PauseAsync` и возобновление по `PausedAtStep` (D3): для `extract-keywords` сохранять `JobKeywords` без CV, при возобновлении класть `JobKeywords` и `SkillSelection` в контекст и не требовать `approvedCv`; проверить: интеграционный тест «пауза на выборе → подтверждение → адаптация получает выбор», существующие тесты ревью проходят
- [ ] 3.5 Обновить `docs/spec/02-pipeline-jobs.md` (новый шаг, статус, возобновление) и `docs/spec/10-configuration-ops.md` (`Pipeline:Steps`); проверить: документы описывают `extract-keywords` и `AwaitingSkills`

## 4. API выбора

- [ ] 4.1 Добавить в `JobDto` поля `jobKeywords`, `skillSelection`, `skillViolations` (D8); проверить: `GET /api/jobs/{id}` для задачи в `AwaitingSkills` возвращает извлечённые навыки
- [ ] 4.2 Добавить `POST /api/jobs/{id}/skills` (202 / 409 / 400) с атомарным переходом из `AwaitingSkills` и фиксацией `UnselectedAllowed` из `Invention.Skills`; пример в `CvAccelerator.Api.http`; проверить: интеграционные тесты на сценарии «Выбор подтверждён», «Задача не ждёт выбора», «Чужой навык»
- [ ] 4.3 Описать поля и эндпоинт в `docs/spec/08-http-api.md`; проверить: документ содержит тело запроса и коды ответов

## 5. Промпты

- [ ] 5.1 В `PromptBuilder` добавить `SkillSelectionSection` для adapt (`must_include` + `forbidden`/`secondary`) и ставить её после секции invention, а при наличии выбора не добавлять `KeywordsSection` (D7); проверить: тесты `PromptBuilderTests` — оба режима, секция идёт после invention, термины проходят через `SafeTerms`, без выбора промпт не меняется
- [ ] 5.2 В секциях compress и refine при наличии выбора передавать `must_include` и `forbidden` вместо `required_skills`; проверить: тест на сценарий «Сжатие с выбором навыков» из дельты `cv-length-limit`
- [ ] 5.3 Обновить `docs/spec/03-adaptation.md` (выбор навыков в промптах и приоритет над invention); проверить: документ описывает оба режима

## 6. Проверка в пайплайне, доработке и ревью

- [ ] 6.1 Вызывать `SkillSelectionGuard` после парсинга в `CvAdaptationStep` и после сжатия в `CompressStep`, писать нарушения в артефакт и сообщение шага; проверить: тест пайплайна, где сжатие вернуло неотмеченный навык в `skills` и он удалён
- [ ] 6.2 Вызывать проверку в `CvRefinementService` после доработки и сжатия; проверить: тест доработки с нарушением в highlights сохраняет нарушение в snapshot
- [ ] 6.3 Переносить нарушения в snapshot в `PauseAsync`/`CompleteAsync`; при возобновлении после ревью пересчитывать только нарушения по одобренному CV, не меняя его; проверить: тест «Пользователь убрал нарушение», тест «Без ревью» — задача завершается с PDF и нарушением
- [ ] 6.4 Считать ATS-скор по `JobKeywords.Restrict(selection)` в `ReviewStep` и `JobProcessor` при наличии выбора; обновить `docs/spec/06-ats-scoring.md`; проверить: тест «Снятый навык не снижает скор»

## 7. Фронтенд

- [ ] 7.1 Добавить `'AwaitingSkills'`, поля `JobDto` и `selectSkills` в `api/types.ts`/`api/jobs.ts`; учесть статус в `useJob`, `useCompletionSound`, `lib/pipeline.ts`, подпись шага в `lib/stepLabels.ts`; проверить: `yarn build` и `oxlint` проходят, поллинг останавливается на `AwaitingSkills`
- [ ] 7.2 Добавить чекбокс «Выбрать навыки вакансии» рядом с «Проверить изменения» с сохранением в localStorage и передачей при создании задачи; проверить вручную: значение переживает перезагрузку и уходит в запросе
- [ ] 7.3 Сделать `SkillSelectionPanel` (три группы, пустые скрыты, всё отмечено, подпись по `invention.skills`, «Продолжить») и показывать его для `AwaitingSkills` в `VacancyWorkspace`; проверить вручную на задаче с выбором: обе подписи, подтверждение продолжает пайплайн
- [ ] 7.4 Подсвечивать неотмеченные термины в `CvDiffEditor` и показывать плашку нарушений в `CvReviewPanel`, пересчитывая подсветку при правке; проверить вручную: подсветка исчезает после удаления термина, подтверждение доступно
- [ ] 7.5 Показывать предупреждение со списком `skillViolations` на завершённой задаче; проверить вручную на задаче без ревью с нарушением
- [ ] 7.6 Обновить `docs/spec/09-frontend.md`; проверить: документ описывает чекбокс, панель выбора и показ нарушений

## 8. Интеграционная проверка

- [ ] 8.1 Прогнать `dotnet test` по решению и `scripts/smoke-api.sh`; вручную пройти сценарий: задача с выбором и ревью при `Invention.Skills = off`, снятый навык из базового CV, проверка нарушений на ревью, готовый PDF; проверить: все тесты зелёные, сценарий проходит

## Workflow follow-up

- Заархивировать change после реализации и проверки (`openspec archive vacancy-skill-selection`), синхронизировав спеки `vacancy-skill-selection` и `cv-length-limit`.
