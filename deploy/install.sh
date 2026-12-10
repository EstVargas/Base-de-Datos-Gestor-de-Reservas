#!/bin/bash
# Instalación en un servidor Linux nuevo (Ubuntu 22.04 o 24.04, procesador x86-64, 4 GB de RAM).
# Uso, desde la carpeta del repositorio:  sudo ./deploy/install.sh
# Instala Docker si falta, crea deploy/.env con claves al azar y arranca todo.
set -euo pipefail
cd "$(dirname "$0")"

if [ "$(id -u)" -ne 0 ]; then echo "Ejecútelo con sudo: sudo ./deploy/install.sh" >&2; exit 1; fi
if [ "$(uname -m)" != "x86_64" ]; then
  echo "SQL Server necesita un procesador x86-64 (Intel o AMD). Este servidor es $(uname -m)." >&2; exit 1
fi
mem_mb=$(awk '/MemTotal/ {print int($2/1024)}' /proc/meminfo)
if [ "$mem_mb" -lt 3500 ]; then echo "Aviso: el servidor tiene ${mem_mb} MB de RAM; se recomiendan 4 GB."; fi

if ! command -v docker >/dev/null 2>&1; then
  echo "Instalando Docker Engine..."
  curl -fsSL https://get.docker.com | sh
fi
docker compose version >/dev/null

# Una clave al azar con mayúsculas, minúsculas y números (cumple la política de SQL Server).
secret() { echo "$(tr -dc 'A-Za-z0-9' </dev/urandom | head -c "$1")Aa9"; }

if [ -f .env ]; then
  echo "Ya existe deploy/.env: se usa tal cual (para empezar de cero, bórrelo antes)."
else
  read -r -p "Dominio del sistema (por ejemplo app.midominio.com): " domain
  read -r -p "Correo del Super Admin: " admin_email
  [ -n "$domain" ] && [ -n "$admin_email" ] || { echo "Dominio y correo son obligatorios." >&2; exit 1; }
  admin_password="$(secret 13)"
  sed -e "s|^SITE_ADDRESS=.*|SITE_ADDRESS=$domain|" \
      -e "s|^SQL_SA_PASSWORD=.*|SQL_SA_PASSWORD=$(secret 29)|" \
      -e "s|^APP_DB_PASSWORD=.*|APP_DB_PASSWORD=$(secret 29)|" \
      -e "s|^JWT_SIGNING_KEY=.*|JWT_SIGNING_KEY=$(secret 61)|" \
      -e "s|^SUPERADMIN_EMAIL=.*|SUPERADMIN_EMAIL=$admin_email|" \
      -e "s|^SUPERADMIN_PASSWORD=.*|SUPERADMIN_PASSWORD=$admin_password|" \
      .env.example > .env
  chmod 600 .env
fi

if command -v ufw >/dev/null 2>&1 && ufw status | grep -q "Status: active"; then
  ufw allow OpenSSH >/dev/null; ufw allow 80/tcp >/dev/null; ufw allow 443 >/dev/null
fi

echo "Construyendo y arrancando (la primera vez tarda unos minutos)..."
docker compose up -d --build

echo "Esperando a que la API responda..."
for i in $(seq 1 60); do
  if docker compose exec -T web wget -q -O /dev/null http://api:8080/health 2>/dev/null; then break; fi
  sleep 5
done
docker compose ps

site=$(grep '^SITE_ADDRESS=' .env | cut -d= -f2)
echo
echo "Listo. Abra https://$site"
if [ -n "${admin_password:-}" ]; then
  echo "Super Admin: $(grep '^SUPERADMIN_EMAIL=' .env | cut -d= -f2)"
  echo "Contraseña:  $admin_password"
  echo "Guárdela ahora y cámbiela en Mi cuenta después de entrar. También queda en deploy/.env."
fi
