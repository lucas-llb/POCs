# Stages: build (restore + sources) -> test (compiles and runs the xUnit suite) / publish (server) /
# agent-publish (console agent) -> agent-runtime (non-root agent) / runtime (non-root ASP.NET Core server).
# The last stage (runtime) is the default build target; the agent stages build only when targeted.

FROM mcr.microsoft.com/dotnet/sdk:10.0.302 AS build

ENV DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1

WORKDIR /src

# Solution, shared props and project files first, so editing sources does not invalidate the restore layer.
COPY McpDomainServer.sln Directory.Build.props Directory.Packages.props ./
COPY src/McpDomainServer/McpDomainServer.csproj src/McpDomainServer/
COPY src/McpAgentDemo/McpAgentDemo.csproj src/McpAgentDemo/
COPY tests/McpDomainServer.Tests/McpDomainServer.Tests.csproj tests/McpDomainServer.Tests/
RUN dotnet restore McpDomainServer.sln

COPY src/ src/
COPY tests/ tests/


FROM build AS test

RUN dotnet build McpDomainServer.sln -c Release --no-restore

CMD ["dotnet", "test", "McpDomainServer.sln", "-c", "Release", "--no-build"]


FROM build AS publish

RUN dotnet publish src/McpDomainServer/McpDomainServer.csproj -c Release --no-restore -o /app/publish


FROM build AS agent-publish

RUN dotnet publish src/McpAgentDemo/McpAgentDemo.csproj -c Release --no-restore -o /app/publish


# One-shot console agent: no web server, no healthcheck, no writable state.
FROM mcr.microsoft.com/dotnet/runtime:10.0.10 AS agent-runtime

WORKDIR /app
COPY --from=agent-publish /app/publish ./

# APP_UID is the non-root user (uid 1654) that the .NET base image defines.
USER $APP_UID

ENTRYPOINT ["dotnet", "McpAgentDemo.dll"]


FROM mcr.microsoft.com/dotnet/aspnet:10.0.10 AS runtime

# curl serves the container healthcheck; the aspnet image does not include it.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=publish /app/publish ./

# Listen on all interfaces inside the container; the app keeps localhost only outside Docker.
# The public issuer/resource stay http://localhost:8080 because requests reach it through the host.
ENV ASPNETCORE_HTTP_PORTS=8080

# APP_UID is the non-root user (uid 1654) that the aspnet base image defines.
USER $APP_UID

EXPOSE 8080

HEALTHCHECK --interval=10s --timeout=5s --start-period=10s --retries=5 \
    CMD ["curl", "-fsS", "http://127.0.0.1:8080/health"]

ENTRYPOINT ["dotnet", "McpDomainServer.dll"]
