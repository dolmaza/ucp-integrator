FROM node:22-alpine AS deps
WORKDIR /app
COPY package.json package-lock.json ./
# The stamp records which lockfile node_modules was installed from (see the dev CMD).
RUN npm ci && cp package-lock.json node_modules/.lock-stamp

FROM deps AS dev
EXPOSE 5173
# Compose mounts the source over /app and keeps node_modules in a volume that outlives rebuilds,
# so after a dependency change the volume can be stale: reinstall whenever the lockfile differs.
CMD ["sh", "-c", "cmp -s package-lock.json node_modules/.lock-stamp || (npm ci && cp package-lock.json node_modules/.lock-stamp); exec npm run dev -- --host 0.0.0.0"]

FROM deps AS build
COPY . .
# Vite inlines this at build time, so it must be the browser-reachable API URL.
ARG VITE_API_URL
ENV VITE_API_URL=$VITE_API_URL
RUN npm run build

FROM nginx:1.27-alpine AS final
COPY deploy/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 80
HEALTHCHECK --interval=30s --timeout=3s CMD wget -qO- http://localhost/ >/dev/null || exit 1
