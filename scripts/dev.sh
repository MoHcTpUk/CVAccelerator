#!/usr/bin/env bash
# Development: API (dotnet run, http://localhost:5080) and Vite (http://localhost:5173, proxies /api and /health
# to the API) side by side. Ctrl+C stops both.
#
# Usage: scripts/dev.sh
# Environment overrides reach the API, e.g. LLM-free mode: Pipeline__Steps__0=copy-base-cv scripts/dev.sh
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
FRONTEND="$ROOT/frontend"

# PostgreSQL password for the API (Npgsql reads PGPASSWORD): from .env, as docker compose does.
if [[ -z "${PGPASSWORD:-}" && -f "$ROOT/.env" ]]; then
  PGPASSWORD="$(sed -n 's/^POSTGRES_PASSWORD=//p' "$ROOT/.env" | tail -n 1)"
  export PGPASSWORD
fi

if [[ ! -d "$FRONTEND/node_modules" ]]; then
  (cd "$FRONTEND" && npm ci)
fi

# Each child gets its own process group so the trap can stop it together with its children.
set -m
PIDS=()
cleanup() {
  trap - INT TERM EXIT
  for pid in ${PIDS[@]+"${PIDS[@]}"}; do
    kill -TERM -- "-$pid" 2>/dev/null || true
  done
  wait 2>/dev/null || true
}
trap cleanup INT TERM EXIT

dotnet run --project "$ROOT/backend/src/CvAccelerator.Api" --launch-profile http &
PIDS+=($!)
(cd "$FRONTEND" && exec npm run dev) &
PIDS+=($!)

echo
echo "API:      http://localhost:5080 (GET /api/providers, /health)"
echo "Frontend: http://localhost:5173"
echo "Ctrl+C stops both."
echo

# Stop everything as soon as either process exits (polling instead of `wait -n`, which macOS bash 3.2 lacks).
while kill -0 "${PIDS[0]}" 2>/dev/null && kill -0 "${PIDS[1]}" 2>/dev/null; do
  sleep 1
done
