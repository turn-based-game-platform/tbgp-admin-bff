# Admin BFF image. Built in the .NET SDK image, run on the chiseled ASP.NET Core runtime: no shell, no package
# manager, a non-root user, ICU and time zones included (-extra). Both base images are pinned by digest.
# The token for the private package feeds arrives as a BuildKit secret (id=nuget_token), mounted for the restore step
# only - it never lands in a layer or in the image history:
#   docker build --secret id=nuget_token,env=NUGET_TOKEN --build-arg SOURCE_REVISION=<commit> -t admin-bff .

# The SDK is the one global.json names: copied in with the build's settings, it refuses another.
FROM mcr.microsoft.com/dotnet/sdk:10.0.404-resolute@sha256:f685dd6b5a970778b53cead9a11cf54206c4b4fc3c97e4424a59b8bff9aa43d7 AS build
WORKDIR /src

# Restore from the project file alone: the layer is reused while no dependency changes.
COPY global.json nuget.config Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/AdminBffService.Api/AdminBffService.Api.csproj src/AdminBffService.Api/
RUN --mount=type=secret,id=nuget_token,env=NUGET_TOKEN \
    NuGetPackageSourceCredentials_PlatformShared="Username=docker;Password=$NUGET_TOKEN" \
    NuGetPackageSourceCredentials_TurnBasedGame="Username=docker;Password=$NUGET_TOKEN" \
    dotnet restore src/AdminBffService.Api/AdminBffService.Api.csproj

COPY src/ src/
# The commit the image is built from: stamped into the informational version GET /version reports.
ARG SOURCE_REVISION=
RUN dotnet publish src/AdminBffService.Api/AdminBffService.Api.csproj --configuration Release --no-restore \
    --output /app -p:UseAppHost=false -p:SourceRevisionId=$SOURCE_REVISION

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-resolute-chiseled-extra@sha256:728d90568c65ec25adf8bacd9da65356a7f5bbeb37eaca1193e6ed082900a1bc
WORKDIR /app
COPY --from=build /app .
EXPOSE 8080
# Docker learns that the process is ready, not only started: it runs this program with --healthcheck, which asks the
# running process's /ready (the exec form - the image has no shell). Every 5 s while it starts, every 30 s after.
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --start-interval=5s --retries=3 \
    CMD ["dotnet", "TurnBasedGame.AdminBffService.Api.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "TurnBasedGame.AdminBffService.Api.dll"]
