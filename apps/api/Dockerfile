# The API image. Context is apps/api.

FROM python:3.13-slim AS address-data
WORKDIR /src
RUN pip install --no-cache-dir duckdb==1.4.5
COPY address-catalog/build.py address-catalog/build.py
COPY src/FinoboPlatform.Infrastructure/Raadtilbolig/Seed/homes.bin src/FinoboPlatform.Infrastructure/Raadtilbolig/Seed/homes.bin
RUN python address-catalog/build.py /out/addresses.sqlite

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
# The OpenAPI document is committed; generating it here would start the host during the build.
RUN dotnet publish src/FinoboPlatform.Api -c Release -o /out -p:OpenApiGenerateDocumentsOnBuild=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
COPY --from=address-data /out/addresses.sqlite /app/data/addresses.sqlite
ENV ASPNETCORE_HTTP_PORTS=8080
ENV Raadtilbolig__AddressCatalogPath=/app/data/addresses.sqlite
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "FinoboPlatform.Api.dll"]
