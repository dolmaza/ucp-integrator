# `base` must be the first stage: Visual Studio's compose debugging builds only this
# stage in Debug and mounts the compiled output into it.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
# The runtime image ships neither curl nor wget; the HEALTHCHECK needs one.
# `upgrade` takes OS fixes published after the base image was built (the release scan fails on fixed
# HIGH/CRITICAL CVEs).
RUN apt-get update \
    && apt-get upgrade -y \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
USER $APP_UID
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["Directory.Build.props", "Directory.Packages.props", ".editorconfig", "./"]
COPY ["src/Worker/UcpIntegrator.Worker.csproj", "src/Worker/"]
COPY ["src/Application/UcpIntegrator.Application.csproj", "src/Application/"]
COPY ["src/BuildingBlocks/UcpIntegrator.BuildingBlocks.csproj", "src/BuildingBlocks/"]
COPY ["src/Domain/UcpIntegrator.Domain.csproj", "src/Domain/"]
COPY ["src/Infrastructure/UcpIntegrator.Infrastructure.csproj", "src/Infrastructure/"]
RUN dotnet restore "src/Worker/UcpIntegrator.Worker.csproj"
COPY src/ src/
RUN dotnet publish "src/Worker/UcpIntegrator.Worker.csproj" -c $BUILD_CONFIGURATION -o /app/publish --no-restore /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
    CMD curl -fsS http://localhost:8080/alive || exit 1
ENTRYPOINT ["dotnet", "UcpIntegrator.Worker.dll"]
