# Build context: root repo (lihat docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Identity/HRIS.Identity.Api/HRIS.Identity.Api.csproj src/Identity/HRIS.Identity.Api/
RUN dotnet restore src/Identity/HRIS.Identity.Api/HRIS.Identity.Api.csproj
COPY src/Identity/HRIS.Identity.Api/ src/Identity/HRIS.Identity.Api/
RUN dotnet publish src/Identity/HRIS.Identity.Api/HRIS.Identity.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "HRIS.Identity.Api.dll"]
