#!/bin/sh
set -eu

cd "$(dirname "$0")/.."
if [ -e .env ]; then
    echo 'Using the existing backend/.env.'
    exit 0
fi

demo_api_token=$(openssl rand -hex 32)
db_password=$(openssl rand -hex 24)
db_root_password=$(openssl rand -hex 24)

umask 077
set -C
cat > .env <<EOF
DB_NAME=resort_empire
DB_USER=resort_empire
DB_PASSWORD=$db_password
DB_ROOT_PASSWORD=$db_root_password
DEMO_API_TOKEN=$demo_api_token
EOF
echo 'Created backend/.env for local development.'
