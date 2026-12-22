FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY BadgeQuill.slnx ./
COPY src/BadgeQuill.Core/BadgeQuill.Core.csproj src/BadgeQuill.Core/
COPY src/BadgeQuill.Domain/BadgeQuill.Domain.csproj src/BadgeQuill.Domain/
COPY src/BadgeQuill.Application/BadgeQuill.Application.csproj src/BadgeQuill.Application/
COPY src/BadgeQuill.Persistence/BadgeQuill.Persistence.csproj src/BadgeQuill.Persistence/
COPY src/BadgeQuill.Infrastructure/BadgeQuill.Infrastructure.csproj src/BadgeQuill.Infrastructure/
COPY src/BadgeQuill.WebAPI/BadgeQuill.WebAPI.csproj src/BadgeQuill.WebAPI/

RUN dotnet restore src/BadgeQuill.WebAPI/BadgeQuill.WebAPI.csproj

COPY src/ src/
RUN dotnet publish src/BadgeQuill.WebAPI/BadgeQuill.WebAPI.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends libfontconfig1 curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /app/storage/private /app/storage/assets \
    && chown -R app:app /app

COPY --from=build --chown=app:app /app/publish ./

USER app

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

HEALTHCHECK --interval=15s --timeout=5s --start-period=15s --retries=3 \
    CMD curl -fsS http://localhost:8080/api/health || exit 1

ENTRYPOINT ["dotnet", "BadgeQuill.WebAPI.dll"]
