FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend/ .
COPY database/migrations /app/migrations
RUN dotnet restore Workshop.sln
RUN dotnet publish src/Workshop.Api/Workshop.Api.csproj -c Release -o /app/publish --no-restore

FROM maven:3.9-eclipse-temurin-21 AS invoice-tools
WORKDIR /src
RUN mkdir -p /opt/invoice-tools
RUN mvn -B org.apache.maven.plugins:maven-dependency-plugin:3.8.1:get \
    -Dartifact=org.mustangproject:validator:2.26.0:jar:shaded \
    -Dtransitive=false
RUN cp /root/.m2/repository/org/mustangproject/validator/2.26.0/validator-2.26.0-shaded.jar /opt/invoice-tools/mustang-validator-2.26.0-shaded.jar \
    && printf '23e9a985858e9926bd4d820634d7cf1dad418267fe3fa22df14ce2613c106057  /opt/invoice-tools/mustang-validator-2.26.0-shaded.jar\n' | sha256sum --check
COPY backend/tools/einvoice/src/InvoiceTool.java /src/InvoiceTool.java
RUN mkdir -p /opt/invoice-tools/classes \
    && javac -encoding UTF-8 -cp /opt/invoice-tools/mustang-validator-2.26.0-shaded.jar -d /opt/invoice-tools/classes /src/InvoiceTool.java \
    && jar --create --file /opt/invoice-tools/invoice-einvoice-tool.jar -C /opt/invoice-tools/classes .

FROM eclipse-temurin:21-jre AS invoice-jre

FROM mcr.microsoft.com/dotnet/aspnet:10.0
RUN apt-get update && apt-get install -y --no-install-recommends imagemagick tesseract-ocr tesseract-ocr-deu tesseract-ocr-eng && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
COPY --from=build /app/migrations ./migrations
COPY --from=invoice-jre /opt/java/openjdk /opt/java/openjdk
COPY --from=invoice-tools /opt/invoice-tools /app/tools/invoice-einvoice
ENV JAVA_HOME=/opt/java/openjdk
ENV PATH="/opt/java/openjdk/bin:${PATH}"
ENV ASPNETCORE_HTTP_PORTS=8080
ENTRYPOINT ["dotnet", "Workshop.Api.dll"]
