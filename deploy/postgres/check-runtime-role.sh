#!/bin/sh
# Run inside the lab database container. Every unexpected success aborts its transaction.
set -eu
export PGPASSWORD="$(cat /run/secrets/app-password)"
psql --host=127.0.0.1 --username=comunitapp_app --dbname=comunitapp --set=ON_ERROR_STOP=1 <<'SQL'
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname=current_user AND
      (rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls)) THEN
    RAISE EXCEPTION 'Runtime role has elevated privileges';
  END IF;
  IF EXISTS (SELECT 1 FROM unnest(ARRAY['SELECT','INSERT','UPDATE','DELETE']) AS p(privilege)
      WHERE NOT has_table_privilege('public."Expenses"', p.privilege)) THEN
    RAISE EXCEPTION 'Runtime role lacks required DML access';
  END IF;
  BEGIN
    EXECUTE 'CREATE TABLE public.runtime_permission_probe (id integer)';
    RAISE EXCEPTION 'Runtime role can create schema objects';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    EXECUTE 'TRUNCATE public."Expenses" CASCADE';
    RAISE EXCEPTION 'Runtime role can truncate financial records';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    EXECUTE 'ALTER TABLE public."Expenses" DISABLE TRIGGER ALL';
    RAISE EXCEPTION 'Runtime role can disable financial guards';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    EXECUTE 'DELETE FROM public."__EFMigrationsHistory"';
    RAISE EXCEPTION 'Runtime role can rewrite migration history';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    EXECUTE 'SET session_replication_role = replica';
    RAISE EXCEPTION 'Runtime role can bypass triggers';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $$;
SQL
printf '%s\n' 'Runtime role privileges verified.'
