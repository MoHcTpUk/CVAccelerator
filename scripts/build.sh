#!/usr/bin/env bash
# Production build: frontend (npm ci + vite build into the API's wwwroot) and `dotnet publish` of the API into
# out/app — one process serving both the UI and the API.
#
# Usage: scripts/build.sh
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
APP_DIR="$ROOT/out/app"

echo "==> Frontend: npm ci && npm run build"
(cd "$ROOT/frontend" && npm ci && npm run build)

echo "==> API: dotnet publish → out/app"
dotnet publish "$ROOT/backend/src/CvAccelerator.Api" -c Release -o "$APP_DIR"

missing=0
for required in "wwwroot/index.html" "templates/latex/default/resume.cls" "templates/latex/default/cv.tex.scriban"; do
  if [[ ! -f "$APP_DIR/$required" ]]; then
    echo "ERROR: out/app/$required is missing" >&2
    missing=1
  fi
done
[[ $missing -eq 0 ]] || exit 1

echo
# The content root is the working directory (appsettings.json, wwwroot), so the app is started from out/app.
echo "Build is ready in out/app. Run:"
echo "  cd out/app && ASPNETCORE_URLS=http://localhost:5080 dotnet CvAccelerator.Api.dll"
