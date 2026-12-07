FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ai-product-discovery-rag.slnx ./
COPY src/Discovery.Domain/Discovery.Domain.csproj src/Discovery.Domain/
COPY src/Discovery.Infrastructure/Discovery.Infrastructure.csproj src/Discovery.Infrastructure/
COPY src/Discovery.Api/Discovery.Api.csproj src/Discovery.Api/

RUN dotnet restore src/Discovery.Api/Discovery.Api.csproj

COPY src/ src/
COPY samples/ samples/

RUN dotnet publish src/Discovery.Api/Discovery.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
COPY --from=build /src/samples ./samples

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "Discovery.Api.dll"]
