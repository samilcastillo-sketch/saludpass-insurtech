FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY SaludPass.sln ./
COPY src/backend-dotnet/SaludPass.Domain/*.csproj src/backend-dotnet/SaludPass.Domain/
COPY src/backend-dotnet/SaludPass.Application/*.csproj src/backend-dotnet/SaludPass.Application/
COPY src/backend-dotnet/SaludPass.Infrastructure/*.csproj src/backend-dotnet/SaludPass.Infrastructure/
COPY src/backend-dotnet/SaludPass.Api/*.csproj src/backend-dotnet/SaludPass.Api/
COPY tests/SaludPass.Tests/*.csproj tests/SaludPass.Tests/
RUN dotnet restore src/backend-dotnet/SaludPass.Api/SaludPass.Api.csproj

COPY src/backend-dotnet/ src/backend-dotnet/
RUN dotnet publish src/backend-dotnet/SaludPass.Api/SaludPass.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "SaludPass.Api.dll"]
