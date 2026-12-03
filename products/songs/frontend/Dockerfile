# Songs UI image. Node builds the Angular bundle; nginx serves it and proxies the API.
# Build context is products/songs/frontend (see docker-compose.yml / CI).
#
# nginx serves the SPA *and* reverse-proxies /songs + /favourites + /health to the API, so the
# browser stays on one origin and the app's relative URLs work with no CORS config. This is the
# production twin of proxy.conf.json, which does the same job under ng serve. See ADR 0005.

FROM node:22-alpine AS build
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
