# Tasks

## 1. Промпты и сборка промптов (Adaptation)

- [x] 1.1 Обновить `adapt-cv.md` до v8 (D4): убрать `{{ACHIEVEMENTS_FILE}}` из входных файлов, переписать шаг 3 на highlights базового CV того же работодателя, в отчёте оставить только придуманные достижения; проверить: в файле нет `ACHIEVEMENTS`, первая строка `<!-- prompt: adapt-cv v8 -->`
- [x] 1.2 Обновить `refine-cv.md` до v4 и `invention.md` до v2 (D4): убрать файл заметок и ссылки на него, в `invention` оставить «from the base CV», условие `{{#if ACHIEVEMENTS}}` сохранить; проверить: в обоих файлах нет `ACHIEVEMENTS_FILE`, а в `invention.md` есть `{{#if ACHIEVEMENTS}}`
- [x] 1.3 В `PromptBuilder` убрать `AchievementsFileName`, вложение `achievements.md` в `BuildAdaptAsync`/`BuildRefineAsync` и параметр `achievements` у `BuildRefineAsync`. Из секции «forbidden» убрать упоминание файла. В `ApplyPlaceholders` подставлять `{{ACHIEVEMENTS_FILE}}` именем файла базового CV (adapt, invention) или текущего CV (refine) (D1); проверить: тесты `PromptBuilderTests` — вложения adapt и refine не содержат `achievements.md`, текст промпта не содержит `{{ACHIEVEMENTS_FILE}}`
- [x] 1.4 Убрать `{{ACHIEVEMENTS_FILE}}` из списков плейсхолдеров в `PromptLibrary` (adapt-cv, refine-cv, invention); проверить: тест, что `Placeholders` ни одного промпта не содержит `{{ACHIEVEMENTS_FILE}}`
- [x] 1.5 Добавить тест на сохранённую правку `adapt-cv` и `invention` с `{{ACHIEVEMENTS_FILE}}`: сборка проходит, в тексте подставлено имя файла базового CV; проверить: тест проходит
- [x] 1.6 Обновить `InventionPromptTests` и `SkillSelectionPromptTests`: проверять «Do NOT invent achievements» и отсутствие `achievements.md`; проверить: `dotnet test backend/tests/CvAccelerator.Adaptation.Tests` зелёный

## 2. Модель, API и хранение (Core, Api, Infrastructure)

- [x] 2.1 Убрать `AdaptationRequest.Achievements`, передачу достижений в `CvRefinementService` и `JobsEndpoints`; удалить `AchievementsText` и `UserTextKeys.Achievements`; `InventionPolicy.Achievements` оставить; проверить: решение собирается (`dotnet build`), `InventionPolicy` содержит `Achievements`
- [x] 2.2 Убрать `CreateJobRequest.Achievements`, `ProfileDto.Achievements` (D5) и эндпоинт `PUT /api/profile/achievements`, обновить `CvAccelerator.Api.http`; проверить: API-тесты — `GET /api/profile` без поля `achievements`, `PUT /api/profile/achievements` отвечает 404/405, `POST /api/jobs` с полем `achievements` создаёт задачу, а в промпт текст не попадает
- [x] 2.3 Удалить `AchievementsOptions`, его регистрацию в DI, секцию `Achievements` в `appsettings.json` и импорт достижений в `LegacyFileImporter` (импорт промптов оставить); проверить: приложение стартует, существующие тесты импорта промптов (если есть) проходят
- [x] 2.4 Убрать `achievements = ""` из тел запросов в `CompressJobTests` и `SkillSelectionApiTests`; проверить: `dotnet test backend` полностью зелёный
- [x] 2.5 Обновить `docs/spec/01-domain-model.md`, `03-adaptation.md`, `07-persistence.md`, `08-http-api.md`, `10-configuration-ops.md`, `docs/spec/README.md` и `.env.example` (убрать `Achievements__DefaultFile`, отметить, что строка в БД больше не читается); проверить: `grep -rniE "achievements|достижения по работе"` по этим файлам находит только политику выдумывания

## 3. Frontend

- [x] 3.1 Удалить `AchievementsEditor.tsx`, `lib/achievements.ts`, `ACHIEVEMENTS_TAB`, вкладку и её статус в `VacancyWorkspace`; проверить: вкладки «Достижения по работе» в UI нет, остальные вкладки исходных данных переключаются
- [x] 3.2 Убрать `achievements` из `App.tsx` (автосохранение, `shared`), `useProfile` (`useSaveAchievements`, миграция `cvacc.achievements`), `api/profile.ts` (`saveAchievements`) и `api/types.ts` (`CreateJobRequest.achievements`, `ProfileDto.achievements`); `InventionPolicy.achievements` и `InventionSelect` оставить; проверить: `npm run build` и `npm run lint` в `frontend` проходят без ошибок
- [x] 3.3 Обновить `docs/spec/09-frontend.md`; проверить: документ не описывает вкладку достижений, а переключатель «Достижения» в выдумывании описан

## 4. Интеграционная проверка

- [x] 4.1 Обновить `README.md`, `docs/architecture.md` и `docs/plans/invention-categories.md` (там, где речь о заметках); проверить: `grep -rniE "achievements.md|ACHIEVEMENTS_FILE|profile/achievements"` по репозиторию (без `bin`, `obj`, `wwwroot`, `openspec/changes/archive`) находит только этот change и подстановку старого плейсхолдера
- [ ] 4.2 Запустить приложение и создать задачу адаптации: она проходит до PDF, в логах или метаданных версия `adapt-cv v8 + invention v2`, вкладки достижений нет; проверить: вручную через UI
- [x] 4.3 Выполнить `openspec validate remove-work-achievements --strict`; проверить: валидация проходит

## Workflow follow-up

- Заархивировать change после реализации и ревью (`openspec archive remove-work-achievements`).
