#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
if ! command -v docker >/dev/null 2>&1; then
  if [ -x "$HOME/.docker/bin/docker" ]; then PATH="$HOME/.docker/bin:$PATH"; export PATH; fi
fi
mkdir -p .preview
if [ ! -f .preview/preview.env ]; then
  umask 077
  {
    printf 'POSTGRES_PASSWORD=%s\n' "$(openssl rand -hex 24)"
    printf 'JWT_SIGNING_KEY=%s\n' "$(openssl rand -hex 48)"
    printf 'BOOTSTRAP_ADMIN_EMAIL=%s\n' 'preview@energo.local'
    printf 'BOOTSTRAP_ADMIN_PASSWORD=%s\n' "$(openssl rand -hex 16)"
    printf 'PREVIEW_CERT_PASSWORD=%s\n' "$(openssl rand -hex 24)"
    printf 'HTTP_PORT=8081\n'
    printf 'CALCULATION_INVALIDATION_SERVICE_SUBJECT_ID=ece00000-0000-4000-8000-001400000001\n'
  } > .preview/preview.env
fi
set -a
. ./.preview/preview.env
set +a
if [ ! -f .preview/preview.pfx ]; then
  openssl req -x509 -newkey rsa:2048 -nodes -keyout .preview/preview.key -out .preview/preview.crt -days 30 -subj '/CN=api' >/dev/null 2>&1
  openssl pkcs12 -export -out .preview/preview.pfx -inkey .preview/preview.key -in .preview/preview.crt -passout env:PREVIEW_CERT_PASSWORD
  chmod 644 .preview/preview.pfx
fi
docker compose --env-file .preview/preview.env -f compose.yaml -f compose.preview.yaml -p energo-preview up -d --build
printf '\nLocal preview: http://localhost:%s\nLogin: %s\nPassword is stored locally in .preview/preview.env (BOOTSTRAP_ADMIN_PASSWORD).\n' "$HTTP_PORT" "$BOOTSTRAP_ADMIN_EMAIL"
