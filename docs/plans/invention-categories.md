# Выдумывание в адаптации резюме: разрешения по категориям

**Статус:** план утверждён, реализация не начата. Написан относительно коммита `f40de73`.

## Context
Сейчас чекбокс «Придумывать» работает по принципу «всё или ничего»: `AllowInvention` выбирает одну из двух секций промпта в `PromptBuilder`. Нужно разрешать выдумывание отдельно для трёх категорий: навыки, метрики, достижения/проекты. По умолчанию всё запрещено, как и сейчас.

## Изменения

### Backend
1. **`backend/src/CvAccelerator.Core/Jobs/AdaptationRequest.cs`**: добавить `public sealed record InventionPolicy(bool Skills = false, bool Metrics = false, bool Achievements = false)` со `static None`. Заменить `bool AllowInvention = false` на `InventionPolicy? Invention = null`; `null` означает полный запрет. Обновить `<param>`-комментарий.
2. **`backend/src/CvAccelerator.Api/Contracts/CreateJobRequest.cs`**: заменить `bool? AllowInvention` на `InventionPolicy? Invention = null`, обновить XML-комментарий. Нужен `using CvAccelerator.Core.Jobs;`.
3. **`backend/src/CvAccelerator.Api/Endpoints/JobsEndpoints.cs:85`**: передавать `body.Invention` вместо `body.AllowInvention ?? false`.
4. **`backend/src/CvAccelerator.Adaptation/Prompts/PromptBuilder.cs`**: убрать `AllowInventionSection` и `ForbidInventionSection`, добавить `InventionSection(InventionPolicy)`. Он собирает одну секцию `## Invented content`; вызов идёт через существующий `ApplyPlaceholders(prompt, text)` на том же месте, строка 79 (после `KeywordsSection`, до `ExtraPrompt`): `request.Invention ?? InventionPolicy.None`.

Секция всегда начинается так:
> This section takes precedence over every rule above, including the ATS keywords section.
>
> Everything not explicitly allowed here must come from the base CV or `{{ACHIEVEMENTS_FILE}}`. You may rephrase, reorder and shorten it, but must keep its facts and numbers.

Дальше по одному пункту на категорию:

| Категория | Разрешено | Запрещено |
|---|---|---|
| Навыки | You MAY add skills and technologies required by the vacancy even if they are absent from the candidate's data. | Do NOT add skills or technologies absent from the candidate's data. Leave out a vacancy keyword rather than claim experience the candidate has not stated, even if that lowers the ATS score. |
| Метрики | You MAY add invented metrics to highlights when that makes the CV a better fit. They must look genuine and realistic for the role, employer and period. | Do NOT invent or change metrics: every number must come from the candidate's data. |
| Достижения | You MAY invent achievements, projects and responsibilities absent from the candidate's data, as long as they are plausible for the role, employer and period and match the vacancy. | Do NOT invent achievements, projects or responsibilities. |

Комбинации работают так: метрики без достижений добавляют цифры только к реальным пунктам, достижения без метрик дают новые пункты без выдуманных цифр.

`adapt-cv.md` и `refine-cv.md` не меняются: отчёт агента уже называет выдуманные пункты (`adapt-cv.md:42`), а уточнение по-прежнему запрещает выдумывать сверх инструкций (`refine-cv.md:26`).

### Frontend
5. **`frontend/src/api/types.ts`**: добавить `InventionPolicy { skills: boolean; metrics: boolean; achievements: boolean }`, заменить `allowInvention?` на `invention?: InventionPolicy`.
6. **`frontend/src/App.tsx`**: вместо `ALLOW_INVENTION_STORAGE_KEY` (`cvacc.allowInvention`) завести три ключа через существующий `useLocalStorage`: `cvacc.inventSkills`, `cvacc.inventMetrics`, `cvacc.inventAchievements`. В `shared` передавать `invention` и `onInventionChange(changes: Partial<InventionPolicy>)`. Значение включено только при `=== 'true'`.
7. **`frontend/src/components/VacancyWorkspace.tsx`**: обновить `SharedInput` (строки 55-56), деструктуризацию (строка 72) и `buildRequest` (строка 93). В футере (строки 397-404) вместо одного чекбокса показать подпись «Придумывать:» и три чекбокса `footer-checkbox`: «Навыки», «Метрики», «Достижения».

`.app-footer` уже использует `flex-wrap: wrap`, поэтому правка `frontend/src/App.css` может не понадобиться. Нужно посмотреть результат: футер выравнивает элементы по `align-items: flex-end`.

### Что не делаем
- Миграции старого значения нет: это прототип, флаг появился в последнем коммите, а сброс ведёт к безопасному варианту (всё запрещено).
- Автотесты не пишем. Единственный вызов `AdaptationRequest` в тестах (`AtsScoreTests.cs:131`) использует пять аргументов, поэтому замена параметра его не ломает.

## Проверка
- Backend: `dotnet build backend/CvAccelerator.slnx`.
- Frontend: `npm run build` и `npm run lint` в `frontend/`.
- Запустить приложение, убедиться, что три чекбокса видны, не ломают футер и сохраняются после перезагрузки.
- Запустить задания с разными комбинациями (ничего; только навыки; только метрики; всё) и проверить секцию `## Invented content` в отладочном `prompt.md` задания.
- Сравнить результат с резюме: при выключенных категориях соответствующего выдуманного контента быть не должно.
