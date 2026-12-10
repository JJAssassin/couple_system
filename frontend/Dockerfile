# ---- 构建阶段 ----
FROM node:20-alpine AS build
WORKDIR /app
# 推荐部署：自有 Nginx 代理地址在构建期注入，前端只拿到 serviceHost，Key 不进镜像。
ARG VITE_TMAP_SERVICE_HOST
ENV VITE_TMAP_SERVICE_HOST=$VITE_TMAP_SERVICE_HOST
COPY package*.json ./
RUN npm ci
COPY . .
# npm run build = vue-tsc --noEmit && vite build（含类型检查，保证产物可编译）
RUN npm run build

# ---- 运行阶段 ----
# 关键：Docker 官方 nginx 镜像的 core 是源码编译，与 apk 仓库编译的 brotli 模块 ABI 不兼容，
# 会报 "module ... is not binary compatible"，brotli_static 无法加载。
# 改用纯 alpine + 同一次 apk 构建安装 nginx 与 nginx-mod-http-brotli，二者 ABI 一致，
# 模块由 /etc/nginx/modules/10_http_brotli.conf 自动 load_module（被主配置 include）。
# 代价：nginx 版本跟随 Alpine stable（3.20 → nginx 1.26.3），对个人情侣应用无影响。
FROM alpine:3.20 AS runtime
# gettext 提供 envsubst：启动时把 TMAP_KEY 注入 nginx 代理配置，Key 不落镜像层。
RUN apk add --no-cache nginx nginx-mod-http-brotli gettext
COPY nginx.conf /etc/nginx/nginx.conf
COPY security-headers.conf /etc/nginx/security-headers.conf
COPY nginx/tmap-proxy.conf.template /etc/nginx/tmap-proxy.conf.template
COPY nginx/tmap-proxy.disabled.conf /etc/nginx/tmap-proxy.disabled.conf
# 默认放禁用配置，保证即使没走 entrypoint（例如直接调试 nginx）也能正常启动。
COPY nginx/tmap-proxy.disabled.conf /etc/nginx/tmap-proxy.conf
COPY docker-entrypoint.sh /docker-entrypoint.sh
RUN chmod +x /docker-entrypoint.sh
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 80
ENTRYPOINT ["/docker-entrypoint.sh"]
