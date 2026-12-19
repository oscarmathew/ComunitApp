# syntax=docker/dockerfile:1
FROM node:24.22.3-bookworm-slim AS build
RUN --mount=type=bind,target=/source,readonly \
    cp -a /source/frontend /build && cd /build && npm ci && npm run build \
    && cp -a dist/frontend/browser /app && cd / && rm -rf /build /root/.npm

FROM caddy:2.10.2-alpine AS runtime
ARG CADDY_CONFIG=deploy/Caddyfile.lab
COPY --from=build --chown=1000:1000 /app/ /srv/
COPY --chown=1000:1000 ${CADDY_CONFIG} /etc/caddy/Caddyfile
RUN setcap -r /usr/bin/caddy && chown -R 1000:1000 /config /data
USER 1000:1000
EXPOSE 8080 8443
