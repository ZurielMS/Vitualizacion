#!/usr/bin/env bash
set -euo pipefail

# Respaldo automatizado de PostgreSQL para Infrastructure Control Center
CONTAINER_NAME="${CONTAINER_NAME:-icc-postgres}"
POSTGRES_DB="${POSTGRES_DB:-infracontrol}"
POSTGRES_USER="${POSTGRES_USER:-icc_admin}"
BACKUP_DIR="${BACKUP_DIR:-$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/database/backups}"
KEEP_LAST="${KEEP_LAST:-14}"

mkdir -p "$BACKUP_DIR"
STAMP="$(date -u +%Y%m%d-%H%M%S)"
OUT_FILE="${BACKUP_DIR}/infracontrol-${STAMP}.sql.gz"

echo "[1/3] Ejecutando pg_dump comprimido desde ${CONTAINER_NAME}..."
docker exec "$CONTAINER_NAME" pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" --clean --if-exists --no-owner --no-privileges | gzip -9 > "$OUT_FILE"

echo "[2/3] Generando checksum SHA-256..."
sha256sum "$OUT_FILE" > "${OUT_FILE}.sha256"

echo "[3/3] Aplicando retención (últimos ${KEEP_LAST} respaldos)..."
ls -1t "${BACKUP_DIR}"/infracontrol-*.sql.gz 2>/dev/null | tail -n +"$((KEEP_LAST + 1))" | while read -r old; do
  rm -f "$old" "${old}.sha256"
done

echo "Respaldo creado: ${OUT_FILE}"
