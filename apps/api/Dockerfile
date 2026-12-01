FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Manifests first so a source edit reuses the restore layer.
# .editorconfig scopes analyzer severities; without it, generated EF code fails the build.
COPY global.json .editorconfig Directory.Build.props Directory.Build.targets Directory.Packages.props ./
COPY src/FinoboPlatform.Api/FinoboPlatform.Api.csproj src/FinoboPlatform.Api/
COPY src/FinoboPlatform.Calculator/FinoboPlatform.Calculator.csproj src/FinoboPlatform.Calculator/
COPY src/FinoboPlatform.Core/FinoboPlatform.Core.csproj src/FinoboPlatform.Core/
COPY src/FinoboPlatform.Email/FinoboPlatform.Email.csproj src/FinoboPlatform.Email/
COPY src/FinoboPlatform.HubSpotUpload/FinoboPlatform.HubSpotUpload.csproj src/FinoboPlatform.HubSpotUpload/
COPY src/FinoboPlatform.Infrastructure/FinoboPlatform.Infrastructure.csproj src/FinoboPlatform.Infrastructure/
RUN dotnet restore src/FinoboPlatform.Api/FinoboPlatform.Api.csproj

COPY src/ src/
# Infrastructure embeds the redaction rules, so its build fails without them.
COPY pii-redaction.json ./

# Document generation writes outside the image and is already gated in CI.
RUN dotnet publish src/FinoboPlatform.Api/FinoboPlatform.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app \
    -p:OpenApiGenerateDocumentsOnBuild=false

# -extra has ICU and tzdata. Plain chiseled runs globalization-invariant:
# da-DK and Europe/Copenhagen fail after /health already returned 200.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS runtime
WORKDIR /app
COPY --from=build /app .

EXPOSE 8080
USER $APP_UID
# The tag this image is pushed under, reported as its Sentry release. Last, so a new value
# reuses every layer above it.
ARG SENTRY_RELEASE
ENV SENTRY_RELEASE=$SENTRY_RELEASE
ENTRYPOINT ["dotnet", "FinoboPlatform.Api.dll"]
