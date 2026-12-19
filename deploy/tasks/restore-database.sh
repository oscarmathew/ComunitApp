#!/bin/sh
set -eu
export PGPASSWORD="$(cat /state/migrator-password)"
table_count="$(psql --host=postgres --username=comunitapp_migrator --dbname=comunitapp --tuples-only --no-align --set=ON_ERROR_STOP=1 \
  --command="SELECT count(*) FROM pg_tables WHERE schemaname='public'")"
if [ "$table_count" != 0 ]; then
  printf '%s\n' 'Refusing to restore over an existing public schema.' >&2
  exit 1
fi
exec pg_restore --host=postgres --username=comunitapp_migrator --dbname=comunitapp \
  --exit-on-error --single-transaction --no-owner --no-acl /state/database.dump
