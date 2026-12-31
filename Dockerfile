# syntax=docker/dockerfile:1

# ==============================================================================
# Stage 1: Build React / TypeScript / Vite Frontend SPA
# ==============================================================================
FROM --platform=$BUILDPLATFORM node:22-bookworm-slim AS frontend-build
WORKDIR /src

RUN corepack enable

COPY package.json yarn.lock .yarnrc tsconfig.json vite.config.ts index.html ./
RUN yarn install --frozen-lockfile --network-timeout 300000

COPY frontend ./frontend
COPY src/Controllarr.Core/Localization/Core ./src/Controllarr.Core/Localization/Core

RUN yarn build && chmod -R a+rX /src/_output/UI

# ==============================================================================
# Stage 2: Build & Publish .NET 10 Backend (linux-x64 / linux-arm64)
# ==============================================================================
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS backend-build
ARG TARGETARCH
ARG BRANCH=main
ARG VERSION=1.0.0.0
WORKDIR /src

COPY global.json .editorconfig ./
COPY src ./src
COPY Logo ./Logo
COPY LICENSE.md ./

RUN if [ -n "$VERSION" ]; then \
      sed -i "s|<AssemblyVersion>[0-9.*]\+</AssemblyVersion>|<AssemblyVersion>${VERSION}</AssemblyVersion>|g" src/Directory.Build.props src/Controllarr.Common/Controllarr.Common.csproj && \
      sed -i "s|<AssemblyConfiguration>[^<]\+</AssemblyConfiguration>|<AssemblyConfiguration>${BRANCH}</AssemblyConfiguration>|g" src/Directory.Build.props src/Controllarr.Common/Controllarr.Common.csproj; \
    fi

RUN RID=$([ "$TARGETARCH" = "arm64" ] && echo "linux-arm64" || echo "linux-x64") && \
    dotnet publish src/Controllarr.Console/Controllarr.Console.csproj \
      --configuration Release \
      --framework net10.0 \
      --runtime "$RID" \
      --self-contained false \
      -p:PublishSingleFile=false \
      -o /app/bin && \
    rm -f /app/bin/ServiceInstall.* /app/bin/ServiceUninstall.* /app/bin/Controllarr.Windows.* && \
    cp LICENSE.md /app/bin/ && \
    chmod +x /app/bin/Controllarr && \
    chmod -R a+rX /app/bin

# ==============================================================================
# Stage 3: Extract Minimal Headless Disc Tools (chdman / dolphin-tool)
# ==============================================================================
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS tools-extract

ENV DEBIAN_FRONTEND=noninteractive

RUN mkdir -p /opt/disc-tools/bin /opt/disc-tools/lib /opt/disc-tools/wrappers && \
    find /lib /usr/lib \( -type f -o -type l \) -name '*.so*' -exec basename {} \; | sort -u > /tmp/base_libs.txt && \
    apt-get update && \
    apt-get install -y --no-install-recommends mame-tools curl unzip ca-certificates build-essential cmake git ninja-build pkg-config libudev-dev libusb-1.0-0-dev libcurl4-openssl-dev && \
    (apt-get install -y --no-install-recommends dolphin-tool || apt-get install -y --no-install-recommends dolphin-emu || true) && \
    if ! command -v dolphin-tool >/dev/null 2>&1 && [ ! -x /usr/bin/dolphin-tool ] && [ ! -x /usr/games/dolphin-tool ]; then \
      if git clone --depth 1 --branch 2609 https://github.com/dolphin-emu/dolphin.git /tmp/dolphin-src && \
         git -C /tmp/dolphin-src submodule update --init --depth 1 && \
         cmake -G Ninja -S /tmp/dolphin-src -B /tmp/dolphin-src/build \
           -DCMAKE_BUILD_TYPE=Release \
           -DENABLE_CLI_TOOL=ON \
           -DENABLE_QT=OFF \
           -DENABLE_NOGUI=OFF \
           -DENABLE_HEADLESS=OFF \
           -DENABLE_TESTS=OFF \
           -DENABLE_X11=OFF \
           -DENABLE_EGL=OFF \
           -DENABLE_VULKAN=OFF \
           -DENABLE_SDL=OFF \
           -DENABLE_EVDEV=OFF \
           -DENABLE_CUBEB=OFF \
           -DENABLE_LLVM=OFF \
           -DENABLE_AUTOUPDATE=OFF \
           -DENABLE_ANALYTICS=OFF \
           -DUSE_SYSTEM_LIBS=OFF && \
         cmake --build /tmp/dolphin-src/build --target dolphin-tool -j"$(nproc)"; then \
        dolphin_bin="$(find /tmp/dolphin-src/build -type f -name dolphin-tool -executable | head -n 1)"; \
        if [ -n "$dolphin_bin" ] && [ -f "$dolphin_bin" ]; then \
          chmod 755 "$dolphin_bin" && cp -f "$dolphin_bin" /usr/local/bin/dolphin-tool; \
        fi; \
      fi; \
      rm -rf /tmp/dolphin-src; \
    fi && \
    if [ "$(dpkg --print-architecture)" = "amd64" ]; then \
      if curl -fsSL --retry 2 "https://github.com/libretro/virtualjaguar-libretro/releases/download/v3.15.0/jagcd-tools-linux-x64.zip" -o /tmp/jagcd-tools.zip && \
         unzip -q -o /tmp/jagcd-tools.zip -d /tmp/jagcd-tools; then \
        jag_chdman="$(find /tmp/jagcd-tools -type f -name chdman | head -n 1)"; \
        if [ -n "$jag_chdman" ] && [ -f "$jag_chdman" ]; then \
          chmod 755 "$jag_chdman" && cp -f "$jag_chdman" /usr/bin/chdman; \
        fi; \
      fi; \
      rm -rf /tmp/jagcd-tools.zip /tmp/jagcd-tools; \
    fi && \
    if curl -fsSL --retry 2 "https://github.com/XboxDev/extract-xiso/archive/refs/tags/build-202609111233.tar.gz" -o /tmp/extract-xiso.tar.gz && \
       mkdir -p /tmp/extract-xiso-src && \
       tar -xzf /tmp/extract-xiso.tar.gz -C /tmp/extract-xiso-src --strip-components=1 && \
       cmake -S /tmp/extract-xiso-src -B /tmp/extract-xiso-src/build -DCMAKE_BUILD_TYPE=Release && \
       cmake --build /tmp/extract-xiso-src/build -j"$(nproc)"; then \
      xiso_bin="$(find /tmp/extract-xiso-src/build -type f -name extract-xiso -executable | head -n 1)"; \
      if [ -n "$xiso_bin" ] && [ -f "$xiso_bin" ]; then \
        chmod 755 "$xiso_bin" && cp -f "$xiso_bin" /usr/local/bin/extract-xiso; \
      fi; \
    fi && \
    rm -rf /tmp/extract-xiso.tar.gz /tmp/extract-xiso-src && \
    for tool in chdman dolphin-tool extract-xiso; do \
      src=""; \
      for candidate in "/usr/local/bin/${tool}" "/usr/bin/${tool}" "/usr/games/${tool}" "$(command -v "${tool}" 2>/dev/null || true)"; do \
        if [ -n "$candidate" ] && [ -x "$candidate" ]; then \
          src="$candidate"; \
          break; \
        fi; \
      done; \
      if [ -n "$src" ] && [ -x "$src" ]; then \
        cp -L "$src" "/opt/disc-tools/bin/${tool}" && \
        chmod 755 "/opt/disc-tools/bin/${tool}"; \
        ldd "$src" | awk '/=> \// {print $3}' | while IFS= read -r lib_path; do \
          soname="$(basename "$lib_path")"; \
          case "$soname" in \
            libc.so*|libm.so*|libdl.so*|librt.so*|libpthread.so*|libresolv.so*|libgcc_s.so*|libstdc++.so*|ld-linux*) continue ;; \
          esac; \
          if ! grep -Fxq "$soname" /tmp/base_libs.txt && [ ! -e "/opt/disc-tools/lib/${soname}" ]; then \
            cp -L "$lib_path" "/opt/disc-tools/lib/${soname}"; \
          fi; \
        done; \
        printf '#!/bin/sh\nexec env LD_LIBRARY_PATH="/opt/disc-tools/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" /opt/disc-tools/bin/%s "$@"\n' "$tool" > "/opt/disc-tools/wrappers/${tool}" && \
        chmod 755 "/opt/disc-tools/wrappers/${tool}"; \
      fi; \
    done && \
    [ -x /opt/disc-tools/bin/chdman ] && [ -x /opt/disc-tools/wrappers/chdman ] || { echo "ERROR: chdman binary not found after installing mame-tools"; exit 1; } && \
    for bin in /opt/disc-tools/bin/*; do \
      [ -e "$bin" ] || continue; \
      if LD_LIBRARY_PATH=/opt/disc-tools/lib ldd "$bin" | grep -q "not found"; then \
        echo "Missing shared libraries for $bin:"; \
        LD_LIBRARY_PATH=/opt/disc-tools/lib ldd "$bin"; \
        exit 1; \
      fi; \
    done && \
    rm -rf /var/lib/apt/lists/*

# ==============================================================================
# Stage 4: Production Runtime Image
# ==============================================================================
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
ARG BRANCH=main
ARG VERSION=1.0.0.0
ARG REVISION=""
ARG CREATED=""

LABEL org.opencontainers.image.title="Controllarr" \
      org.opencontainers.image.description="Automated ROM library manager and acquisition engine for retro and modern game consoles" \
      org.opencontainers.image.url="https://github.com/12thirtyfour/Controllarr" \
      org.opencontainers.image.source="https://github.com/12thirtyfour/Controllarr" \
      org.opencontainers.image.documentation="https://github.com/12thirtyfour/Controllarr/wiki" \
      org.opencontainers.image.vendor="Team Controllarr" \
      org.opencontainers.image.version="${VERSION}" \
      org.opencontainers.image.revision="${REVISION}" \
      org.opencontainers.image.created="${CREATED}" \
      org.opencontainers.image.licenses="GPL-3.0-only"

ENV DEBIAN_FRONTEND=noninteractive \
    ASPNETCORE_HTTP_PORTS="" \
    DOTNET_EnableDiagnostics=0 \
    COMPlus_EnableDiagnostics=0 \
    HOME=/config \
    XDG_CONFIG_HOME=/config \
    XDG_CACHE_HOME=/tmp/controllarr-cache \
    PUID=568 \
    PGID=568 \
    UMASK=002 \
    TZ=UTC \
    PATH="/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin"

WORKDIR /app

# Install minimal runtime dependencies:
# - ca-certificates: TLS verification for metadata scrapers, DAT sync & indexers
# - curl: container healthcheck
# - gosu: non-root PUID/PGID privilege drop in entrypoint
# - libsqlite3-0: native SQLite library resolved by Controllarr
# - 7zip: official upstream `7z` for .7z and multi-format archive extraction
# - unrar-free: GPL-3.0 RAR extraction CLI for ToolchainStatus parity
# - tzdata: timezone support even when running read-only / non-root on TrueNAS SCALE
RUN apt-get update && apt-get install -y --no-install-recommends \
    7zip \
    ca-certificates \
    curl \
    gosu \
    libsqlite3-0 \
    tzdata \
    unrar-free \
    && if ! command -v unrar >/dev/null 2>&1 && command -v unrar-free >/dev/null 2>&1; then \
         ln -sf "$(command -v unrar-free)" /usr/local/bin/unrar; \
       fi \
    && rm -rf /var/lib/apt/lists/*

COPY --from=tools-extract /opt/disc-tools/bin /opt/disc-tools/bin
COPY --from=tools-extract /opt/disc-tools/lib /opt/disc-tools/lib
COPY --from=tools-extract /opt/disc-tools/wrappers/ /usr/local/bin/
COPY --from=backend-build /app/bin /app/bin
COPY --from=frontend-build /src/_output/UI /app/bin/UI
COPY --chmod=755 docker/entrypoint.sh /entrypoint.sh

RUN ln -snf /app/bin/UI /app/UI && \
    for bin in /opt/disc-tools/bin/*; do \
      [ -e "$bin" ] || continue; \
      if LD_LIBRARY_PATH=/opt/disc-tools/lib ldd "$bin" | grep -q "not found"; then \
        echo "Missing shared libraries in runtime stage for $bin:"; \
        LD_LIBRARY_PATH=/opt/disc-tools/lib ldd "$bin"; \
        exit 1; \
      fi; \
    done && \
    printf "PackageVersion=%s-%s\nPackageAuthor=Team Controllarr (https://github.com/12thirtyfour/Controllarr)\nUpdateMethod=Docker\nUpdateMethodMessage=Pull the latest Controllarr Docker image to update\nBranch=%s\nReleaseVersion=%s\n" \
      "${VERSION}" "${BRANCH}" "${BRANCH}" "${VERSION}" > /app/package_info && \
    groupadd -o -g 568 controllarr && \
    useradd -o -u 568 -g 568 -d /config -s /usr/sbin/nologin -M controllarr && \
    mkdir -p /config /roms /downloads && \
    chown 568:568 /config /roms /downloads && \
    chmod 750 /config && \
    chmod 755 /roms /downloads

VOLUME ["/config"]
EXPOSE 7050

HEALTHCHECK --interval=30s --timeout=5s --start-period=45s --start-interval=2s --retries=3 \
    CMD curl -fsSL "http://127.0.0.1:${CONTROLLARR__SERVER__PORT:-7050}/ping" || exit 1

ENTRYPOINT ["/entrypoint.sh"]
