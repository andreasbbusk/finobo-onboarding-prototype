# The API image. Context is apps/api.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
# The OpenAPI document is committed; generating it here would start the host during the build.
RUN dotnet publish src/FinoboPlatform.Api -c Release -o /out -p:OpenApiGenerateDocumentsOnBuild=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_HTTP_PORTS=8080
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "FinoboPlatform.Api.dll"]
