#!/usr/bin/env bash
# ALIAS CRM demo on this computer (docs/runbooks/DEMO.md). The same commands as deploy/demo.ps1.
# Usage: bash deploy/demo.sh start|stop|status|password|sync|audit|certificate|reset
# ALIAS_DEMO_PORT changes the port (default 5443).
set -euo pipefail
# Git Bash: do not rewrite container paths into Windows paths.
export MSYS_NO_PATHCONV=1

cd "$(dirname "${BASH_SOURCE[0]}")"
export ALIAS_DEMO_PORT="${ALIAS_DEMO_PORT:-5443}"
CERTIFICATE=".demo/localhost.crt"

# The project name is given here because COMPOSE_PROJECT_NAME would win over the one in the file.
compose() { docker compose --project-name alias-crm-demo --file compose.demo.yml "$@"; }
fail() { echo "ERROR: $*" >&2; exit 1; }
random_hex() { od -An -N24 -tx1 /dev/urandom | tr -d ' \n'; }
port_answers() { (exec 3<>"/dev/tcp/127.0.0.1/$ALIAS_DEMO_PORT") 2>/dev/null; }

stop_failed_start() {
  if compose down >/dev/null 2>&1; then
    fail "$1 Everything was stopped; the data is kept."
  fi
  fail "$1 It could not be stopped either: run 'bash deploy/demo.sh stop'."
}

# Ctrl+C: a second one must not interrupt the clean-up.
interrupted() {
  trap '' INT TERM
  echo >&2
  echo "Interrupted. Stopping the demo..." >&2
  stop_failed_start "the start was interrupted."
}

start() {
  # Synthetic values for the mock ERP, new at each start; passed through the environment, never as arguments.
  ALIAS_DEMO_ERP_ATLAS="$(random_hex)"
  ALIAS_DEMO_ERP_OASIS="$(random_hex)"
  export ALIAS_DEMO_ERP_ATLAS ALIAS_DEMO_ERP_OASIS
  echo "Starting the demo. The first start takes several minutes."
  trap interrupted INT TERM
  if ! compose up --build --detach --wait --wait-timeout 300 host || ! port_answers; then
    echo "--- last log lines" >&2
    compose logs --tail 20 >&2 || true
    stop_failed_start "the demo did not start (see above)."
  fi
  trap - INT TERM
  echo
  echo "The demo is ready:  https://localhost:$ALIAS_DEMO_PORT"
  echo "Password:           bash deploy/demo.sh password"
  echo "Stop it after use:  bash deploy/demo.sh stop"
}

show() {
  docker volume inspect alias-crm-demo_secrets >/dev/null 2>&1 || fail "the demo was never started."
  compose --progress quiet run --rm --no-deps -T show "$1"
}

running() { [ -n "$(compose ps --status running --quiet host)" ]; }

scenario() {
  running || fail "the demo is not running. Start it first."
  compose --progress quiet run --rm --no-deps -T scenario "$1"
}

usage() { echo "Usage: bash deploy/demo.sh start|stop|status|password|sync|audit|certificate|reset" >&2; exit 2; }

[ $# -eq 1 ] || usage
case "$1" in start | stop | status | password | sync | audit | certificate | reset) ;; *) usage ;; esac
[[ "$ALIAS_DEMO_PORT" =~ ^[0-9]{1,5}$ ]] || fail "ALIAS_DEMO_PORT must be a port number."
command -v docker >/dev/null || fail "Docker is not installed."
docker info >/dev/null 2>&1 || fail "Docker is not running. Start Docker Desktop and try again."

case "$1" in
  start) start ;;
  stop)
    compose down || fail "the demo could not be stopped."
    echo "The demo is stopped. The data is kept."
    ;;
  status)
    compose ps --all
    if running; then
      echo "Running. Address: https://$(compose port host 8443 | sed 's/^127\.0\.0\.1/localhost/')"
    else
      echo "Not running."
    fi
    ;;
  password) show show-password ;;
  sync | audit) scenario "$1" ;;
  certificate)
    # Written only after a successful read: an earlier export is not lost.
    pem="$(show show-certificate)" || fail "the certificate could not be read."
    mkdir -p .demo
    printf '%s\n' "$pem" > "$CERTIFICATE"
    echo "Certificate (public part, no key): $PWD/$CERTIFICATE"
    ;;
  reset)
    echo "This deletes the demo's data, passwords and certificate. Nothing else on this computer is touched."
    printf 'Type RESET to continue: '
    read -r answer || answer=""
    [ "$answer" = "RESET" ] || fail "nothing was deleted."
    compose down --volumes || fail "the demo could not be reset."
    # The only file these scripts create; the folder goes only if it is empty.
    rm -f "$CERTIFICATE"
    if [ -d .demo ]; then rmdir .demo || true; fi
    echo "The demo is reset. The next start creates new data and a new password."
    ;;
esac
