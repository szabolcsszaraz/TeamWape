#!/bin/sh
set -eu

cd "$(dirname "$0")/.."
umask 077
if [ -e .env ]; then
    echo 'Using the existing backend/.env.'
else
    db_password=$(openssl rand -hex 24)
    db_root_password=$(openssl rand -hex 24)

    set -C
    cat > .env <<EOF
DB_NAME=resort_empire
DB_USER=resort_empire
DB_PASSWORD=$db_password
DB_ROOT_PASSWORD=$db_root_password
EOF
    set +C
    echo 'Created backend/.env for local development.'
fi
