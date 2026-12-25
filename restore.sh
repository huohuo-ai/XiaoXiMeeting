#!/usr/bin/env bash
# Only for an empty, isolated DR namespace with the original secret and no incoming traffic.
set -euo pipefail
ctx=${1:?DR context required}
ns=${2:?isolated DR namespace required}
dir=${3:?backup directory required}
[[ "$ns" == *-restore ]] || { echo 'Use a dedicated namespace ending with -restore.'; exit 1; }
k=(kubectl --context "$ctx" -n "$ns")
test -s "$dir/meetings.dump"
tar -tzf "$dir/audio.tar.gz" >/dev/null
"${k[@]}" scale deployment/xiaoxi-worker --replicas=0
"${k[@]}" exec -i deployment/xiaoxi-api -- tar -C /data -xzf - < "$dir/audio.tar.gz"
"${k[@]}" scale deployment/xiaoxi-api --replicas=0
"${k[@]}" wait --for=delete pod -l 'app in (xiaoxi-api,xiaoxi-worker)' --timeout=120s
# Restore into a fresh database, never overwrite the original.
"${k[@]}" exec xiaoxi-db-0 -- createdb -U xiaoxi xiaoxi_restore
"${k[@]}" exec -i xiaoxi-db-0 -- pg_restore -U xiaoxi -d xiaoxi_restore --no-owner --exit-on-error --single-transaction < "$dir/meetings.dump"
echo 'Set XX_DB in the DR Secret to Database=xiaoxi_restore and redeploy with AI workers disabled until verification.'
