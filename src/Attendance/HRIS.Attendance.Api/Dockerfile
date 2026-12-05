# Build context: root repo (lihat docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/BuildingBlocks/HRIS.BuildingBlocks/HRIS.BuildingBlocks.csproj src/BuildingBlocks/HRIS.BuildingBlocks/
COPY src/Attendance/HRIS.Attendance.Api/HRIS.Attendance.Api.csproj src/Attendance/HRIS.Attendance.Api/
RUN dotnet restore src/Attendance/HRIS.Attendance.Api/HRIS.Attendance.Api.csproj
COPY src/BuildingBlocks/HRIS.BuildingBlocks/ src/BuildingBlocks/HRIS.BuildingBlocks/
COPY src/Attendance/HRIS.Attendance.Api/ src/Attendance/HRIS.Attendance.Api/
RUN dotnet publish src/Attendance/HRIS.Attendance.Api/HRIS.Attendance.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "HRIS.Attendance.Api.dll"]
