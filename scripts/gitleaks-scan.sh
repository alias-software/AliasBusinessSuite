#!/bin/sh
# Runs INSIDE the pinned gitleaks container (called by scripts/ci.sh and scripts/ci.ps1).
# The repository is mounted read-only at /src. Scans:
#   1. the full git history of every ref (git log --all);
#   2. the working tree: tracked and untracked files that are not git-ignored (so build output and
#      node_modules are excluded exactly as git excludes them), copied to a container-local directory.
# Suppression mechanisms are disabled (review finding S-01): inline `gitleaks:allow` comments are ignored,
# no .gitleaksignore is loaded, and the gate fails if any gitleaks configuration/ignore file exists in the
# repository (a repository-level .gitleaks.toml would otherwise replace the default rules and allow-lists).
# Busybox sh has no pipefail, so every step writes to a file and checks its own exit status (finding L-01).
set -eu

fail() { echo "gitleaks gate: $*" >&2; exit 1; }

# Only the built-in default configuration may be used.
unset GITLEAKS_CONFIG GITLEAKS_CONFIG_TOML 2>/dev/null || true
NO_IGNORE_FILE=/nonexistent/gitleaks-ignore   # never exists: no .gitleaksignore is loaded
FLAGS="--no-banner --redact --exit-code 1 --ignore-gitleaks-allow --gitleaks-ignore-path $NO_IGNORE_FILE"

git config --global --add safe.directory /src
cd /src

git -c core.quotePath=false ls-files --cached --others --exclude-standard > /tmp/ls-files.txt \
  || fail "git ls-files failed"
[ -s /tmp/ls-files.txt ] || fail "git ls-files returned no files"

echo "-- gitleaks: configuration / ignore files must not exist"
config_found=0
if grep -E '(^|/)\.gitleaks(\.toml|\.ya?ml|ignore)$' /tmp/ls-files.txt > /tmp/config-files.txt; then
  config_found=1
fi
for f in .gitleaks.toml .gitleaks.yml .gitleaks.yaml .gitleaksignore; do
  # Also catch git-ignored files at the root, which gitleaks would still load from the scan target.
  if [ -e "/src/$f" ]; then echo "$f" >> /tmp/config-files.txt; config_found=1; fi
done
if [ "$config_found" -ne 0 ]; then
  sort -u /tmp/config-files.txt
  fail "gitleaks configuration or ignore file present (suppressions are not allowed; see docs/REVIEW-GATES.md §5)"
fi
echo "none found"

echo "-- gitleaks: git history (all refs)"
# shellcheck disable=SC2086 # FLAGS is a fixed list of options without spaces in values
gitleaks git $FLAGS --log-opts="--all" /src

echo "-- gitleaks: working tree (tracked + untracked, not git-ignored)"
: > /tmp/worktree.list
while IFS= read -r file; do
  if [ -f "$file" ]; then printf '%s\n' "$file" >> /tmp/worktree.list; fi
done < /tmp/ls-files.txt
expected=$(wc -l < /tmp/worktree.list)
[ "$expected" -gt 0 ] || fail "no working-tree files to scan"

mkdir -p /tmp/worktree
tar -cf /tmp/worktree.tar -T /tmp/worktree.list || fail "tar (create) failed"
tar -xf /tmp/worktree.tar -C /tmp/worktree || fail "tar (extract) failed"
copied=$(find /tmp/worktree -type f | wc -l)
echo "files listed: $expected, files copied: $copied"
[ "$copied" -eq "$expected" ] || fail "copied file count ($copied) differs from the list ($expected)"

cd /tmp
# shellcheck disable=SC2086
gitleaks dir $FLAGS /tmp/worktree
