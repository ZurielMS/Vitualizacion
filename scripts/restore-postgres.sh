#!/usr/bin/env bash
set -euo pipefail

# Restauración verificada de PostgreSQL para Infrastructure Control Center
if [[ $# -lt 1 ]]; then
  echo "Uso: bash restore-postgres.sh /ruta/infracontrol-YYYYMMDD-HHMMSS.sql.gz" >&2
  exit 1
fi

BACKUP_FILE="$1"
CONTAINER_NAME="${CONTAINER_NAME:-icc-postgres}"
POSTGRES_DB="${POSTGRES_DB:-infracontrol}"
POSTGRES_USER="${POSTGRES_USER:-icc_admin}"

if [[ ! -f "$BACKUP_FILE" ]]; then
  echo "[ERROR] Archivo no encontrado: $BACKUP_FILE" >&2
  exit 1
fi

if [[ -f "${BACKUP_FILE}.sha256" ]]; then
  (cd "$(dirname "$BACKUP_FILE")" && sha256sum -c "$(basename "${BACKUP_FILE}.sha256")")
fi

echo "Restaurando ${BACKUP_FILE} en ${CONTAINER_NAME}/${POSTGRES_DB}..."
gzip -dc "$BACKUP_FILE" | docker exec -i "$CONTAINER_NAME" psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB"
echo "Restauración completada."
