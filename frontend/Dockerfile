FROM node:22-alpine AS build
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci

COPY . .

ARG VITE_API_BASE_URL=
ARG VITE_BRAND_NAME=BadgeQuill
ARG VITE_CODE_PREFIX=BQ
ARG VITE_DNS_TXT_PREFIX=badgequill-verify
ARG VITE_STUDIO_NAME=KalibreWorks

ENV VITE_API_BASE_URL=${VITE_API_BASE_URL}
ENV VITE_BRAND_NAME=${VITE_BRAND_NAME}
ENV VITE_CODE_PREFIX=${VITE_CODE_PREFIX}
ENV VITE_DNS_TXT_PREFIX=${VITE_DNS_TXT_PREFIX}
ENV VITE_STUDIO_NAME=${VITE_STUDIO_NAME}

RUN npm run build

FROM nginx:1.27-alpine AS runtime
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html

EXPOSE 80
CMD ["nginx", "-g", "daemon off;"]
