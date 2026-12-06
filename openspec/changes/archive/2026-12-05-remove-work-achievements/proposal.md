# Proposal

## Why

Вкладка «Достижения по работе» дублирует базовый CV: всё, что пользователь хочет заявить о своей работе, уже лежит в
`work[].highlights` базового CV. Второй источник фактов добавляет поле, которое надо заполнять и синхронизировать.
Он раздувает промпты (лишний файл `achievements.md`, правила сопоставления заметок с работодателями) и оставляет
агенту возможность брать факты не оттуда, где пользователь их ведёт.

## What Changes

- **BREAKING** Убирается вкладка «Достижения по работе» в UI вместе с редактором, автосохранением и миграцией из
  `localStorage`.
- **BREAKING** Убирается эндпоинт `PUT /api/profile/achievements`. Из `GET /api/profile` пропадает поле
  `achievements`, а из тела `POST /api/jobs` — поле `achievements`. Если старый клиент его пришлёт, оно игнорируется.
- Промпты `adapt-cv`, `refine-cv` и `invention` больше не получают файл `achievements.md` и не упоминают его.
  Единственный источник фактов о кандидате — базовый CV (при доработке — текущий CV). Версии промптов повышаются.
- Плейсхолдер `{{ACHIEVEMENTS_FILE}}` убирается из списка плейсхолдеров редактора промптов. Если отредактированный
  пользователем промпт его ещё содержит, сборка промпта не ломается (см. design).
- Секция «forbidden» в выборе навыков вакансии больше не упоминает `achievements.md`.
- Убираются настройка `Achievements:DefaultFile`, `AchievementsOptions`, импорт достижений из файла в
  `LegacyFileImporter`, `AchievementsText` и ключ `UserTextKeys.Achievements`.
- Переключатель «Достижения» в блоке «Что можно придумать» (`InventionPolicy.Achievements`) **остаётся**: он разрешает
  агенту придумывать достижения и к удаляемым заметкам не относится. Меняется только формулировка в `invention.md`:
  «из базового CV» вместо «из базового CV или `achievements.md`».
- Обновляются документы `docs/spec/*`, `docs/architecture.md`, `README.md` и `.env.example`.

## Capabilities

### New Capabilities
- `cv-candidate-data`: откуда агент берёт факты о кандидате при адаптации и доработке CV. Единственный источник —
  базовый (или текущий) CV, отдельных заметок о достижениях нет. Политика выдумывания достижений по-прежнему
  управляется `InventionPolicy.Achievements`.

### Modified Capabilities
<!-- Нет: в существующих спеках слово «достижения» означает highlights в CV, а не заметки пользователя. -->

## Impact

- Backend: `CvAccelerator.Core` (`AdaptationRequest`, `UserTexts`), `CvAccelerator.Adaptation` (`PromptBuilder`,
  `PromptLibrary`, `CvRefinementService`, промпты `adapt-cv.md`, `refine-cv.md`, `invention.md`),
  `CvAccelerator.Api` (`CreateJobRequest`, `ProfileDto`, `ProfileEndpoints`, `JobsEndpoints`, `.http`,
  `appsettings.json`), `CvAccelerator.Infrastructure` (`AchievementsOptions`, `LegacyFileImporter`, регистрация DI).
- Frontend: `AchievementsEditor`, `lib/achievements.ts`, `lib/pipeline.ts`, `VacancyWorkspace`, `App.tsx`,
  `useProfile`, `api/profile.ts`, `api/types.ts`.
- Тесты: `InventionPromptTests`, `CompressJobTests`, `SkillSelectionApiTests` и тесты на `achievements.md` и профиль.
- Данные: строка `achievements` в таблице пользовательских текстов больше не читается. Она остаётся в БД, её никто
  не удаляет.
- Внешних зависимостей изменение не добавляет.
