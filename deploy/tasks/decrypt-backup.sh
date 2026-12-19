#!/bin/sh
set -eu
umask 077
# Decrypt completely before extraction so a truncated/authentication-failed archive cannot be used.
archive_file="$(mktemp)"
trap 'rm -f "$archive_file"' EXIT HUP INT TERM
age --decrypt --identity /identity/key /archive/backup.age > "$archive_file"
python3 /tasks/unpack-backup.py /restore < "$archive_file"
printf '%s\n' 'Archive authenticated and extracted. Restore only into a new, empty rehearsal project.'
