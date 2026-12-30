
Dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/Mafia.Server -c Release -o /app
 
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# The hosting service tells us which port to use.
CMD ["sh", "-c", "dotnet Mafia.Server.dll --urls http://0.0.0.0:${PORT:-8080}"]
 