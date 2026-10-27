#!/usr/bin/env bash
# Development without Vite: builds the frontend into the API's wwwroot and runs the API (dotnet run, Development
# environment), which serves both the UI and the API on http://localhost:5080. Frontend changes need a re-run;
# for hot reload use scripts/dev.sh.
#
# Usage: scripts/serve-dev.sh
# Environment overrides reach the API, e.g. LLM-free mode: Pipeline__Steps__0=copy-base-cv scripts/serve-dev.sh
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

echo "==> Frontend: npm run build → backend/src/CvAccelerator.Api/wwwroot"
(cd "$FRONTEND" && npm run build)

echo
echo "==> API: dotnet run (Development), UI and API on http://localhost:5080. Ctrl+C stops it."
echo
exec dotnet run --project "$ROOT/backend/src/CvAccelerator.Api" --launch-profile http
