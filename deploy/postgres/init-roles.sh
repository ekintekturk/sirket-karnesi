#!/bin/sh
# Creates the two database roles on an empty server. Run by the postgres image at first start,
# locally (compose.yaml) and in the integration tests alike.
#   app_migrator  owns the tables; used only by the one-shot migrate step
#   app_runtime   data rights only; used by the application; row-level security always applies
#   app_sign_in_lookup  cannot log in; owns only the sign-in lookup function (spec 0002, ADR 0002)
set -eu
: "${APP_MIGRATOR_PASSWORD:?missing}" "${APP_RUNTIME_PASSWORD:?missing}"
psql -v ON_ERROR_STOP=1 -v db="$POSTGRES_DB" \
  -v migrator="$APP_MIGRATOR_PASSWORD" -v runtime="$APP_RUNTIME_PASSWORD" \
  --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<'SQL'
CREATE ROLE app_migrator LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS PASSWORD :'migrator';
CREATE ROLE app_runtime LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS PASSWORD :'runtime';
CREATE ROLE app_sign_in_lookup NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
REVOKE ALL ON DATABASE :"db" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"db" TO app_migrator, app_runtime;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE, CREATE ON SCHEMA public TO app_migrator;
GRANT USAGE ON SCHEMA public TO app_runtime, app_sign_in_lookup;
-- The migration creates the lookup function as its owner, so it may switch to that role, never inherit it.
GRANT app_sign_in_lookup TO app_migrator WITH INHERIT FALSE, SET TRUE;
CREATE SCHEMA sign_in AUTHORIZATION app_sign_in_lookup;
GRANT USAGE ON SCHEMA sign_in TO app_runtime;
SQL
