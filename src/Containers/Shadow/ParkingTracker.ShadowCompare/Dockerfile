# syntax=docker/dockerfile:1
# Build context: the repository root.
#   docker build -f src/Containers/Shadow/ParkingTracker.ShadowCompare/Dockerfile \
#     --secret id=github_packages_user,env=GITHUB_PACKAGES_USER \
#     --secret id=github_packages_token,env=GITHUB_PACKAGES_TOKEN -t parking-tracker-shadow .
# The Pivot packages come from GitHub Packages; the credentials are BuildKit secrets, never a build argument or a layer.

# mcr.microsoft.com/dotnet/sdk:10.0
FROM mcr.microsoft.com/dotnet/sdk@sha256:bef136a371963aaa46ec97882845ef6f54dec15728bb4b128b1c2a400ffbc9b4 AS build
WORKDIR /src

# Package and project files first, so the restore layer survives a change of source.
COPY global.json nuget.config .editorconfig Directory.Build.props Directory.Packages.props stylecop.json ./
COPY src/Containers/Shadow/ParkingTracker.ShadowCompare/ParkingTracker.ShadowCompare.csproj src/Containers/Shadow/ParkingTracker.ShadowCompare/
COPY src/Containers/Aspire/Defaults/ParkingTracker.ServiceDefaults/ParkingTracker.ServiceDefaults.csproj src/Containers/Aspire/Defaults/ParkingTracker.ServiceDefaults/
COPY src/Infrastructure/ParkingTracker.Persistence.EntityFrameworkCore/ParkingTracker.Persistence.EntityFrameworkCore.csproj src/Infrastructure/ParkingTracker.Persistence.EntityFrameworkCore/
COPY src/Core/ParkingTracker.Domain/ParkingTracker.Domain.csproj src/Core/ParkingTracker.Domain/
COPY src/Core/ParkingTracker.Backend.Application/ParkingTracker.Backend.Application.csproj src/Core/ParkingTracker.Backend.Application/
COPY src/Core/ParkingTracker.Contracts/ParkingTracker.Contracts.csproj src/Core/ParkingTracker.Contracts/
COPY src/Infrastructure/ParkingTracker.Infrastructure.Upstream/ParkingTracker.Infrastructure.Upstream.csproj src/Infrastructure/ParkingTracker.Infrastructure.Upstream/
COPY src/Core/ParkingTracker.Application/ParkingTracker.Application.csproj src/Core/ParkingTracker.Application/
COPY src/Infrastructure/ParkingTracker.Infrastructure/ParkingTracker.Infrastructure.csproj src/Infrastructure/ParkingTracker.Infrastructure/
RUN --mount=type=secret,id=github_packages_user,env=GITHUB_PACKAGES_USER \
    --mount=type=secret,id=github_packages_token,env=GITHUB_PACKAGES_TOKEN \
    dotnet restore src/Containers/Shadow/ParkingTracker.ShadowCompare/ParkingTracker.ShadowCompare.csproj

COPY src/Containers/Shadow/ParkingTracker.ShadowCompare/ src/Containers/Shadow/ParkingTracker.ShadowCompare/
COPY src/Containers/Aspire/Defaults/ParkingTracker.ServiceDefaults/ src/Containers/Aspire/Defaults/ParkingTracker.ServiceDefaults/
COPY src/Infrastructure/ParkingTracker.Persistence.EntityFrameworkCore/ src/Infrastructure/ParkingTracker.Persistence.EntityFrameworkCore/
COPY src/Core/ParkingTracker.Domain/ src/Core/ParkingTracker.Domain/
COPY src/Core/ParkingTracker.Backend.Application/ src/Core/ParkingTracker.Backend.Application/
COPY src/Core/ParkingTracker.Contracts/ src/Core/ParkingTracker.Contracts/
COPY src/Infrastructure/ParkingTracker.Infrastructure.Upstream/ src/Infrastructure/ParkingTracker.Infrastructure.Upstream/
COPY src/Core/ParkingTracker.Application/ src/Core/ParkingTracker.Application/
COPY src/Infrastructure/ParkingTracker.Infrastructure/ src/Infrastructure/ParkingTracker.Infrastructure/
RUN dotnet publish src/Containers/Shadow/ParkingTracker.ShadowCompare/ParkingTracker.ShadowCompare.csproj \
    --no-restore -c Release -o /app/publish -p:UseAppHost=false

# mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra (ICU and time-zone data, no shell, no package manager)
FROM mcr.microsoft.com/dotnet/aspnet@sha256:cae5b962bfb786606def03d250c6a645cc98839095c89e806e4bd8978a68115b AS final
WORKDIR /app
COPY --from=build /app/publish ./

# Workstation GC and a conservative heap keep the process inside its memory budget on the shared server (ADR-0028).
ENV DOTNET_gcServer=0 \
    DOTNET_GCConserveMemory=7
# The non-root "app" user of the image (uid 1654).
USER 1654
ENTRYPOINT ["dotnet", "ParkingTracker.ShadowCompare.dll"]
