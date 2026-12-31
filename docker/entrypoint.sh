#!/usr/bin/env bash
set -euo pipefail

PUID="${PUID:-${USER_ID:-568}}"
PGID="${PGID:-${GROUP_ID:-568}}"
UMASK="${UMASK:-${UMASK_SET:-002}}"
TZ="${TZ:-UTC}"

export HOME="/config"
export XDG_CONFIG_HOME="/config"
export XDG_CACHE_HOME="/tmp/controllarr-cache"
mkdir -p /tmp/controllarr-cache 2>/dev/null || true
umask "${UMASK}" || true

if [ "$(id -u)" = "0" ]; then
    if [ -f "/usr/share/zoneinfo/${TZ}" ]; then
        ln -snf "/usr/share/zoneinfo/${TZ}" /etc/localtime 2>/dev/null || true
        echo "${TZ}" > /etc/timezone 2>/dev/null || true
    fi

    mkdir -p /config /roms /downloads 2>/dev/null || true

    if ! gosu "${PUID}:${PGID}" test -w /config; then
        chown "${PUID}:${PGID}" /config 2>/dev/null || true

        if ! gosu "${PUID}:${PGID}" test -w /config; then
            find /config -maxdepth 1 \( ! -user "${PUID}" -o ! -group "${PGID}" \) -exec chown "${PUID}:${PGID}" {} + 2>/dev/null || true
        fi
    fi

    if ! gosu "${PUID}:${PGID}" test -w /config; then
        CONFIG_UID="$(stat -c '%u' /config 2>/dev/null || echo "${PUID}")"
        CONFIG_GID="$(stat -c '%g' /config 2>/dev/null || echo "${PGID}")"

        if [ "${CONFIG_UID}" != "0" ] && [ "${CONFIG_UID}:${CONFIG_GID}" != "${PUID}:${PGID}" ] && gosu "${CONFIG_UID}:${CONFIG_GID}" test -w /config; then
            echo "[entrypoint] WARNING: /config is not writable by ${PUID}:${PGID} (for example, restricted ACLs on TrueNAS ZFS). Falling back to /config owner ${CONFIG_UID}:${CONFIG_GID}."
            PUID="${CONFIG_UID}"
            PGID="${CONFIG_GID}"
        elif [ "${CONFIG_UID}" = "0" ]; then
            echo "[entrypoint] WARNING: /config is owned by root (0:0) and not writable by ${PUID}:${PGID}. Refusing to fall back to root; check dataset/volume permissions."
        else
            echo "[entrypoint] WARNING: /config does not appear writable by ${PUID}:${PGID}. Check dataset/volume permissions."
        fi
    fi

    for dir in /roms /downloads; do
        if [ -d "${dir}" ] && ! gosu "${PUID}:${PGID}" test -w "${dir}"; then
            chown "${PUID}:${PGID}" "${dir}" 2>/dev/null || true
        fi
    done

    if ! getent group controllarr >/dev/null 2>&1; then
        groupadd -o -g "${PGID}" controllarr 2>/dev/null || true
    else
        groupmod -o -g "${PGID}" controllarr 2>/dev/null || true
    fi

    if ! id -u controllarr >/dev/null 2>&1; then
        useradd -o -u "${PUID}" -g "${PGID}" -d /config -s /usr/sbin/nologin -M controllarr 2>/dev/null || true
    else
        usermod -o -u "${PUID}" -g "${PGID}" controllarr 2>/dev/null || true
    fi

    if ! gosu "${PUID}:${PGID}" true 2>/dev/null; then
        echo "[entrypoint] ERROR: Unable to drop privileges to ${PUID}:${PGID} via gosu (CAP_SETUID/CAP_SETGID may be dropped). Run the container directly as non-root (e.g. user: \"568:568\") or grant SETUID/SETGID capabilities." >&2
        exit 1
    fi

    chown "${PUID}:${PGID}" /tmp/controllarr-cache 2>/dev/null || true

    exec gosu "${PUID}:${PGID}" /app/bin/Controllarr -nobrowser -data=/config "$@"
fi

mkdir -p /config 2>/dev/null || true
if [ ! -w /config ]; then
    echo "[entrypoint] WARNING: /config is not writable by $(id -u):$(id -g). Check dataset/volume permissions." >&2
fi
exec /app/bin/Controllarr -nobrowser -data=/config "$@"
