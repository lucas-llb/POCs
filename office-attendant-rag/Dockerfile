# Stages: build (restore + sources) -> test (compiles and runs the xUnit suite) / publish -> runtime (non-root ASP.NET Core server).
# The last stage (runtime) is the default build target.

FROM mcr.microsoft.com/dotnet/sdk:10.0.403 AS build

ENV DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1

WORKDIR /src

# Solution, shared props and project files first, so editing sources does not invalidate the restore layer.
COPY OfficeAttendant.sln Directory.Build.props Directory.Packages.props ./
COPY src/OfficeAttendant/OfficeAttendant.csproj src/OfficeAttendant/
COPY tests/OfficeAttendant.Tests/OfficeAttendant.Tests.csproj tests/OfficeAttendant.Tests/
RUN dotnet restore OfficeAttendant.sln

COPY knowledge/ knowledge/
COPY src/ src/
COPY tests/ tests/


FROM build AS test

RUN dotnet build OfficeAttendant.sln -c Release --no-restore

CMD ["dotnet", "test", "OfficeAttendant.sln", "-c", "Release", "--no-build"]


FROM build AS publish

RUN dotnet publish src/OfficeAttendant/OfficeAttendant.csproj -c Release --no-restore -o /app/publish


FROM mcr.microsoft.com/dotnet/aspnet:10.0.14 AS runtime

# curl serves the container healthcheck.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=publish /app/publish ./

ENV ASPNETCORE_HTTP_PORTS=8000

# APP_UID is the non-root user (uid 1654) that the aspnet base image defines.
USER $APP_UID

EXPOSE 8000

# Startup ingestion can wait on Qdrant/embeddings (up to 30 x 2 s), hence the long start period.
HEALTHCHECK --interval=15s --timeout=5s --start-period=90s --retries=5 \
    CMD ["curl", "-fsS", "http://127.0.0.1:8000/health"]

ENTRYPOINT ["dotnet", "OfficeAttendant.dll"]
