#!/bin/sh
set -eu

# 腾讯地图 Key 代理：把服务器环境变量 TMAP_KEY 注入 nginx location 配置。
# 不把 Key 写进镜像层，也不让前端拿到 Key。
if [ -n "${TMAP_KEY:-}" ]; then
  envsubst '${TMAP_KEY}' < /etc/nginx/tmap-proxy.conf.template > /etc/nginx/tmap-proxy.conf
else
  echo '[map-proxy] TMAP_KEY 未设置，/_TMapService 将返回 503（前端显示地图未配置）' >&2
  cp /etc/nginx/tmap-proxy.disabled.conf /etc/nginx/tmap-proxy.conf
fi

exec nginx -g 'daemon off;'
