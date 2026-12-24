#!/bin/bash
# Draws with your tree as it stands, also what isn't committed, on the shared machine with a real graphics card, and brings the files back.
#   bash tools/card/draw.sh TO COMMAND...       COMMAND is what comes after "Rider"; OUT stands for the folder that comes back as TO. The level is there already.
#   bash tools/card/draw.sh /tmp/a views OUT -only square,gate -light still -size 1920x1080
#   bash tools/card/draw.sh /tmp/a film-route OUT race_town -at 1,20 -size 1920x1080
#   bash tools/card/draw.sh /tmp/a pace OUT/ride.csv -light still          (the FPS are that card's: fine for comparing two trees, never for coran's laptop)
#   bash tools/card/draw.sh -jobs               who is drawing what
# LONGEST=900 before it lets it draw for 900 seconds, the most there is, instead of 600.
# Where the machine is and its key: the file CARD (else /mnt/project-files/rs-rider/card/address), two lines. The key never goes into the repository.
set -o pipefail
card=${CARD:-/mnt/project-files/rs-rider/card/address}; { read -r url; read -r key; } < "$card" || { echo "No machine at the moment: $card is missing"; exit 1; }
ask() { curl -sS --fail-with-body --retry 4 --retry-all-errors --max-time 95 -H "X-Key: $key" "$@"; }
[ "$1" = -jobs ] && { ask "$url/jobs" | python3 -c 'import json,sys; [print(j["state"], j["who"], " ".join(j["words"]), j["built"], j["ran"]) for j in json.load(sys.stdin)]'; exit; }
[ $# -ge 2 ] || { sed -n 2,8p "$0"; exit 1; }
to=$1; shift; mkdir -p "$to"; to=$(cd "$to" && pwd); cd "$(git rev-parse --show-toplevel)" || exit 1
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
# the tree as it stands, as a commit that no branch knows
cp "$(git rev-parse --git-path index)" "$tmp/index"; export GIT_INDEX_FILE=$tmp/index; git add -A; tree=$(git write-tree); unset GIT_INDEX_FILE
if [ "$tree" = "$(git rev-parse 'HEAD^{tree}')" ]; then commit=$(git rev-parse HEAD); else commit=$(git -c user.name=card -c user.email=card@localhost commit-tree "$tree" -p HEAD -m "as it stands"); fi
if [ -z "$(git rev-list -n 1 "$commit" --not --remotes=origin)" ]; then : > "$tmp/bundle"
else
  # the name is given in a folder of its own, so that two at once from one clone don't take each other's tree
  git init -q --bare "$tmp/git"; echo "$(cd "$(git rev-parse --git-common-dir)" && pwd)/objects" > "$tmp/git/objects/info/alternates"
  git --git-dir "$tmp/git" update-ref refs/card/tree "$commit"; { echo refs/card/tree; git for-each-ref --format='^%(objectname)' refs/remotes/origin; } | git --git-dir "$tmp/git" bundle create -q "$tmp/bundle" --stdin || exit 1
fi
# who asks gets the same working copy again: every clone in the cloud lies in the same place, so each keeps a number of its own
mine=$(git rev-parse --git-common-dir)/card-who; [ -s "$mine" ] || python3 -c 'import secrets; print(secrets.token_hex(4))' > "$mine"
job=$(python3 -c 'import json,sys; print(json.dumps({"who": sys.argv[1], "commit": sys.argv[2], "words": sys.argv[4:], "seconds": int(sys.argv[3])}))' "${WHO:-$(cat "$mine"):${PWD##*/}}" "$commit" "${LONGEST:-600}" "$@")
id=$(ask -X POST -H "X-Job: $job" --data-binary "@$tmp/bundle" "$url/job" | python3 -c 'import json,sys; print(json.load(sys.stdin)["id"])') || exit 1
said=
while :; do
  ask "$url/job/$id" > "$tmp/state" || { cat "$tmp/state"; exit 1; }
  state=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["state"])' "$tmp/state")
  [ "$state" = "$said" ] || { echo "$state"; said=$state; }
  [ "$state" = done ] && break; sleep 2
done
python3 -c 'import json,sys; s = json.load(open(sys.argv[1])); open(sys.argv[2], "w").write(s["log"]); print(s["log"][-3000:]); print("built in", s["built"], "s, drawn in", s["ran"], "s, ended with", s["code"]); sys.exit(min(s["code"], 255) if s["code"] and s["code"] > 0 else bool(s["code"]))' "$tmp/state" "$to/card.log"; code=$?
ask "$url/job/$id/out" -o "$tmp/out.tar" 2>/dev/null && tar -xf "$tmp/out.tar" -C "$to" && ls "$to"
exit $code
