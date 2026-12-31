FROM node:24-alpine AS front
WORKDIR /repo/web
COPY web/package.json web/package-lock.json ./
COPY web/vendor/ vendor/
RUN npm ci
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilacion
WORKDIR /repo
COPY Directory.Build.props nuget.config ./
COPY paquetes/ paquetes/
COPY src/DrinkTrack.Domain/*.csproj src/DrinkTrack.Domain/
COPY src/DrinkTrack.Application/*.csproj src/DrinkTrack.Application/
COPY src/Artifact.DrinkTrack.MySql/*.csproj src/Artifact.DrinkTrack.MySql/
COPY src/DrinkTrack.Api/*.csproj src/DrinkTrack.Api/
RUN dotnet restore src/DrinkTrack.Api
COPY src/ src/
COPY --from=front /repo/src/DrinkTrack.Api/wwwroot src/DrinkTrack.Api/wwwroot
RUN dotnet publish src/DrinkTrack.Api -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=compilacion /app .
USER $APP_UID
EXPOSE 8080
# ZeroDeployer mira /health por su cuenta. Esto es para quien la levante con Docker a secas; la imagen no trae curl.
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s --retries=4 CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health HTTP/1.0\\r\\n\\r\\n' >&3 && head -1 <&3 | grep -q ' 200 '"]
ENTRYPOINT ["dotnet", "DrinkTrack.Api.dll"]
