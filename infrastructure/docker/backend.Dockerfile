FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY nuget.config InfrastructureControlCenter.sln ./
COPY Domain/Domain.csproj Domain/
COPY Application/Application.csproj Application/
COPY Infrastructure/Infrastructure.csproj Infrastructure/
COPY Security/Security.csproj Security/
COPY Modules/Modules.csproj Modules/
COPY Connectors/Aws/AwsConnector.csproj Connectors/Aws/
COPY Connectors/Azure/AzureConnector.csproj Connectors/Azure/
COPY Connectors/Docker/DockerConnector.csproj Connectors/Docker/
COPY Connectors/HyperV/HyperVConnector.csproj Connectors/HyperV/
COPY Connectors/Kvm/KvmConnector.csproj Connectors/Kvm/
COPY Connectors/Proxmox/ProxmoxConnector.csproj Connectors/Proxmox/
COPY Connectors/VMware/VMwareConnector.csproj Connectors/VMware/
COPY API/API.csproj API/

RUN dotnet restore API/API.csproj --configfile nuget.config

COPY . .
RUN dotnet publish API/API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && adduser --disabled-password --gecos "" appuser \
    && chown -R appuser:appuser /app

USER appuser
COPY --from=build /app/publish .

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["sh", "-c", "exec dotnet API.dll --urls http://0.0.0.0:${PORT:-8080}"]
