# Frontend — Vite/React build served by nginx. Build context: this directory (web).
FROM node:22-alpine AS build
WORKDIR /app

COPY package*.json ./
RUN npm ci

COPY . ./
# Vite inlines env at build time, so the backend URL the *browser* uses must be
# baked here. Defaults to the host-mapped backend port from docker-compose.
ARG VITE_API_BASE=http://localhost:5119
ENV VITE_API_BASE=$VITE_API_BASE
RUN npm run build

FROM nginx:alpine AS runtime
COPY --from=build /app/dist /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 80
