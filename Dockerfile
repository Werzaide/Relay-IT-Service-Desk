FROM node:22-bookworm-slim AS frontend
WORKDIR /app
COPY frontend/package.json frontend/
RUN npm --prefix frontend install --no-audit --no-fund
COPY frontend/ frontend/
RUN npm --prefix frontend run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app
COPY src/ src/
COPY --from=frontend /app/src/ServiceDesk.Web/wwwroot/ src/ServiceDesk.Web/wwwroot/
RUN dotnet publish src/ServiceDesk.Web/ServiceDesk.Web.csproj -c Release -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish/ ./
RUN mkdir -p /data && chown -R app:app /data
USER app
ENV ASPNETCORE_HTTP_PORTS=5080
EXPOSE 5080
ENTRYPOINT ["dotnet","ServiceDesk.Web.dll"]
