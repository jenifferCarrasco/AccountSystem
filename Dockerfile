FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY global.json ./
COPY src/AccountSystem.API/*.csproj src/AccountSystem.API/
COPY src/AccountSystem.Application/*.csproj src/AccountSystem.Application/
COPY src/AccountSystem.Domain/*.csproj src/AccountSystem.Domain/
COPY src/AccountSystem.Infrastructure/*.csproj src/AccountSystem.Infrastructure/
RUN dotnet restore src/AccountSystem.API/AccountSystem.API.csproj
COPY src/ src/
RUN dotnet publish src/AccountSystem.API/AccountSystem.API.csproj -c Release --no-restore -o /publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish/ ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "AccountSystem.API.dll"]
