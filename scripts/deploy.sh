#!/usr/bin/env bash
# Build the image locally, ship it to the server over ssh and (re)start the compose project there.
#
#   scripts/deploy.sh                       # root@100.96.191.24, /opt/cv-accelerator
#   DEPLOY_HOST=user@host scripts/deploy.sh
#   SKIP_BUILD=1 scripts/deploy.sh          # ship the already built image
#
# On the first deploy $REMOTE_DIR/.env is created with OPENROUTER_API_KEY from the local .env and a fresh
# random POSTGRES_PASSWORD; later deploys leave it alone (edit it on the server).
set -euo pipefail

DEPLOY_HOST=${DEPLOY_HOST:-root@100.96.191.24}
REMOTE_DIR=${REMOTE_DIR:-/opt/cv-accelerator}
IMAGE=cv-accelerator:latest

cd "$(dirname "$0")/.."

platform=$(ssh "$DEPLOY_HOST" 'case "$(uname -m)" in aarch64|arm64) echo linux/arm64;; *) echo linux/amd64;; esac')

if [[ -z "${SKIP_BUILD:-}" ]]; then
  echo "==> build $IMAGE ($platform)"
  docker build --platform "$platform" -t "$IMAGE" .
fi

echo "==> ship $IMAGE to $DEPLOY_HOST"
docker save "$IMAGE" | gzip -1 | ssh "$DEPLOY_HOST" 'gunzip | docker load'

echo "==> compose files to $DEPLOY_HOST:$REMOTE_DIR"
ssh "$DEPLOY_HOST" "mkdir -p '$REMOTE_DIR'"
scp -q deploy/compose.yaml "$DEPLOY_HOST:$REMOTE_DIR/compose.yaml"

if ! ssh "$DEPLOY_HOST" "test -f '$REMOTE_DIR/.env'"; then
  echo "==> create $REMOTE_DIR/.env"
  key=$(grep -E '^OPENROUTER_API_KEY=' .env 2>/dev/null | cut -d= -f2- || true)
  password=$(openssl rand -hex 24)
  printf 'OPENROUTER_API_KEY=%s\nPOSTGRES_PASSWORD=%s\n' "$key" "$password" \
    | ssh "$DEPLOY_HOST" "umask 077 && cat > '$REMOTE_DIR/.env'"
fi

echo "==> up"
ssh "$DEPLOY_HOST" "cd '$REMOTE_DIR' && docker compose up -d --remove-orphans && docker image prune -f >/dev/null && docker compose ps"
