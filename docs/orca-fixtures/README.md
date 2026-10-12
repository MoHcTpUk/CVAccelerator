# Фикстуры Orca CLI

Реальные ответы Orca 1.4.221 (macOS), снятые во время спайка части 1 (2026-10-12). Файлы `*.json` — stdout
команды без изменений, кроме одного: имя пользователя заменено на `example` (домашний каталог — `/Users/example`).
Все команды запускались в чистом окружении: `env -i PATH="$PATH" HOME="$HOME" orca …` (см. `docs/orca-integration.md` §2).

Обозначения в командах: `$WS` — `/Users/example/.cv-accelerator/orca-workspace`, `$SEL` — `path:$WS`,
`$H` — handle терминала-координатора, `$RUN`, `$D` (dispatch), `$DEL` (deliveryId) — из предыдущих ответов.
Код возврата указан, если он не 0.

## Старт

| Файл | Команда | Что показывает |
|------|---------|----------------|
| `status.json` | `orca status --json` | `result.runtime.reachable: true` |
| `terminal-create.json` | `orca terminal create --worktree $SEL --title "cv-accelerator coordinator …" --json` | `result.terminal.handle` |
| `run-create.json` | `orca orchestration run-create --objective "…" --from $H --json` | `result.run.id`, `coordinator_handle == $H` |
| `run-create-second-from-same-terminal.json` | второй `run-create --from $H` с того же терминала | новый Run; у первого `coordinator_handle` становится `null` |
| `worker-start-ready.json` | `orca orchestration worker-start --spec "…" --worktree $SEL --agent claude --model claude-haiku-4-5-20251001 --run $RUN --from $H --timeout-ms 120000 --json` | `state: ready`, `dispatchId`, `taskId`, `launch.requested/effective`, терминал агента в `effects[]` |
| `worker-start-ready-bad-model.json` | то же с `--model claude-nonexistent-9-9` | Orca модель **не проверяет**: `ready`, ошибка проявится позже (см. `worker-show-bad-model.json`) |
| `worker-start-failed-agent-readiness-timeout.json` | то же с `--timeout-ms 200` · exit 1 | **`ok: true`**, `state: failed`, `failedStage: agent_readiness`, `lastError: timeout`, `residualResources`, `recovery` |
| `worker-start-failed-unknown-agent.json` | `--agent nosuchagent` · exit 1 | `error.code: agent_unconfigured` |
| `worker-start-failed-selector-not-found.json` | `--worktree path:/nonexistent/dir` · exit 1 | `error.code: selector_not_found` |
| `worker-start-failed-consumer-fenced-unbound-run.json` | `worker-start --run <первый Run> --from $H` после второго `run-create` · exit 1 | `error.code: consumer_fenced` |

## Ожидание (`check`)

| Файл | Команда | Что показывает |
|------|---------|----------------|
| `check-worker-done-succeeded.json` | `orca orchestration check --terminal $H --run $RUN --wait --types worker_done,escalation --timeout-ms 90000 --json` | `deliveryId`, `messages[].type == "worker_done"`, `payload` — **JSON-строка** `{taskId, dispatchId, outcome}` |
| `check-worker-done-succeeded-files-modified.json` | то же (sonnet) | в `payload` есть `filesModified` (воркер передал `--files-modified`) |
| `check-worker-done-failed.json` | то же, режим `fail` | `outcome: failed`, причина в `subject` |
| `check-worker-done-succeeded-no-output.json` | то же, режим `no-output` | `outcome: succeeded`, но файла результата нет — проверять файл обязательно |
| `check-timeout-empty.json` | то же, воркер не ответил за `--timeout-ms 60000` | `count: 0`, `timedOut: true`, `deliveryId: null` |
| `check-wait-keepalive.stderr` | stderr того же вызова | keepalive-строки раз в 15 с: `{"_keepalive":true,"_heartbeat":true,"elapsedMs":…,"deadlineMs":…}` |
| `check-replay-unacked.json` | `orca orchestration check --terminal $H --run $RUN --json` (без `--ack`) | та же пачка повторно: тот же `deliveryId`, `replayed: true` |
| `check-ack-empty.json` | `orca orchestration check --terminal $H --run $RUN --ack $DEL --json` | `acknowledged: $DEL`, `messages: []` |
| `check-consumer-fenced-old-run.json` | `check --terminal $H --run <первый Run>` после второго `run-create` · exit 1 | `error.code: consumer_fenced` («bound to … not …») |
| `check-no-terminal-clean-env.json` | `orca orchestration check --json` в чистом окружении без `--terminal` | `ok: true`, пусто, **без** `runId` — молчаливо бесполезно, `--terminal` обязателен |

## Наблюдение за воркером

| Файл | Команда | Что показывает |
|------|---------|----------------|
| `worker-show-settled-succeeded.json` | `orca orchestration worker-show --dispatch $D --json` после `worker_done` | `worker.state: succeeded`, `projection.resource.terminalState: reclaimable`, `nextAction: release` |
| `worker-show-working.json` | то же, агент выполняет долгую команду | `projection.stage.activity: working`, `outcome: in_progress` |
| `worker-show-turn-ended-no-worker-done.json` | то же, агент закончил ход без `worker_done` (режим `silent`) | `activity: done` при `outcome: in_progress`, `observation.agentWait: null` |
| `worker-show-bad-model.json` | то же, воркер с несуществующей моделью | `activity: done`, `outcome: in_progress` — тот же признак |
| `worker-show-stop-unknown-user-owned.json` | то же после `worker-stop` → `stop_unknown` | `terminalResource.ownershipState: user_owned`, `retainedReason: user_takeover` |
| `worker-read.json` | `orca orchestration worker-read --dispatch $D --limit 200 --json` | `source: transcript`, `transcript.messages[]` (`role`, `blocks[]`); первое сообщение — преамбула (обрезана) |
| `worker-read-bad-model.json` | `worker-read --dispatch $D --limit 10 --json` | последний ответ ассистента: «There's an issue with the selected model…» |
| `worker-read-before-stop.json` | `worker-read --dispatch $D --limit 6 --json` | хвост для диагностики перед `worker-stop` |
| `worker-preamble.txt` | первое user-сообщение из транскрипта Claude Code воркера (`~/.claude/projects/<workspace>/<session>.jsonl`) | полная преамбула, которую Orca внедряет воркеру (TASK — наш spec) |

## Уборка

| Файл | Команда | Что показывает |
|------|---------|----------------|
| `worker-release.json` | `orca orchestration worker-release --dispatch $D --json` | `state: released`, `processAction: closed_agent_terminal`, `archive.status: captured` |
| `worker-release-already-released.json` | повторный `worker-release` | `state: already_released`, exit 0 |
| `worker-stop.json` | `orca orchestration worker-stop --dispatch $D --json` (дедлайн) | `state: stopped`, `processAction: closed_agent_terminal`, `close.ptyKilled: true` |
| `worker-release-after-stop.json` | `worker-release` после `worker-stop` | `state: released`, `processAction: none`, `archive.status: unavailable` |
| `worker-release-after-failed-start.json` | `worker-release` для `worker-start` с `state: failed` | `released`, `closed_agent_terminal` |
| `worker-stop-stop-unknown-user-owned.json` | `worker-stop` для терминала, в который вмешался человек · exit 1 | `state: stop_unknown`, `lastError: "The worker terminal is user_owned; no terminal was closed."` |
| `worker-stop-again-dispatch-inactive.json` | повторный `worker-stop` после `stop_unknown` · exit 1 | `error.code: dispatch_inactive` |
| `worker-release-error-stop-unknown.json` | `worker-release` после `stop_unknown` · exit 1 | `error.code: dispatch_inactive` |
| `worker-abandon-user-owned.json` | `orca orchestration worker-abandon --dispatch $D --json` | `state: abandoned`, `residualResources` (терминал остаётся) |
| `worker-list-after-release.json` | `orca orchestration worker-list --run $RUN --json` | `terminalState: released` |
| `worker-list-after-stop-release.json` | то же после stop + release | `workerState: stopped`, `terminalState: released` |
| `worker-list-reclaimable.json` | `worker-list --run $RUN --terminal-state reclaimable --json` (запуск с `--keep`) | строка, требующая release |
| `terminal-close.json` | `orca terminal close --terminal $H --tab --json` | `ok: true`, `ptyKilled: false`; закрытие асинхронное |
| `terminal-list-closing.json` | `orca terminal list --worktree $SEL --json` сразу после close | терминалы ещё в списке |
| `terminal-list-empty.json` | то же через ~2 с | `terminals: []` |

## Ошибки окружения

| Файл | Команда | Что показывает |
|------|---------|----------------|
| `error-no-active-sender-terminal.json` | `orca orchestration run-current --json` в чистом окружении без `--from` · exit 1 | `error.code: no_active_sender_terminal` |
| `error-consumer-fenced-inherited-env.json` | `orca orchestration run-create --from $H --json` **с унаследованными** `ORCA_*` из терминала Orca · exit 1 | `error.code: consumer_fenced`: «This terminal is attested as term_… and cannot act as term_…» |

Сценарии целиком воспроизводит `scripts/orca-spike.sh --capture <dir>`: он сохраняет каждый ответ и
`commands.tsv` с точной командой и кодом возврата.
