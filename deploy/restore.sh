#!/bin/bash
# Restaura un respaldo sobre la base del servidor. REEMPLAZA todos los datos actuales.
# Uso (desde la carpeta deploy):
#   ./restore.sh                         lista los respaldos guardados en el servidor
#   ./restore.sh GestorReservas_20261208_0900.bak   restaura uno de esos
#   ./restore.sh /ruta/a/mi-respaldo.bak            restaura un archivo traído de otra máquina (por ejemplo, de Windows)
set -euo pipefail
cd "$(dirname "$0")"
set -a; source .env; set +a
DB="${DB_NAME:-GestorReservas}"
DIR=/var/opt/mssql/backup
sql() { docker compose exec -T -e SQLCMDPASSWORD="$SQL_SA_PASSWORD" sql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b "$@"; }

if [ $# -eq 0 ]; then
  echo "Respaldos en el servidor:"
  docker compose exec -T sql ls -1t "$DIR" 2>/dev/null || echo "(ninguno)"
  exit 0
fi

if [ -f "$1" ]; then
  name="restore_$(date -u +%Y%m%d_%H%M%S).bak"
  docker compose cp "$1" "sql:$DIR/$name" </dev/null
  docker compose exec -T -u root sql chown mssql:mssql "$DIR/$name" </dev/null
else
  name="$(basename "$1")"
fi
file="$DIR/$name"

read -r -p "Esto reemplaza TODOS los datos de $DB con $name. Escriba RESTAURAR para seguir: " ok
[ "$ok" = "RESTAURAR" ] || { echo "Cancelado."; exit 1; }

# Nombres lógicos de los archivos dentro del respaldo (cambian si vino de otra instalación).
mapfile -t files < <(sql -h -1 -W -s "|" -Q "SET NOCOUNT ON; RESTORE FILELISTONLY FROM DISK = N'$file';" | awk -F'|' 'NF>3 {print $1"|"$3}')
move=""
for f in "${files[@]}"; do
  logical="${f%%|*}"; type="${f##*|}"
  if [ "$type" = "L" ]; then target="/var/opt/mssql/data/${DB}_log.ldf"; else target="/var/opt/mssql/data/${DB}.mdf"; fi
  move+=", MOVE N'$logical' TO N'$target'"
done

echo "Deteniendo la API..."
docker compose stop api backup
sql -Q "IF DB_ID(N'$DB') IS NOT NULL ALTER DATABASE [$DB] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
RESTORE DATABASE [$DB] FROM DISK = N'$file' WITH REPLACE, CHECKSUM$move;
ALTER DATABASE [$DB] SET MULTI_USER;"
echo "Preparando usuarios y catálogos..."
docker compose run --rm db-init
docker compose start api backup
echo "Listo: $DB restaurada desde $name."
