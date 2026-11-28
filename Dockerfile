FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY SchoolManagement.csproj ./
RUN dotnet restore SchoolManagement.csproj
COPY . ./
RUN dotnet publish SchoolManagement.csproj -c Release -o /app/publish /p:UseAppHost=false --no-restore

FROM runtime AS final
WORKDIR /app
COPY --from=build /app/publish ./
COPY appsettings.example.json ./appsettings.json
RUN mkdir -p /app/wwwroot/uploads && chown -R $APP_UID /app/wwwroot/uploads
USER $APP_UID
ENTRYPOINT ["sh", "-c", "export ASPNETCORE_URLS=http://+:${PORT:-8080}; exec dotnet SchoolManagement.dll"]
