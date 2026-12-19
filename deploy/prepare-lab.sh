#!/usr/bin/env bash
set -euo pipefail
umask 077
deploy_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
state_dir="$deploy_dir/local"
if [[ -e "$state_dir" ]]; then
  printf '%s\n' 'Local deployment state already exists. Preserve it; do not regenerate keys for an existing database.' >&2
  exit 1
fi
command -v openssl >/dev/null
mkdir -m 700 "$state_dir"
# Credentials are never printed. This directory is excluded from Git and Docker build contexts.
for name in admin-password migrator-password app-password certificate-password; do
  printf '%s' "$(openssl rand -hex 32)" > "$state_dir/$name"
done
printf '%s' "$(openssl rand -base64 32)" > "$state_dir/sepa-key"
for role in app migrator; do
  password="$(cat "$state_dir/$role-password")"
  printf 'Host=postgres;Database=comunitapp;Username=comunitapp_%s;Password=%s' "$role" "$password" > "$state_dir/$role-connection"
done
openssl req -x509 -newkey rsa:3072 -sha256 -nodes -days 365 \
  -subj '/CN=ComunitApp local rehearsal' \
  -keyout "$state_dir/certificate-key.pem" -out "$state_dir/certificate.pem" >/dev/null 2>&1
openssl pkcs12 -export -out "$state_dir/data-protection.pfx" \
  -inkey "$state_dir/certificate-key.pem" -in "$state_dir/certificate.pem" \
  -passout "file:$state_dir/certificate-password"
rm "$state_dir/certificate-key.pem" "$state_dir/certificate.pem"
# Containers run without root. The enclosing host directory remains private (0700).
chmod 644 "$state_dir"/*
printf '%s\n' 'Local fictitious-data rehearsal prepared. Follow docs/DESPLEGAMENT-LOCAL.md.'
