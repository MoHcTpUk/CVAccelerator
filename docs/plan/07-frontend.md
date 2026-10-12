# Часть 7/8 — Frontend (Vite + React + TypeScript) и сборка в один процесс

> ТЗ для агента-исполнителя. Выполняй только эту часть.

## 0. Перед началом

1. Прочитай `docs/architecture.md` §9 «Frontend» и `docs/plan/PROGRESS.md`. В записи части 6 — итоговый
   HTTP-контракт: если он отличается от §3 ниже, верен он.
2. Проверь предусловия: `node --version` (24.x), `npm --version`; API запускается
   (`dotnet run --project backend/src/CvAccelerator.Api`) и отвечает на `GET /api/agents`.
3. Общие правила:
   - Если код предыдущих частей расходится с описанием здесь — важнее код; зафиксируй расхождение в PROGRESS.md.
   - Не реализуй функциональность других частей. Тексты UI — на русском, код — на английском.
   - Минимум зависимостей: React, TanStack Query; UI-библиотеки и CSS-фреймворки не нужны.
   - Не делай `git commit`/`push`, если об этом явно не попросили.

## 1. Контекст

Backend готов: `POST /api/jobs` создаёт задачу (адаптация через Orca → LaTeX → PDF), `GET /api/jobs/{id}` отдаёт статус
и шаги, `GET /api/jobs/{id}/pdf` — результат. Нужен один экран: слева ввод, справа прогресс и предпросмотр PDF.
В production сборка frontend лежит в `wwwroot` API — один процесс.

## 2. Результат

- `frontend/` — приложение на Vite + React + TS, тесты на Vitest.
- `npm run build` кладёт сборку в `backend/src/CvAccelerator.Api/wwwroot`; API отдаёт UI по `http://localhost:5080/`.
- `scripts/dev.sh` (API + Vite вместе) и `scripts/build.sh` (production-сборка).

## 3. Контракт API (TypeScript, `src/api/types.ts`)

```ts
export type JobStatus = 'Queued' | 'Running' | 'Succeeded' | 'Failed';
export type StepStatus = 'Pending' | 'Running' | 'Succeeded' | 'Failed';
export interface AgentDto { id: string; displayName: string; models: string[] }
export interface CreateJobRequest { vacancyText: string; baseCv: unknown; agentId: string; modelId: string }
export interface CreateJobResponse { jobId: string }
export interface JobStepDto { name: string; status: StepStatus; startedAt: string | null; finishedAt: string | null; message: string | null }
export interface JobErrorDto { step: string; message: string; details: string | null }
export interface JobDto {
  id: string; status: JobStatus; agentId: string; modelId: string;
  createdAt: string; startedAt: string | null; finishedAt: string | null;
  currentStep: string | null; steps: JobStepDto[]; error: JobErrorDto | null;
  pdfUrl: string | null; fileName: string | null;
}
export interface ProblemDetails { type?: string; title?: string; status?: number; detail?: string; traceId?: string }
export interface HealthDto { status: string; checks: { name: string; status: string; description?: string; durationMs?: number }[] }
```

`src/api/client.ts`: обёртка над `fetch`. Ответ не-2xx с `application/problem+json` → `ApiError`
(status + ProblemDetails). Сетевая ошибка → `ApiError` «Сервер недоступен».

## 4. Структура и компоненты

```
frontend/src/
  main.tsx, App.tsx, App.css
  api/        client.ts, types.ts, agents.ts, jobs.ts, health.ts
  hooks/      useAgents.ts, useCreateJob.ts, useJob.ts, usePdfBlob.ts, useLocalStorage.ts
  components/ VacancyInput, BaseCvInput, AgentSelector, AdaptButton, JobProgress, ErrorPanel, PdfPreview, DownloadButton, HealthBanner
  lib/        stepLabels.ts, cvValidation.ts
```

| Компонент | Поведение |
|-----------|-----------|
| `VacancyInput` | textarea «Текст вакансии», счётчик символов |
| `BaseCvInput` | загрузка `.json` (`<input type="file" accept=".json,application/json">` → текст) или вставка в textarea. Клиентская проверка: `JSON.parse` + корень — объект; ошибка показывается с текстом `SyntaxError`. Валидный CV сохраняется в `localStorage` (`cvacc.baseCv`) и восстанавливается при загрузке |
| `AgentSelector` | два select'а: агент → модели (из `GET /api/agents`). Выбор хранится в `localStorage` (`cvacc.agent`, `cvacc.model`); если сохранённого значения нет в каталоге — первый вариант |
| `AdaptButton` | «Адаптировать». Активна, только если вакансия не пуста, CV валиден, агент и модель выбраны, нет отправки и текущая задача не `Queued`/`Running` |
| `JobProgress` | шаги из `job.steps`: иконка статуса (ожидание / выполняется / готово / ошибка), человекочитаемое имя (`stepLabels`), `message` шага, длительность; общее время задачи |
| `ErrorPanel` | при `Failed`: шаг, сообщение, раскрываемые детали (`<details><pre>`). При 400 на POST: `title` + `detail` ProblemDetails. После ошибки кнопка снова активна |
| `PdfPreview` | при `Succeeded`: PDF скачивается blob'ом (`GET pdfUrl`), `URL.createObjectURL` → `<iframe title="Предпросмотр PDF">`. URL отзывается при смене задачи и размонтировании |
| `DownloadButton` | `<a href={blobUrl} download={job.fileName}>` — имя `cv-<company>-<date>.pdf` формирует сервер |
| `HealthBanner` (желательно) | `GET /health` при загрузке и раз в 30 с; если что-то Unhealthy — баннер с описаниями (например, «Orca не запущена») |

`stepLabels`: `adapt` → «Адаптация под вакансию», `copy-base-cv` → «Базовое CV без адаптации», `render-latex` →
«Генерация LaTeX», `export-pdf` → «Сборка PDF (1 страница A4)»; неизвестное имя показывается как есть.

## 5. Данные и состояние

- TanStack Query: `useAgents` (`staleTime: Infinity`), `useCreateJob` (mutation), `useJob(jobId)` с
  `refetchInterval: q => (q.state.data && ['Succeeded', 'Failed'].includes(q.state.data.status)) ? false : 1000`,
  `usePdfBlob(job)` — включается только при `Succeeded`.
- Текущий `jobId` хранится в `sessionStorage` (`cvacc.jobId`): после перезагрузки страницы прогресс продолжает
  отображаться. 404 по сохранённому id (задача истекла) → id сбрасывается.
- Отправка: `baseCv` уходит **объектом** (`JSON.parse` текста), не строкой.
- Чтение `localStorage`/`sessionStorage` — в `try/catch`: в приватном режиме они могут бросать исключения.

## 6. Вёрстка

Две колонки: слева ввод (вакансия, CV, агент/модель, кнопка), справа прогресс, ошибка и предпросмотр. При ширине
< 1000px колонки идут друг под другом. Простой CSS в `App.css`: нейтральная палитра, системный шрифт, предпросмотр
PDF на всю высоту колонки. Все надписи — по-русски.

## 7. Dev и production-сборка

- Создание проекта: `npm create vite@latest frontend -- --template react-ts`. Версии — те, что ставит шаблон;
  вручную не пинить. Добавь `@tanstack/react-query`, для тестов — `vitest`, `@testing-library/react`,
  `@testing-library/user-event`, `@testing-library/jest-dom`, `jsdom`.
- `vite.config.ts`:
  - `server: { port: 5173, proxy: { '/api': 'http://localhost:5080', '/health': 'http://localhost:5080' } }`;
  - `build: { outDir: '../backend/src/CvAccelerator.Api/wwwroot', emptyOutDir: true }`;
  - `test: { environment: 'jsdom', setupFiles: … }`.
- `package.json` scripts: `dev`, `build` (`tsc -b && vite build`), `test` (`vitest run`), `lint`.
- `.gitignore`: `frontend/node_modules/`, `backend/src/CvAccelerator.Api/wwwroot/`.
- `scripts/dev.sh` — API (`dotnet run`) и Vite (`npm run dev`) параллельно; `trap` гасит оба по Ctrl+C. Печатает URL.
- `scripts/build.sh` — `npm ci && npm run build` в `frontend/`, затем
  `dotnet publish backend/src/CvAccelerator.Api -c Release -o out/app`. Печатает команду запуска:
  `ASPNETCORE_URLS=http://localhost:5080 dotnet out/app/CvAccelerator.Api.dll`.
  Проверь, что в `out/app` есть `wwwroot/index.html` и `templates/latex/default/`.

## 8. Тесты (Vitest + Testing Library, `fetch` мокается через `vi.stubGlobal` или MSW)

1. `BaseCvInput`: невалидный JSON → ошибка и `onChange` с invalid; валидный → сохранён в `localStorage`;
   загрузка файла заполняет поле.
2. `AgentSelector`: список моделей следует за агентом; восстановление из `localStorage`; неизвестное сохранённое значение → первый вариант.
3. `AdaptButton`: все условия неактивности из §4.
4. `JobProgress`: подписи шагов, статусы, сообщение шага.
5. `ErrorPanel`: шаг, сообщение, детали свёрнуты по умолчанию.
6. Сквозной сценарий `App`: агенты загружены → заполнение → клик → POST → поллинг (`Queued → Running → Succeeded`) →
   загрузка PDF → у iframe blob-src (`URL.createObjectURL` замокан) → у ссылки скачивания `download = fileName`.
7. POST → 400 ProblemDetails → в `ErrorPanel` есть `detail`, кнопка снова активна.
8. Перезагрузка: `jobId` из `sessionStorage` → поллинг возобновлён.

## 9. Ручная проверка

1. LLM-free режим: `Pipeline__Steps__0=copy-base-cv dotnet run --project backend/src/CvAccelerator.Api` (подменяет
   `adapt` первым шагом) + `npm run dev` → `http://localhost:5173`: вставить вакансию, загрузить
   `samples/base-cv.json`, «Адаптировать» → шаги проходят, PDF в превью, скачивание даёт файл с правильным именем.
2. С реальной Orca (обычный конфиг, модель haiku) — тот же сценарий; шаг `adapt` показывает сообщения агента.
3. Production: `scripts/build.sh`, запуск собранного приложения → UI открывается на `http://localhost:5080/`, сценарий работает.
4. Для визуальной проверки можно использовать встроенный браузер Orca (`orca tab create --url http://localhost:5173 --json`,
   `orca snapshot`, `orca screenshot`) или открыть страницу вручную. Приложи скриншот или описание в PROGRESS.md.

## 10. Вне объёма

SSE, авторизация, история задач, редактор CV, i18n. Изменения backend — только если без них UI не работает
(например, CORS не нужен благодаря proxy); каждое такое изменение — в PROGRESS.md.

## 11. Критерии приёмки

- В `frontend/`: `npm ci && npm run lint && npm test && npm run build` проходят без ошибок.
- `dotnet test backend/CvAccelerator.slnx` по-прежнему зелёный.
- Ручная проверка §9 (пункты 1–3) пройдена.

## 12. Завершение

Запись в `docs/plan/PROGRESS.md`: структура frontend, версии ключевых пакетов из шаблона, как запускать dev и prod,
результаты ручной проверки, отклонения от плана.
