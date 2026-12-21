#!/bin/sh
set -eu

cd "$(dirname "$0")/.."
umask 077
if [ -e .env ]; then
    echo 'Using the existing backend/.env.'
else
    demo_api_token=$(openssl rand -hex 32)
    db_password=$(openssl rand -hex 24)
    db_root_password=$(openssl rand -hex 24)

    set -C
    cat > .env <<EOF
DB_NAME=resort_empire
DB_USER=resort_empire
DB_PASSWORD=$db_password
DB_ROOT_PASSWORD=$db_root_password
DEMO_API_TOKEN=$demo_api_token
EOF
    set +C
    echo 'Created backend/.env for local development.'
fi

# Export only the local demo token. Never source developer-supplied shell code.
tmp=$(mktemp .env.editor-token.XXXXXX)
trap 'rm -f "$tmp"' EXIT
awk '
    { sub(/\r$/, "") }
    /^[[:space:]]*DEMO_API_TOKEN[[:space:]]*=/ {
        sub(/^[^=]*=[[:space:]]*/, "")
        sub(/[[:space:]]+$/, "")
        if ($0 ~ /^".*"$/ || $0 ~ /^\047.*\047$/) $0 = substr($0, 2, length($0)-2)
        token = $0
    }
    END {
        if (token !~ /^[A-Za-z0-9._~+\/-]+=*$/) exit 1
        print token
    }
' .env > "$tmp" || {
    echo 'Check DEMO_API_TOKEN in backend/.env. Expected a plain bearer token.' >&2
    exit 1
}
mv -f "$tmp" .env.editor-token
echo 'Updated the local Unity Editor demo token.'
