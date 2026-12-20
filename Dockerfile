# Admin BFF image. Built in the .NET SDK image, run on the chiseled ASP.NET Core runtime: no shell, no package
# manager, a non-root user, ICU and time zones included (-extra). Both base images are pinned by digest.
# The package feeds ask for a token even for a public package: it arrives as a BuildKit secret (id=nuget_token),
# mounted for the restore step only - it never lands in a layer or in the image history:
#   docker build --secret id=nuget_token,env=NUGET_TOKEN --build-arg SOURCE_REVISION=<commit> -t admin-bff .

# The SDK is the one global.json names: copied in with the build's settings, it refuses another.
FROM mcr.microsoft.com/dotnet/sdk:10.0.405-resolute@sha256:a291396c6f8008e53f2feae3c2b1a5f6e7413207ca56b21e72536e41a6215ac1 AS build
# The platform the image is for (BuildKit sets it: amd64, arm64): the restore and the publish take it, so the image holds
# a package's native files for that platform alone, not a set for every platform the package ships.
ARG TARGETARCH
WORKDIR /src

# Restore from the project file alone: the layer is reused while no dependency changes.
COPY global.json nuget.config Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/AdminBffService.Api/AdminBffService.Api.csproj src/AdminBffService.Api/
RUN --mount=type=secret,id=nuget_token,env=NUGET_TOKEN \
    NuGetPackageSourceCredentials_PlatformShared="Username=docker;Password=$NUGET_TOKEN" \
    NuGetPackageSourceCredentials_TurnBasedGame="Username=docker;Password=$NUGET_TOKEN" \
    dotnet restore src/AdminBffService.Api/AdminBffService.Api.csproj -a $TARGETARCH

COPY src/ src/
# The commit the image is built from: stamped into the informational version GET /version reports.
ARG SOURCE_REVISION=
RUN dotnet publish src/AdminBffService.Api/AdminBffService.Api.csproj --configuration Release --no-restore -a $TARGETARCH \
    --output /app -p:UseAppHost=false -p:SourceRevisionId=$SOURCE_REVISION

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-resolute-chiseled-extra@sha256:d7907c67789aaf7d5e097dbe44b56519e21b464139cf64e7a44d0e1597a6ecc2
WORKDIR /app
COPY --from=build /app .
EXPOSE 8080
# Docker learns that the process is ready, not only started: it runs this program with --healthcheck, which asks the
# running process's /ready (the exec form - the image has no shell). Every 5 s while it starts, every 30 s after.
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --start-interval=5s --retries=3 \
    CMD ["dotnet", "TurnBasedGame.AdminBffService.Api.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "TurnBasedGame.AdminBffService.Api.dll"]
