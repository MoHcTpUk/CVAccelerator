# Журнал реализации

Каждая часть плана по завершении дописывает запись в конец файла. Предыдущие записи не переписываются.
Следующая часть читает журнал перед началом работы: здесь фиксируются отклонения от плана и решения,
от которых зависят следующие части.

## Шаблон записи

```markdown
### Часть N — <название> — <YYYY-MM-DD>
- Статус: done | partial | blocked (причина) | GO / NO-GO (для части 1)
- Сделано: …
- Отклонения от плана и почему: …
- Решения и контракты, важные для следующих частей (имена, сигнатуры, конфиг): …
- Как проверить: команды
- Известные проблемы / TODO: …
```

---

### Часть 1 — Spike: протокол работы с Orca CLI — 2026-10-12
- Статус: **GO**. Orca 1.4.221, Claude Code 2.1.296, macOS.
- Сделано:
  - `scripts/orca-setup-workspace.sh`: идемпотентная настройка `~/.cv-accelerator/orca-workspace` (CLAUDE.md роли
    воркера, `.claude/settings.json` с deny, `jobs/`, `.gitignore`, `git init` + `orca repo add`); повторный запуск
    → «Папка уже зарегистрирована», код 0.
  - `scripts/orca-spike.sh` (`--mode success|fail|timeout|no-output|silent|cv`, `--model`, `--agent`, `--workspace`,
    `--timeout-sec`, `--keep`, `--capture`), чистое окружение, trap-уборка, тайминги, PASS/FAIL.
  - `docs/orca-integration.md` (ответы на Q1–Q10), `docs/orca-fixtures/` (45 JSON + stderr + преамбула + README),
    `docs/architecture.md` §5 переписан.
- Прогоны: `success` haiku-4.5 ×2 подряд — PASS (20 и 29 с до worker_done); sonnet-5.5 — PASS (12 с);
  opus-5.5 и алиас `haiku` — PASS; `cv` на sonnet (адаптация JSON Resume) — PASS за 22 с; два параллельных
  `success` — оба PASS. `fail` → FAIL «агент сообщил о неудаче»; `no-output` → FAIL «не создал output.json»;
  `timeout --timeout-sec 90` → FAIL по дедлайну, worker-stop; `silent` → FAIL «завершил ход, не отправив
  worker_done» за 74 с (без дедлайна). Во всех случаях уборка полная.
- Отклонения от плана и почему:
  - Регистрация папки — только `git init` + `orca repo add`: `project setup-existing-folder --kind folder` для новой
    папки из CLI невозможен (id проекта `repo:<uuid>` выводится Orca после импорта, иначе «Imported folder does not
    match the selected project identity» и откат).
  - Удаление `ORCA_*` у дочерних `orca` — **обязательно**, а не «на всякий случай»: с унаследованным
    `ORCA_TERMINAL_HANDLE` `--from` отклоняется (`consumer_fenced`).
  - Неудачный `worker-start` отвечает `ok: true` с кодом 1 — проверять код и `result.state == "ready"`.
  - `payload` в `worker_done` — JSON-строка; `outcome: succeeded` без файла возможен.
  - После `worker-stop` нужен ещё `worker-release` (ресурс `retained` → `released`); `worker-read` — до stop
    (архив после stop недоступен).
  - Добавлен режим `silent` и признак «ход завершён без worker_done» (`worker-show`: `projection.stage.activity ==
    "done"` при `projection.outcome == "in_progress"`, 2 наблюдения подряд); им же ловится несуществующая модель
    (Orca модель не валидирует, воркер доходит до `ready`). Добавлен режим `cv` для замера Q8.
  - В `check --types` добавлен `question`: `ask` воркера бэкенд не может обслужить → ошибка сразу.
  - `timeout` с `sleep 1800` haiku отклонил и прислал `escalation` — инструкция заменена на `sleep 300`
    (запускать с `--timeout-sec` < 300); escalation обработан как ошибка.
- Решения и контракты для следующих частей:
  - Координатор — схема (a): свой терминал + свой Run на задачу (терминал привязан к одному Run).
  - Папка `~/.cv-accelerator/orca-workspace`, селектор `path:<папка>`, папки обмена `jobs/<id>/`.
  - `OrcaOptions` по умолчанию: `ExecutablePath=orca`, `WorkspacePath=~/.cv-accelerator/orca-workspace`,
    `WorktreeSelector=""`→`path:<WorkspacePath>`, `JobsDirectory=jobs`, `CommandTimeout=60с`,
    `WorkerStartTimeout=3мин` (+30 с к таймауту процесса), `WorkerTimeout=15мин`, `WaitSlice=60с`
    (таймаут процесса `check` = WaitSlice + CommandTimeout), **новое** `IdleRecheckSlice=10с`,
    `CleanupTimeout=30с`, `CoordinatorTitle="CV Accelerator"`, `RemoveEnvironmentPrefixes=["ORCA_"]`,
    `KeepExchangeDirectories=false`; типы ожидания `worker_done,escalation,question`.
  - `MaxConcurrency` = 2 (проверено 2 параллельно).
  - Таблица ошибок для `OrcaInvocationException` — `docs/orca-integration.md` §6; уборка — §7.
- Тайминги: терминал и Run < 1 с; `ready` 2–6 с; тривиальная задача до worker_done 12–33 с; адаптация CV на sonnet
  22 с (16 с работы модели); уборка 3–6 с (закрытие терминала асинхронно, 1–3 с).
- Как проверить:
  - `scripts/orca-setup-workspace.sh` (дважды) → код 0, без повторной регистрации.
  - `scripts/orca-spike.sh --mode success` (haiku по умолчанию), `--model claude-sonnet-5-5`,
    `--mode cv --model claude-sonnet-5-5`; `--mode fail|no-output|silent`, `--mode timeout --timeout-sec 90` → код 1.
  - Проверка уборки после всех прогонов:
    ```
    $ orca terminal list --worktree path:$HOME/.cv-accelerator/orca-workspace --json | jq '{totalCount, terminals}'
    {"totalCount":0,"terminals":[]}
    $ orca orchestration worker-list --limit 100 --json | jq '<воркеры папки по terminalState>'
    {"total":22,"byTerminalState":{"released":21,"retained":1},"needAction":[]}
    ```
    `retained` — dispatch `ctx_8eee4ca1c2f9` в `abandoned` (терминал помечен `user_owned` после вмешательства в
    видимую вкладку; закрыт вручную `terminal close`), действий не требует.
- Известные проблемы / TODO:
  - «Orca не запущена» не проверялось (спайк внутри Orca) — ожидаемое поведение описано в §11.
  - `observation.agentWait` в bypass-режиме не воспроизведён; обработка — по документации.
  - Bash deny по префиксу обходим (python/`bash -c`); транскрипты воркеров с текстом вакансии копятся в
    `~/.claude/projects/…cv-accelerator-orca-workspace/`; воркер наследует глобальные MCP/хуки пользователя.
  - Случай `user_owned` (`stop_unknown`) воспроизвелся 1 раз, причина не подтверждена (вероятно, клик во вкладку).
