FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

COPY global.json Directory.Build.props Directory.Packages.props CmsSync.slnx ./
COPY src/CmsSync.Api/CmsSync.Api.csproj src/CmsSync.Api/
COPY src/CmsSync.Core/CmsSync.Core.csproj src/CmsSync.Core/
COPY src/CmsSync.Infrastructure/CmsSync.Infrastructure.csproj src/CmsSync.Infrastructure/
COPY tests/CmsSync.IntegrationTests/CmsSync.IntegrationTests.csproj tests/CmsSync.IntegrationTests/
RUN dotnet restore CmsSync.slnx

COPY . .
RUN dotnet publish src/CmsSync.Api/CmsSync.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
RUN mkdir /data && chown app:app /data
COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app

ENTRYPOINT ["dotnet", "CmsSync.Api.dll"]
