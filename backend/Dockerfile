# ---- 构建阶段 ----
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
# 后端为单项目结构（Api 项目内含 Application/Core/Infrastructure 各层；Tests 不参与发布）
COPY . .
# 国内网络下 nuget.org 访问不稳（NU1301），切华为云镜像源保证容器内 restore 可用
RUN dotnet nuget add source https://repo.huaweicloud.com/repository/nuget/v3/index.json -n huawei \
    && dotnet nuget disable source nuget.org
RUN dotnet restore CoupleLoveSystem.Api/CoupleLoveSystem.Api.csproj
RUN dotnet publish CoupleLoveSystem.Api/CoupleLoveSystem.Api.csproj -c Release -o /app/publish --no-restore

# ---- 运行阶段 ----
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish ./
# 运行时所需目录：上传文件 / JWT 私钥(由宿主机挂载) / 日志
RUN mkdir -p /app/uploads /app/keys /app/logs
ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_URLS=http://0.0.0.0:5199
EXPOSE 5199
# 容器健康检查（阶段一 2.6）：用 liveness 端点，只判进程存活，
# 避免 MySQL/Redis 抖动导致容器被反复重启（那类故障应由 readiness + 监控告警处理）。
# aspnet:8.0 基于 Debian slim，默认不带 curl/wget —— 显式安装（仅 ~1MB），
# 否则 HEALTHCHECK 会因找不到 curl 而永远失败，容器被误判 unhealthy。
RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
    CMD curl -fsS http://localhost:5199/health/live > /dev/null || exit 1
ENTRYPOINT ["dotnet", "CoupleLoveSystem.Api.dll"]
