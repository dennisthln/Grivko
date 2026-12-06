FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend/ .
COPY database/migrations /app/migrations
RUN dotnet restore Workshop.sln
RUN dotnet publish src/Workshop.Api/Workshop.Api.csproj -c Release -o /app/publish --no-restore
FROM mcr.microsoft.com/dotnet/aspnet:10.0
RUN apt-get update && apt-get install -y --no-install-recommends imagemagick tesseract-ocr tesseract-ocr-deu tesseract-ocr-eng && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
COPY --from=build /app/migrations ./migrations
ENV ASPNETCORE_HTTP_PORTS=8080
ENTRYPOINT ["dotnet", "Workshop.Api.dll"]
