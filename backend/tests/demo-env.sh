#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
work_dir=$(mktemp -d)
trap 'rm -f "$work_dir"/.env "$work_dir"/scripts/setup-demo-env.sh; rmdir "$work_dir"/scripts "$work_dir"' EXIT
mkdir "$work_dir/scripts"
cp scripts/setup-demo-env.sh "$work_dir/scripts/"
cd "$work_dir"

sh scripts/setup-demo-env.sh
test -s .env
grep -q '^DB_PASSWORD=' .env
if grep -q TOKEN .env; then exit 1; fi
test "$(ls -ld .env | cut -c1-10)" = "-rw-------"
before=$(cksum .env)
sh scripts/setup-demo-env.sh
test "$(cksum .env)" = "$before"
test ! -e .env.editor-token
echo 'Demo configuration checks passed.'
