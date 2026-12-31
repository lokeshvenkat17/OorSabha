# OorSabha hosted preview image (ADR 0007, ADR 0010): one container serving the API at /api/v1 and the exported
# resident web app at /, so browser session cookies stay on one origin. Built by Render from this repository.
# Secrets (database, session hashing key, preview numbers) are never baked in; Render injects them at runtime.

# ---- 1. Resident web app (Expo web export) ----
FROM node:24-bookworm-slim AS web
ENV EXPO_NO_TELEMETRY=1 CI=true
WORKDIR /src
RUN corepack enable
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./
# Every workspace manifest is copied so the frozen lockfile matches; both static clients use their locked dependencies.
COPY apps/mobile/package.json apps/mobile/
COPY apps/admin/package.json apps/admin/
COPY packages/api-client/package.json packages/api-client/
RUN pnpm install --frozen-lockfile --filter @villora/mobile... --filter @villora/admin... --filter @villora/api-client
COPY contracts contracts
COPY packages packages
COPY apps/mobile apps/mobile
COPY apps/admin apps/admin
# The web build talks to the API on its own origin, so no API address is compiled in.
RUN pnpm gen:api-client && pnpm --filter @villora/mobile web:export && pnpm build:admin

# ---- 2. API ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY global.json .editorconfig ./
COPY services/api services/api
# Locked restore; the build-time OpenAPI generation is for CI only and is skipped here.
RUN dotnet restore services/api/src/Villora.Api/Villora.Api.csproj --locked-mode \
 && dotnet publish services/api/src/Villora.Api/Villora.Api.csproj -c Release -o /out --no-restore \
      -p:OpenApiGenerateDocuments=false

# ---- 3. Runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /out ./
COPY --from=web /src/apps/mobile/dist ./webapp
COPY --from=web /src/apps/admin/out ./webapp/admin
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=10000 \
    Hosting__WebAppPath=/app/webapp \
    DOTNET_gcServer=0
EXPOSE 10000
# The aspnet image ships a non-root user; never run the API as root.
USER $APP_UID
ENTRYPOINT ["dotnet", "Villora.Api.dll"]
