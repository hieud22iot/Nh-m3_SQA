FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy the complete source tree so project references always resolve on Linux.
COPY src/ ./src/

# Restore and publish in one command. Do not use --no-restore here because
# Docker Desktop can reuse a stale restore layer from a previous build.
RUN dotnet publish ./src/NotificationService/NotificationService.csproj     --configuration Release     --output /app/publish     /p:UseAppHost=false     --verbosity minimal

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
COPY --from=build /app/publish/ ./
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "NotificationService.dll"]
