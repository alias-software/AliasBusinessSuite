#!/bin/sh
# Runs INSIDE the pinned gitleaks container (called by scripts/ci.sh and scripts/ci.ps1).
# The repository is mounted read-only at /src. Scans:
#   1. the full git history of every ref (git log --all);
#   2. the working tree: tracked and untracked files that are not git-ignored (so build output and
#      node_modules are excluded exactly as git excludes them), copied to a container-local directory.
set -eu

git config --global --add safe.directory /src

echo "-- gitleaks: git history (all refs)"
gitleaks git --no-banner --redact --exit-code 1 --log-opts="--all" /src

echo "-- gitleaks: working tree (tracked + untracked, not git-ignored)"
mkdir -p /tmp/worktree
cd /src
git -c core.quotePath=false ls-files --cached --others --exclude-standard \
  | while IFS= read -r file; do [ -f "$file" ] && printf '%s\n' "$file"; done > /tmp/worktree.list
echo "files staged for scanning: $(wc -l < /tmp/worktree.list)"
tar -cf - -T /tmp/worktree.list | tar -xf - -C /tmp/worktree
gitleaks dir --no-banner --redact --exit-code 1 /tmp/worktree
