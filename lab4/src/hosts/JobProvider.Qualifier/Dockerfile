FROM mcr.microsoft.com/dotnet/runtime:10.0 AS base
USER $APP_UID
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["src/hosts/JobProvider.Qualifier/JobProvider.Qualifier.csproj", "src/hosts/JobProvider.Qualifier/"]
RUN dotnet restore "src/hosts/JobProvider.Qualifier/JobProvider.Qualifier.csproj"
COPY . .
WORKDIR "/src/src/hosts/JobProvider.Qualifier/JobProvider.Qualifier"
RUN dotnet build "./JobProvider.Qualifier.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./JobProvider.Qualifier.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "JobProvider.Qualifier.dll"]
