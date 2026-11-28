# Imagem da API "Vale a pena?" (tela do chat em React + API REST).
# Construir:  docker build -t vale-a-pena .
# A configuração vem de variáveis de ambiente (veja docs/ARQUITETURA.md, "Publicação").

# 1. Tela do chat (React + TypeScript + Tailwind), gerada dentro do wwwroot da API.
FROM node:24-alpine AS web
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

# 2. API em .NET.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Chatbot.Api/Chatbot.Api.csproj src/Chatbot.Api/
RUN dotnet restore src/Chatbot.Api/Chatbot.Api.csproj
COPY src/ src/
COPY --from=web /src/src/Chatbot.Api/wwwroot src/Chatbot.Api/wwwroot
RUN dotnet publish src/Chatbot.Api/Chatbot.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# O driver do PostgreSQL (Npgsql) procura a biblioteca do Kerberos ao conectar; sem ela, só registra um erro inofensivo.
RUN apt-get update && apt-get install -y --no-install-recommends libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    Banco__AplicarMigrationsAoIniciar=true \
    Publicacao__AtrasDeProxy=true
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Chatbot.Api.dll"]
