# Build context: root repo (lihat docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Web/HRIS.Web/HRIS.Web.csproj src/Web/HRIS.Web/
RUN dotnet restore src/Web/HRIS.Web/HRIS.Web.csproj
COPY src/Web/HRIS.Web/ src/Web/HRIS.Web/
RUN dotnet publish src/Web/HRIS.Web/HRIS.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
# Folder kunci enkripsi cookie; dipasang sebagai volume agar login bertahan saat container dibuat ulang.
RUN mkdir -p /keys && chown $APP_UID /keys
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DataProtection__KeysPath=/keys
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "HRIS.Web.dll"]
