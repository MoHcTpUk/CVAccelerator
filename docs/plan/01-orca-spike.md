# Часть 1/8 — Spike: протокол работы с Orca CLI

> ТЗ для агента-исполнителя. Выполняй только эту часть. C#-код в этой части не пишется.

## 0. Перед началом

1. Прочитай `docs/architecture.md` (§1, §5 «Интеграция с Orca CLI», §11) и `docs/plan/PROGRESS.md`.
2. Загрузи справку Orca: `orca skills get orchestration`, затем по необходимости
   `orca skills get orchestration --reference references/<name>.md` (`worker-contract`, `recovery-and-cleanup`,
   `placement-and-remote`, `messaging-and-gates`). Схема команд: `orca agent-context --json`, справка — `orca <cmd> --help`.
3. Проверь окружение: `orca --version`, `orca status --json` (`result.runtime.reachable == true`).
4. Общие правила:
   - Если факты ниже не подтверждаются — источник истины поведение Orca; зафиксируй расхождение.
   - Не меняй глобальные настройки пользователя (`~/.claude/settings.json`, настройки Orca) — только предлагай
     в документе. Файлы внутри рабочей папки воркеров менять можно.
   - Не выполняй `orca orchestration reset`, `orca terminal close --all`, не закрывай чужие терминалы и вкладки.
   - Не делай `git commit`/`push`, если об этом явно не попросили.

## 1. Зачем эта часть

Шаг `adapt` делегирует LLM-работу supervised-воркеру Orca: команды «промпт → stdout» у Orca нет. Это самая
неопределённая интеграция проекта. До C#-кода нужно на практике подтвердить сценарий «внешний процесс →
воркер Claude Code → файл результата → `worker_done`» и зафиксировать точный протокол: команды, JSON-ответы,
коды ошибок, уборку. По этому протоколу часть 5 реализует `OrcaLlmClient` без догадок.

**Важно.** Бэкенд (ASP.NET) — внешний процесс, он не живёт в терминале Orca. Ты сам, скорее всего, запущен
внутри терминала Orca и наследуешь `ORCA_TERMINAL_HANDLE` и другие `ORCA_*`. Поэтому все сценарии запускай
в «чистом» окружении — так, как будет у бэкенда:
`env -i PATH="$PATH" HOME="$HOME" orca …`.

## 2. Что уже установлено при подготовке плана (Orca 1.4.221)

- Без `ORCA_TERMINAL_HANDLE` любая `orca orchestration …` отвечает
  `{"ok":false,"error":{"code":"no_active_sender_terminal","message":"… Pass --from with your own terminal's handle …"}}`.
- Внешний процесс может завести собственный терминал и действовать от его имени (проверено):
  ```
  env -i PATH=… HOME=… orca terminal create --worktree path:<abs-dir> --title "cv-accelerator-probe" --json
    → result.terminal.handle = "term_<uuid>", result.terminal.worktreeId = "<repoId>::<path>"
  env -i … orca orchestration run-current --from term_<uuid> --json          → ok:true, result.run:null
  env -i … orca orchestration check --terminal term_<uuid> --peek --json      → ok:true, result.messages:[]
  env -i … orca terminal close --terminal term_<uuid> --tab --json            → ok:true
  ```
  Не проверено: `run-create --from`, `worker-start --run/--from`, доставка `worker_done` такому координатору.
- `run-create` требует `--objective <text>` — в `architecture.md` флаг не указан.
- Конверт ответа `--json`: `{ "id", "ok": true|false, "result" | "error": { "code", "message", "data"? }, "_meta" }`.
- `worker-start` завершается с кодом 0 только при состоянии `ready`. При `failed`/`outcome_unknown` — код 1 и JSON
  с `stage`/`failedStage`, `residualResources` и командами восстановления.
- `check --wait` раз в 15 с пишет keepalive-JSON в stderr, итог — в stdout. `--types` — только условие пробуждения:
  возвращается вся FIFO-пачка, и она повторяется, пока её не подтвердят через `--ack <deliveryId>`.
- `worker-release` идемпотентен (код 1 только при `release_unknown`). `worker-stop` закрывает только терминал воркера.
- `repo add --path` принимает только git-репозитории. Обычная папка регистрируется через
  `orca project setup-existing-folder --project <id> --host local --path <abs> --kind folder --json`.
  Селекторы рабочей области: `path:<abs>`, `id:<repoId>::<path>`.
- Текущий репозиторий на этой машине зарегистрирован в Orca. Это частность машины: в значения по умолчанию её не закладывать.
- Orca запускает Claude Code командой `claude --dangerously-skip-permissions` (пользовательская настройка вкладок
  агентов). Запросов разрешений, скорее всего, не будет, но воркер с полными правами обрабатывает недоверенный
  текст вакансии.

## 3. Вопросы, на которые нужно ответить (с доказательствами)

| № | Вопрос | Что проверить и зафиксировать |
|---|--------|-------------------------------|
| Q1 | Идентичность координатора | `run-create --from`, `worker-start --run <id> --from <h>`, `check --terminal <h> --run <id>`. Что с привязкой Run, если от одного терминала создать два Run? Выбрать схему: (a) свой терминал на каждую задачу или (b) один на процесс. По умолчанию — (a), если (b) не даёт явных преимуществ |
| Q2 | Рабочая папка воркеров | Где запускать воркер (`--worktree`) и где лежат файлы задачи, чтобы воркер читал входы и писал результат без интерактивных вопросов (диалог доверия папке у Claude Code при первом запуске, разрешения). Гипотеза: отдельная папка `~/.cv-accelerator/orca-workspace` вне репозитория — воркер не должен видеть код проекта и его CLAUDE.md. В ней: `CLAUDE.md` с ролью воркера, `.claude/settings.json`, подпапка `jobs/<id>/`. Регистрацию проверить двумя способами: `git init` + `orca repo add --path` и `project setup-existing-folder --kind folder`; выбрать надёжный и скриптуемый |
| Q3 | Сигнал завершения | Точная форма `worker_done` в выводе `check`: тип, id dispatch/task, outcome, subject/body, files-modified. Нужен ли `--ack`. Доставляется ли сообщение координатору-терминалу, созданному извне |
| Q4 | Модель | Принимает ли `--model` полные id из каталога (`claude-opus-5-5`, `claude-sonnet-5-5`, `claude-haiku-4-5-20251001`). Где в ответе фактическая модель (`launch.requested` и `launch.effective`) |
| Q5 | Ошибки | (a) воркер сам сообщает `--outcome failed`; (b) таймаут ожидания → `worker-stop`; (c) воркер завершился без файла результата; (d) несуществующая модель; (e) неизвестный агент. Для каждого случая — код возврата, JSON, `error.code` |
| Q6 | Уборка | После успеха, ошибки и таймаута не остаётся терминалов и воркеров в состоянии reclaimable: `orca terminal list --worktree <sel> --json`, `orca orchestration worker-list --run <id> --json` |
| Q7 | Окружение | Отличается ли поведение с унаследованными `ORCA_*` и в чистом окружении. Какие переменные бэкенд удаляет у дочерних `orca` (по умолчанию — все `ORCA_*`) |
| Q8 | Тайминги | Создание терминала, run, старт воркера до `ready`, время до `worker_done`: для тривиальной задачи и для задачи масштаба «адаптация CV» на sonnet |
| Q9 | Параллельность | Две задачи одновременно (разные папки) — сообщения не путаются, обе завершаются |
| Q10 | Безопасность | Применяются ли `permissions.deny` из `.claude/settings.json` рабочей папки при `--dangerously-skip-permissions` (например, запрет `WebFetch`, `WebSearch`, `Bash(curl:*)`). Если да — включить такие правила в setup-скрипт; если нет — зафиксировать риск |

Дополнительно сохрани преамбулу, которую Orca внедряет воркеру (через `worker-read`). Часть 5 должна
дополнять её в spec, а не дублировать.

## 4. Артефакты части

1. **`scripts/orca-setup-workspace.sh`** — идемпотентная разовая настройка. Создаёт папку (по умолчанию
   `~/.cv-accelerator/orca-workspace`, переопределяется аргументом или переменной), `CLAUDE.md`,
   `.claude/settings.json`, `jobs/`, `.gitignore`. Регистрирует папку в Orca выбранным способом и печатает
   селектор `--worktree` для конфига. Если шаг требует действия человека (например, подтвердить доверие папке
   в Claude Code), скрипт печатает инструкцию.
2. **`scripts/orca-spike.sh`** — воспроизводимый сценарий из раздела 5. Флаги: `--model`, `--agent`,
   `--workspace`, `--timeout-sec`, `--mode success|fail|timeout|no-output`, `--keep` (не убирать за собой),
   `--capture <dir>` (сохранить сырые JSON-ответы). `orca` всегда запускается в чистом окружении, `trap` на выходе
   выполняет уборку. Скрипт печатает тайминги и итог PASS/FAIL.
3. **`docs/orca-integration.md`** — протокол, структура в разделе 6.
4. **`docs/orca-fixtures/`** — реальные JSON-ответы (stdout), домашний каталог заменён на `/Users/example`:
   `terminal-create.json`, `run-create.json`, `worker-start-ready.json`, `worker-start-failed-*.json`,
   `check-worker-done-succeeded.json`, `check-worker-done-failed.json`, `check-timeout-empty.json`,
   `worker-show-*.json`, `worker-read.json`, `worker-stop.json`, `worker-release.json`, `terminal-close.json`,
   `error-no-active-sender-terminal.json` и другие полезные. К ним `README.md`: какой командой получен каждый файл.
   Часть 5 использует их в unit-тестах.
5. **`docs/architecture.md`, §5 «Интеграция с Orca CLI»** — переписать под подтверждённый протокол (коротко,
   со ссылкой на `docs/orca-integration.md`).

## 5. Сценарий (гипотеза — проверить и уточнить)

Переменные: `WS` — рабочая папка воркеров, `SEL` — селектор (`path:$WS` или то, что вернёт регистрация),
`JOB=$WS/jobs/spike-<timestamp>`.

1. `orca status --json` → `result.runtime.reachable`.
2. Подготовить `JOB/`. `input.json`: `{"name":"spike","items":[1,2,3]}`. `instructions.md`: прочитать `input.json`,
   записать `output.json` = `{"name":"SPIKE","count":3}`, больше ничего не менять. В режимах
   `fail`/`timeout`/`no-output` инструкция описывает соответствующее поведение: сообщить о неудаче;
   подождать дольше таймаута; завершиться без файла.
3. Координатор: `orca terminal create --worktree "$SEL" --title "cv-accelerator coordinator <job>" --json` → `H`.
4. `orca orchestration run-create --objective "cv-accelerator spike <job>" --from "$H" --json` → `RUN`.
5. `orca orchestration worker-start --spec "<spec>" --worktree "$SEL" --agent claude --model "$MODEL"
   --run "$RUN" --from "$H" --timeout-ms 120000 --json` → `DISPATCH`, `TASK`. Spec — короткий: абсолютный путь
   к `JOB`, «прочитай instructions.md и выполни», «результат — только в output.json», «по завершении отправь
   worker_done с outcome succeeded/failed». Входные данные в spec не вставлять.
6. Цикл до дедлайна:
   `orca orchestration check --terminal "$H" --run "$RUN" --wait --types worker_done,escalation --timeout-ms 60000 --json`.
   Ищи `worker_done` от своего `DISPATCH`; обработанную пачку подтверждай через `--ack`. После каждого пустого
   ожидания — `worker-show --dispatch "$DISPATCH" --json`: зафиксируй `observation.agentWait` и статус.
7. Проверить `output.json`.
8. Уборка: `worker-release` после `worker_done` или `worker-stop` при таймауте/ошибке; затем
   `terminal close --terminal "$H" --tab`. Убедиться, что ничего не осталось (Q6).

Если флаг или поле не подтверждается — замени реальным и задокументируй.

## 6. Структура `docs/orca-integration.md`

1. Предусловия и разовая настройка: папка воркеров, регистрация, доверие, `.claude/settings.json`, deny-правила.
2. Окружение процесса `orca`: путь к исполняемому файлу, какие переменные удалять.
3. Последовательность и состояния одной задачи.
4. Каждая команда: точный argv, таймаут, признак успеха, JSON-пути нужных полей, возможные ошибки
   (код возврата, `error.code`).
5. Разбор вывода `check`: форма `worker_done`, сопоставление с dispatch, значения outcome, `--ack`.
6. Таблица «ситуация → действие бэкенда → текст ошибки для пользователя (рус.)» — основа
   `OrcaInvocationException` в части 5.
7. Правила уборки: release / stop / abandon, закрытие терминала-координатора; уборка при отмене (остановке сервера).
8. Параллельность и рекомендуемый `MaxConcurrency`.
9. Конфигурация для части 5: `OrcaOptions` с рекомендуемыми значениями по умолчанию (`ExecutablePath`,
   `WorkspacePath`, `WorktreeSelector`, таймауты команд, старта воркера и ожидания, интервал `check --wait`).
10. Безопасность: недоверенный текст вакансии, bypass-режим, deny-правила, изоляция папки.
11. Тайминги, ограничения, открытые вопросы.

## 7. Вне объёма

- C#-код, backend, frontend.
- Изменение глобальных настроек Orca и Claude Code пользователя.
- Тест «Orca не запущена»: ты сам работаешь внутри Orca. Опиши ожидаемое поведение по документации и
  выводу `orca status`, приложение не останавливай.

## 8. Критерии приёмки

- `scripts/orca-setup-workspace.sh` идемпотентен: повторный запуск проходит без ошибок и без повторной регистрации.
- `scripts/orca-spike.sh --mode success` проходит 2 раза подряд на `claude-haiku-4-5-20251001` и 1 раз на
  `claude-sonnet-5-5`. Режимы `fail`, `timeout`, `no-output` дают ожидаемый FAIL с понятной диагностикой и уборкой.
- Два одновременных запуска `--mode success` проходят. Если нет — задокументировано, почему параллельность
  нужно ограничить.
- После всех прогонов не осталось терминалов и воркеров спайка; вывод проверочных команд приложен в PROGRESS.md.
- `docs/orca-integration.md` отвечает на Q1–Q10 со ссылками на фикстуры; `docs/orca-fixtures/` заполнен.
- Если надёжный сценарий невозможен: в документе — блокер, доказательства и рекомендуемая альтернатива
  (например, `orca terminal create --command "claude -p …"` + `orca terminal wait --for exit`) без реализации;
  в PROGRESS.md — статус NO-GO.

## 9. Завершение

Добавь запись в `docs/plan/PROGRESS.md`: итог (GO/NO-GO), выбранная схема (координатор, папка, селектор),
значения конфигурации для части 5, тайминги, отклонения от плана, открытые вопросы.
