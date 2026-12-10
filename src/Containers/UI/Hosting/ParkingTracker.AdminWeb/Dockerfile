# syntax=docker/dockerfile:1
# Build context: the repository root.
#   docker build -f src/Containers/UI/Hosting/ParkingTracker.AdminWeb/Dockerfile \
#     --secret id=github_packages_user,env=GITHUB_PACKAGES_USER \
#     --secret id=github_packages_token,env=GITHUB_PACKAGES_TOKEN -t parking-tracker-admin .
# The Pivot packages come from GitHub Packages; the credentials are BuildKit secrets, never a build argument or a layer.

# mcr.microsoft.com/dotnet/sdk:11.0.101
FROM mcr.microsoft.com/dotnet/sdk@sha256:6a14ece77c00a311b43289dd63ba7ae5aec70242374648fb9c32e629a1434f7d AS build
WORKDIR /src

# Package and project files first, so the restore layer survives a change of source.
COPY global.json nuget.config .editorconfig Directory.Build.props Directory.Packages.props stylecop.json ./
COPY src/Containers/UI/Hosting/ParkingTracker.AdminWeb/ParkingTracker.AdminWeb.csproj src/Containers/UI/Hosting/ParkingTracker.AdminWeb/
COPY src/Containers/Aspire/Defaults/ParkingTracker.ServiceDefaults/ParkingTracker.ServiceDefaults.csproj src/Containers/Aspire/Defaults/ParkingTracker.ServiceDefaults/
COPY src/Core/ParkingTracker.Contracts/ParkingTracker.Contracts.csproj src/Core/ParkingTracker.Contracts/
RUN --mount=type=secret,id=github_packages_user,env=GITHUB_PACKAGES_USER \
    --mount=type=secret,id=github_packages_token,env=GITHUB_PACKAGES_TOKEN \
    dotnet restore src/Containers/UI/Hosting/ParkingTracker.AdminWeb/ParkingTracker.AdminWeb.csproj

COPY src/Containers/UI/Hosting/ParkingTracker.AdminWeb/ src/Containers/UI/Hosting/ParkingTracker.AdminWeb/
COPY src/Containers/Aspire/Defaults/ParkingTracker.ServiceDefaults/ src/Containers/Aspire/Defaults/ParkingTracker.ServiceDefaults/
COPY src/Core/ParkingTracker.Contracts/ src/Core/ParkingTracker.Contracts/
RUN dotnet publish src/Containers/UI/Hosting/ParkingTracker.AdminWeb/ParkingTracker.AdminWeb.csproj \
    --no-restore -c Release -o /app/publish -p:UseAppHost=false
# The Data Protection keys folder. The final image has no shell, so the folder is made here and its owner is set when it is
# copied; a named volume mounted at /keys takes that owner on first use, so the app user can write the keys.
RUN mkdir /keys

# mcr.microsoft.com/dotnet/aspnet:11.0.1-resolute-chiseled-extra (ICU and time-zone data, no shell, no package manager)
FROM mcr.microsoft.com/dotnet/aspnet@sha256:d593c0a912867bbc887bc558ac2dce9bee7d78a37d9be693bec77e45a8a00d33 AS final
WORKDIR /app
COPY --from=build /app/publish ./
COPY --from=build --chown=1654:1654 /keys /keys

# Workstation GC and a conservative heap keep the process inside its memory budget on the shared server (ADR-0028).
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0 \
    DOTNET_GCConserveMemory=7
EXPOSE 8080
# The non-root "app" user of the image (uid 1654).
USER 1654
ENTRYPOINT ["dotnet", "ParkingTracker.AdminWeb.dll"]
