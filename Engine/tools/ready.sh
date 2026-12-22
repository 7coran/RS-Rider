#!/bin/sh
# The last step before a pull request into main: sh Engine/tools/ready.sh, then merge the pull request at once.
# Merges main into this branch, builds what comes out, and pushes. Two pieces of work that each build can still break together.
cd "$(dirname "$0")/.." || exit 1
for try in 1 2 3; do
  git fetch -q origin main && git merge -q --no-edit origin/main || { echo "Settle the conflicts, commit, and start again"; exit 1; }
  dotnet build Sapien.csproj -c Release -v q --nologo > /tmp/ready.log 2>&1 || { grep -E "error" /tmp/ready.log | sort -u | head; echo "Main and this branch don't build together"; exit 1; }
  git fetch -q origin main
  if git merge-base --is-ancestor origin/main HEAD; then git push -q -u origin HEAD && echo "Ready: merge now"; exit; fi
done
echo "Main keeps moving: start again"; exit 1
