#!/bin/sh
set -eu

cd "$(dirname "$0")/.."
work_dir=$(mktemp -d)
container="teamwape-integration-$(basename "$work_dir")"
api_pid=
db_started=
cleanup() {
    if [ -n "$api_pid" ]; then kill "$api_pid" 2>/dev/null || true; fi
    if [ -n "$db_started" ]; then docker stop "$container" >/dev/null || true; fi
    rm -f "$work_dir/api.log"
    rmdir "$work_dir"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

export DB_HOST=127.0.0.1 DB_NAME=teamwape_integration DB_USER=root
DB_PASSWORD=$(php -r 'echo bin2hex(random_bytes(24));')
export DB_PASSWORD

docker run --rm -d --name "$container" -p 127.0.0.1::3306 \
    -e MARIADB_DATABASE="$DB_NAME" -e MARIADB_ROOT_PASSWORD="$DB_PASSWORD" \
    "${TEAMWAPE_TEST_DB_IMAGE:-mariadb:11.8}" >/dev/null
db_started=1
DB_PORT=$(docker port "$container" 3306/tcp)
DB_PORT=${DB_PORT##*:}
export DB_PORT

attempt=0
until docker exec "$container" healthcheck.sh --connect --innodb_initialized >/dev/null 2>&1; do
    attempt=$((attempt + 1))
    if [ "$attempt" -ge 60 ]; then
        echo 'MariaDB did not become ready.' >&2
        exit 1
    fi
    sleep 1
done

php database/migrate.php
php database/migrate.php

api_address=$(php -r '
    $socket = stream_socket_server("tcp://127.0.0.1:0");
    if ($socket === false) exit(1);
    echo stream_socket_get_name($socket, false);
')
for phase in initial restart; do
    php -S "$api_address" -t public public/index.php >"$work_dir/api.log" 2>&1 &
    api_pid=$!
    if ! php tests/integration.php "http://$api_address" "$phase"; then
        cat "$work_dir/api.log" >&2
        exit 1
    fi
    kill "$api_pid"
    wait "$api_pid" || true
    api_pid=
done
