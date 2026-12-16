#See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

ARG BASE_IMAGE=mcr.microsoft.com/dotnet/aspnet:10.0
ARG BUILD_IMAGE=mcr.microsoft.com/dotnet/sdk:10.0

FROM ${BASE_IMAGE} AS base
WORKDIR /app

ENV ASPNETCORE_URLS="http://[::]:8080"

FROM --platform=$BUILDPLATFORM ${BUILD_IMAGE} AS build
WORKDIR /src
COPY ["src/Site/Site.csproj", "src/Site/"]
COPY ["src/OrchardCore.Transformalize/OrchardCore.Transformalize.csproj", "src/OrchardCore.Transformalize/"]
COPY ["src/OrchardCore.Proxy/OrchardCore.Proxy.csproj", "src/OrchardCore.Proxy/"]
COPY ["src/OrchardCore.BootswatchTheme/OrchardCore.BootswatchTheme.csproj", "src/OrchardCore.BootswatchTheme/"]
COPY ["src/OrchardCore.BootswatchTheme.Settings/OrchardCore.BootswatchTheme.Settings.csproj", "src/OrchardCore.BootswatchTheme.Settings/"]
COPY ["src/OrchardCoreContrib.ContentPermissions/OrchardCoreContrib.ContentPermissions.csproj", "src/OrchardCoreContrib.ContentPermissions/"]
RUN dotnet restore "src/Site/Site.csproj"
COPY . .
WORKDIR "/src/src/Site"
RUN dotnet build "Site.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "Site.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Site.dll"]
