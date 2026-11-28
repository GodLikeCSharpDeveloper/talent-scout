FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER root
RUN mkdir -p /home/app/.aspnet/DataProtection-Keys && chown -R $APP_UID:$APP_UID /home/app/.aspnet
USER $APP_UID
WORKDIR /app
EXPOSE 8080
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["TalentScout.Api/TalentScout.Api.csproj","TalentScout.Api/"]
COPY ["TalentScout.Data/TalentScout.Data.csproj", "TalentScout.Data/"]
RUN dotnet restore "./TalentScout.Api/TalentScout.Api.csproj"
COPY . .
WORKDIR "/src/TalentScout.Api"
RUN dotnet build "./TalentScout.Api.csproj" -c $BUILD_CONFIGURATION -o /app/build
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./TalentScout.Api.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "TalentScout.Api.dll"]
