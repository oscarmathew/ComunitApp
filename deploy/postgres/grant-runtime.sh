#!/bin/sh
set -eu
export PGPASSWORD="$(cat /run/secrets/migrator-password)"
exec psql --set=ON_ERROR_STOP=1 --file=/tasks/grant-runtime.sql
