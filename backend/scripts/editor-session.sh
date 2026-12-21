#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
umask 077
tmp=$(mktemp .env.editor-token.XXXXXX)
trap 'rm -f "$tmp"' EXIT
docker compose exec -T api php scripts/player_session.php issue "${1:-1}" > "$tmp"
test "$(wc -l < "$tmp")" -eq 1
grep -Eq '^[0-9a-f]{64}$' "$tmp"
mv -f "$tmp" .env.editor-token
echo 'Editor session updated. Restart Play Mode.'
