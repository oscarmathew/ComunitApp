# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0.405-alpine3.25 AS build
RUN --mount=type=bind,target=/source,readonly \
    mkdir /build && cp /source/Directory.Build.props /build/ \
    && cp -a /source/src /build/src \
    && dotnet publish /build/src/Api/Api.csproj -c Release -o /app /p:UseAppHost=false \
    && rm -rf /build /root/.nuget/packages

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-alpine3.25 AS runtime
USER root
RUN apk add --no-cache curl icu-libs icu-data-full tzdata
WORKDIR /app
COPY --from=build --chown=app:app /app/ ./
ENV ASPNETCORE_HTTP_PORTS=8080
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
USER app
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=20s --retries=12 \
    CMD curl --fail --silent --output /dev/null http://localhost:8080/health/ready || exit 1
ENTRYPOINT ["dotnet", "ComunitApp.Api.dll"]
