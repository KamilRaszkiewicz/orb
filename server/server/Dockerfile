# Backend — ASP.NET Core (.NET 10). Build context: this directory (server/server).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first (cached unless the csproj changes).
COPY Orb.Server.csproj ./
RUN dotnet restore

# Build + publish.
COPY . ./
RUN dotnet publish Orb.Server.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Orb.Server.dll"]
