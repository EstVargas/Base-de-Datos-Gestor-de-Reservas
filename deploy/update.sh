#!/bin/bash
# Actualiza el sistema a la última versión de main. Los datos no se tocan.
set -euo pipefail
cd "$(dirname "$0")"
git -C .. pull --ff-only
docker compose up -d --build
docker image prune -f >/dev/null
docker compose ps
