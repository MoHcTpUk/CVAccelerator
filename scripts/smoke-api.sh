#!/usr/bin/env bash
# Smoke test of a running API: /health → POST job (samples/base-cv.json + samples/vacancy-example.txt) →
# poll until a terminal status → download the PDF to ./out/ → check it is one A4 page (scripts/check-pdf.cs).
#
# Usage: scripts/smoke-api.sh [--base-url http://localhost:5080] [--provider orca] [--agent claude-code]
#                             [--model claude-sonnet-5-5] [--timeout-sec 900]
# Defaults per provider: orca → agent claude-code, model claude-sonnet-5-5; openrouter → no agent,
# model anthropic/claude-sonnet-5.5 (e.g. --provider openrouter --model google/gemini-3.8-flash).
# Requires curl and python3 (jq is not needed). Exit code 0 — PASS, 1 — FAIL.
set -euo pipefail

BASE_URL="http://localhost:5080"
PROVIDER="orca"
AGENT=""
MODEL=""
TIMEOUT_SEC=900

while [[ $# -gt 0 ]]; do
  case "$1" in
    --base-url) BASE_URL="${2%/}"; shift 2 ;;
    --provider) PROVIDER="$2"; shift 2 ;;
    --agent) AGENT="$2"; shift 2 ;;
    --model) MODEL="$2"; shift 2 ;;
    --timeout-sec) TIMEOUT_SEC="$2"; shift 2 ;;
    -h|--help) sed -n '2,10p' "$0"; exit 0 ;;
    *) echo "Unknown argument: $1" >&2; exit 2 ;;
  esac
done

if [[ "$PROVIDER" == "orca" ]]; then
  AGENT="${AGENT:-claude-code}"
  MODEL="${MODEL:-claude-sonnet-5-5}"
else
  MODEL="${MODEL:-anthropic/claude-sonnet-5.5}"
fi

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT_DIR="$ROOT/out"
mkdir -p "$OUT_DIR"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

fail() { echo "FAIL: $*" >&2; exit 1; }
json_get() { python3 -c 'import json,sys; v=json.load(sys.stdin); [v:=v[k] for k in sys.argv[1:]]; print("" if v is None else v)' "$@"; }

echo "== Health: $BASE_URL/health"
curl -sS -o "$TMP/health.json" "$BASE_URL/health" || fail "API is not reachable at $BASE_URL"
# Only the checks this run needs must be healthy: another provider may be unconfigured (503 overall).
python3 - "$TMP/health.json" "$PROVIDER" <<'PY' || fail "/health: tectonic or $PROVIDER is not healthy"
import json, sys
health = json.load(open(sys.argv[1], encoding="utf-8"))
print("  " + health["status"])
for c in health["checks"]:
    print(f"  - {c['name']}: {c['status']} — {c.get('description')}")
statuses = {c["name"]: c["status"] for c in health["checks"]}
sys.exit(0 if all(statuses.get(name) == "Healthy" for name in ("tectonic", sys.argv[2])) else 1)
PY

echo "== Create job: provider=$PROVIDER agent=${AGENT:--} model=$MODEL"
python3 - "$ROOT/samples/base-cv.json" "$ROOT/samples/vacancy-example.txt" "$PROVIDER" "$AGENT" "$MODEL" > "$TMP/body.json" <<'PY'
import json, sys
cv_path, vacancy_path, provider, agent, model = sys.argv[1:6]
with open(cv_path, encoding="utf-8") as f:
    cv = json.load(f)
with open(vacancy_path, encoding="utf-8") as f:
    vacancy = f.read()
body = {"vacancyText": vacancy, "baseCv": cv, "providerId": provider, "modelId": model}
if agent:
    body["agentId"] = agent
json.dump(body, sys.stdout, ensure_ascii=False)
PY
CREATE_CODE=$(curl -sS -o "$TMP/created.json" -w '%{http_code}' -X POST "$BASE_URL/api/jobs" \
  -H 'Content-Type: application/json' --data-binary "@$TMP/body.json")
[[ "$CREATE_CODE" == "202" ]] || fail "POST /api/jobs returned $CREATE_CODE: $(cat "$TMP/created.json")"
JOB_ID=$(json_get jobId < "$TMP/created.json")
echo "  jobId: $JOB_ID"

echo "== Poll status (timeout ${TIMEOUT_SEC}s)"
START=$(date +%s)
LAST=""
while true; do
  curl -sS -o "$TMP/job.json" "$BASE_URL/api/jobs/$JOB_ID" || fail "GET /api/jobs/$JOB_ID failed"
  STATUS=$(json_get status < "$TMP/job.json")
  LINE="$STATUS / $(json_get currentStep < "$TMP/job.json")"
  if [[ "$LINE" != "$LAST" ]]; then
    echo "  [$(( $(date +%s) - START ))s] $LINE"
    LAST="$LINE"
  fi
  [[ "$STATUS" == "Succeeded" || "$STATUS" == "Failed" ]] && break
  (( $(date +%s) - START > TIMEOUT_SEC )) && fail "job $JOB_ID did not finish within ${TIMEOUT_SEC}s"
  sleep 2
done

python3 - "$TMP/job.json" <<'PY'
import json, sys
from datetime import datetime
job = json.load(open(sys.argv[1], encoding="utf-8"))
parse = lambda s: datetime.fromisoformat(s.replace("Z", "+00:00")) if s else None
for s in job["steps"]:
    start, end = parse(s["startedAt"]), parse(s["finishedAt"])
    took = f"{(end - start).total_seconds():.1f}s" if start and end else "-"
    print(f"  - {s['name']}: {s['status']} ({took}) {s['message'] or ''}")
start, end = parse(job["startedAt"]), parse(job["finishedAt"])
if start and end:
    print(f"  total: {(end - start).total_seconds():.1f}s")
if job["error"]:
    e = job["error"]
    print(f"  error [{e['step']}]: {e['message']}")
PY

[[ "$STATUS" == "Succeeded" ]] || fail "job $JOB_ID finished with status $STATUS"

FILE_NAME=$(json_get fileName < "$TMP/job.json")
PDF="$OUT_DIR/$FILE_NAME"
echo "== Download PDF → $PDF"
PDF_CODE=$(curl -sS -o "$PDF" -w '%{http_code}' "$BASE_URL/api/jobs/$JOB_ID/pdf?download=1")
[[ "$PDF_CODE" == "200" ]] || fail "GET pdf returned $PDF_CODE"

echo "== Check PDF"
dotnet run "$ROOT/scripts/check-pdf.cs" -- "$PDF" --expect-pages 1 --expect-a4 || fail "PDF check failed"

echo "PASS: job $JOB_ID → $PDF"
