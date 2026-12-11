# 📦 部署手册

## 1. 部署架构（单机 Docker Compose）

```
                 ┌────────────────────────────────────────────┐
 浏览器/App ──▶  Cloudflare 边缘（TLS 终结）                    │
                 └──────────┬─────────────────────────────────┘
                            │ Cloudflare Tunnel（QUIC 反隧道）
                 ┌──────────▼─────────────────────────────────┐
                 │  frontend (nginx:80)  ←── :8080（本机直连）  │
                 │   /api /uploads /hub 反代 → backend         │
                 └──────────┬─────────────────────────────────┘
          ┌─────────────────┼──────────────────┐
    backend (ASP.NET 8:5199)  redis (7)          mysql (8.0.39)
          │  JWT RSA 密钥（secrets/）             命名卷 mysql-data
          │  DataProtection 密钥环（命名卷）
    uploads-data 命名卷（相册图片）
```

五容器：`mysql` / `redis` / `backend` / `frontend` / `cloudflared`。

## 2. 部署配置目录

- **配置文件位置**：`D:\Docker\couple-love-system`
  - `docker-compose.yml`（Caddyfile / certs / backend-pub 等旧方案文件已清理删除）
  - `secrets/`：`jwt-private.pem`（JWT RSA 私钥）、`couple-release.keystore` + `keystore-password.txt`（APK 正式签名）——**均不入库**
  - `.env`：MySQL 密码等（不入库，参照 `.env.example`）
  - `app/`：APK 自动更新分发目录（`couple-love-vX.Y.apk` + `version.json`，**不入库/不入镜像**）
- **源码位置**：`D:\Code\My_vscode\couple-love-system`（compose 的 build.context 指向此处绝对路径，单一来源）

## 3. 一键启动

```bash
cd D:\Docker\couple-love-system
docker compose up -d --build        # 首次含构建，5-10 分钟
```

- 本机访问：`http://localhost:8080`
- 公网访问：`https://7182629.xyz`（Cloudflare Tunnel，见下）

## 4. 公网 HTTPS（Cloudflare Tunnel，免公网 IP）

家用宽带无公网 IP / 封 80/443 的标准解法；隧道免费、证书自动续期。

### 已落地（免绑卡命令行方案）
1. **凭据**：`D:\System_Environment\cloudflared\credentials\`
   - `cert.pem`（授权凭据）、`<tunnel-id>.json`（隧道凭据）、`config.yml`（ingress 配置）
   - 隧道 id：`aed59d37-faab-4d78-8ff0-2618316b04cd`（couple-love）
2. **compose 的 cloudflared 服务**：挂载凭据目录 + `tunnel --config config.yml run`（本地凭据模式，无需 token）
3. **DNS**：Cloudflare 面板 → 站点 `7182629.xyz` → DNS → `CNAME @ → <tunnel-id>.cfargotunnel.com`（Proxied 橙云）

### 常见操作
```bash
# 查看隧道状态
docker logs couple_cloudflared --tail 20

# 升级 cloudflared
docker pull cloudflare/cloudflared:latest && docker compose up -d cloudflared

# 凭据泄露处理：面板删隧道重建 → 更新 DNS CNAME + credentials 目录
```

## 5. 安卓 APK 构建与自动更新

### 构建环境（本机已装，`D:\System_Environment\`）
- `jdk-21`（Capacitor 7 要求 source 21；**JAVA_HOME 必须指 jdk-21**，17 会报「无效的源发行版:21」）
- `Android\`：commandline-tools + platform-tools + platforms;android-36 + build-tools;34.0.0

### 构建
```bash
cd D:\Code\My_vscode\couple-love-system\mobile\android
$env:JAVA_HOME="D:\System_Environment\jdk-21"; $env:ANDROID_HOME="D:\System_Environment\Android"
.\gradlew.bat assembleRelease --no-daemon
# 产物：app\build\outputs\apk\release\app-release.apk（正式签名 CN=Couple Love）
```

### 发布新版本（用户 App 自动更新）
```bash
# 1. 构建（见上）
# 2. 拷贝 APK + 更新清单
cp app-release.apk D:/Docker/couple-love-system/app/couple-love-vX.Y.apk
# 3. 编辑 D:/Docker/couple-love-system/app/version.json：versionCode +1、versionName、url
# 4. 无需重启（挂载目录 nginx 热读）
```
> 用户 App 下次打开自动检测 version.json，弹「立即更新」→ 系统下载 → 安装。
> **注意**：versionCode 递增即可；签名变更需先卸载旧版。

## 6. 发版流程速查（Web 内容）

```bash
# 后端 / 前端代码改动
cd D:\Docker\couple-love-system
docker compose up -d --build backend frontend
# App 在线加载 → 立即生效；PWA 用户硬刷新（Ctrl+Shift+R）一次
```

## 7. 数据与备份

- 数据卷：`mysql-data` / `redis-data` / `uploads-data` / `data-protection-keys`
- 每日 02:30 自动备份 + 健康巡检：见 [运维手册 OPS.md](OPS.md)

## 8. 腾讯地图 Key 代理部署（推荐方案）

已选定**自有服务器 Nginx 代理**：Key 只存在于服务器环境变量，前端 `_TMapSecurityConfig` 只拿到 `serviceHost`，SDK URL 不带 `key`。WorkBuddy 预览仍走运行时注入的本地代理，无需改动。

### 8.1 申请 Key
- 腾讯位置服务控制台 → 应用管理 → 创建应用（Web 端）→ 添加 Key → 勾选 **JavaScript API GL**；用到 `libraries=service` 再勾 WebService API。
- 域名白名单填实际部署域名；本地开发填 `localhost,127.0.0.1`；**不要填 `*`**。

### 8.2 构建与运行
```bash
cd frontend
docker build \
  --build-arg VITE_TMAP_SERVICE_HOST=https://你的域名/_TMapService \
  -t couple-frontend .

docker run -d --name couple-frontend \
  -e TMAP_KEY=你的Key \
  -p 8080:80 couple-frontend
```
- `VITE_TMAP_SERVICE_HOST`：构建期注入前端，只决定代理地址，不含 Key。
- `TMAP_KEY`：运行期注入容器，由 `docker-entrypoint.sh` + `envsubst` 写进 nginx location，不落镜像层。
- 未设置 `TMAP_KEY` 时 `/_TMapService` 返回 503，前端显示「地图未配置」提示，不会白屏。

### 8.3 代理路径
`frontend/nginx/tmap-proxy.conf.template` 按腾讯官方方案转发 4 个路径：`/_TMapService`、`/checkKey`、`/oversea`、`/service`。

### 8.4 验证
```bash
curl -I https://你的域名/_TMapService/checkKey   # 不应返回 503
```
打开足迹页地图正常显示；DevTools 里 `map.qq.com/api/gljs` 不带 `key=`，源码中也搜不到可用 Key。

### 8.5 回退与其他模式
- WorkBuddy 预览：占位符自动替换，零配置；
- 自申请 Key：仅设置 `VITE_TMAP_KEY`，前端 URL 带 key，适合本地/内部验证，公网商用请改回代理；
- `security-headers.conf` 已把 `geolocation` 改为 `(self)`，否则足迹打点会被浏览器 Permissions-Policy 拦截。

## 9. 移动推送配置（APNs / FCM）

推送默认关闭。配齐凭据并显式开启后才生效——无凭据时渠道不注册，业务不受影响。

### 9.1 获取凭据
- **APNs（iOS）**：Apple Developer → Certificates, Identifiers & Profiles → Keys → 新建并勾选 *Apple Push Notifications service*，下载 `.p8`；Team ID 在 Membership 页（10 位，多为字母数字混合），Key ID 在 Keys 列表（10 位）。Bundle ID 默认 `com.couple.world`，须与 App 签名一致。
- **FCM（Android）**：Firebase 控制台 → 项目设置 → 服务账号 → 生成新私钥，下载 JSON 全文（后端实际读取 `client_email` / `private_key` / `token_uri`）。

### 9.2 填入 .env
编辑 `D:\Docker\couple-love-system\.env`：
```dotenv
Push__Enabled=true
Push__SiteBaseUrl=https://7182629.xyz
# iOS
Push__Apns__Enabled=true
Push__Apns__UseSandbox=false          # 生产必须 false；TestFlight/开发填 true
Push__Apns__BundleId=com.couple.world
Push__Apns__TeamId=9L5Q4H7ABC
Push__Apns__KeyId=ABC123DEFG
Push__Apns__P8PrivateKey=-----BEGIN PRIVATE KEY-----\nMI....\n-----END PRIVATE KEY-----   # 单行，换行写成字面 \n
# Android
Push__Fcm__Enabled=true
Push__Fcm__ProjectId=my-project-id
Push__Fcm__ServiceAccountJson={"type":"service_account","project_id":"...","private_key":"-----BEGIN PRIVATE KEY-----\n...\n-----END PRIVATE KEY-----\n","client_email":"...","token_uri":"https://oauth2.googleapis.com/token",...}   # 单行 JSON，内部换行本就是 \n
```
- APNs 的 `P8PrivateKey` 必须**单行存储**，换行写成字面 `\n`；后端会归一化为真实换行后导入（直接粘贴真实多行会破坏 `.env` 解析）。
- FCM 的 `ServiceAccountJson` 保持单行 JSON（私有密钥字段里的 `\n` 是合法 JSON 转义，解析时自动还原）。
- `UseSandbox` 配错（生产用沙箱或反之）会导致全部静默失败，务必核对。

### 9.3 生效与验证
```bash
cd D:\Docker\couple-love-system
docker compose up -d --build backend
docker compose logs -f backend | grep -iE "apns|fcm|push"
```
在未配有对应平台设备令牌时渠道返回 `Skipped`（无有效设备）属正常；配置错误会在日志中以 `APNs 推送异常` / `获取 FCM Access Token 失败` 暴露。站内消息不受推送配置影响。

## 10. 告警规则（阶段一 2.6 · 6.5）

`deploy/prometheus/alerts.yml` 提供 5 条开箱即用规则：

| 告警 | 触发条件 |
|---|---|
| `CoupleLoveHigh5xxRate` | HTTP 5xx 占比 > 5% 持续 3 分钟 |
| `CoupleLoveNotificationFailureRate` | 外部通知失败率 > 10% 持续 5 分钟（站内消息不受影响） |
| `CoupleLoveLoginFailureSpike` | 登录失败率 > 50% 持续 3 分钟（疑似撞库） |
| `CoupleLoveScheduledJobStalled` | `couplelove_jobs_heartbeat_total` 5 分钟无增长（定时任务停摆） |
| `CoupleLoveServiceDown` | 后端实例 `up == 0` 持续 1 分钟 |

接入方式：把这份规则挂载到 Prometheus 的 `rule_files`，并配置抓取任务 `job="couple-love-api"` 指向 `http://backend:5199/metrics`。指标只含枚举标签与计数，不含用户 ID、用户名、IP 或通知标题。
