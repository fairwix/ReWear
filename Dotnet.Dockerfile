FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Shared/Shared.csproj Shared/
COPY CartService/CartService.csproj CartService/
COPY ImageService/ImageService.csproj ImageService/
COPY OrderService/OrderService.csproj OrderService/
COPY CatalogService/CatalogService.API/*.csproj CatalogService/CatalogService.API/
COPY CatalogService/CatalogService.Infrastructure/*.csproj CatalogService/CatalogService.Infrastructure/
COPY CatalogService/CatalogService.Application/*.csproj CatalogService/CatalogService.Application/
COPY CatalogService/CatalogService.Domain/*.csproj CatalogService/CatalogService.Domain/
COPY ReWear.sln .
RUN dotnet restore ReWear.sln
ARG PROJECT
COPY . .
RUN dotnet publish "$PROJECT" --no-restore -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet"]
