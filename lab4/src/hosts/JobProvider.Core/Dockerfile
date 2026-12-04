FROM mcr.microsoft.com/dotnet/runtime:10.0 AS base
USER $APP_UID
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["src/hosts/JobProvider.Core/JobProvider.Core.csproj", "src/hosts/JobProvider.Core/"]
RUN dotnet restore "src/hosts/JobProvider.Core/JobProvider.Core.csproj"
COPY . .
WORKDIR "/src/src/hosts/JobProvider.Core"
RUN dotnet build "./JobProvider.Core.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./JobProvider.Core.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "JobProvider.Core.dll"]
