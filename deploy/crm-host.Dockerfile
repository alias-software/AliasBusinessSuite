# ALIAS CRM host with the built web app (M1 T09a). Build context: the repository root.
#   host        (default) the product: no shell, no package manager, no SDK, no demo tool
#   demo-tools  secrets generator and synthetic data seeder of the local demo, never shipped
# Base images are pinned by digest (docs/DEPENDENCIES.md §7.14): change the tag and the digest together.
# The SDK image only builds, and the output is portable (no native host), so its Linux distribution does not matter.
ARG DOTNET_SDK=mcr.microsoft.com/dotnet/sdk:10.0.405-alpine3.24@sha256:044eb0d119adb0b9f8a2a9ad039742d61aa70ff17a8e9d67648464250da0193e
# "extra" adds ICU and time zones. The plain chiseled and the Alpine images have no ICU and switch on
# InvariantGlobalization, which would store account codes un-normalised without an error (D-40).
ARG DOTNET_ASPNET=mcr.microsoft.com/dotnet/aspnet:10.0.16-noble-chiseled-extra@sha256:d423e62cc92855b5bfcd0ddde7d03d11731d5e689ec82f7e93a1756302a400a8
ARG NODE=node:24.14.0-alpine3.23@sha256:7fddd9ddeae8196abf4a3ef2de34e11f7b1a722119f91f28ddf1e99dcafdf114

FROM ${NODE} AS web
ENV CI=true
RUN npm install --global pnpm@12.8.1
WORKDIR /repo
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./
COPY web/ web/
RUN pnpm install --frozen-lockfile --filter "@alias/crm..."
# The build scans its own source maps for demo fixtures (check-dist), so the maps are removed afterwards.
RUN pnpm --filter @alias/crm build && find web/apps/crm/dist -name '*.map' -delete

FROM ${DOTNET_SDK} AS dotnet
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /repo
COPY .editorconfig Directory.Build.props Directory.Packages.props global.json nuget.config ./
COPY src/ src/
COPY tools/ tools/
RUN dotnet restore src/crm/Alias.Crm.Host --locked-mode \
 && dotnet restore tools/Alias.HealthProbe --locked-mode \
 && dotnet restore tools/Alias.DemoSetup --locked-mode
RUN set -e; publish() { dotnet publish "$1" -c Release --no-restore -o "$2" \
      -p:UseAppHost=false -p:DebugType=none -p:ContinuousIntegrationBuild=true; }; \
    publish src/crm/Alias.Crm.Host /out/app; \
    publish tools/Alias.HealthProbe /out/probe; \
    publish tools/Alias.DemoSetup /out/demo-tools; \
    mkdir /out/secrets

FROM ${DOTNET_ASPNET} AS demo-tools
USER 0:0
WORKDIR /opt/alias/demo-tools
COPY --from=dotnet /out/demo-tools ./
# A new volume mounted here takes this owner, so the generator needs neither root nor a capability.
COPY --from=dotnet --chown=1654:1654 /out/secrets /secrets
USER 1654:1654
ENTRYPOINT ["dotnet", "Alias.DemoSetup.dll"]

# The account that runs the host must not be able to change the application or the web files (threat model T9). The base
# image is already non-root, and WORKDIR creates folders for the current account: hence root for the copies.
FROM ${DOTNET_ASPNET} AS host
USER 0:0
WORKDIR /opt/alias/app
COPY --from=dotnet /out/probe /opt/alias/probe
COPY --from=dotnet /out/app ./
COPY --from=web /repo/web/apps/crm/dist /opt/alias/web
ENV Alias__WebApp__Path=/opt/alias/web \
    DOTNET_EnableDiagnostics=0
USER 1654:1654
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=30s --start-interval=2s --retries=3 \
  CMD ["dotnet", "/opt/alias/probe/Alias.HealthProbe.dll"]
ENTRYPOINT ["dotnet", "Alias.Crm.Host.dll"]
