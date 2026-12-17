#!/bin/bash
# Prepara la base de datos. Se ejecuta en cada arranque y se puede repetir: los scripts solo crean lo que falta.
# 1. Crea la base si no existe.  2. Aplica database/schema y database/seed.  3. Revisa que estén las 31 tablas.
# 4. Crea (o actualiza) el usuario con el que entra la API, que solo puede leer y escribir datos.
set -euo pipefail

SQLCMD=(/opt/mssql-tools18/bin/sqlcmd -S sql -U sa -C -b -I)
export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"
DB="${DB_NAME:-GestorReservas}"

echo "Esperando a SQL Server..."
for i in $(seq 1 60); do
  if "${SQLCMD[@]}" -Q "SELECT 1" >/dev/null 2>&1; then break; fi
  if [ "$i" = 60 ]; then echo "SQL Server no respondió en 3 minutos." >&2; exit 1; fi
  sleep 3
done

"${SQLCMD[@]}" -Q "IF DB_ID(N'$DB') IS NULL CREATE DATABASE [$DB];"

# Todos los scripts de schema en orden (01 a 10...), menos 99_Validacion, y luego los de seed.
for f in /database/schema/[0-9]*.sql /database/seed/*.sql; do
  [ "$(basename "$f")" = "99_Validacion.sql" ] && continue
  echo "Aplicando $(basename "$(dirname "$f")")/$(basename "$f")"
  "${SQLCMD[@]}" -d "$DB" -i "$f" >/dev/null
done

TABLES=$("${SQLCMD[@]}" -d "$DB" -h -1 -W -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo');")
if [ "${TABLES//[[:space:]]/}" -lt 31 ]; then
  echo "La base tiene ${TABLES} tablas y deberían ser 31." >&2
  exit 1
fi

"${SQLCMD[@]}" -d "$DB" -v AppUser="$APP_DB_USER" AppPassword="$APP_DB_PASSWORD" -Q "
IF SUSER_ID(N'\$(AppUser)') IS NULL
    CREATE LOGIN [\$(AppUser)] WITH PASSWORD = N'\$(AppPassword)', CHECK_POLICY = ON;
ELSE
    ALTER LOGIN [\$(AppUser)] WITH PASSWORD = N'\$(AppPassword)';
IF USER_ID(N'\$(AppUser)') IS NULL
    CREATE USER [\$(AppUser)] FOR LOGIN [\$(AppUser)];
ELSE
    ALTER USER [\$(AppUser)] WITH LOGIN = [\$(AppUser)];
ALTER ROLE db_datareader ADD MEMBER [\$(AppUser)];
ALTER ROLE db_datawriter ADD MEMBER [\$(AppUser)];"

echo "Base de datos lista: $DB (${TABLES//[[:space:]]/} tablas)."
