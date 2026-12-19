# Build context: the output of dotnet publish, containing no deployment secrets.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-alpine3.25
USER root
RUN apk add --no-cache curl icu-libs icu-data-full tzdata
WORKDIR /app
COPY --chown=app:app . ./
ENV ASPNETCORE_HTTP_PORTS=8080
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
USER app
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=20s --retries=12 \
    CMD curl --fail --silent --output /dev/null http://localhost:8080/health/ready || exit 1
ENTRYPOINT ["dotnet", "ComunitApp.Api.dll"]
