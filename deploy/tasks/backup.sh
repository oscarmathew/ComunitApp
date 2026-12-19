#!/bin/sh
set -eu
set -o pipefail
umask 077
work_dir="$(mktemp -d)"
encrypted_file="$(mktemp /backup/.pending-XXXXXX)"
trap 'rm -rf "$work_dir"; rm -f "$encrypted_file"' EXIT HUP INT TERM
export PGPASSWORD="$(cat /state/migrator-password)"
pg_dump --host=postgres --username=comunitapp_migrator --dbname=comunitapp \
  --format=custom --no-owner --no-acl --file="$work_dir/database.dump"
unset PGPASSWORD
for name in admin-password migrator-password app-password app-connection migrator-connection certificate-password sepa-key data-protection.pfx; do
  cp "/state/$name" "$work_dir/$name"
done
printf 'format=comunitapp-lab-v1\ncreated_utc=%s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" > "$work_dir/manifest"
recipient="$(cat /state/backup-recipient)"
tar -C "$work_dir" -cf - . | age --encrypt --recipient "$recipient" > "$encrypted_file"
suffix="${encrypted_file##*-}"
backup_name="comunitapp-$(date -u +%Y%m%dT%H%M%SZ)-$suffix.tar.age"
# Both paths are on the backup volume. Publish atomically without replacing an earlier backup.
ln "$encrypted_file" "/backup/$backup_name"
printf 'Encrypted backup created: %s\n' "$backup_name"
