#!/usr/bin/env bash
# Only for the bundled database, release xiaoxi. Run during a maintenance window.
set -euo pipefail
umask 077
ctx=${1:?kube context required}
ns=${2:-xiaoxi}
dir=xiaoxi-backup-$(date -u +%Y%m%dT%H%M%SZ)
mkdir "$dir"
k=(kubectl --context "$ctx" -n "$ns")
"${k[@]}" exec xiaoxi-db-0 -- pg_dump -U xiaoxi -d xiaoxi -Fc > "$dir/meetings.dump"
"${k[@]}" exec -i xiaoxi-db-0 -- pg_restore -l < "$dir/meetings.dump" > "$dir/contents.txt"
"${k[@]}" exec deployment/xiaoxi-api -- tar -C /data -czf - . > "$dir/audio.tar.gz"
tar -tzf "$dir/audio.tar.gz" > "$dir/audio.txt"
echo "Verify $dir and separately back up xiaoxi-secrets using your secret manager."
