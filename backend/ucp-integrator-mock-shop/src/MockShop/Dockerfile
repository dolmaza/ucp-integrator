FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
# The runtime image ships neither curl nor wget; the HEALTHCHECK needs one.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
USER $APP_UID
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["Directory.Build.props", "Directory.Packages.props", ".editorconfig", "./"]
COPY ["src/MockShop/UcpIntegrator.MockShop.csproj", "src/MockShop/"]
RUN dotnet restore "src/MockShop/UcpIntegrator.MockShop.csproj"
COPY src/ src/
RUN dotnet publish "src/MockShop/UcpIntegrator.MockShop.csproj" -c $BUILD_CONFIGURATION -o /app/publish --no-restore /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
    CMD curl -fsS http://localhost:8080/alive || exit 1
ENTRYPOINT ["dotnet", "UcpIntegrator.MockShop.dll"]
