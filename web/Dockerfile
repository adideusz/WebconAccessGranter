# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Wspoldzielony kod z wersja WinForms - projekt webowy linkuje go jako ../*.cs,
# wiec musi wyladowac poziom wyzej niz web/. Kontekst builda = katalog repo.
COPY Models.cs WebconClient.cs GrantRunner.cs ./
COPY web/ ./web/

RUN dotnet publish web/WebconAccessGranter.Web.csproj -c Release -o /app

# ---------- runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app ./

# W kontenerze musimy sluchac na 0.0.0.0; na zewnatrz port publikujemy
# wylacznie na 127.0.0.1 (patrz docker-compose.yml), bo w konfiguracji jest ClientSecret.
ENV ASPNETCORE_URLS=http://0.0.0.0:8080 \
    ReportDirectory=/app/out

# Obrazy .NET 8 maja gotowego uzytkownika nie-root o nazwie "app".
RUN mkdir -p /app/out /app/config && chown -R app /app
USER app

EXPOSE 8080
ENTRYPOINT ["dotnet", "WebconAccessGranter.Web.dll"]
