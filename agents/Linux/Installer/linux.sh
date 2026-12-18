#!/usr/bin/env bash
set -euo pipefail

# Infrastructure Control Center - Instalador Oficial de Agente Linux
# Compatible con Ubuntu, Debian, Rocky Linux, AlmaLinux, CentOS Stream y RHEL (x64 / ARM64)

SERVER_URL=""
TOKEN=""
SERVER_NAME="$(hostname)"
GROUP_NAME="DEFAULT"
INTERVAL="60"
INSTALL_BIN="/usr/local/bin/infracontrol-agent"
CONFIG_DIR="/etc/infracontrol"
LOG_DIR="/var/log/infracontrol"
SERVICE_USER="infracontrol"
SERVICE_FILE="/etc/systemd/system/infracontrol-agent.service"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --server) SERVER_URL="$2"; shift 2 ;;
    --token) TOKEN="$2"; shift 2 ;;
    --name) SERVER_NAME="$2"; shift 2 ;;
    --group) GROUP_NAME="$2"; shift 2 ;;
    --interval) INTERVAL="$2"; shift 2 ;;
    *) echo "Parámetro desconocido: $1" >&2; exit 1 ;;
  esac
done

if [[ $EUID -ne 0 ]]; then
  echo "[ERROR] Este instalador debe ejecutarse con privilegios root (sudo)." >&2
  exit 1
fi

if [[ -z "$SERVER_URL" || -z "$TOKEN" ]]; then
  echo "Uso: sudo bash linux.sh --server https://monitor.tudominio.com --token TOKEN [--name HOST] [--group GRUPO] [--interval 60]" >&2
  exit 1
fi

SERVER_URL="${SERVER_URL%/}"
if [[ "$SERVER_URL" != http://* && "$SERVER_URL" != https://* ]]; then
  SERVER_URL="http://${SERVER_URL}"
fi

echo "[1/15] Detectando distribución..."
if [[ -f /etc/os-release ]]; then
  # shellcheck disable=SC1091
  source /etc/os-release
  DISTRO_ID="${ID:-unknown}"
  DISTRO_NAME="${PRETTY_NAME:-$DISTRO_ID}"
else
  DISTRO_ID="unknown"
  DISTRO_NAME="Linux"
fi
echo "       Distribución: ${DISTRO_NAME}"

case "$DISTRO_ID" in
  ubuntu|debian|rocky|almalinux|centos|rhel) ;;
  *) echo "[AVISO] Distribución '$DISTRO_ID' no listada explícitamente; continuando en modo compatible." ;;
esac

echo "[2/15] Detectando arquitectura..."
UNAME_ARCH="$(uname -m)"
case "$UNAME_ARCH" in
  x86_64|amd64) ARCH="x64" ;;
  aarch64|arm64) ARCH="arm64" ;;
  *) echo "[ERROR] Arquitectura no soportada: $UNAME_ARCH" >&2; exit 1 ;;
esac
echo "       Arquitectura: ${ARCH}"

echo "[3/15] Validando dependencias..."
for cmd in curl sha256sum; do
  if ! command -v "$cmd" >/dev/null 2>&1; then
    echo "[ERROR] Dependencia faltante: $cmd" >&2
    exit 1
  fi
done

echo "[4/15] Verificando conectividad con ${SERVER_URL}..."
HEALTH_BODY="$(curl -fsSL --connect-timeout 8 --max-time 25 "${SERVER_URL}/health" || true)"
if [[ -z "$HEALTH_BODY" ]]; then
  echo "[ERROR] No se pudo conectar con ${SERVER_URL}/health" >&2
  echo "        Verifica:" >&2
  echo "        1) Que la URL apunte al BACKEND de InfraControl (NO a la URL del Frontend SPA ni a localhost si es remota)." >&2
  echo "           - Si esta VM está en Azure/Nube y tu InfraControl en tu PC, usa VPN (ej. NetBird), túnel (cloudflared) o Render." >&2
  echo "        2) Que el puerto HTTP (80) / HTTPS (443) esté permitido en el Firewall del servidor anfitrión." >&2
  exit 1
fi
if echo "$HEALTH_BODY" | grep -qiE '<!doctype|<html'; then
  echo "[ERROR] ${SERVER_URL}/health devolvió HTML en lugar del API JSON." >&2
  echo "        Probablemente pusiste la URL del Frontend (ej. icc-frontend-*.onrender.com) en vez de la URL del Backend (ej. icc-backend-*.onrender.com)." >&2
  exit 1
fi

echo "[5/15] Descargando binario del agente..."
TMP_BIN="$(mktemp)"
HDR_FILE="$(mktemp)"
trap 'rm -f "$TMP_BIN" "$HDR_FILE"' EXIT

curl -fSL --connect-timeout 10 --max-time 180 -D "$HDR_FILE" "${SERVER_URL}/api/v1/agents/binaries/linux/${ARCH}" -o "$TMP_BIN"

echo "[6/15] Validando formato ELF e integridad SHA-256..."
if head -c 512 "$TMP_BIN" | tr -d '\0' | grep -qiE '<!doctype|<html'; then
  echo "[ERROR] El archivo descargado desde ${SERVER_URL}/api/v1/agents/binaries/linux/${ARCH} es HTML, no un binario Linux." >&2
  echo "        Asegúrate de usar la URL del BACKEND (ej. https://icc-backend-xxxx.onrender.com), no la del Frontend." >&2
  exit 1
fi
if command -v od >/dev/null 2>&1; then
  ELF_MAGIC="$(od -An -tx1 -N4 "$TMP_BIN" | tr -d ' \r\n')"
  if [[ "$ELF_MAGIC" != "7f454c46" ]]; then
    echo "[ERROR] El archivo descargado desde ${SERVER_URL}/api/v1/agents/binaries/linux/${ARCH} no es un binario Linux ELF válido (cabecera: ${ELF_MAGIC:-desconocida})." >&2
    exit 1
  fi
fi
EXPECTED_SHA="$(grep -i '^X-Checksum-Sha256:' "$HDR_FILE" | awk '{print $2}' | tr -d '\r\n' || true)"
ACTUAL_SHA="$(sha256sum "$TMP_BIN" | awk '{print $1}')"
if [[ -n "$EXPECTED_SHA" && "$EXPECTED_SHA" != "$ACTUAL_SHA" ]]; then
  echo "[ERROR] Falló la verificación SHA-256 (esperado: $EXPECTED_SHA, actual: $ACTUAL_SHA)" >&2
  exit 1
fi

echo "[7/15] Creando usuario de servicio '${SERVICE_USER}'..."
if ! id -u "$SERVICE_USER" >/dev/null 2>&1; then
  useradd --system --no-create-home --shell /usr/sbin/nologin "$SERVICE_USER"
fi

echo "[8/15] Instalando binario en ${INSTALL_BIN}..."
install -m 0755 "$TMP_BIN" "$INSTALL_BIN"

echo "[9/15] Generando directorios de configuración..."
mkdir -p "$CONFIG_DIR" "$LOG_DIR"
chown -R "${SERVICE_USER}:${SERVICE_USER}" "$CONFIG_DIR" "$LOG_DIR"
chmod 0750 "$CONFIG_DIR"

echo "[10/15] Registrando servidor automáticamente y enviando inventario inicial..."
"$INSTALL_BIN" enroll \
  --server "$SERVER_URL" \
  --token "$TOKEN" \
  --name "$SERVER_NAME" \
  --group "$GROUP_NAME" \
  --interval "$INTERVAL" \
  --config "${CONFIG_DIR}/credentials.json"

chown "${SERVICE_USER}:${SERVICE_USER}" "${CONFIG_DIR}/credentials.json"
chmod 0600 "${CONFIG_DIR}/credentials.json"

if [[ -d /run/systemd/system ]] && command -v systemctl >/dev/null 2>&1; then
  echo "[11/15] Creando unidad systemd ${SERVICE_FILE}..."
  cat > "$SERVICE_FILE" <<EOF
[Unit]
Description=Infrastructure Control Center Agent
After=network-online.target
Wants=network-online.target

[Service]
Type=simple
User=${SERVICE_USER}
Group=${SERVICE_USER}
ExecStart=${INSTALL_BIN} --config ${CONFIG_DIR}/credentials.json
Restart=always
RestartSec=10
NoNewPrivileges=true

[Install]
WantedBy=multi-user.target
EOF

  echo "[12/15] Habilitando inicio automático..."
  systemctl daemon-reload
  systemctl enable infracontrol-agent

  echo "[13/15] Iniciando servicio infracontrol-agent..."
  systemctl restart infracontrol-agent

  echo "[14/15] Verificando estado del servicio..."
  systemctl is-active --quiet infracontrol-agent
else
  echo "[11/15] Entorno sin systemd activo (p. ej. WSL o contenedor)..."
  pkill -f "infracontrol-agent --config" >/dev/null 2>&1 || true
  echo "[12/15] Preparando ejecución en segundo plano..."
  echo "[13/15] Iniciando agente infracontrol-agent en segundo plano..."
  su -s /bin/sh "$SERVICE_USER" -c "nohup ${INSTALL_BIN} --config ${CONFIG_DIR}/credentials.json > ${LOG_DIR}/agent.log 2>&1 &"
  sleep 2
  echo "[14/15] Verificando proceso del agente..."
  pgrep -f "infracontrol-agent --config" >/dev/null
fi

echo "[15/15] Instalación completada. Agente monitoreando 24/7."
echo "Comandos útiles:"
echo "  sudo systemctl status infracontrol-agent"
echo "  sudo journalctl -u infracontrol-agent -f"
echo "  infracontrol-agent --version"
