# syntax=docker/dockerfile:1.7
FROM node:20-alpine AS build
WORKDIR /app

ARG VITE_DEMO_MODE=false
ENV VITE_DEMO_MODE=$VITE_DEMO_MODE

# Force a complete development dependency install for the build stage.
ENV NODE_ENV=development \
    NPM_CONFIG_PRODUCTION=false \
    NPM_CONFIG_OMIT=""

COPY frontend/package.json frontend/package-lock.json frontend/.npmrc ./

RUN --mount=type=cache,target=/root/.npm \
    npm ci \
      --include=dev \
      --no-audit \
      --no-fund \
      --prefer-offline \
    && test -x node_modules/.bin/tsc \
    && test -x node_modules/.bin/vite \
    && node_modules/.bin/tsc --version \
    && node_modules/.bin/vite --version

COPY frontend/ ./
RUN node_modules/.bin/tsc -b && node_modules/.bin/vite build

FROM nginx:1.27-alpine
COPY frontend/nginx.conf /etc/nginx/nginx.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 80
