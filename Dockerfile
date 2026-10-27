# syntax=docker/dockerfile:1
# CV Accelerator: UI and API in one container. The only LLM provider is OpenRouter (Orca needs the desktop app and is
# off); Tectonic's package cache is warmed up at build time, so the first job does not download ~42 MB of packages.
#
#   docker build -t cv-accelerator .
#   docker run -p 5080:8080 -e OPENROUTER_API_KEY=sk-or-v1-... -v cv-accelerator-data:/data cv-accelerator

ARG TECTONIC_VERSION=0.17.0

# Frontend: vite builds into ../backend/src/CvAccelerator.Api/wwwroot (frontend/vite.config.ts).
FROM node:24-slim AS frontend
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN --mount=type=cache,target=/root/.npm npm ci
COPY frontend/ ./
RUN npm run build

# Tectonic: static musl build from GitHub releases.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS tectonic
ARG TECTONIC_VERSION
ARG TARGETARCH
RUN case "$TARGETARCH" in \
      amd64) target=x86_64-unknown-linux-musl ;; \
      arm64) target=aarch64-unknown-linux-musl ;; \
      *) echo "Unsupported architecture: $TARGETARCH" >&2; exit 1 ;; \
    esac \
    && curl -fsSL "https://github.com/tectonic-typesetting/tectonic/releases/download/tectonic%40${TECTONIC_VERSION}/tectonic-${TECTONIC_VERSION}-${target}.tar.gz" \
      | tar -xz -C /usr/local/bin tectonic \
    && tectonic --version

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS source
WORKDIR /src
COPY global.json ./
COPY backend/ backend/
COPY templates/ templates/

# API: the same `dotnet publish` as scripts/build.sh.
FROM source AS build
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet publish backend/src/CvAccelerator.Api -c Release -o /app

# Package cache: the sample CV compiled with the real template and one-page fitting (scripts/render-cv.cs).
FROM source AS tectonic-cache
COPY --from=tectonic /usr/local/bin/tectonic /usr/local/bin/tectonic
COPY scripts/render-cv.cs scripts/
COPY samples/base-cv.json samples/
ENV TECTONIC_CACHE_DIR=/opt/tectonic-cache
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet run scripts/render-cv.cs -- samples/base-cv.json --out /tmp/warmup

FROM mcr.microsoft.com/dotnet/aspnet:10.0
COPY --from=tectonic /usr/local/bin/tectonic /usr/local/bin/tectonic
COPY --from=tectonic-cache --chown=app:app /opt/tectonic-cache /opt/tectonic-cache
RUN mkdir /data && chown app:app /data

# Content root = working directory (appsettings.json, wwwroot, templates).
WORKDIR /app
COPY --from=build /app ./
COPY --from=frontend /src/backend/src/CvAccelerator.Api/wwwroot ./wwwroot

ENV ASPNETCORE_HTTP_PORTS=8080 \
    Orca__Enabled=false \
    Applications__SqlitePath=/data/applications.db \
    Applications__ImportSqlitePath=/data/applications.db \
    Prompts__Directory=/data/prompts \
    Latex__Tectonic__CacheDirectory=/opt/tectonic-cache

USER app
EXPOSE 8080
VOLUME /data
ENTRYPOINT ["dotnet", "CvAccelerator.Api.dll"]
