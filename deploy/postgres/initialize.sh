#!/bin/sh
set -eu
export MIGRATOR_PASSWORD="$(cat /run/secrets/migrator-password)"
export APP_PASSWORD="$(cat /run/secrets/app-password)"
psql --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" --set=ON_ERROR_STOP=1 <<'SQL'
\getenv migrator_password MIGRATOR_PASSWORD
\getenv app_password APP_PASSWORD
CREATE ROLE comunitapp_migrator LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'migrator_password';
CREATE ROLE comunitapp_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'app_password';
ALTER DATABASE comunitapp OWNER TO comunitapp_migrator;
REVOKE ALL ON DATABASE comunitapp FROM PUBLIC;
GRANT CONNECT ON DATABASE comunitapp TO comunitapp_app;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
ALTER SCHEMA public OWNER TO comunitapp_migrator;
GRANT USAGE ON SCHEMA public TO comunitapp_app;
SQL
unset MIGRATOR_PASSWORD APP_PASSWORD
