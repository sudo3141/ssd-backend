# syntax=docker/dockerfile:1

# ---- Build: full .NET SDK ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, from the project files only, so this layer is cached until a dependency changes.
COPY global.json ./
COPY src/CodeRoom.Api/CodeRoom.Api.csproj                       src/CodeRoom.Api/
COPY src/CodeRoom.Domain/CodeRoom.Domain.csproj                 src/CodeRoom.Domain/
COPY src/CodeRoom.Infrastructure/CodeRoom.Infrastructure.csproj src/CodeRoom.Infrastructure/
RUN dotnet restore src/CodeRoom.Api/CodeRoom.Api.csproj

COPY src/ src/
RUN dotnet publish src/CodeRoom.Api/CodeRoom.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---- Runtime: ASP.NET Core only (much smaller, no SDK) ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Uploaded media lives on a named volume mounted here; the non-root app user must own it.
RUN mkdir -p /app/media && chown "$APP_UID" /app/media

COPY --from=build /app/publish .

USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "CodeRoom.Api.dll"]
