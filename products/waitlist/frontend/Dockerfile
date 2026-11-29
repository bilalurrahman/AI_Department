# Waitlist UI image. Node builds the Angular bundle; nginx serves it and proxies the API.
# Build context is products/waitlist/frontend (see docker-compose.yml / CI).
#
# nginx serves the SPA *and* reverse-proxies /waitlist + /health to the API, so the browser stays on
# one origin and the app's relative URLs work with no CORS config. See ADR 0005.

FROM node:20-alpine AS build
WORKDIR /src

# Install from the lockfile first so the layer caches until dependencies change.
COPY package.json package-lock.json ./
RUN npm ci

COPY . .
RUN npm run build -- --configuration production

FROM nginx:alpine AS final
COPY nginx.conf /etc/nginx/conf.d/default.conf

# Angular 19's application builder emits the browser bundle under dist/<project>/browser.
COPY --from=build /src/dist/product-frontend/browser /usr/share/nginx/html

EXPOSE 80
