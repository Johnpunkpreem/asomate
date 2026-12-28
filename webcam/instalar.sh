#!/bin/sh
# Hace que Asomate Webcam arranque sola en Linux o Raspberry Pi (64 bits), con systemd.
# Instalar o actualizar:   sudo sh instalar.sh [--ajustes archivo]
# Quitarla:                sudo sh instalar.sh --quitar     (conserva los ajustes y la clave)
set -eu
nombre=asomate-webcam
programa=/usr/local/bin/$nombre
datos=/var/lib/$nombre
servicio=/etc/systemd/system/$nombre.service
aqui=$(cd "$(dirname "$0")" && pwd)

[ "$(id -u)" = 0 ] || { echo "Usalo con sudo." >&2; exit 1; }

ajustes=
case "${1-}" in
    '') ;;
    --quitar)
        systemctl disable --now $nombre 2>/dev/null || true
        rm -f "$servicio" "$programa"
        systemctl daemon-reload
        echo "Quitada. Los ajustes siguen en $datos"
        exit 0 ;;
    --ajustes)
        ajustes=${2-}
        [ -f "$ajustes" ] || { echo "No existe el archivo de ajustes." >&2; exit 1; } ;;
    *) echo "Opcion desconocida: $1" >&2; exit 1 ;;
esac

nuevo=$aqui/dist-linux/$(uname -m)/$nombre
[ -f "$nuevo" ] || { echo "Falta $nuevo" >&2; exit 1; }

# Usuario propio, sin contrasena ni sesion; solo puede usar la webcam (grupo video).
id $nombre >/dev/null 2>&1 || useradd --system --user-group --no-create-home --home-dir "$datos" --shell /usr/sbin/nologin $nombre
install -d -m 700 -o $nombre -g $nombre "$datos"
[ -z "$ajustes" ] || install -m 600 -o $nombre -g $nombre "$ajustes" "$datos/ajustes.txt"
# Se copia aparte y se cambia de golpe: asi se puede actualizar con la camara encendida.
install -m 755 "$nuevo" "$programa.nuevo"
mv -f "$programa.nuevo" "$programa"

cat > "$servicio" <<FIN
[Unit]
Description=Asomate Webcam: camara de red con deteccion de personas
Wants=network-online.target
After=network-online.target
StartLimitIntervalSec=0

[Service]
User=$nombre
SupplementaryGroups=video
ExecStart=$programa --ajustes $datos/ajustes.txt --red
Restart=always
RestartSec=5
NoNewPrivileges=yes
ProtectSystem=strict
ReadWritePaths=$datos
ProtectHome=yes
PrivateTmp=yes
CapabilityBoundingSet=

[Install]
WantedBy=multi-user.target
FIN
systemctl daemon-reload
systemctl enable -q $nombre
systemctl restart $nombre
echo "Instalada. Usuario y clave:  sudo cat $datos/ajustes.txt"
echo "Registro:                    journalctl -u $nombre"
