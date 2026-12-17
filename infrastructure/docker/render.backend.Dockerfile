FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY backend/nuget.config backend/InfrastructureControlCenter.sln ./
COPY backend/Domain/Domain.csproj Domain/
COPY backend/Application/Application.csproj Application/
COPY backend/Infrastructure/Infrastructure.csproj Infrastructure/
COPY backend/Security/Security.csproj Security/
COPY backend/Modules/Modules.csproj Modules/
COPY backend/Connectors/Aws/AwsConnector.csproj Connectors/Aws/
COPY backend/Connectors/Azure/AzureConnector.csproj Connectors/Azure/
COPY backend/Connectors/Docker/DockerConnector.csproj Connectors/Docker/
COPY backend/Connectors/HyperV/HyperVConnector.csproj Connectors/HyperV/
COPY backend/Connectors/Kvm/KvmConnector.csproj Connectors/Kvm/
COPY backend/Connectors/Proxmox/ProxmoxConnector.csproj Connectors/Proxmox/
COPY backend/Connectors/VMware/VMwareConnector.csproj Connectors/VMware/
COPY backend/API/API.csproj API/

RUN dotnet restore API/API.csproj --configfile nuget.config

COPY backend/ .
RUN dotnet publish API/API.csproj -c Release -o /app/publish --no-restore

# Build native agent binaries so /install/* and /api/v1/agents/binaries/* work in Render/cloud deployments
WORKDIR /agents-src
COPY agents/ ./
RUN mkdir -p /app/agents-dist \
 && dotnet publish Linux/Service/LinuxAgent.csproj --configfile /src/nuget.config -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o /tmp/linux-x64 \
 && cp /tmp/linux-x64/infracontrol-agent /app/agents-dist/infracontrol-agent-linux-x64 \
 && dotnet publish Linux/Service/LinuxAgent.csproj --configfile /src/nuget.config -c Release -r linux-arm64 --self-contained true -p:PublishSingleFile=true -o /tmp/linux-arm64 \
 && cp /tmp/linux-arm64/infracontrol-agent /app/agents-dist/infracontrol-agent-linux-arm64 \
 && dotnet publish Windows/Service/WindowsAgent.csproj --configfile /src/nuget.config -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o /tmp/win-x64 \
 && cp /tmp/win-x64/InfrastructureControlAgent.exe /app/agents-dist/InfrastructureControlAgent-win-x64.exe \
 && rm -rf /tmp/linux-x64 /tmp/linux-arm64 /tmp/win-x64

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && adduser --disabled-password --gecos "" appuser \
    && chown -R appuser:appuser /app

USER appuser
COPY --from=build /app/publish .
COPY --chown=appuser:appuser agents/Linux/Installer /app/agents/Linux/Installer
COPY --chown=appuser:appuser agents/Windows/Installer /app/agents/Windows/Installer
COPY --from=build --chown=appuser:appuser /app/agents-dist /app/agents-dist

EXPOSE 8080
ENTRYPOINT ["sh", "-c", "exec dotnet API.dll --urls http://0.0.0.0:${PORT:-8080}"]
