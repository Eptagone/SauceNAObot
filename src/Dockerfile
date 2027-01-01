# SauceNAO WebApp
FROM debian:stable-slim AS base
ENV APP_UID=1654
ENV DOTNET_RUNNING_IN_CONTAINER=true
RUN apt update && apt upgrade -y
RUN apt install -y --no-install-recommends wget ca-certificates
RUN wget https://packages.microsoft.com/config/debian/13/packages-microsoft-prod.deb -O packages-microsoft-prod.deb
RUN dpkg -i packages-microsoft-prod.deb
RUN rm packages-microsoft-prod.deb
RUN apt update

FROM base AS dotnet-sdk
RUN apt install -y dotnet-sdk-10.0

FROM base AS dotnet-runtime
RUN apt install -y ffmpeg aspnetcore-runtime-10.0

FROM dotnet-sdk AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["App/SauceNAO.App.csproj", "App/"]
COPY ["Core/SauceNAO.Core.csproj", "Core/"]
COPY ["Infrastructure/SauceNAO.Infrastructure.csproj", "Infrastructure/"]
COPY ["Directory.Packages.props", "Directory.Build.props", "./"]
RUN dotnet restore "./App/SauceNAO.App.csproj"
COPY . .
WORKDIR "/src/App"
RUN dotnet build "./SauceNAO.App.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./SauceNAO.App.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM dotnet-runtime AS runtime
RUN groupadd --gid $APP_UID app \
    && useradd --uid $APP_UID --gid $APP_UID --create-home --shell /usr/sbin/nologin app
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
COPY --from=publish --chown=$APP_UID:$APP_UID /app/publish .
USER $APP_UID
HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
    CMD wget -qO- http://localhost:8080/health >/dev/null 2>&1 || exit 1
ENTRYPOINT ["dotnet", "SauceNAO.App.dll"]
