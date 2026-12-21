#!/bin/sh
set -eu

cd "$(dirname "$0")/.."
work_dir=$(mktemp -d)
trap 'rm -f "$work_dir"/.env "$work_dir"/.env.editor-token "$work_dir"/scripts/setup-demo-env.sh; rmdir "$work_dir"/scripts "$work_dir"' EXIT
mkdir "$work_dir/scripts"
cp scripts/setup-demo-env.sh "$work_dir/scripts/"
cd "$work_dir"

sh scripts/setup-demo-env.sh
test "$(wc -l < .env.editor-token)" -eq 1
test "$(cat .env.editor-token)" = "$(sed -n 's/^DEMO_API_TOKEN=//p' .env)"
test -s .env.editor-token
test "$(ls -ld .env.editor-token | cut -c1-10)" = "-rw-------"

printf 'DB_PASSWORD=private\r\nDEMO_API_TOKEN="changed+/=="\r\n' > .env
before=$(cksum .env)
sh scripts/setup-demo-env.sh
test "$(cksum .env)" = "$before"
test "$(cat .env.editor-token)" = 'changed+/=='

printf 'DB_PASSWORD=private\n' > .env
if sh scripts/setup-demo-env.sh >/dev/null 2>&1; then
    echo 'Accepted configuration without a demo token' >&2
    exit 1
fi
echo 'Demo configuration checks passed.'
