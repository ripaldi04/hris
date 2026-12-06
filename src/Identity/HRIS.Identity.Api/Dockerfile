# Build context: root repo (lihat docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/BuildingBlocks/HRIS.BuildingBlocks/HRIS.BuildingBlocks.csproj src/BuildingBlocks/HRIS.BuildingBlocks/
COPY src/Identity/HRIS.Identity.Api/HRIS.Identity.Api.csproj src/Identity/HRIS.Identity.Api/
RUN dotnet restore src/Identity/HRIS.Identity.Api/HRIS.Identity.Api.csproj
COPY src/BuildingBlocks/HRIS.BuildingBlocks/ src/BuildingBlocks/HRIS.BuildingBlocks/
COPY src/Identity/HRIS.Identity.Api/ src/Identity/HRIS.Identity.Api/
RUN dotnet publish src/Identity/HRIS.Identity.Api/HRIS.Identity.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
# Kunci Data Protection (untuk enkripsi rahasia MFA) disimpan di volume supaya tidak hilang saat container dibuat ulang.
RUN mkdir -p /keys && chown $APP_UID /keys
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DataProtection__KeysPath=/keys
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "HRIS.Identity.Api.dll"]
