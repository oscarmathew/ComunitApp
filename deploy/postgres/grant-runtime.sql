BEGIN;
-- Run after every migration, as the schema owner. Never grant ownership or TRUNCATE.
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO comunitapp_app;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO comunitapp_app;
REVOKE ALL ON TABLE public."__EFMigrationsHistory" FROM comunitapp_app;
GRANT SELECT ON TABLE public."__EFMigrationsHistory" TO comunitapp_app;
COMMIT;
