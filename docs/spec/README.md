# CV Accelerator — функциональная спецификация (as-is, для переписывания)

> **Назначение документа.** Полное описание **работающего** функционала CV Accelerator на момент коммита `e5cb3df`
> (2026-11-15) — основа для плана реализации той же программы на новой архитектуре агентами (AI-First).
> Описывается **что** система делает и **по каким правилам**, а не как устроен текущий код. Пути к текущему коду
> (`Источник`) даны только для сверки поведения.

## Как пользоваться

- Каждая функция имеет **стабильный якорь `F<N>`** (`<a id="FN">`), сквозная нумерация F1…F150. Ссылка:
  `docs/spec/<файл>.md#F<N>`. План новой реализации и задачи агентам должны ссылаться на эти якоря
  (например: «Реализовать F18, F20–F22; приёмка — критерии F18»).
- Новые функции добавляются **с номерами > F150**; существующие номера не переиспользуются и не перенумеровываются.
  Удалённая функция помечается «удалено» вместо удаления якоря.
- Структура описания функции: назначение → поведение (нумерованные шаги/правила) → граничные случаи и ошибки
  (тексты сообщений — дословно, они видны пользователю) → связи (ссылки на другие F) → источник → критерии приёмки.
- **Тексты для пользователя — по-русски и дословно** (сообщения ошибок, подписи UI). Идентификаторы, имена полей
  JSON, ключи конфигурации, имена шагов — как есть.
- Нормативные артефакты, которые переносятся **без изменений** (не пересказываются здесь полностью):
  - `backend/src/CvAccelerator.Adaptation/Prompts/{adapt-cv,refine-cv,extract-job-keywords}.md` — встроенные промпты ([F43](03-adaptation.md#F43));
  - `templates/latex/default/{cv.tex.scriban,resume.cls,README.md}` — шаблон CV ([F66](05-rendering-pdf.md#F66));
  - `backend/tests/CvAccelerator.Scoring.Tests/Golden/*` — эталоны ATS score ([F79](06-ats-scoring.md#F79));
  - `docs/orca-integration.md` + `docs/orca-fixtures/` — протокол Orca CLI ([F53](04-llm-providers.md#F53)–[F57](04-llm-providers.md#F57));
  - `samples/base-cv.json`, `samples/vacancy-example.txt` — тестовые данные.

## Что это за продукт

Однопользовательское локальное веб-приложение: пользователь вставляет текст вакансии, а система адаптирует его
базовое CV (JSON Resume) под вакансию с помощью LLM (Orca → Claude Code или OpenRouter → любая модель) и выдаёт
**одностраничный PDF A4, оптимизированный под ATS**. Дополнительно: проверка и правка изменений в diff перед сборкой
PDF, доработка CV агентом по описанию правок, ATS score «до/после», история отправленных CV с пометками и CSV-экспортом,
редактор промптов, список источников вакансий, несколько вакансий параллельно.

```
React SPA ──HTTP/JSON (поллинг)──▶ API ──▶ очередь ──▶ процессор ──▶ пайплайн
                                    │                                 ├─ adapt        JSON → JSON (LLM)
                                    │                                 ├─ review       ATS score; пауза: diff/правка/доработка
                                    │                                 ├─ render-latex JSON → LaTeX (шаблон)
                                    │                                 └─ export-pdf   LaTeX → PDF (Tectonic, 1 стр. A4)
                                    ├─ PostgreSQL: история, базовое CV, достижения, промпты, источники
                                    └─ в памяти: задачи, PDF (TTL 2 ч)
```

## Модули

| # | Файл | Якоря | Содержание |
|---|---|---|---|
| 01 | [01-domain-model.md](01-domain-model.md) | F1–F12 | CV, запрос, состояние задачи, артефакты, достижения, записи БД |
| 02 | [02-pipeline-jobs.md](02-pipeline-jobs.md) | F13–F32 | Пайплайн, очередь, процессор, пауза/ревью/доработка/отмена, TTL, файлы |
| 03 | [03-adaptation.md](03-adaptation.md) | F33–F45 | Шаги adapt/review, ключевые слова, промпты, выдумывание, LLM-абстракция |
| 04 | [04-llm-providers.md](04-llm-providers.md) | F46–F60 | OpenRouter, Orca |
| 05 | [05-rendering-pdf.md](05-rendering-pdf.md) | F61–F73 | LaTeX-рендер, экранирование, шаблон, Tectonic, подгонка под 1 страницу |
| 06 | [06-ats-scoring.md](06-ats-scoring.md) | F74–F79 | ATS score (порт Resume Matcher) |
| 07 | [07-persistence.md](07-persistence.md) | F80–F87 | PostgreSQL, миграции, хранилища, фоновые сервисы БД |
| 08 | [08-http-api.md](08-http-api.md) | F88–F108 | Все эндпоинты, DTO, коды и тексты ошибок |
| 09 | [09-frontend.md](09-frontend.md) | F109–F140 | Весь UI |
| 10 | [10-configuration-ops.md](10-configuration-ops.md) | F141–F150 | Конфиг, .env, логи, health, старт, Docker, скрипты |

## Сквозные пользовательские сценарии

Используются как приёмочные E2E-сценарии новой реализации.

| Сценарий | Шаги | Функции |
|---|---|---|
| **S1. Адаптация с проверкой** | ввести вакансию → (CV и достижения уже сохранены) → выбрать провайдера/модель → «Адаптировать» → прогресс шагов → `AwaitingReview`, звук → diff, ATS score base→current → правка → «Подтвердить и собрать PDF» → предпросмотр, скачивание | F115–F124, F18, F20, F33–F36, F38–F40, F22, F125–F129, F23, F25, F61, F68, F21, F130, F133 |
| **S2. Адаптация без проверки** | галочка «Проверить изменения» выкл. → шаги `adapt → render-latex → export-pdf` (review скрыт, но score считается) → PDF | F18, F36, F21, F128 |
| **S3. Доработка агентом** | на ревью ввести «Описание правок» → «Доработать агентом» → агент → снова `AwaitingReview` с новым CV и отчётом; ошибка агента → назад на ревью с сообщением | F24, F42, F129 |
| **S4. Пересборка готового PDF** | после `Succeeded` (ещё не «Отправлено») поправить CV в ревью → «Пересобрать PDF» | F23 (`ReopenReview`), F6, F129 |
| **S5. «Отправлено» и история** | комментарий → «Отправлено» → запись в истории → пометки (цвет, избранное, ответили/отказано), поиск, плитки-фильтры, CSV; через 14 дней без ответа — «Проигнорировали» | F99, F132, F135, F82, F83, F100–F104 |
| **S6. Повторная подача в компанию** | ввод компании → «Уже отправляли …» → клик → история с подсветкой строки | F118, F135 |
| **S7. Параллельные вакансии** | «+» → вторая вакансия → обе задачи идут параллельно (до MaxConcurrency), вкладки показывают статусы; перезагрузка страницы не теряет прогресс | F112, F20, F125 |
| **S8. Отмена** | «Отмена» в Queued/Running/AwaitingReview → `Cancelled`, шаг «Выполнение отменено»; закрытие вкладки с активной задачей отменяет её | F26, F98, F132, F112 |
| **S9. Без вакансии / офлайн** | пустая вакансия → «Сгенерировать без адаптации» → PDF из базового CV; или `Pipeline__Steps__0=copy-base-cv` | F33, F17, F146 |
| **S10. Редактирование промптов** | «Промпты» → правка → «Сохранить» → следующая задача использует новую версию (`custom-<hash>`) → «Сбросить по умолчанию» | F37, F105, F136 |
| **S11. Источники вакансий** | добавить/изменить/удалить, перетащить порядок | F85, F107, F137 |
| **S12. Ошибки и диагностика** | неверный JSON CV → 400/подсказка; Orca не запущена → баннер и ошибка шага с «Подробностями»; CV не влезает на страницу → ошибка шага с историей попыток | F2, F131, F134, F58, F68 |
| **S13. Скачивание промежуточных результатов** | на каждом шаге «Скачать CV (JSON)» / «Скачать LaTeX» / «Скачать PDF» | F28, F94, F126 |

## Нефункциональные требования (обязательны и для новой архитектуры)

- **NFR1. ATS-качество PDF:** одна страница A4, извлекаемый текст с настоящими пробелами, кириллица, одна колонка,
  стандартные заголовки, метаданные Title/Author/Subject/Keywords ([F66](05-rendering-pdf.md#F66), [F68](05-rendering-pdf.md#F68)).
- **NFR2. Длительные задачи асинхронны:** LLM-шаг — от 30 с до 15 мин; API не блокируется, прогресс доступен
  поллингом раз в секунду; перезагрузка страницы не прерывает задачу.
- **NFR3. Без скрытых повторов:** ни шаги, ни LLM-вызовы не ретраятся автоматически; первая ошибка останавливает
  задачу с понятным сообщением по-русски и `details` для диагностики ([F15](02-pipeline-jobs.md#F15)).
- **NFR4. Безопасность промптов:** вакансия и извлечённые из неё термины — данные, не инструкции
  ([F39](03-adaptation.md#F39), [F43](03-adaptation.md#F43)); данные агенту передаются файлами, не через argv ([F53](04-llm-providers.md#F53)).
- **NFR5. LaTeX-инъекции невозможны:** всё содержимое CV экранируется до шаблона ([F62](05-rendering-pdf.md#F62), [F63](05-rendering-pdf.md#F63));
  Tectonic запускается с `--untrusted`.
- **NFR6. Конфигурируемость без кода:** всё внешнее (пути к `orca`/`tectonic`, таймауты, лимиты, шаги) — через
  конфиг/переменные окружения; машинно-специфичных путей в коде нет ([F141](10-configuration-ops.md#F141)).
- **NFR7. Расширяемость пайплайна:** новый шаг/провайдер/шаблон добавляется без правки существующих
  ([F13](02-pipeline-jobs.md#F13), [F44](03-adaptation.md#F44), [F66](05-rendering-pdf.md#F66)).
- **NFR8. Совместимость данных:** существующая БД пользователя открывается без потерь ([F81](07-persistence.md#F81));
  наследуемые файлы/`localStorage` импортируются ([F86](07-persistence.md#F86), [F117](09-frontend.md#F117)).
- **NFR9. Наблюдаемость:** структурные логи со скоупом задачи; поллинг не засоряет логи; `/health` по внешним
  зависимостям ([F143](10-configuration-ops.md#F143), [F144](10-configuration-ops.md#F144)).
- **NFR10. Развёртывание:** один процесс (UI + API) и Docker-образ с прогретым кэшем Tectonic и PostgreSQL рядом
  ([F147](10-configuration-ops.md#F147), [F148](10-configuration-ops.md#F148)).
- **NFR11. Локальное однопользовательское приложение:** аутентификации нет; ресурсы — ПК пользователя.

## Глобальные инварианты

1. CV везде — JSON Resume; неизвестные поля сохраняются ([F1](01-domain-model.md#F1)).
2. Сравнение CV (diff, «edited») — только по канонической сериализации ([F2](01-domain-model.md#F2)).
3. Контакты, работодатели, даты, образование агент не меняет (промпт, [F43](03-adaptation.md#F43)).
4. Score необязателен и никогда не валит задачу ([F74](06-ats-scoring.md#F74)); извлечение ключевых слов не валит адаптацию ([F33](03-adaptation.md#F33)).
5. Одна запись истории на задачу; «Отправлено» только для `Succeeded` ([F99](08-http-api.md#F99)).
6. После «Отправлено» CV задачи нельзя переподтвердить ([F23](02-pipeline-jobs.md#F23)).
7. Задачи и PDF не переживают перезапуск; история — переживает ([F30](02-pipeline-jobs.md#F30), [F82](07-persistence.md#F82)).
8. Пауза возможна только в контрольной точке; возобновлённый пайплайн видит только её артефакты ([F14](02-pipeline-jobs.md#F14), [F16](02-pipeline-jobs.md#F16)).

## Не реализовано (вне текущего функционала, кандидаты)

SSE/WebSocket-прогресс (`/api/jobs/{id}/events`), персистентное хранилище задач, горизонтальное масштабирование,
другие агенты Orca кроме Claude Code (конфигурируемо, не проверялось), шаги `cover-letter`/`translate`/`export-docx`,
аутентификация. Существующие планы: `docs/plan/` (история реализации), `docs/plans/invention-categories.md` (уже реализовано — [F40](03-adaptation.md#F40)).

## Глоссарий

| Термин | Значение |
|---|---|
| Базовое CV | CV пользователя в JSON Resume, хранится в БД (`user_texts.base-cv`) |
| Задача (job) | одна адаптация одной вакансии; живёт в памяти с TTL |
| Шаг (step) | этап пайплайна: `adapt`, `copy-base-cv`, `review`, `render-latex`, `export-pdf` |
| Артефакт | типизированный результат шага (`adapted-cv`, `latex`, `pdf`, …) |
| Контрольная точка | шаг, после которого возможна пауза (`review`) |
| Ревью | проверка пользователем diff базового и предложенного CV |
| Предложенное / подтверждённое / итоговое CV | после адаптации или доработки / присланное пользователем / из которого собран PDF |
| Доработка (refine) | повторный вызов агента по «Описанию правок» |
| Провайдер / агент / модель | `orca`/`openrouter` / `claude-code` (у Orca) / id модели |
| Воркер Orca | supervised-процесс Claude Code, запущенный Orca по заданию |
| Подача (application) | запись истории после «Отправлено» |
| ATS score | оценка 0–100 совпадения CV с вакансией (Resume Matcher) |
| Подгонка (fit) | уплотнение вёрстки, пока PDF не станет одностраничным |

## Реестр функций

| Якорь | Функция | Файл |
|---|---|---|
| [F1](01-domain-model.md#F1) | Модель CV (JSON Resume + расширения `meta`) | `01-domain-model.md` |
| [F2](01-domain-model.md#F2) | Разбор и каноническая сериализация CV | `01-domain-model.md` |
| [F3](01-domain-model.md#F3) | Входной запрос задачи (`AdaptationRequest`) и политика выдумывания | `01-domain-model.md` |
| [F4](01-domain-model.md#F4) | Состояние задачи (`JobSnapshot`) и статусы | `01-domain-model.md` |
| [F5](01-domain-model.md#F5) | Применение прогресса шага к задаче (`Apply`) | `01-domain-model.md` |
| [F6](01-domain-model.md#F6) | Переходы «Отмена» и «Повторное открытие ревью» | `01-domain-model.md` |
| [F7](01-domain-model.md#F7) | Артефакты пайплайна | `01-domain-model.md` |
| [F8](01-domain-model.md#F8) | Формат достижений и склейка для промпта | `01-domain-model.md` |
| [F9](01-domain-model.md#F9) | Идентификатор задачи | `01-domain-model.md` |
| [F10](01-domain-model.md#F10) | Запись истории подач (`Application`) | `01-domain-model.md` |
| [F11](01-domain-model.md#F11) | Источник вакансий (`Source`) | `01-domain-model.md` |
| [F12](01-domain-model.md#F12) | Тексты пользователя (ключ → текст) | `01-domain-model.md` |
| [F13](02-pipeline-jobs.md#F13) | Контракт шага пайплайна и контрольной точки | `02-pipeline-jobs.md` |
| [F14](02-pipeline-jobs.md#F14) | Конфигурация и валидация цепочки при старте | `02-pipeline-jobs.md` |
| [F15](02-pipeline-jobs.md#F15) | Выполнение пайплайна (runner) | `02-pipeline-jobs.md` |
| [F16](02-pipeline-jobs.md#F16) | Пауза на проверку и возобновление (семантика) | `02-pipeline-jobs.md` |
| [F17](02-pipeline-jobs.md#F17) | Шаг `copy-base-cv` (офлайн-режим) | `02-pipeline-jobs.md` |
| [F18](02-pipeline-jobs.md#F18) | Создание задачи | `02-pipeline-jobs.md` |
| [F19](02-pipeline-jobs.md#F19) | Очередь задач | `02-pipeline-jobs.md` |
| [F20](02-pipeline-jobs.md#F20) | Фоновый процессор задач | `02-pipeline-jobs.md` |
| [F21](02-pipeline-jobs.md#F21) | Успешное завершение задачи | `02-pipeline-jobs.md` |
| [F22](02-pipeline-jobs.md#F22) | Обработка паузы | `02-pipeline-jobs.md` |
| [F23](02-pipeline-jobs.md#F23) | Подтверждение ревью (approve) | `02-pipeline-jobs.md` |
| [F24](02-pipeline-jobs.md#F24) | Доработка CV агентом по «Описанию правок» (refine) | `02-pipeline-jobs.md` |
| [F25](02-pipeline-jobs.md#F25) | Пересчёт ATS score при изменении CV | `02-pipeline-jobs.md` |
| [F26](02-pipeline-jobs.md#F26) | Отмена задачи | `02-pipeline-jobs.md` |
| [F27](02-pipeline-jobs.md#F27) | Падение задачи | `02-pipeline-jobs.md` |
| [F28](02-pipeline-jobs.md#F28) | Скачиваемые результаты шагов | `02-pipeline-jobs.md` |
| [F29](02-pipeline-jobs.md#F29) | Именование файлов результата | `02-pipeline-jobs.md` |
| [F30](02-pipeline-jobs.md#F30) | Хранилище задач в памяти и TTL | `02-pipeline-jobs.md` |
| [F31](02-pipeline-jobs.md#F31) | Временные рабочие папки задач | `02-pipeline-jobs.md` |
| [F32](02-pipeline-jobs.md#F32) | Упорядоченная доставка прогресса и запись состояния | `02-pipeline-jobs.md` |
| [F33](03-adaptation.md#F33) | Шаг `adapt` — адаптация CV под вакансию | `03-adaptation.md` |
| [F34](03-adaptation.md#F34) | Разбор ответа модели в CV | `03-adaptation.md` |
| [F35](03-adaptation.md#F35) | Извлечение требований вакансии (job keywords) | `03-adaptation.md` |
| [F36](03-adaptation.md#F36) | Шаг `review` — контрольная точка: ATS score и пауза | `03-adaptation.md` |
| [F37](03-adaptation.md#F37) | Библиотека редактируемых промптов | `03-adaptation.md` |
| [F38](03-adaptation.md#F38) | Сборка промпта адаптации (`adapt-cv`) | `03-adaptation.md` |
| [F39](03-adaptation.md#F39) | Секция «ATS keywords to cover» в промпте | `03-adaptation.md` |
| [F40](03-adaptation.md#F40) | Политика выдумывания по категориям (секция «Invented content») | `03-adaptation.md` |
| [F41](03-adaptation.md#F41) | Дополнительные инструкции к вакансии (extra prompt) | `03-adaptation.md` |
| [F42](03-adaptation.md#F42) | Доработка CV агентом (refine) | `03-adaptation.md` |
| [F43](03-adaptation.md#F43) | Содержание встроенных промптов (нормативные тексты) | `03-adaptation.md` |
| [F44](03-adaptation.md#F44) | Абстракция LLM-клиента и маршрутизация по провайдеру | `03-adaptation.md` |
| [F45](03-adaptation.md#F45) | Каталог провайдеров: список, валидация выбора, отображаемое имя | `03-adaptation.md` |
| [F46](04-llm-providers.md#F46) | OpenRouter: построение запроса | `04-llm-providers.md` |
| [F47](04-llm-providers.md#F47) | OpenRouter: разбор ответа и ошибки | `04-llm-providers.md` |
| [F48](04-llm-providers.md#F48) | OpenRouter: прогресс | `04-llm-providers.md` |
| [F49](04-llm-providers.md#F49) | OpenRouter: каталог моделей | `04-llm-providers.md` |
| [F50](04-llm-providers.md#F50) | OpenRouter: health check `openrouter` | `04-llm-providers.md` |
| [F51](04-llm-providers.md#F51) | OpenRouter: конфигурация | `04-llm-providers.md` |
| [F52](04-llm-providers.md#F52) | Orca: каталог агентов и конфигурация | `04-llm-providers.md` |
| [F53](04-llm-providers.md#F53) | Orca: запуск воркера на задачу | `04-llm-providers.md` |
| [F54](04-llm-providers.md#F54) | Orca: ожидание `worker_done` | `04-llm-providers.md` |
| [F55](04-llm-providers.md#F55) | Orca: результат и отчёт | `04-llm-providers.md` |
| [F56](04-llm-providers.md#F56) | Orca: уборка (всегда, со своим токеном `CleanupTimeout`) | `04-llm-providers.md` |
| [F57](04-llm-providers.md#F57) | Orca CLI: обёртка процесса | `04-llm-providers.md` |
| [F58](04-llm-providers.md#F58) | Orca: health check `orca` | `04-llm-providers.md` |
| [F59](04-llm-providers.md#F59) | Orca: режим «API в WSL, Orca на Windows» | `04-llm-providers.md` |
| [F60](04-llm-providers.md#F60) | Orca: разовая настройка папки воркеров (скрипт) | `04-llm-providers.md` |
| [F61](05-rendering-pdf.md#F61) | Шаг `render-latex` | `05-rendering-pdf.md` |
| [F62](05-rendering-pdf.md#F62) | Модель шаблона из CV | `05-rendering-pdf.md` |
| [F63](05-rendering-pdf.md#F63) | Экранирование LaTeX | `05-rendering-pdf.md` |
| [F64](05-rendering-pdf.md#F64) | Формат дат | `05-rendering-pdf.md` |
| [F65](05-rendering-pdf.md#F65) | Рендерер шаблонов (Scriban) | `05-rendering-pdf.md` |
| [F66](05-rendering-pdf.md#F66) | Шаблон `default` и требования ATS | `05-rendering-pdf.md` |
| [F67](05-rendering-pdf.md#F67) | Параметры вёрстки (`LayoutOptions`) | `05-rendering-pdf.md` |
| [F68](05-rendering-pdf.md#F68) | Шаг `export-pdf` и подгонка под одну страницу | `05-rendering-pdf.md` |
| [F69](05-rendering-pdf.md#F69) | Компиляция LaTeX (Tectonic) | `05-rendering-pdf.md` |
| [F70](05-rendering-pdf.md#F70) | Разбор ошибки компиляции | `05-rendering-pdf.md` |
| [F71](05-rendering-pdf.md#F71) | Прогрев кэша Tectonic при старте | `05-rendering-pdf.md` |
| [F72](05-rendering-pdf.md#F72) | Health check `tectonic` | `05-rendering-pdf.md` |
| [F73](05-rendering-pdf.md#F73) | Инспекция PDF | `05-rendering-pdf.md` |
| [F74](06-ats-scoring.md#F74) | Контракт оценки и когда она считается | `06-ats-scoring.md` |
| [F75](06-ats-scoring.md#F75) | Проекция CV для оценки (`ScoringResume`) | `06-ats-scoring.md` |
| [F76](06-ats-scoring.md#F76) | Совпадение ключевых слов и анализ пробелов | `06-ats-scoring.md` |
| [F77](06-ats-scoring.md#F77) | Остальные компоненты | `06-ats-scoring.md` |
| [F78](06-ats-scoring.md#F78) | Итоговый балл и округление | `06-ats-scoring.md` |
| [F79](06-ats-scoring.md#F79) | Совместимость с эталонами | `06-ats-scoring.md` |
| [F80](07-persistence.md#F80) | Подключение к БД | `07-persistence.md` |
| [F81](07-persistence.md#F81) | Схема и миграции | `07-persistence.md` |
| [F82](07-persistence.md#F82) | Хранилище истории подач | `07-persistence.md` |
| [F83](07-persistence.md#F83) | Автоматическая пометка «Проигнорировали» | `07-persistence.md` |
| [F84](07-persistence.md#F84) | Хранилище текстов пользователя | `07-persistence.md` |
| [F85](07-persistence.md#F85) | Хранилище источников вакансий | `07-persistence.md` |
| [F86](07-persistence.md#F86) | Импорт наследуемых файлов при старте | `07-persistence.md` |
| [F87](07-persistence.md#F87) | Инициализация БД при старте | `07-persistence.md` |
| [F88](08-http-api.md#F88) | Общие соглашения API | `08-http-api.md` |
| [F89](08-http-api.md#F89) | `GET /api/providers` — провайдеры LLM | `08-http-api.md` |
| [F90](08-http-api.md#F90) | `GET /api/providers/{id}/models` — каталог моделей | `08-http-api.md` |
| [F91](08-http-api.md#F91) | `POST /api/jobs` — создать задачу | `08-http-api.md` |
| [F92](08-http-api.md#F92) | `GET /api/jobs/{id}` — состояние задачи (поллинг) | `08-http-api.md` |
| [F93](08-http-api.md#F93) | `GET /api/jobs/{id}/pdf[?download=1|true]` | `08-http-api.md` |
| [F94](08-http-api.md#F94) | `GET /api/jobs/{id}/steps/{step}/artifact` | `08-http-api.md` |
| [F95](08-http-api.md#F95) | `GET /api/jobs/{id}/review` | `08-http-api.md` |
| [F96](08-http-api.md#F96) | `POST /api/jobs/{id}/approve` | `08-http-api.md` |
| [F97](08-http-api.md#F97) | `POST /api/jobs/{id}/refine` | `08-http-api.md` |
| [F98](08-http-api.md#F98) | `POST /api/jobs/{id}/cancel` | `08-http-api.md` |
| [F99](08-http-api.md#F99) | `POST /api/applications` — «Отправлено» | `08-http-api.md` |
| [F100](08-http-api.md#F100) | `GET /api/applications` — история | `08-http-api.md` |
| [F101](08-http-api.md#F101) | `GET /api/applications/export` — CSV | `08-http-api.md` |
| [F102](08-http-api.md#F102) | `GET /api/applications/{id}`, `/pdf`, `/cv` | `08-http-api.md` |
| [F103](08-http-api.md#F103) | `PATCH /api/applications/{id}` — пометки | `08-http-api.md` |
| [F104](08-http-api.md#F104) | `DELETE /api/applications/{id}` | `08-http-api.md` |
| [F105](08-http-api.md#F105) | Промпты: `/api/prompts` | `08-http-api.md` |
| [F106](08-http-api.md#F106) | Профиль кандидата: `/api/profile` | `08-http-api.md` |
| [F107](08-http-api.md#F107) | Источники: `/api/sources` | `08-http-api.md` |
| [F108](08-http-api.md#F108) | `GET /health` | `08-http-api.md` |
| [F109](09-frontend.md#F109) | Оболочка приложения и разделы | `09-frontend.md` |
| [F110](09-frontend.md#F110) | Клиент API | `09-frontend.md` |
| [F111](09-frontend.md#F111) | Кэш запросов (TanStack Query) | `09-frontend.md` |
| [F112](09-frontend.md#F112) | Вкладки вакансий (параллельные адаптации) | `09-frontend.md` |
| [F113](09-frontend.md#F113) | Рабочая область вакансии: вертикальные вкладки шагов | `09-frontend.md` |
| [F114](09-frontend.md#F114) | Автоследование выбранной вкладки за пайплайном | `09-frontend.md` |
| [F115](09-frontend.md#F115) | Вкладка «Базовое CV» | `09-frontend.md` |
| [F116](09-frontend.md#F116) | Автосохранение текстов на сервере | `09-frontend.md` |
| [F117](09-frontend.md#F117) | Загрузка профиля и миграция из localStorage | `09-frontend.md` |
| [F118](09-frontend.md#F118) | Вкладка «Исходные данные»: компания, ссылка, «Уже отправляли» | `09-frontend.md` |
| [F119](09-frontend.md#F119) | Текст вакансии | `09-frontend.md` |
| [F120](09-frontend.md#F120) | Вкладка «Инструкции для агента» (extra prompt) | `09-frontend.md` |
| [F121](09-frontend.md#F121) | Вкладка «Достижения по работе» | `09-frontend.md` |
| [F122](09-frontend.md#F122) | Выбор провайдера → агента → модели | `09-frontend.md` |
| [F123](09-frontend.md#F123) | «Проверить изменения» и «Придумывать» | `09-frontend.md` |
| [F124](09-frontend.md#F124) | Кнопка «Адаптировать» и сборка запроса | `09-frontend.md` |
| [F125](09-frontend.md#F125) | Поллинг задачи | `09-frontend.md` |
| [F126](09-frontend.md#F126) | Панель шага | `09-frontend.md` |
| [F127](09-frontend.md#F127) | Отображение отчёта «Что сделано» | `09-frontend.md` |
| [F128](09-frontend.md#F128) | Панель ATS score | `09-frontend.md` |
| [F129](09-frontend.md#F129) | Панель проверки изменений (ревью) | `09-frontend.md` |
| [F130](09-frontend.md#F130) | Предпросмотр PDF | `09-frontend.md` |
| [F131](09-frontend.md#F131) | Панель ошибок | `09-frontend.md` |
| [F132](09-frontend.md#F132) | Кнопки «Сброс», «Отмена», «Отправлено» и вкладка «Комментарий» | `09-frontend.md` |
| [F133](09-frontend.md#F133) | Звуковые уведомления | `09-frontend.md` |
| [F134](09-frontend.md#F134) | Баннер состояния сервиса | `09-frontend.md` |
| [F135](09-frontend.md#F135) | Раздел «История подач» | `09-frontend.md` |
| [F136](09-frontend.md#F136) | Раздел «Промпты» | `09-frontend.md` |
| [F137](09-frontend.md#F137) | Раздел «Источники» | `09-frontend.md` |
| [F138](09-frontend.md#F138) | Форматирование значений | `09-frontend.md` |
| [F139](09-frontend.md#F139) | Реестр ключей браузерного хранилища | `09-frontend.md` |
| [F140](09-frontend.md#F140) | Доступность | `09-frontend.md` |
| [F141](10-configuration-ops.md#F141) | Система конфигурации и полный перечень ключей | `10-configuration-ops.md` |
| [F142](10-configuration-ops.md#F142) | Загрузка `.env` | `10-configuration-ops.md` |
| [F143](10-configuration-ops.md#F143) | Логирование | `10-configuration-ops.md` |
| [F144](10-configuration-ops.md#F144) | Health checks | `10-configuration-ops.md` |
| [F145](10-configuration-ops.md#F145) | Порядок старта и остановки | `10-configuration-ops.md` |
| [F146](10-configuration-ops.md#F146) | Офлайн-режим (без LLM) | `10-configuration-ops.md` |
| [F147](10-configuration-ops.md#F147) | Сборка и режимы запуска | `10-configuration-ops.md` |
| [F148](10-configuration-ops.md#F148) | Docker | `10-configuration-ops.md` |
| [F149](10-configuration-ops.md#F149) | Вспомогательные инструменты разработки | `10-configuration-ops.md` |
| [F150](10-configuration-ops.md#F150) | Разрешение путей из конфигурации | `10-configuration-ops.md` |
