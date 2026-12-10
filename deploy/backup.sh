#!/bin/bash
# Respaldo completo de la base todos los días a la hora BACKUP_HOUR_UTC (por defecto 09 UTC = 3 a. m. en Costa Rica).
# Guarda los archivos en /var/opt/mssql/backup (dentro del volumen de datos) y borra los de más de BACKUP_KEEP_DAYS días.
# "backup.sh now" hace un respaldo en el momento y termina.
set -uo pipefail

SQLCMD=(/opt/mssql-tools18/bin/sqlcmd -S sql -U sa -C -b)
export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"
DB="${DB_NAME:-GestorReservas}"
DIR=/var/opt/mssql/backup
HOUR="${BACKUP_HOUR_UTC:-09}"
KEEP="${BACKUP_KEEP_DAYS:-14}"

backup() {
  mkdir -p "$DIR"
  local file="$DIR/${DB}_$(date -u +%Y%m%d_%H%M).bak"
  if "${SQLCMD[@]}" -Q "BACKUP DATABASE [$DB] TO DISK = N'$file' WITH INIT, CHECKSUM;" >/dev/null; then
    "${SQLCMD[@]}" -Q "RESTORE VERIFYONLY FROM DISK = N'$file' WITH CHECKSUM;" >/dev/null \
      && echo "$(date -u +%FT%TZ) Respaldo listo: $file" \
      || echo "$(date -u +%FT%TZ) ERROR: el respaldo $file no pasó la verificación" >&2
  else
    echo "$(date -u +%FT%TZ) ERROR: falló el respaldo de $DB" >&2
    return 1
  fi
  find "$DIR" -name "${DB}_*.bak" -mtime +"$KEEP" -print -delete
}

if [ "${1:-}" = "now" ]; then
  backup
  exit $?
fi

echo "Respaldo diario a las ${HOUR}:00 UTC, se guardan ${KEEP} días."
last=""
while true; do
  today=$(date -u +%F)
  if [ "$(date -u +%H)" = "$HOUR" ] && [ "$last" != "$today" ]; then
    backup && last="$today"
  fi
  sleep 300
done
